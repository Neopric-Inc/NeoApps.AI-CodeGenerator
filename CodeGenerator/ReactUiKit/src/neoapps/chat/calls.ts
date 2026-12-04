// Voice and video calls of up to 4 people: WebRTC between the browsers (each person connected to each), set up over the
// chat socket. The person who joins sends an offer to everyone already in the call; they answer. Strict networks use the
// TURN relay the server hands out (GET Chat/ice).
import { useSyncExternalStore } from "react";
import { api } from "../api";
import { onChatMessage, send } from "./chatClient";

export interface Remote { conn: string; userId: number; name: string; stream: MediaStream | null; state: string }
export interface CallView {
  callId: string | null; conversationId: number | null; video: boolean;
  phase: "idle" | "starting" | "in-call" | "full" | "error";
  local: MediaStream | null; muted: boolean; cameraOff: boolean; remotes: Remote[]; error?: string;
}

const idle: CallView = { callId: null, conversationId: null, video: false, phase: "idle", local: null, muted: false, cameraOff: false, remotes: [] };
let view: CallView = idle;
const listeners = new Set<() => void>();
const setView = (p: Partial<CallView>) => { view = { ...view, ...p }; listeners.forEach((l) => l()); };
export const useCall = () => useSyncExternalStore((l) => { listeners.add(l); return () => { listeners.delete(l); }; }, () => view);
export const callView = () => view;

interface Peer { pc: RTCPeerConnection; userId: number; name: string; stream: MediaStream | null; pending: RTCIceCandidateInit[] }
const peers = new Map<string, Peer>();
let ice: RTCIceServer[] | null = null;

const remotes = (): Remote[] => [...peers.entries()].map(([conn, p]) => ({ conn, userId: p.userId, name: p.name, stream: p.stream, state: p.pc.connectionState }));
const refresh = () => setView({ remotes: remotes() });

async function media(video: boolean): Promise<MediaStream> {
  if (!navigator.mediaDevices?.getUserMedia) throw new Error("This browser can't use the microphone here (it needs https).");
  try {
    return await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true }, video: video ? { width: { ideal: 640 }, height: { ideal: 480 } } : false });
  } catch (e) {
    if (!video) throw e;
    return navigator.mediaDevices.getUserMedia({ audio: true, video: false }); // no camera: join with sound only
  }
}

async function prepare(video: boolean, conversationId: number) {
  if (view.phase !== "idle") throw new Error("You're already in a call.");
  setView({ ...idle, phase: "starting", video, conversationId });
  try {
    const [stream, servers] = await Promise.all([media(video), ice ? Promise.resolve({ iceServers: ice }) : api<{ iceServers: RTCIceServer[] }>("GET", "Chat/ice")]);
    ice = servers.iceServers;
    setView({ local: stream, video: video && stream.getVideoTracks().length > 0 });
  } catch (e: any) {
    setView({ ...idle });
    throw new Error(e?.name === "NotAllowedError" ? "Allow the microphone (and camera) for this site to make calls." : e?.message || "Couldn't start the call.");
  }
}

/** Start a call in a conversation (or join the one already going on there). */
export async function startCall(conversationId: number, video: boolean) {
  await prepare(video, conversationId);
  send({ t: "call-start", conversationId, video });
}

export async function joinCall(callId: string, conversationId: number, video: boolean) {
  await prepare(video, conversationId);
  send({ t: "call-join", callId });
}

export const declineCall = (callId: string) => send({ t: "call-decline", callId });

export function leaveCall() {
  if (view.callId) send({ t: "call-leave", callId: view.callId });
  cleanup();
}

function cleanup() {
  for (const p of peers.values()) p.pc.close();
  peers.clear();
  view.local?.getTracks().forEach((t) => t.stop());
  setView({ ...idle });
}

export function toggleMute() {
  const on = !view.muted;
  view.local?.getAudioTracks().forEach((t) => { t.enabled = !on; });
  setView({ muted: on });
}

export function toggleCamera() {
  const off = !view.cameraOff;
  view.local?.getVideoTracks().forEach((t) => { t.enabled = !off; });
  setView({ cameraOff: off });
}

function peer(conn: string, userId = 0, name = ""): Peer {
  let p = peers.get(conn);
  if (p) { if (name) { p.name = name; p.userId = userId; } return p; }
  const pc = new RTCPeerConnection({ iceServers: ice || [] });
  p = { pc, userId, name, stream: null, pending: [] };
  peers.set(conn, p);
  view.local?.getTracks().forEach((t) => pc.addTrack(t, view.local!));
  pc.onicecandidate = (e) => { if (e.candidate) signal(conn, { candidate: e.candidate.toJSON() }); };
  pc.ontrack = (e) => { const x = peers.get(conn); if (x) { x.stream = e.streams[0] || new MediaStream([e.track]); refresh(); } };
  pc.onconnectionstatechange = () => {
    refresh();
    // a dropped connection: the person who joined later offers again
    if (pc.connectionState === "failed") pc.restartIce?.();
  };
  refresh();
  return p;
}

const signal = (to: string, data: any) => send({ t: "call-signal", callId: view.callId, to, data });

async function offer(conn: string, userId: number, name: string) {
  const p = peer(conn, userId, name);
  const o = await p.pc.createOffer();
  await p.pc.setLocalDescription(o);
  signal(conn, { sdp: p.pc.localDescription });
}

async function onSignal(from: string, data: any) {
  const p = peer(from);
  if (data.sdp) {
    await p.pc.setRemoteDescription(data.sdp);
    for (const c of p.pending.splice(0)) await p.pc.addIceCandidate(c).catch(() => undefined);
    if (data.sdp.type === "offer") {
      await p.pc.setLocalDescription(await p.pc.createAnswer());
      signal(from, { sdp: p.pc.localDescription });
    }
  } else if (data.candidate) {
    if (p.pc.remoteDescription) await p.pc.addIceCandidate(data.candidate).catch(() => undefined);
    else p.pending.push(data.candidate);
  }
}

onChatMessage((m) => {
  switch (m.t) {
    case "call-joined":
      if (view.phase !== "starting") { send({ t: "call-leave", callId: m.callId }); return; } // joined from another tab and left meanwhile
      setView({ callId: m.callId, conversationId: m.conversationId, phase: "in-call" });
      for (const x of m.peers || []) offer(x.conn, x.userId, x.name).catch(() => undefined);
      break;
    case "call-full":
      view.local?.getTracks().forEach((t) => t.stop());
      setView({ ...idle, phase: "full", error: `This call is full (up to ${m.max} people).` });
      setTimeout(() => { if (view.phase === "full") setView({ ...idle }); }, 4000);
      break;
    case "call-peer-joined":
      if (m.callId === view.callId) peer(m.conn, m.userId, m.name);
      break;
    case "call-signal":
      if (m.callId === view.callId && m.data) onSignal(m.from, m.data).catch(() => undefined);
      break;
    case "call-peer-left":
      if (m.callId === view.callId) { peers.get(m.conn)?.pc.close(); peers.delete(m.conn); refresh(); }
      break;
    case "call-ended":
      if (m.callId === view.callId) cleanup();
      break;
    case "hello":
      // the connection dropped and came back: the server forgot this tab's place in the call
      if (view.phase === "in-call" || view.phase === "starting") cleanup();
      break;
  }
});

if (typeof window !== "undefined") window.addEventListener("pagehide", () => { if (view.callId) leaveCall(); });
