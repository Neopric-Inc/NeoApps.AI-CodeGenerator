// Voice interviews: questionnaires designed in the app, taken by talking with an AI interviewer, tapping or typing.
// Server: Controllers/VoiceController.cs (protocol described there).
import { api, apiBase } from "../api";

export type Kind = "text" | "number" | "yesno" | "choice" | "multi" | "scale" | "date";
export interface Question {
  id: number; position?: number; code: string; prompt: string; kind: Kind; options: string[];
  min?: number | null; max?: number | null; unit?: string | null; required: boolean;
  askIf?: any; help?: string | null; targetColumn?: string | null;
}
export interface Questionnaire {
  id: number; name: string; purpose?: string; intro?: string; closing?: string; tone?: string; voice?: string;
  targetTable?: string | null; language?: string | null; who: "members" | "admins"; published: boolean; questionCount?: number; questions?: Question[];
}
export interface AnswerView { value: any; display: string; said?: string; confidence?: number; source: string }
export interface Session {
  id: number; questionnaireId: number; questionnaire?: any; userName: string; status: string; currentQuestionId?: number | null;
  answered: number; total: number; recordId?: string | null; flag?: string | null; startedAt: string; endedAt?: string | null; live?: boolean;
  answers?: Record<string, AnswerView>; missing?: number[]; turns?: { speaker: string; text: string; questionId?: number; at: string }[];
}
export interface VoiceStatus {
  enabled: boolean; isAdmin: boolean; ai: boolean; speech: "server" | "browser"; voice: string; language: string;
  kinds: Kind[]; tables: { name: string; columns: string[] }[];
}

export const KIND_LABEL: Record<Kind, string> = {
  text: "Free text", number: "Number", yesno: "Yes / no", choice: "One option", multi: "Several options", scale: "Scale", date: "Date",
};
export const STATUS_LABEL: Record<string, string> = {
  in_progress: "In progress", submitted: "Submitted", reviewed: "Reviewed", needs_follow_up: "Needs follow-up", handoff: "Asked for a person", abandoned: "Abandoned",
};
export const STATUS_COLOR: Record<string, "default" | "info" | "success" | "warning" | "error"> = {
  in_progress: "info", submitted: "success", reviewed: "default", needs_follow_up: "warning", handoff: "error", abandoned: "default",
};

export const voiceStatus = () => api<VoiceStatus>("GET", "Voice/status");
export const listQuestionnaires = () => api<Questionnaire[]>("GET", "Voice/questionnaires");
export const getQuestionnaire = (id: number) => api<Questionnaire>("GET", `Voice/questionnaires/${id}`);
export const saveQuestionnaire = (q: Partial<Questionnaire>, id?: number) =>
  id ? api<Questionnaire>("PUT", `Voice/questionnaires/${id}`, q) : api<Questionnaire>("POST", "Voice/questionnaires", q);
export const deleteQuestionnaire = (id: number) => api("DELETE", `Voice/questionnaires/${id}`);
export const startSession = (questionnaireId: number) => api<{ id: number; resumed: boolean }>("POST", "Voice/sessions", { questionnaireId });
export const listSessions = (questionnaireId?: number) => api<Session[]>("GET", "Voice/sessions" + (questionnaireId ? `?questionnaireId=${questionnaireId}` : ""));
export const getSession = (id: number) => api<Session>("GET", `Voice/sessions/${id}`);
export const setAnswer = (id: number, questionId: number, value: any, skip = false) =>
  api<any>("PUT", `Voice/sessions/${id}/answers/${questionId}`, skip ? { skip: true } : { value });
export const submitSession = (id: number) => api<{ message: string; recordId?: string; table?: string }>("POST", `Voice/sessions/${id}/submit`);
export const reviewSession = (id: number, status: "reviewed" | "needs_follow_up", note?: string) =>
  api<Session>("POST", `Voice/sessions/${id}/review`, { status, note });

/** WebSocket address on the API's origin (the app's own origin when deployed). */
export function voiceSocketUrl(path: string): string {
  const base = new URL(apiBase(), window.location.href);
  base.protocol = base.protocol === "https:" ? "wss:" : "ws:";
  return new URL(path, base).toString();
}
