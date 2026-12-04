// Microphone capture (16-bit mono PCM at 16 kHz, ~100 ms frames) and gapless playback of the interviewer's voice.

const WORKLET = `
class Tap extends AudioWorkletProcessor {
  constructor() { super(); this.buf = []; this.n = 0; }
  process(inputs) {
    const ch = inputs[0] && inputs[0][0];
    if (ch) { this.buf.push(new Float32Array(ch)); this.n += ch.length; }
    if (this.n >= sampleRate / 10) {
      const out = new Float32Array(this.n); let o = 0;
      for (const b of this.buf) { out.set(b, o); o += b.length; }
      this.port.postMessage(out, [out.buffer]); this.buf = []; this.n = 0;
    }
    return true;
  }
}
registerProcessor("neoapps-mic-tap", Tap);`;

export interface Mic { stop(): void; setMuted(m: boolean): void; level(): number }

/** Starts the microphone with echo cancellation (so the interviewer's voice isn't heard back) and calls onFrame with PCM16. */
export async function startMic(onFrame: (pcm16: ArrayBuffer) => void, targetRate = 16000): Promise<Mic> {
  if (!navigator.mediaDevices?.getUserMedia) throw new Error("This browser can't use the microphone here (it needs https).");
  const stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, autoGainControl: true, channelCount: 1 } });
  let ctx: AudioContext;
  try { ctx = new AudioContext({ sampleRate: targetRate }); } catch { ctx = new AudioContext(); }
  const url = URL.createObjectURL(new Blob([WORKLET], { type: "application/javascript" }));
  await ctx.audioWorklet.addModule(url);
  URL.revokeObjectURL(url);
  const src = ctx.createMediaStreamSource(stream);
  const node = new AudioWorkletNode(ctx, "neoapps-mic-tap");
  let muted = false, lastLevel = 0;
  node.port.onmessage = (e) => {
    const f32 = e.data as Float32Array;
    let sum = 0;
    for (let i = 0; i < f32.length; i++) sum += f32[i] * f32[i];
    lastLevel = Math.sqrt(sum / Math.max(1, f32.length));
    if (muted) return;
    onFrame(toPcm16(ctx.sampleRate === targetRate ? f32 : downsample(f32, ctx.sampleRate, targetRate)));
  };
  src.connect(node);
  // the worklet must be connected to run in some browsers; a muted gain keeps it silent
  const sink = ctx.createGain(); sink.gain.value = 0; node.connect(sink); sink.connect(ctx.destination);
  return {
    stop: () => { stream.getTracks().forEach((t) => t.stop()); node.disconnect(); src.disconnect(); void ctx.close(); },
    setMuted: (m) => { muted = m; stream.getAudioTracks().forEach((t) => (t.enabled = !m)); },
    level: () => lastLevel,
  };
}

function downsample(input: Float32Array, from: number, to: number): Float32Array {
  const ratio = from / to, out = new Float32Array(Math.floor(input.length / ratio));
  for (let i = 0; i < out.length; i++) {
    const start = Math.floor(i * ratio), end = Math.min(input.length, Math.floor((i + 1) * ratio));
    let s = 0; for (let j = start; j < end; j++) s += input[j];
    out[i] = s / Math.max(1, end - start);
  }
  return out;
}

function toPcm16(f32: Float32Array): ArrayBuffer {
  const out = new Int16Array(f32.length);
  for (let i = 0; i < f32.length; i++) { const v = Math.max(-1, Math.min(1, f32[i])); out[i] = v < 0 ? v * 0x8000 : v * 0x7fff; }
  return out.buffer;
}

/** Plays 16-bit mono PCM chunks back to back; stop() cuts it off at once (when the person starts talking). */
export class Player {
  private ctx: AudioContext | null = null;
  private next = 0;
  private sources: AudioBufferSourceNode[] = [];
  private carry: Uint8Array | null = null;
  onIdle?: () => void;
  constructor(private rate: number) {}
  get playing() { return this.sources.length > 0; }
  /** Call from a click first: browsers only allow sound after the person interacts. */
  unlock() { if (!this.ctx) this.ctx = new AudioContext(); void this.ctx.resume(); }
  push(chunk: ArrayBuffer) {
    this.unlock();
    const ctx = this.ctx!;
    let bytes = new Uint8Array(chunk);
    if (this.carry) { const b = new Uint8Array(this.carry.length + bytes.length); b.set(this.carry); b.set(bytes, this.carry.length); bytes = b; this.carry = null; }
    if (bytes.length % 2) { this.carry = bytes.slice(bytes.length - 1); bytes = bytes.slice(0, bytes.length - 1); }
    if (!bytes.length) return;
    const i16 = new Int16Array(bytes.buffer, bytes.byteOffset, bytes.length / 2);
    const buf = ctx.createBuffer(1, i16.length, this.rate);
    const ch = buf.getChannelData(0);
    for (let i = 0; i < i16.length; i++) ch[i] = i16[i] / 0x8000;
    const src = ctx.createBufferSource();
    src.buffer = buf; src.connect(ctx.destination);
    const at = Math.max(ctx.currentTime + 0.03, this.next);
    src.start(at); this.next = at + buf.duration;
    this.sources.push(src);
    src.onended = () => { this.sources = this.sources.filter((s) => s !== src); if (!this.sources.length) this.onIdle?.(); };
  }
  stop() {
    for (const s of this.sources) { try { s.stop(); } catch { /* already ended */ } }
    this.sources = []; this.next = 0; this.carry = null;
  }
  close() { this.stop(); void this.ctx?.close(); this.ctx = null; }
}

// ---- browser speech, when the server has no speech service

type Recognition = any;
export const browserCanListen = () => typeof window !== "undefined" && !!((window as any).SpeechRecognition || (window as any).webkitSpeechRecognition);
export const browserCanSpeak = () => typeof window !== "undefined" && "speechSynthesis" in window;

/** Continuous browser speech recognition that restarts itself; returns a stop function. */
export function browserListen(lang: string, onPartial: (t: string) => void, onFinal: (t: string) => void, onError: (m: string) => void): { stop(): void; pause(p: boolean): void } {
  const Ctor = (window as any).SpeechRecognition || (window as any).webkitSpeechRecognition;
  let stopped = false, paused = false;
  const r: Recognition = new Ctor();
  r.lang = lang; r.continuous = true; r.interimResults = true;
  r.onresult = (e: any) => {
    for (let i = e.resultIndex; i < e.results.length; i++) {
      const text = String(e.results[i][0].transcript || "").trim();
      if (!text) continue;
      if (e.results[i].isFinal) onFinal(text); else onPartial(text);
    }
  };
  r.onerror = (e: any) => { if (e.error === "not-allowed") { stopped = true; onError("Microphone permission was declined."); } };
  r.onend = () => { if (!stopped && !paused) try { r.start(); } catch { /* starting */ } };
  r.start();
  return {
    stop: () => { stopped = true; try { r.stop(); } catch { /* stopped */ } },
    pause: (p) => { paused = p; try { p ? r.stop() : r.start(); } catch { /* state */ } },
  };
}

// Browsers ship several voices; the default is often the most robotic. Prefer the natural-sounding ones where present:
// Edge "Natural" (Microsoft online), Apple "Premium"/"Enhanced", Google's online voices, then any voice for the language.
let voices: SpeechSynthesisVoice[] = [];
if (browserCanSpeak()) {
  const load = () => { voices = window.speechSynthesis.getVoices(); };
  load();
  window.speechSynthesis.addEventListener?.("voiceschanged", load);
}
const QUALITY = [/natural/i, /neural/i, /premium/i, /enhanced/i, /siri/i, /^google/i, /online/i];
export function bestVoice(lang: string): SpeechSynthesisVoice | undefined {
  const base = lang.toLowerCase().split("-")[0];
  const same = voices.filter((v) => v.lang.toLowerCase().replace("_", "-") === lang.toLowerCase());
  const family = same.length ? same : voices.filter((v) => v.lang.toLowerCase().startsWith(base));
  if (!family.length) return undefined;
  const score = (v: SpeechSynthesisVoice) => {
    const i = QUALITY.findIndex((r) => r.test(v.name));
    return (i < 0 ? 100 : i) + (v.localService ? 0.5 : 0); // online voices usually sound better
  };
  return [...family].sort((a, b) => score(a) - score(b))[0];
}

export function browserSpeak(text: string, lang: string, onEnd?: () => void) {
  const u = new SpeechSynthesisUtterance(text);
  u.lang = lang; u.rate = 1;
  const v = bestVoice(lang);
  if (v) u.voice = v;
  u.onend = () => onEnd?.();
  window.speechSynthesis.speak(u);
}
export const browserStopSpeaking = () => { if (browserCanSpeak()) window.speechSynthesis.cancel(); };
