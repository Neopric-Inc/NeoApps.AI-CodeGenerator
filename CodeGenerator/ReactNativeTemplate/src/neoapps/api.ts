// Talks to the app's generated API with a bearer token (phones don't use the web app's cookie). The token lives in the
// phone's secure storage (Keychain / Keystore), never in plain storage.
import Constants from "expo-constants";
import * as SecureStore from "expo-secure-store";
import { Platform } from "react-native";

const KEY = "neoapps.session";
let token: string | null = null;
let onSignedOut: (() => void) | null = null;

export const apiBase = (): string => {
  const base = (Constants.expoConfig?.extra as any)?.apiBaseUrl || "";
  return base.endsWith("/") ? base : base + "/";
};

const store = {
  get: async () => (Platform.OS === "web" ? globalThis.sessionStorage?.getItem(KEY) ?? null : SecureStore.getItemAsync(KEY)),
  set: async (v: string) => (Platform.OS === "web" ? globalThis.sessionStorage?.setItem(KEY, v) : SecureStore.setItemAsync(KEY, v)),
  del: async () => (Platform.OS === "web" ? globalThis.sessionStorage?.removeItem(KEY) : SecureStore.deleteItemAsync(KEY)),
};

export async function loadToken() { token = await store.get(); return token; }
export async function saveToken(v: string) { token = v; await store.set(v); }
export async function clearToken() { token = null; await store.del(); }
export const whenSignedOut = (f: () => void) => { onSignedOut = f; };

export class ApiError extends Error {
  constructor(public status: number, message: string, public details?: any) { super(message); }
}

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));

/** Calls the API. A sleeping serverless app answers 502/503 while it starts: those are retried for up to 2 minutes. */
export async function api<T = any>(method: string, path: string, body?: any): Promise<T> {
  const headers: Record<string, string> = { "Content-Type": "application/json", Accept: "application/json" };
  if (token) headers.Authorization = `Bearer ${token}`;
  const deadline = Date.now() + 120_000;
  let res: Response;
  for (let delay = 800; ; delay = Math.min(delay * 1.5, 4000)) {
    res = await fetch(apiBase() + path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
    if ((res.status !== 502 && res.status !== 503) || Date.now() > deadline) break;
    await sleep(delay);
  }
  const text = await res.text();
  let json: any = null;
  try { json = text ? JSON.parse(text) : null; } catch { json = null; }
  if (res.status === 401 && path !== "Token" && !path.startsWith("Token/")) {
    await clearToken();
    onSignedOut?.();
    throw new ApiError(401, "Please sign in again.");
  }
  if (res.status === 400 && json?.errors && typeof json.errors === "object")
    throw new ApiError(400, "Please check: " + Object.keys(json.errors).join(", "), json.errors);
  if (!res.ok) {
    const msg = (json && (json.message === "Exception" ? json.document : json.message)) || res.statusText || "Request failed";
    throw new ApiError(res.status, typeof msg === "string" ? msg : JSON.stringify(msg));
  }
  return json as T;
}

export interface Page<T = Record<string, any>> { records: T[]; total: number }

export interface Where { column: string; value: any }

/** One page of rows, optionally searched and limited to rows where a column equals a value (a parent's children). */
export async function listRecords(table: string, page = 1, pageSize = 25, search?: string, orderBy?: string, where?: Where): Promise<Page> {
  const q = new URLSearchParams({ page: String(page), itemsPerPage: String(pageSize) });
  if (orderBy) q.set("orderBy", orderBy);
  if (where) {
    if (search && search.trim()) q.set("searchKey", search.trim());
    const res = await api<any>("POST", `${table}/filter?${q}`, [{ columnName: where.column, columnCondition: 5, columnValue: String(where.value) }]);
    const doc = res?.code === 1 ? res.document : null;
    return { records: doc?.records || [], total: doc?.totalRecords || 0 };
  }
  let path = `${table}?${q}`;
  if (search && search.trim()) { q.set("searchKey", search.trim()); path = `${table}/search?${q}`; }
  const res = await api<any>("GET", path);
  const doc = res?.code === 1 ? res.document : null;
  return { records: doc?.records || [], total: doc?.totalRecords || 0 };
}

export async function getRecord(table: string, id: any) {
  const res = await api<any>("GET", `${table}/${encodeURIComponent(id)}`);
  return res?.code === 1 ? res.document : null;
}
export const createRecord = (table: string, data: any) => api<any>("POST", table, data);
export const putRecord = (table: string, id: any, data: any) => api<any>("PUT", `${table}/${encodeURIComponent(id)}`, data);
export const deleteRecord = (table: string, id: any) => api<any>("DELETE", `${table}/${encodeURIComponent(id)}`);

export type Challenge = { mfa: "verify" | "setup"; ticket: string };

/** Signs in. Returns the two-step challenge when an authenticator code comes next. */
export async function login(username: string, password: string): Promise<Challenge | undefined> {
  const res = await api<any>("POST", "Token", { username, password });
  if (res?.code !== 1) throw new ApiError(401, "Invalid username or password.");
  const d = res.document;
  if (d?.mfa === "verify" || d?.mfa === "setup") return { mfa: d.mfa, ticket: d.ticket };
  if (!d?.accessToken) throw new ApiError(401, "Sign-in didn't return a session.");
  await saveToken(d.accessToken);
}

export async function verifyCode(ticket: string, code: string) {
  const res = await api<any>("POST", "Token/mfa", { ticket, code });
  const tok = res?.document?.accessToken;
  if (res?.code !== 1 || !tok) throw new ApiError(401, res?.message || "That code didn't work. Try the newest one.");
  await saveToken(tok);
}

export async function signOut() {
  await api("POST", "Access/logout").catch(() => undefined);
  await clearToken();
}
