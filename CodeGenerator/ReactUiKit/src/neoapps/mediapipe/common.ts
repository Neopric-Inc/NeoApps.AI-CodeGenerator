/**
 * Shared bits for Google MediaPipe in custom screens (Apache-2.0). Input data (camera frames, text, audio) is processed in
 * the browser and is not sent to the app's server, NeoApps or Google; MediaPipe does send anonymous usage and performance
 * metrics to Google (https://goo.gle/mediapipe-privacy). Each package has its own helper so an app only carries the ones
 * its screens import:
 *   ../neoapps/vision               camera or photos: hands, gestures, face mesh, face boxes, pose, holistic, objects,
 *                                   labels, segmentation, tap-to-select an object, photo similarity
 *   ../neoapps/mediapipe/text       sentiment/topic classification, text similarity, language detection
 *   ../neoapps/mediapipe/audio      sound classification from the microphone, speech-to-text, text-to-speech
 *   ../neoapps/mediapipe/llm        an on-device language model (Gemma; WebGPU; the app supplies the model)
 *   ../neoapps/mediapipe/retrieval  on-device semantic search over the app's own text
 *   ../neoapps/mediapipe/decision   yes/no, category and score judgements on text
 */

/** Where the build serves a package's engine (see vite.config.ts). */
export const wasmBase = (pkg: "vision" | "text" | "audio" | "genai" | "retrieval" | "decision") =>
  new URL(`${import.meta.env.BASE_URL}mediapipe/${pkg}`, window.location.origin).href;

const G = "https://storage.googleapis.com/mediapipe-models";
const HF = "https://huggingface.co/litert-community";
/** Google's standard models (from the MediaPipe 1.3 package docs) and open models on Hugging Face. Gemma-family models
 *  (LLM, EmbeddingGemma) come under Google's Gemma terms and some need a sign-in to download: host them in the app's
 *  public/models folder and pass that URL instead. Large models download once per browser and are cached. */
export const MODELS = {
  hands: `${G}/hand_landmarker/hand_landmarker/float16/1/hand_landmarker.task`,
  gestures: `${G}/gesture_recognizer/gesture_recognizer/float16/1/gesture_recognizer.task`,
  face: `${G}/face_landmarker/face_landmarker/float16/1/face_landmarker.task`,
  faceBoxes: `${G}/face_detector/blaze_face_short_range/float16/1/blaze_face_short_range.tflite`,
  pose: `${G}/pose_landmarker/pose_landmarker_lite/float16/1/pose_landmarker_lite.task`,
  objects: `${G}/object_detector/efficientdet_lite0/float16/1/efficientdet_lite0.tflite`,
  labels: `${G}/image_classifier/efficientnet_lite0/float32/1/efficientnet_lite0.tflite`,
  segment: `${G}/image_segmenter/deeplab_v3/float32/1/deeplab_v3.tflite`,
  tapToSegment: `${G}/interactive_segmenter_v2/magic_touch/int8/1/interactive_segmentation.task`,
  imageEmbed: `${G}/image_embedder/mobilenet_v3_small/float32/1/mobilenet_v3_small.tflite`,
  textClassify: `${G}/text_classifier/bert_classifier/float32/1/bert_classifier.tflite`,
  textEmbed: `${G}/text_embedder/universal_sentence_encoder/float32/1/universal_sentence_encoder.tflite`,
  language: `${G}/language_detector/language_detector/float32/1/language_detector.tflite`,
  sounds: `${G}/audio_classifier/yamnet/float32/1/yamnet.tflite`,
  speechToText: `${HF}/parakeet-tdt-0.6b-v3/resolve/main/parakeet_tdt_0.6b_v3_5s_i8_stateful.litertlm`,
  textToSpeech: `${HF}/Kokoro-82M/resolve/main/kokoro_int8_gpu_fp16.litertlm`,
} as const;

/** Plain-language error for a model or engine that failed to load. */
export function friendly(e: unknown): Error {
  const msg = String((e as Error)?.message ?? e);
  return new Error(/fetch|network|load|404|403/i.test(msg)
    ? "The AI model couldn't be downloaded. Check the internet connection and try again."
    : `On-device AI couldn't start on this device (${msg}).`);
}

/** Tries GPU first, then CPU (some devices and browsers have no usable GPU). */
export async function gpuThenCpu<T>(make: (delegate: "GPU" | "CPU") => Promise<T>, delegate?: "GPU" | "CPU"): Promise<T> {
  try { return await make(delegate ?? "GPU"); }
  catch (first) {
    if ((delegate ?? "GPU") !== "GPU") throw friendly(first);
    try { return await make("CPU"); } catch (e) { throw friendly(e); }
  }
}

/** Cosine similarity of two embeddings (1 = same meaning, 0 = unrelated). */
export function similarity(a: ArrayLike<number>, b: ArrayLike<number>): number {
  let dot = 0, na = 0, nb = 0;
  for (let i = 0; i < Math.min(a.length, b.length); i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
  return na && nb ? dot / Math.sqrt(na * nb) : 0;
}
