/**
 * On-device vision for custom screens, with Google's MediaPipe (Apache-2.0): hands, face, pose, objects and image labels.
 * Camera frames are processed in the browser and never sent to the app's server or to NeoApps. The engine is served by the
 * app itself (/mediapipe/wasm/, copied into the build only when a screen imports this file); the model file is downloaded
 * once from Google's model storage unless you pass your own `model` URL (e.g. one in the app's public folder).
 *
 *   import { useCamera, startVision, drawPoints } from "../neoapps/vision";
 *   const { videoRef, ready, error } = useCamera();
 *   useEffect(() => ready ? startVision("hands", videoRef.current!, (r) => setCount(r.landmarks.length)) : undefined, [ready]);
 *   return <video ref={videoRef} playsInline muted />;
 *
 * Ask the person before turning the camera on, explain what it's for, and store results (counts, labels), not images.
 */
import { useEffect, useRef, useState } from "react";
import {
  FaceLandmarker, FilesetResolver, HandLandmarker, ImageClassifier, ObjectDetector, PoseLandmarker,
  type FaceLandmarkerResult, type HandLandmarkerResult, type ImageClassifierResult, type NormalizedLandmark,
  type ObjectDetectorResult, type PoseLandmarkerResult,
} from "@mediapipe/tasks-vision";

export type VisionKind = "hands" | "face" | "pose" | "objects" | "labels";
export type VisionResult<K extends VisionKind> =
  K extends "hands" ? HandLandmarkerResult : K extends "face" ? FaceLandmarkerResult : K extends "pose" ? PoseLandmarkerResult :
  K extends "objects" ? ObjectDetectorResult : ImageClassifierResult;

const MODELS: Record<VisionKind, string> = {
  hands: "https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/1/hand_landmarker.task",
  face: "https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task",
  pose: "https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_lite/float16/1/pose_landmarker_lite.task",
  objects: "https://storage.googleapis.com/mediapipe-models/object_detector/efficientdet_lite0/int8/1/efficientdet_lite0.tflite",
  labels: "https://storage.googleapis.com/mediapipe-models/image_classifier/efficientnet_lite0/float32/1/efficientnet_lite0.tflite",
};

export interface VisionOptions {
  /** Model file URL (default: Google's standard model for the kind). */
  model?: string;
  /** Hands/faces/poses to track (default 2 hands, 1 face, 1 pose). */
  max?: number;
  /** Objects/labels: how many results and the minimum score (default 5 and 0.5). */
  maxResults?: number;
  minScore?: number;
  /** "GPU" (default, falls back to CPU) or "CPU". */
  delegate?: "GPU" | "CPU";
}

let files: ReturnType<typeof FilesetResolver.forVisionTasks> | undefined;
const engine = () => (files ??= FilesetResolver.forVisionTasks(new URL(`${import.meta.env.BASE_URL}mediapipe/wasm`, window.location.origin).href));

type Task = { detectForVideo?: (v: HTMLVideoElement, t: number) => unknown; classifyForVideo?: (v: HTMLVideoElement, t: number) => unknown; close(): void };

/** Creates a vision task for video frames. Call `.close()` when done. */
export async function createVision(kind: VisionKind, o: VisionOptions = {}): Promise<Task> {
  const fileset = await engine();
  const make = async (delegate: "GPU" | "CPU"): Promise<Task> => {
    const baseOptions = { modelAssetPath: o.model ?? MODELS[kind], delegate };
    const runningMode = "VIDEO" as const;
    switch (kind) {
      case "hands": return HandLandmarker.createFromOptions(fileset, { baseOptions, runningMode, numHands: o.max ?? 2 });
      case "face": return FaceLandmarker.createFromOptions(fileset, { baseOptions, runningMode, numFaces: o.max ?? 1 });
      case "pose": return PoseLandmarker.createFromOptions(fileset, { baseOptions, runningMode, numPoses: o.max ?? 1 });
      case "objects": return ObjectDetector.createFromOptions(fileset, { baseOptions, runningMode, maxResults: o.maxResults ?? 5, scoreThreshold: o.minScore ?? 0.5 });
      case "labels": return ImageClassifier.createFromOptions(fileset, { baseOptions, runningMode, maxResults: o.maxResults ?? 5, scoreThreshold: o.minScore ?? 0.5 });
    }
  };
  try { return await make(o.delegate ?? "GPU"); }
  catch (first) {
    if ((o.delegate ?? "GPU") !== "GPU") throw friendly(first);
    try { return await make("CPU"); } catch (e) { throw friendly(e); }
  }
}

function friendly(e: unknown): Error {
  const msg = String((e as Error)?.message ?? e);
  return new Error(/fetch|network|load/i.test(msg)
    ? "The vision model couldn't be downloaded. Check the internet connection and try again."
    : `On-device vision couldn't start on this device (${msg}).`);
}

/** Runs a vision task on every new video frame and calls `onResult`. Returns a stop function (use it as an effect cleanup). */
export function startVision<K extends VisionKind>(kind: K, video: HTMLVideoElement, onResult: (r: VisionResult<K>) => void,
  o: VisionOptions = {}, onError?: (e: unknown) => void): () => void {
  let stopped = false, frame = 0, lastTime = -1, task: Task | undefined;
  createVision(kind, o).then((t) => {
    if (stopped) { t.close(); return; }
    task = t;
    const tick = () => {
      if (stopped) return;
      if (video.readyState >= 2 && video.currentTime !== lastTime) {
        lastTime = video.currentTime;
        const now = performance.now();
        const r = (task!.detectForVideo ?? task!.classifyForVideo)!.call(task, video, now);
        onResult(r as VisionResult<K>);
      }
      frame = requestAnimationFrame(tick);
    };
    tick();
  }, (e) => { if (!stopped) onError?.(e); });
  return () => { stopped = true; cancelAnimationFrame(frame); task?.close(); };
}

/** Front or back camera into a <video>. Asks the browser for permission when `on` becomes true; stops the camera on unmount. */
export function useCamera(on = true, facing: "user" | "environment" = "user") {
  const videoRef = useRef<HTMLVideoElement>(null);
  const [ready, setReady] = useState(false);
  const [error, setError] = useState<string>();
  useEffect(() => {
    if (!on) return;
    let stream: MediaStream | undefined, cancelled = false;
    setError(undefined);
    if (!navigator.mediaDevices?.getUserMedia) { setError("This browser can't use the camera here (it needs https)."); return; }
    navigator.mediaDevices.getUserMedia({ video: { facingMode: facing, width: { ideal: 1280 }, height: { ideal: 720 } }, audio: false })
      .then(async (s) => {
        if (cancelled) { s.getTracks().forEach((t) => t.stop()); return; }
        stream = s;
        const v = videoRef.current;
        if (!v) return;
        v.srcObject = s; v.muted = true; v.playsInline = true;
        await v.play().catch(() => undefined);
        setReady(true);
      })
      .catch((e) => setError(e?.name === "NotAllowedError" ? "Camera permission was declined." : "The camera couldn't start."));
    return () => { cancelled = true; setReady(false); stream?.getTracks().forEach((t) => t.stop()); };
  }, [on, facing]);
  return { videoRef, ready, error };
}

/** Draws landmark dots (hands, face, pose) over a canvas sized like the video. */
export function drawPoints(canvas: HTMLCanvasElement, video: HTMLVideoElement, sets: NormalizedLandmark[][], color = "#22c55e", radius = 3) {
  canvas.width = video.videoWidth; canvas.height = video.videoHeight;
  const g = canvas.getContext("2d");
  if (!g) return;
  g.clearRect(0, 0, canvas.width, canvas.height);
  g.fillStyle = color;
  for (const pts of sets) for (const p of pts) { g.beginPath(); g.arc(p.x * canvas.width, p.y * canvas.height, radius, 0, Math.PI * 2); g.fill(); }
}
