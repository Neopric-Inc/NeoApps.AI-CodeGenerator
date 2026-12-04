/**
 * On-device text understanding with MediaPipe (see ./common.ts): sentiment/topic classification, "how similar are these
 * two texts" and language detection. Text stays in the browser.
 *
 *   const tone = await classifyText("The technician was late again.");   // [{ label: "negative", score: 0.93 }, ...]
 *   const s = await textSimilarity("Leaking pipe in kitchen", "Water under the sink");  // 0..1
 *   const lang = await detectLanguage("Bonjour, j'ai une question");     // [{ language: "fr", score: 0.99 }]
 */
import { FilesetResolver, LanguageDetector, TextClassifier, TextEmbedder } from "@mediapipe/tasks-text";
import { MODELS, friendly, similarity, wasmBase } from "./common";

let files: ReturnType<typeof FilesetResolver.forTextTasks> | undefined;
/** The text engine, for using any @mediapipe/tasks-text class directly. */
export const textFiles = () => (files ??= FilesetResolver.forTextTasks(wasmBase("text")));

const cache = new Map<string, Promise<unknown>>();
function once<T>(key: string, make: () => Promise<T>): Promise<T> {
  if (!cache.has(key)) cache.set(key, make().catch((e) => { cache.delete(key); throw friendly(e); }));
  return cache.get(key) as Promise<T>;
}

/** Labels for a text (default model: positive/negative sentiment). Pass your own `model` for other categories. */
export async function classifyText(text: string, model: string = MODELS.textClassify) {
  const c = await once(`c:${model}`, async () => TextClassifier.createFromOptions(await textFiles(), { baseOptions: { modelAssetPath: model } }));
  return (c.classify(text).classifications[0]?.categories ?? []).map((x) => ({ label: x.displayName || x.categoryName, score: x.score }));
}

/** Embedding (meaning vector) of a text, for search, de-duplication or grouping. */
export async function embedText(text: string, model: string = MODELS.textEmbed): Promise<number[]> {
  const e = await once(`e:${model}`, async () => TextEmbedder.createFromOptions(await textFiles(), { baseOptions: { modelAssetPath: model } }));
  return Array.from(e.embed(text).embeddings[0]?.floatEmbedding ?? []);
}

/** How alike two texts are in meaning, 0 (unrelated) to 1 (same). */
export async function textSimilarity(a: string, b: string, model?: string) {
  return similarity(await embedText(a, model), await embedText(b, model));
}

/** Likely languages of a text, most likely first (ISO codes such as "en", "fr"). */
export async function detectLanguage(text: string, model: string = MODELS.language) {
  const d = await once(`l:${model}`, async () => LanguageDetector.createFromOptions(await textFiles(), { baseOptions: { modelAssetPath: model } }));
  return d.detect(text).languages.map((l) => ({ language: l.languageCode, score: l.probability }));
}
