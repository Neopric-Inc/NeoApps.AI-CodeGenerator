// Thin client for the generated .NET API (responses are { code, message, document }).
// The session is an HttpOnly cookie set by POST /Token: scripts never see the token, so nothing is kept in localStorage.
import { t, tx } from "./i18n";
import { fetchWaking } from "./waking";
const LEGACY_TOKEN_KEY = "neoapps.token";

export const apiBase = (): string => {
  const base = import.meta.env.REACT_APP_API_BASE_URL || "http://localhost:5000/v1/api/";
  return base.endsWith("/") ? base : base + "/";
};

/** @deprecated The session lives in an HttpOnly cookie; kept so older custom code still compiles. Always null. */
export const getToken = (): string | null => null;

/** @deprecated Clears a token left in localStorage by older versions. */
export const setToken = (_token?: string | null) => {
  try {
    localStorage.removeItem(LEGACY_TOKEN_KEY);
  } catch {
    /* storage unavailable */
  }
};
setToken(null);

/** fetch() against the API with the session cookie and the client header (required for writes). */
export function apiFetch(path: string, init: RequestInit = {}): Promise<Response> {
  const headers = new Headers(init.headers || {});
  headers.set("X-NeoApps-Client", "web");
  return fetchWaking(path.startsWith("http") || path.startsWith("/") ? path : apiBase() + path, { ...init, headers, credentials: "include" });
}

export class ApiError extends Error {
  status: number;
  fieldErrors?: Record<string, string[]>;
  constructor(status: number, message: string, fieldErrors?: Record<string, string[]>) {
    super(message);
    this.status = status;
    this.fieldErrors = fieldErrors;
  }
}

/** Asks the person to sign (re-enter their password) for a step that needs it; resolves null when they cancel. */
export type SignatureHandler = (meaning: string) => Promise<string | null>;
let signatureHandler: SignatureHandler | null = null;
export const setSignatureHandler = (h: SignatureHandler | null) => { signatureHandler = h; };
const toBase64 = (s: string) => btoa(String.fromCharCode(...new TextEncoder().encode(s)));

export async function api<T = any>(method: string, path: string, body?: any, signature?: string): Promise<T> {
  const headers: Record<string, string> = { "Content-Type": "application/json" };
  if (signature) headers["X-NeoApps-Signature"] = toBase64(signature); // checked once by the server, never stored
  const res = await apiFetch(path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  if (res.status === 428 && signatureHandler) {
    // a lifecycle step with "signature": ask for the password, then send the same request once more
    const msg = await res.clone().json().then((j) => j?.message as string).catch(() => "");
    const password = await signatureHandler(String(msg || "").replace(/^Signature required:\s*/, ""));
    if (!password) throw new ApiError(428, t("Not signed: nothing was changed."));
    return api<T>(method, path, body, password);
  }
  const text = await res.text();
  let json: any = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = null;
  }
  if (res.status === 401 && path !== "Token") {
    throw new ApiError(401, t("You don't have permission for this action."));
  }
  // data-rule violations (tenancy, lifecycle steps, read-only data, plan limits) come with a readable message
  if (res.status === 403) throw new ApiError(403, (json && typeof json.message === "string" && tx(json.message)) || t("Administrators only."));
  if (res.status === 400 && json && json.errors && typeof json.errors === "object") {
    // ASP.NET model validation: {"errors": {"field": ["The field is required."]}}
    const names = Object.keys(json.errors).join(", ");
    throw new ApiError(400, t("Please check: {fields}", { fields: names }), json.errors);
  }
  if (!res.ok) {
    const msg = (json && (json.message === "Exception" ? json.document : json.message)) || res.statusText || t("Request failed");
    throw new ApiError(res.status, typeof msg === "string" ? tx(msg) : JSON.stringify(msg)); // known API messages are translated
  }
  return json as T;
}

export interface Page<T = Record<string, any>> {
  records: T[];
  total: number;
}

/** Lists records (page is 1-based). Missing data comes back as code 0 "No Record Found". */
export async function listRecords(table: string, page = 1, pageSize = 25, orderBy?: string, search?: string): Promise<Page> {
  const params = new URLSearchParams({ page: String(page), itemsPerPage: String(pageSize) });
  if (orderBy) params.set("orderBy", orderBy);
  let path = `${table}?${params}`;
  if (search && search.trim()) {
    params.set("searchKey", search.trim());
    path = `${table}/search?${params}`;
  }
  const res = await api<any>("GET", path);
  const doc = res && res.code === 1 ? res.document : null;
  return { records: doc?.records || [], total: doc?.totalRecords || 0 };
}

/**
 * Lists records with filters ({columnName, columnCondition, columnValue}, all must match) and an optional search,
 * through the generated /filter endpoint; without filters it is listRecords.
 */
export async function queryRecords(table: string, page = 1, pageSize = 25, orderBy?: string, search?: string,
  where: { columnName: string; columnCondition: number; columnValue: string }[] = []): Promise<Page> {
  if (!where.length) return listRecords(table, page, pageSize, orderBy, search);
  const params = new URLSearchParams({ page: String(page), itemsPerPage: String(pageSize) });
  if (orderBy) params.set("orderBy", orderBy);
  if (search && search.trim()) params.set("searchKey", search.trim());
  const res = await api<any>("POST", `${table}/filter?${params}`, where);
  const doc = res && res.code === 1 ? res.document : null;
  return { records: doc?.records || [], total: doc?.totalRecords || 0 };
}

export const getRecord = async (table: string, id: any) => {
  const res = await api<any>("GET", `${table}/${encodeURIComponent(id)}`);
  return res?.code === 1 ? res.document : null;
};
/** Creates a row. The response is {code, message, document: newId}; `id` repeats the new id for convenience. */
export const createRecord = async (table: string, data: any) => {
  const res = await api<any>("POST", table, data);
  return res && typeof res === "object" && (typeof res.document === "number" || typeof res.document === "string") ? { ...res, id: res.document } : res;
};
/** Replaces a row with exactly `data` (every required field). The admin forms use this. */
export const putRecord = (table: string, id: any, data: any) => api<any>("PUT", `${table}/${encodeURIComponent(id)}`, data);
const SYSTEM_COLUMNS = new Set(["createdBy", "modifiedBy", "createdAt", "modifiedAt", "created_by_user", "modified_by_user"]);
/** Changes some fields of a row: fields not in `data` keep their current values (custom screens can send only what changed). */
export const updateRecord = async (table: string, id: any, data: any) => {
  const current = await getRecord(table, id).catch(() => null);
  const base: any = {};
  if (current && typeof current === "object")
    for (const [k, v] of Object.entries(current)) if (!SYSTEM_COLUMNS.has(k) && !(k in (data || {}))) base[k] = v;
  return putRecord(table, id, { ...base, ...data });
};
export const deleteRecord = (table: string, id: any) => api<any>("DELETE", `${table}/${encodeURIComponent(id)}`);

/** Number of active rows in `table` where `column` equals `value` (generated /filter endpoint, condition 5 = Equals). */
export async function countWhere(table: string, column: string, value: any): Promise<number> {
  const res = await api<any>("POST", `${table}/filter?page=1&itemsPerPage=1`, [{ columnName: column, columnCondition: 5, columnValue: String(value) }]).catch(() => null);
  return res && res.code === 1 ? res.document?.totalRecords || 0 : 0;
}

/** Active rows of `table` where `column` equals `value` (e.g. every GPS point of one walk), up to `max` rows. */
export async function listWhere(table: string, column: string, value: any, max = 1000, orderBy?: string): Promise<Record<string, any>[]> {
  const q = new URLSearchParams({ page: "1", itemsPerPage: String(max) });
  if (orderBy) q.set("orderBy", orderBy);
  const res = await api<any>("POST", `${table}/filter?${q}`, [{ columnName: column, columnCondition: 5, columnValue: String(value) }]);
  return res && res.code === 1 && res.document ? res.document.records || [] : [];
}

/** Signs in with a password. Returns the two-step challenge when an authenticator code comes next (no session yet). */
export async function login(username: string, password: string): Promise<{ mfa: "verify" | "setup"; ticket: string } | undefined> {
  const res = await api<any>("POST", "Token", { username, password });
  if (res?.code !== 1) throw new ApiError(401, t("Invalid username or password.")); // the cookie is set by the response
  const d = res?.document;
  return d && (d.mfa === "verify" || d.mfa === "setup") ? { mfa: d.mfa, ticket: d.ticket } : undefined;
}

/**
 * For pages without sign-in (extensions.publicRoutes): calls v1/api/public/... without the session cookie. The server
 * allows only what the "Public" role grants. Throws an Error with a plain message on failure.
 */
export async function publicApi<T = any>(method: string, path: string, body?: any): Promise<T> {
  const res = await fetchWaking(apiBase() + "public/" + path.replace(/^\/+/, ""), {
    method,
    credentials: "omit",
    headers: body !== undefined ? { "Content-Type": "application/json" } : undefined,
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });
  let data: any = null;
  try { data = await res.json(); } catch { /* no body */ }
  if (!res.ok) throw new Error(data?.message || (res.status === 429 ? t("Too many requests. Please wait a minute and try again.") : t("Something went wrong. Please try again.")));
  return data as T;
}
