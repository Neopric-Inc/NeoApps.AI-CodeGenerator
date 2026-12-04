/**
 * An on-device language model with MediaPipe LLM Inference (see ./common.ts): summarise a note, draft a reply, extract
 * fields from text, without sending the text anywhere. Needs a browser with WebGPU (recent Chrome/Edge; Safari 26+)
 * and a model the app serves, e.g. a Gemma web model from https://huggingface.co/litert-community placed in public/models
 * (Gemma comes under Google's Gemma terms; models are 1-4 GB and download once per browser).
 *
 *   if (llmSupported()) { const llm = await createLlm("/models/gemma-4-E2B-it-gpu.litertlm");
 *     const answer = await llm.generateResponse("Summarise: ...", (part, done) => setText((t) => t + part)); }
 * For questions over the app's own records and documents, prefer the app's built-in AI assistant (server side).
 */
import { FilesetResolver, LlmInference, type LlmInferenceOptions } from "@mediapipe/tasks-genai";
import { friendly, wasmBase } from "./common";

let files: ReturnType<typeof FilesetResolver.forGenAiTasks> | undefined;
/** The GenAI engine, for using @mediapipe/tasks-genai directly. */
export const genaiFiles = () => (files ??= FilesetResolver.forGenAiTasks(wasmBase("genai")));

/** True when this browser can run an on-device language model (WebGPU). */
export const llmSupported = () => typeof navigator !== "undefined" && "gpu" in navigator;

/** Loads a model served by the app (or another CORS-enabled URL). Call `.close()` when done. */
export async function createLlm(model: string, options: Omit<LlmInferenceOptions, "baseOptions"> = {}): Promise<LlmInference> {
  if (!llmSupported()) throw new Error("This browser can't run an on-device language model (it needs WebGPU: recent Chrome or Edge).");
  try { return await LlmInference.createFromOptions(await genaiFiles(), { maxTokens: 1024, temperature: 0.7, ...options, baseOptions: { modelAssetPath: model } }); }
  catch (e) { throw friendly(e); }
}
