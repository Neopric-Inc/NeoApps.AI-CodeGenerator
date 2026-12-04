/**
 * On-device vision for custom screens, with Google's MediaPipe (Apache-2.0; see ./mediapipe/common.ts for the other kinds).
 * Camera frames and photos are processed in the browser and never sent to the app's server or to NeoApps. The engine is
 * served by the app itself (copied into the build only when a screen imports this file); model files download once from
 * Google's model storage unless you pass your own `model` URL (e.g. one in the app's public folder).
 *
 *   Live camera:  hands, gestures (thumbs up, open palm...), face (478-point mesh + expressions), faceBoxes, pose,
 *                 holistic (pose + face + hands), objects, labels, segment (person/background mask)
 *     const { videoRef, ready, error } = useCamera();
 *     useEffect(() => ready ? startVision("gestures", videoRef.current!, (r) => setSign(r.gestures[0]?.[0]?.categoryName)) : undefined, [ready]);
 *     return <video ref={videoRef} playsInline muted />;
 *   Photos:       const r = await analyzeImage("objects", imgElement);           // same kinds, one image
 *                 const mask = await tapToSegment(imgElement, 0.4, 0.6);         // the object at a tapped point
 *                 const s = await imageSimilarity(photoA, photoB);               // 0..1, e.g. duplicate photo check
 *
 * Ask the person before turning the camera on, explain what it's for, and store results (counts, labels), not images.
 * Don't use face results to identify people or to guess age, gender, emotion-as-fact, health or other sensitive traits.
 */
import { useEffect, useRef, useState } from "react";
import {
  FaceDetector, FaceLandmarker, FilesetResolver, GestureRecognizer, HandLandmarker, HolisticLandmarker, ImageClassifier,
  ImageEmbedder, ImageSegmenter, InteractiveSegmenter, ObjectDetector, PoseLandmarker,
  type BrushMode, type FaceDetectorResult as DetectionResult, type FaceLandmarkerResult, type GestureRecognizerResult, type HandLandmarkerResult,
  type HolisticLandmarkerResult, type ImageClassifierResult, type ImageSegmenterResult, type ImageSource,
  type NormalizedLandmark, type PoseLandmarkerResult,
} from "@mediapipe/tasks-vision";
import { MODELS, friendly, gpuThenCpu, wasmBase } from "./mediapipe/common";

export type VisionKind = "hands" | "gestures" | "face" | "faceBoxes" | "pose" | "holistic" | "objects" | "labels" | "segment";
export type VisionResult<K extends VisionKind> =
  K extends "hands" ? HandLandmarkerResult : K extends "gestures" ? GestureRecognizerResult :
  K extends "face" ? FaceLandmarkerResult : K extends "pose" ? PoseLandmarkerResult :
  K extends "holistic" ? HolisticLandmarkerResult : K extends "labels" ? ImageClassifierResult :
  K extends "segment" ? ImageSegmenterResult : DetectionResult;

const DEFAULT_MODEL: Record<VisionKind, string> = {
  hands: MODELS.hands, gestures: MODELS.gestures, face: MODELS.face, faceBoxes: MODELS.faceBoxes, pose: MODELS.pose,
  // Path as published in the MediaPipe 1.3 package docs.
  holistic: "https://storage.googleapis.com/mediapipe-models/holistic_landmarker/holistic_landmarker/float16/1/hand_landmark.task",
  objects: MODELS.objects, labels: MODELS.labels, segment: MODELS.segment,
};

export interface VisionOptions {
  /** Model file URL (default: Google's standard model for the kind). */
  model?: string;
  /** Hands/faces/poses to track (default 2 hands, 1 face, 1 pose). */
  max?: number;
  /** Objects/labels/gestures: how many results and the minimum score (default 5 and 0.5). */
  maxResults?: number;
  minScore?: number;
  /** "GPU" (default, falls back to CPU) or "CPU". */
  delegate?: "GPU" | "CPU";
}

let files: ReturnType<typeof FilesetResolver.forVisionTasks> | undefined;
/** The vision engine, for using any @mediapipe/tasks-vision class directly. */
export const visionFiles = () => (files ??= FilesetResolver.forVisionTasks(wasmBase("vision")));

type Mode = "VIDEO" | "IMAGE";
type Task = { run(src: ImageSource, t?: number): unknown; close(): void };

/** Creates a vision task. `mode` "VIDEO" for camera frames (default), "IMAGE" for photos. Call `.close()` when done. */
export async function createVision(kind: VisionKind, o: VisionOptions = {}, mode: Mode = "VIDEO"): Promise<Task> {
  const fileset = await visionFiles();
  const video = mode === "VIDEO";
  return gpuThenCpu(async (delegate): Promise<Task> => {
    const baseOptions = { modelAssetPath: o.model ?? DEFAULT_MODEL[kind], delegate };
    const runningMode = mode;
    const top = { maxResults: o.maxResults ?? 5, scoreThreshold: o.minScore ?? 0.5 };
    const wrap = <T extends { close(): void }>(t: T, img: (s: ImageSource) => unknown, vid: (s: ImageSource, n: number) => unknown): Task =>
      ({ run: (s, n) => (video ? vid(s, n ?? performance.now()) : img(s)), close: () => t.close() });
    switch (kind) {
      case "hands": { const t = await HandLandmarker.createFromOptions(fileset, { baseOptions, runningMode, numHands: o.max ?? 2 }); return wrap(t, (s) => t.detect(s), (s, n) => t.detectForVideo(s, n)); }
      case "gestures": { const t = await GestureRecognizer.createFromOptions(fileset, { baseOptions, runningMode, numHands: o.max ?? 2, cannedGesturesClassifierOptions: { scoreThreshold: o.minScore ?? 0.5 } }); return wrap(t, (s) => t.recognize(s), (s, n) => t.recognizeForVideo(s, n)); }
      case "face": { const t = await FaceLandmarker.createFromOptions(fileset, { baseOptions, runningMode, numFaces: o.max ?? 1, outputFaceBlendshapes: true }); return wrap(t, (s) => t.detect(s), (s, n) => t.detectForVideo(s, n)); }
      case "faceBoxes": { const t = await FaceDetector.createFromOptions(fileset, { baseOptions, runningMode, minDetectionConfidence: o.minScore ?? 0.5 }); return wrap(t, (s) => t.detect(s), (s, n) => t.detectForVideo(s, n)); }
      case "pose": { const t = await PoseLandmarker.createFromOptions(fileset, { baseOptions, runningMode, numPoses: o.max ?? 1 }); return wrap(t, (s) => t.detect(s), (s, n) => t.detectForVideo(s, n)); }
      case "holistic": { const t = await HolisticLandmarker.createFromOptions(fileset, { baseOptions, runningMode }); return wrap(t, (s) => t.detect(s), (s, n) => t.detectForVideo(s, n)); }
      case "objects": { const t = await ObjectDetector.createFromOptions(fileset, { baseOptions, runningMode, ...top }); return wrap(t, (s) => t.detect(s), (s, n) => t.detectForVideo(s, n)); }
      case "labels": { const t = await ImageClassifier.createFromOptions(fileset, { baseOptions, runningMode, ...top }); return wrap(t, (s) => t.classify(s), (s, n) => t.classifyForVideo(s, n)); }
      case "segment": { const t = await ImageSegmenter.createFromOptions(fileset, { baseOptions, runningMode, outputCategoryMask: true, outputConfidenceMasks: false }); return wrap(t, (s) => t.segment(s), (s, n) => t.segmentForVideo(s, n)); }
    }
  }, o.delegate);
}

/** Runs a vision task on every new video frame and calls `onResult`. Returns a stop function (use it as an effect cleanup).
 *  "segment" results hold a mask that is freed after `onResult` returns: read it (e.g. `r.categoryMask?.getAsUint8Array()`) inside. */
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
        const r = task!.run(video, performance.now()) as VisionResult<K> & { close?: () => void };
        try { onResult(r); } finally { r?.close?.(); }
      }
      frame = requestAnimationFrame(tick);
    };
    tick();
  }, (e) => { if (!stopped) onError?.(e); });
  return () => { stopped = true; cancelAnimationFrame(frame); task?.close(); };
}

/** Runs one vision kind on a photo (an <img>, <canvas>, ImageBitmap...). For "segment", read the mask before the next call. */
export async function analyzeImage<K extends VisionKind>(kind: K, image: ImageSource, o: VisionOptions = {}): Promise<VisionResult<K>> {
  const t = await createVision(kind, o, "IMAGE");
  try { return t.run(image) as VisionResult<K>; } finally { if (kind !== "segment") t.close(); }
}

/** The object at a tapped point of a photo (x, y from 0 to 1), or along a scribble (several points). Returns a mask:
 *  1 where the object is, 0 elsewhere (e.g. to cut out a product photo or measure a damaged area). */
export async function tapToSegment(image: TexImageSource, x: number | { x: number; y: number }[], y = 0, model: string = MODELS.tapToSegment) {
  const fileset = await visionFiles();
  const t = await gpuThenCpu((delegate) => InteractiveSegmenter.createFromOptions(fileset, { baseOptions: { modelAssetPath: model, delegate } }));
  try {
    t.setImage(image);
    const point = typeof x === "number" ? [{ x, y }] : x;
    const m = t.segment([{ brushMode: 1 as BrushMode /* POSITIVE; the enum isn't exported at runtime */, point, isCompleted: true }]);
    const out = { width: m.width, height: m.height, mask: m.getAsUint8Array().slice() };
    m.close();
    return out;
  } finally { t.close(); }
}

let embedder: Promise<ImageEmbedder> | undefined;
/** How alike two photos look, 0 (unrelated) to 1 (same picture); useful for duplicate or "similar items" checks. */
export async function imageSimilarity(a: ImageSource, b: ImageSource, model: string = MODELS.imageEmbed) {
  embedder ??= visionFiles().then((f) => ImageEmbedder.createFromOptions(f, { baseOptions: { modelAssetPath: model }, runningMode: "IMAGE" }))
    .catch((e) => { embedder = undefined; throw friendly(e); });
  const e = await embedder;
  return ImageEmbedder.cosineSimilarity(e.embed(a).embeddings[0], e.embed(b).embeddings[0]);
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
