/**
 * On-device semantic search with MediaPipe (see ./common.ts): index the app's own text (FAQ answers, product notes,
 * procedures) in the browser and find the passages that match a question by meaning, not keywords.
 * Needs an embedding model the app serves, e.g. EmbeddingGemma from https://huggingface.co/litert-community in
 * public/models (Gemma terms apply).
 *
 *   const search = await createSearch("/models/embeddinggemma-2-text-270m.litertlm");
 *   for (const a of articles) await search.add(String(a.article_id), a.body);
 *   const hits = await search.find("How do I reset the alarm?");   // [{ id, text, score }]
 * For search across all records with access rules, prefer the app's built-in AI assistant (server side).
 */
import { DefaultTextChunker, FilesetResolver, MemoryVectorStore, SemanticRetriever, SemanticRetrieverComponents, UniversalEmbedder } from "@mediapipe/tasks-retrieval";
import { friendly, wasmBase } from "./common";

let files: ReturnType<typeof FilesetResolver.forRetrievalTasks> | undefined;
/** The retrieval engine, for using @mediapipe/tasks-retrieval directly (UniversalEmbedder also embeds images). */
export const retrievalFiles = () => (files ??= FilesetResolver.forRetrievalTasks(wasmBase("retrieval")));

export async function createSearch(model: string) {
  try {
    const f = await retrievalFiles();
    const embedder = await UniversalEmbedder.createFromOptions(f, { baseOptions: { modelAssetPath: model } });
    const components = new SemanticRetrieverComponents()
      .setVectorStore(new MemoryVectorStore())
      .addProvider(embedder.getProvider())
      .setTextChunker(await DefaultTextChunker.create(f));
    const retriever = await SemanticRetriever.createFromComponents(components);
    return {
      add: (id: string, text: string) => retriever.insertDocument(id, text),
      find: async (question: string, max = 5) => (await retriever.retrieve(question)).slice(0, max)
        .map((r) => ({ id: String((r as { documentId?: string }).documentId ?? ""), text: r.content.map((c) => (c as { text?: string }).text ?? "").join(" "), score: r.score })),
      close: () => { (retriever as unknown as { close?: () => void }).close?.(); embedder.close(); },
    };
  } catch (e) { throw friendly(e); }
}
