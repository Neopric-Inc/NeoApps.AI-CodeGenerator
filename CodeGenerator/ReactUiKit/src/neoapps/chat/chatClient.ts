// Team chat (ui.config.json "chat": true): one WebSocket per tab to /v1/api/Chat/socket for new messages, typing,
// read receipts, online status and call set-up. Messages are sent and loaded over REST. Server: Controllers/ChatController.cs.
import { useSyncExternalStore } from "react";
import { api, apiBase } from "../api";

export interface Person { id: number; name: string; online?: boolean; you?: boolean }
export interface Message { id: number; conversationId: number; userId: number; userName: string; body: string; kind: "text" | "call" | "system"; at: string }
export interface CallInfo { callId: string; count: number; video: boolean }
export interface Conversation {
  id: number; title: string; isGroup: boolean; members: Person[]; readUpTo: Record<string, number>;
  last: Message | null; unread: number; lastAt: string; call: CallInfo | null;
}
export interface Ring { callId: string; conversationId: number; video: boolean; from: { id: number; name: string } }

type Listener = () => void;
type Handler = (m: any) => void;

interface State {
  status: "off" | "connecting" | "open" | "closed";
  me: { id: number; name: string } | null;
  calls: boolean; maxCall: number; conn: string | null;
  online: Set<number>;
  conversations: Conversation[];
  loaded: boolean;
  typing: Record<number, { name: string; until: number }[]>;
  ring: Ring | null;
}

let state: State = { status: "off", me: null, calls: false, maxCall: 4, conn: null, online: new Set(), conversations: [], loaded: false, typing: {}, ring: null };
const listeners = new Set<Listener>();
const handlers = new Set<Handler>();
let ws: WebSocket | null = null;
let started = false;
let retry = 0;
let timer: ReturnType<typeof setTimeout> | undefined;

const set = (patch: Partial<State>) => { state = { ...state, ...patch }; listeners.forEach((l) => l()); };
const subscribe = (l: Listener) => { listeners.add(l); return () => { listeners.delete(l); }; };

/** The chat state, re-rendering when it changes. */
export function useChat<T>(pick: (s: State) => T): T {
  return useSyncExternalStore(subscribe, () => pick(state));
}
export const chatState = () => state;
/** Raw socket messages (the call code listens to call-* messages). */
export function onChatMessage(h: Handler) { handlers.add(h); return () => { handlers.delete(h); }; }

export function socketUrl(): string {
  const base = new URL(apiBase(), window.location.href);
  base.protocol = base.protocol === "https:" ? "wss:" : "ws:";
  return new URL("Chat/socket", base).toString();
}

export function send(m: any): boolean {
  if (!ws || ws.readyState !== WebSocket.OPEN) return false;
  ws.send(JSON.stringify(m));
  return true;
}

/** Opens the connection once per tab (called by the header when chat is on). */
export function startChat() {
  if (started) return;
  started = true;
  connect();
  refreshConversations();
}

export function stopChat() {
  started = false;
  clearTimeout(timer);
  ws?.close();
  ws = null;
  set({ status: "off", conversations: [], loaded: false, ring: null });
}

function connect() {
  set({ status: "connecting" });
  ws = new WebSocket(socketUrl());
  ws.onopen = () => { retry = 0; set({ status: "open" }); };
  ws.onmessage = (ev) => {
    let m: any;
    try { m = JSON.parse(ev.data); } catch { return; }
    receive(m);
    handlers.forEach((h) => h(m));
  };
  ws.onclose = () => {
    set({ status: "closed", conn: null });
    if (!started) return;
    timer = setTimeout(() => { connect(); refreshConversations(); }, Math.min(10000, 500 * 2 ** retry++));
  };
}

const upsert = (c: Conversation) => {
  const others = state.conversations.filter((x) => x.id !== c.id);
  set({ conversations: [c, ...others].sort((a, b) => b.lastAt.localeCompare(a.lastAt)) });
};
const patchConv = (id: number, f: (c: Conversation) => Conversation) =>
  set({ conversations: state.conversations.map((c) => (c.id === id ? f(c) : c)) });

/** Messages shown in the open conversation get read right away (set by the thread). */
let openConversation: number | null = null;
export const setOpenConversation = (id: number | null) => { openConversation = id; };

function receive(m: any) {
  switch (m.t) {
    case "hello":
      set({ me: m.me, calls: !!m.calls, maxCall: m.maxCall || 4, conn: m.conn, online: new Set<number>(m.online || []) });
      break;
    case "presence": {
      const online = new Set(state.online);
      if (m.online) online.add(m.userId); else online.delete(m.userId);
      set({ online });
      break;
    }
    case "message": {
      const msg: Message = m.message;
      const c = state.conversations.find((x) => x.id === msg.conversationId);
      if (!c) { refreshConversation(msg.conversationId); break; }
      const mine = msg.userId === state.me?.id;
      const reading = openConversation === msg.conversationId && document.visibilityState === "visible";
      upsert({ ...c, last: msg, lastAt: msg.at, unread: mine || reading || msg.kind !== "text" ? c.unread : c.unread + 1 });
      const typing = { ...state.typing, [msg.conversationId]: (state.typing[msg.conversationId] || []).filter((x) => x.name !== msg.userName) };
      set({ typing });
      if (!mine && msg.kind === "text" && !reading) notify(c, msg);
      break;
    }
    case "read":
      patchConv(m.conversationId, (c) => ({ ...c, readUpTo: { ...c.readUpTo, [m.userId]: Math.max(c.readUpTo[m.userId] || 0, m.messageId) },
        unread: m.userId === state.me?.id ? 0 : c.unread }));
      break;
    case "typing": {
      const list = (state.typing[m.conversationId] || []).filter((x) => x.name !== m.name && x.until > Date.now());
      set({ typing: { ...state.typing, [m.conversationId]: [...list, { name: m.name, until: Date.now() + 4000 }] } });
      setTimeout(() => set({ typing: { ...state.typing } }), 4100);
      break;
    }
    case "conversation":
      refreshConversation(m.id);
      break;
    case "call-state":
      patchConv(m.conversationId, (c) => ({ ...c, call: m.count > 0 ? { callId: m.callId, count: m.count, video: !!m.video } : null }));
      break;
    case "call-ended":
      if (m.conversationId) patchConv(m.conversationId, (c) => ({ ...c, call: null }));
      if (state.ring?.callId === m.callId) set({ ring: null });
      break;
    case "call-ring":
      set({ ring: { callId: m.callId, conversationId: m.conversationId, video: !!m.video, from: m.from } });
      break;
    case "call-ring-stop":
      if (state.ring?.callId === m.callId) set({ ring: null });
      break;
  }
}

export const clearRing = () => set({ ring: null });

function notify(c: Conversation, msg: Message) {
  try {
    if (document.visibilityState === "visible" || typeof Notification === "undefined" || Notification.permission !== "granted") return;
    new Notification(c.isGroup ? `${msg.userName} · ${c.title}` : msg.userName, { body: msg.body.slice(0, 120), tag: `chat-${c.id}` });
  } catch { /* not available */ }
}

export async function refreshConversations() {
  try {
    const list = await api<Conversation[]>("GET", "Chat/conversations");
    set({ conversations: list, loaded: true });
  } catch { set({ loaded: true }); }
}

async function refreshConversation(id: number) {
  // the list endpoint filters to the caller's conversations; reload it (small) rather than add another endpoint
  await refreshConversations();
  void id;
}

export const totalUnread = (s: State) => s.conversations.reduce((n, c) => n + (c.unread || 0), 0);

export const people = () => api<Person[]>("GET", "Chat/people");
export const createConversation = async (userIds: number[], title?: string) => {
  const c = await api<Conversation>("POST", "Chat/conversations", { userIds, title: title || null });
  upsert(c);
  return c;
};
export const changeConversation = async (id: number, change: { title?: string; addUserIds?: number[] }) => {
  const c = await api<Conversation>("PUT", `Chat/conversations/${id}`, change);
  upsert(c);
  return c;
};
export const loadMessages = (id: number, before?: number) =>
  api<Message[]>("GET", `Chat/conversations/${id}/messages?limit=50${before ? `&before=${before}` : ""}`);
export const sendMessage = (id: number, body: string) => api<Message>("POST", `Chat/conversations/${id}/messages`, { body });
export const markRead = (id: number, messageId: number) => {
  patchConv(id, (c) => ({ ...c, unread: 0 }));
  return api("POST", `Chat/conversations/${id}/read`, { messageId }).catch(() => undefined);
};
let lastTyping = 0;
export const sendTyping = (conversationId: number) => {
  if (Date.now() - lastTyping < 2500) return;
  lastTyping = Date.now();
  send({ t: "typing", conversationId });
};
