/**
 * On-device audio with MediaPipe (see ./common.ts): recognise sounds from the microphone (speech, alarm, dog bark, glass
 * breaking...), transcribe speech, and read text aloud. Audio stays in the browser.
 *
 *   const stop = await listenForSounds((labels) => setHeard(labels[0]?.label));   // microphone; call stop() to end
 *   const text = await transcribe(float32Samples16kHz);                           // speech-to-text (Parakeet, ~0.6B)
 *   await speak("Your order is ready");                                           // text-to-speech (Kokoro)
 * Ask before turning the microphone on, and save text or labels, not recordings.
 */
import { AudioClassifier, AudioTranscriber, FilesetResolver, TextToSpeech } from "@mediapipe/tasks-audio";
import { MODELS, friendly, wasmBase } from "./common";

let files: ReturnType<typeof FilesetResolver.forAudioTasks> | undefined;
/** The audio engine, for using any @mediapipe/tasks-audio class directly. */
export const audioFiles = () => (files ??= FilesetResolver.forAudioTasks(wasmBase("audio")));

export type SoundLabel = { label: string; score: number };

/** Listens to the microphone and reports the top sounds about once a second. Returns a stop function. */
export async function listenForSounds(onLabels: (labels: SoundLabel[]) => void, model: string = MODELS.sounds): Promise<() => void> {
  let classifier: AudioClassifier;
  try { classifier = await AudioClassifier.createFromOptions(await audioFiles(), { baseOptions: { modelAssetPath: model }, maxResults: 3 }); }
  catch (e) { throw friendly(e); }
  const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
  const ctx = new AudioContext({ sampleRate: 16000 });
  const source = ctx.createMediaStreamSource(stream);
  const node = ctx.createScriptProcessor(16384, 1, 1);
  node.onaudioprocess = (ev) => {
    const results = classifier.classify(ev.inputBuffer.getChannelData(0), ctx.sampleRate);
    const cats = results[0]?.classifications[0]?.categories ?? [];
    onLabels(cats.map((c) => ({ label: c.displayName || c.categoryName, score: c.score })));
  };
  source.connect(node); node.connect(ctx.destination);
  return () => { node.disconnect(); source.disconnect(); stream.getTracks().forEach((t) => t.stop()); void ctx.close(); classifier.close(); };
}

let transcriber: Promise<AudioTranscriber> | undefined;
/** Speech-to-text for 16 kHz mono samples (e.g. from recordSpeech()). The model (~600 MB) downloads once per browser. */
export async function transcribe(samples16k: Float32Array, model: string = MODELS.speechToText): Promise<string> {
  transcriber ??= audioFiles().then((f) => AudioTranscriber.createFromOptions(f, { baseOptions: { modelAssetPath: model }, sampleRateHz: 16000 }))
    .catch((e) => { transcriber = undefined; throw friendly(e); });
  return (await (await transcriber).transcribe(samples16k, true)).text;
}

/** Records the microphone at 16 kHz until the returned stop() is called; stop() resolves to the samples. */
export async function recordSpeech(): Promise<() => Promise<Float32Array>> {
  const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
  const ctx = new AudioContext({ sampleRate: 16000 });
  const source = ctx.createMediaStreamSource(stream);
  const node = ctx.createScriptProcessor(4096, 1, 1);
  const chunks: Float32Array[] = [];
  node.onaudioprocess = (ev) => chunks.push(new Float32Array(ev.inputBuffer.getChannelData(0)));
  source.connect(node); node.connect(ctx.destination);
  return async () => {
    node.disconnect(); source.disconnect(); stream.getTracks().forEach((t) => t.stop()); await ctx.close();
    const out = new Float32Array(chunks.reduce((n, c) => n + c.length, 0));
    let o = 0; for (const c of chunks) { out.set(c, o); o += c.length; }
    return out;
  };
}

let tts: Promise<TextToSpeech> | undefined;
/** Reads text aloud with an on-device voice (the model, ~80 MB, downloads once per browser). */
export async function speak(text: string, model: string = MODELS.textToSpeech): Promise<void> {
  tts ??= audioFiles().then((f) => TextToSpeech.createFromOptions(f, { baseOptions: { modelAssetPath: model } }))
    .catch((e) => { tts = undefined; throw friendly(e); });
  const r = await (await tts).synthesize(text);
  const ctx = new AudioContext();
  const buf = ctx.createBuffer(1, r.samples.length, r.sampleRateHz);
  buf.copyToChannel(new Float32Array(r.samples), 0);
  const src = ctx.createBufferSource(); src.buffer = buf; src.connect(ctx.destination);
  await new Promise<void>((done) => { src.onended = () => done(); src.start(); });
  await ctx.close();
}
