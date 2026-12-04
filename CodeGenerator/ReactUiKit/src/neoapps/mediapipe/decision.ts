/**
 * On-device judgements on text with MediaPipe Decision Maker (see ./common.ts): "is this a refund request?", "which team
 * should handle this?", "how satisfied is this customer (1-5)?", with calibrated probabilities, in one fast pass.
 * Needs an embedding model the app serves, e.g. EmbeddingGemma from https://huggingface.co/litert-community in
 * public/models (Gemma terms apply). Use it to suggest (pre-fill a field, sort a queue), and let a person confirm.
 *
 *   const dm = await createDecisionMaker("/models/embeddinggemma-2-text-270m.litertlm");
 *   const r = await dm.evaluateBoolean(ticket.body, { condition: "The customer is asking for a refund." });
 *   const team = await dm.evaluateChoice(ticket.body, { criteria: { billing: "Payment issues", shipping: "Delivery problems" } });
 */
import { DecisionMaker, FilesetResolver } from "@mediapipe/tasks-decision";
import { friendly, wasmBase } from "./common";

let files: ReturnType<typeof FilesetResolver.forDecisionTasks> | undefined;
/** The decision engine, for using @mediapipe/tasks-decision directly. */
export const decisionFiles = () => (files ??= FilesetResolver.forDecisionTasks(wasmBase("decision")));

/** Loads Decision Maker with a model served by the app. Call `.close()` when done. */
export async function createDecisionMaker(model: string): Promise<DecisionMaker> {
  try { return await DecisionMaker.createFromOptions(await decisionFiles(), { baseOptions: { modelAssetPath: model } }); }
  catch (e) { throw friendly(e); }
}
