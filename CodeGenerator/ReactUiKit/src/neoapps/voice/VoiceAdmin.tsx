import React, { useCallback, useEffect, useRef, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import {
  Alert, Box, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, LinearProgress, Paper, Stack, Tab, Table, TableBody, TableCell, TableHead, TableRow, Tabs, TextField, Typography,
} from "@mui/material";
import { api } from "../api";
import { copyText } from "../clipboard";
import { t } from "../i18n";
import {
  deleteQuestionnaire, getSession, listQuestionnaires, listSessions, reviewSession, STATUS_COLOR, STATUS_LABEL, voiceSocketUrl, voiceStatus,
  type Question, type Questionnaire, type Session, type VoiceStatus,
} from "./voiceApi";

const when = (s?: string | null) => (s ? new Date(s).toLocaleString() : "");

/** Admin > Interviews: questionnaires (design, publish) and the interviews people took (live, review). */
interface CheckStep { step: string; what: string; ok: boolean; ms: number; result?: string; error?: string }
interface SpeechCheckReport {
  mode: string; server: string; keySource?: string | null; keyPresent: boolean; keyEnding?: string | null; keyLooksLikeNvidia: boolean;
  relay?: string | null; asrFunctionId: string; ttsFunctionId: string; steps: CheckStep[]; verdict: string;
}

/** Admin > Interviews > Test voice service: the server runs each speech call from where the app runs and reports it. */
const SpeechCheckDialog: React.FC<{ open: boolean; onClose: () => void }> = ({ open, onClose }) => {
  const [report, setReport] = useState<SpeechCheckReport>();
  const [error, setError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const run = useCallback(() => {
    setBusy(true); setReport(undefined); setError(undefined);
    api<SpeechCheckReport>("GET", "Voice/speech-check").then(setReport).catch((e) => setError(e.message)).finally(() => setBusy(false));
  }, []);
  useEffect(() => { if (open) run(); }, [open, run]);
  const copy = () => { if (report) void copyText(JSON.stringify(report, null, 2)); };
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="md" data-neoapps="speech-check">
      <DialogTitle>{t("Test voice service")}</DialogTitle>
      <DialogContent>
        {busy && <><LinearProgress sx={{ mb: 1 }} /><Typography color="text.secondary">{t("Calling the speech service from this app's server… (up to a minute)")}</Typography></>}
        {error && <Alert severity="error">{error}</Alert>}
        {report && (
          <>
            <Alert severity={report.steps.every((s) => s.ok) ? "success" : "warning"} sx={{ mb: 2 }} data-neoapps="speech-verdict">{report.verdict || t("All checks passed.")}</Alert>
            <Typography variant="body2" sx={{ mb: 1 }}>
              {t("Mode")}: <b>{report.mode}</b> · {t("Server")}: {report.server}
              {report.relay ? ` · ${t("Relay")}: ${report.relay}` : ""} · {t("Key")}: {report.keyPresent ? `${report.keySource} (…${report.keyEnding || ""})` : t("none")}
            </Typography>
            <Table size="small">
              <TableBody>
                {report.steps.map((s) => (
                  <TableRow key={s.step}>
                    <TableCell sx={{ width: 28, color: s.ok ? "success.main" : "error.main", fontWeight: 700 }}>{s.ok ? "✓" : "✗"}</TableCell>
                    <TableCell>
                      <Typography variant="body2">{s.what}</Typography>
                      <Typography variant="caption" color={s.ok ? "text.secondary" : "error"} sx={{ wordBreak: "break-word" }}>{s.ok ? s.result : s.error}</Typography>
                    </TableCell>
                    <TableCell align="right" sx={{ whiteSpace: "nowrap" }}>{s.ms} ms</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </>
        )}
      </DialogContent>
      <DialogActions>
        {report && <Button onClick={copy}>{t("Copy report")}</Button>}
        <Button onClick={run} disabled={busy}>{t("Run again")}</Button>
        <Button variant="contained" onClick={onClose}>{t("Close")}</Button>
      </DialogActions>
    </Dialog>
  );
};

export const VoiceAdmin: React.FC = () => {
  const [checking, setChecking] = useState(false);
  const navigate = useNavigate();
  const [tab, setTab] = useState(0);
  const [status, setStatus] = useState<VoiceStatus>();
  const [items, setItems] = useState<Questionnaire[]>();
  const [sessions, setSessions] = useState<Session[]>();
  const [error, setError] = useState<string>();
  const load = useCallback(() => {
    voiceStatus().then(setStatus).catch((e) => setError(e.message));
    listQuestionnaires().then(setItems).catch((e) => setError(e.message));
    listSessions().then(setSessions).catch(() => undefined);
  }, []);
  useEffect(() => { load(); const h = setInterval(() => listSessions().then(setSessions).catch(() => undefined), 10000); return () => clearInterval(h); }, [load]);

  const remove = async (q: Questionnaire) => {
    if (!window.confirm(t("Delete {name}?", { name: q.name }))) return;
    try { await deleteQuestionnaire(q.id); load(); } catch (e: any) { setError(e.message); }
  };

  return (
    <Box>
      <Stack direction="row" sx={{ alignItems: "center", mb: 1 }}>
        <Typography variant="h5" sx={{ flex: 1 }}>{t("Interviews")}</Typography>
        <Button onClick={() => setChecking(true)} sx={{ mr: 1 }} data-neoapps="speech-check-button">{t("Test voice service")}</Button>
        <Button variant="contained" onClick={() => navigate("/admin/interviews/q/new")}>{t("New questionnaire")}</Button>
      </Stack>
      <SpeechCheckDialog open={checking} onClose={() => setChecking(false)} />
      {status && (
        <Alert severity={status.ai ? "info" : "warning"} sx={{ mb: 2 }}>
          {status.ai ? t("The AI interviewer is on.") : t("No AI key is set: spoken and typed answers are matched to the question directly, without follow-up questions.")}{" "}
          {status.speech === "server" ? t("Speech runs on the server ({voice}).", { voice: status.voice }) : t("Speech uses each person's browser; set NVIDIA_API_KEY for the server voice.")}
        </Alert>
      )}
      {error && <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(undefined)}>{error}</Alert>}
      <Tabs value={tab} onChange={(_, v) => setTab(v)} sx={{ mb: 2 }}>
        <Tab label={t("Questionnaires")} />
        <Tab label={t("Interviews taken")} />
      </Tabs>
      {tab === 0 && (
        <Paper variant="outlined">
          {!items && <LinearProgress />}
          <Table size="small">
            <TableHead><TableRow><TableCell>{t("Name")}</TableCell><TableCell>{t("Questions")}</TableCell><TableCell>{t("Saves to")}</TableCell><TableCell>{t("Status")}</TableCell><TableCell /></TableRow></TableHead>
            <TableBody>
              {items?.map((q) => (
                <TableRow key={q.id} hover>
                  <TableCell>{q.name}</TableCell>
                  <TableCell>{q.questionCount}</TableCell>
                  <TableCell>{q.targetTable || "—"}</TableCell>
                  <TableCell><Chip size="small" label={q.published ? t("Published") : t("Draft")} color={q.published ? "success" : "default"} /></TableCell>
                  <TableCell align="right">
                    <Button size="small" onClick={() => navigate(`/admin/interviews/q/${q.id}`)}>{t("Edit")}</Button>
                    <Button size="small" onClick={() => navigate("/interviews")}>{t("Try it")}</Button>
                    <Button size="small" color="error" onClick={() => remove(q)}>{t("Delete")}</Button>
                  </TableCell>
                </TableRow>
              ))}
              {items?.length === 0 && <TableRow><TableCell colSpan={5}>{t("No questionnaires yet.")}</TableCell></TableRow>}
            </TableBody>
          </Table>
        </Paper>
      )}
      {tab === 1 && (
        <Paper variant="outlined">
          {!sessions && <LinearProgress />}
          <Table size="small">
            <TableHead><TableRow><TableCell>{t("Person")}</TableCell><TableCell>{t("Questionnaire")}</TableCell><TableCell>{t("Started")}</TableCell><TableCell>{t("Progress")}</TableCell><TableCell>{t("Status")}</TableCell><TableCell /></TableRow></TableHead>
            <TableBody>
              {sessions?.map((s) => (
                <TableRow key={s.id} hover sx={{ cursor: "pointer" }} onClick={() => navigate(`/admin/interviews/s/${s.id}`)}>
                  <TableCell>{s.userName}</TableCell>
                  <TableCell>{(s as any).questionnaire}</TableCell>
                  <TableCell>{when(s.startedAt)}</TableCell>
                  <TableCell>{s.answered} / {s.total}</TableCell>
                  <TableCell>
                    <Chip size="small" color={STATUS_COLOR[s.status]} label={t(STATUS_LABEL[s.status] || s.status)} />
                    {s.live && <Chip size="small" color="error" label={t("Live")} sx={{ ml: 1 }} />}
                  </TableCell>
                  <TableCell align="right"><Button size="small">{t("Open")}</Button></TableCell>
                </TableRow>
              ))}
              {sessions?.length === 0 && <TableRow><TableCell colSpan={6}>{t("Nobody has taken an interview yet.")}</TableCell></TableRow>}
            </TableBody>
          </Table>
        </Paper>
      )}
    </Box>
  );
};

/** Admin: one interview: answers, the conversation, live while it happens, and review. */
export const SessionView: React.FC = () => {
  const { id } = useParams();
  const sid = Number(id);
  const navigate = useNavigate();
  const [s, setS] = useState<Session>();
  const [note, setNote] = useState("");
  const [error, setError] = useState<string>();
  const timer = useRef<number | undefined>(undefined);
  const load = useCallback(() => getSession(sid).then((x) => { setS(x); setNote((n) => n || x.flag || ""); }).catch((e) => setError(e.message)), [sid]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => {
    if (!s?.live) return;
    // follow it live: refresh (at most twice a second) whenever something happens
    const ws = new WebSocket(voiceSocketUrl(`Voice/sessions/${sid}/watch`));
    ws.onmessage = () => { if (!timer.current) timer.current = window.setTimeout(() => { timer.current = undefined; load(); }, 500); };
    ws.onclose = () => load();
    return () => ws.close();
  }, [s?.live, sid, load]);

  const review = async (status: "reviewed" | "needs_follow_up") => {
    try { await reviewSession(sid, status, note); load(); } catch (e: any) { setError(e.message); }
  };

  if (!s) return error ? <Alert severity="error">{error}</Alert> : <LinearProgress />;
  const questions: Question[] = s.questionnaire?.questions || [];
  return (
    <Box sx={{ maxWidth: 1200, mx: "auto" }}>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 2 }}>
        <Box sx={{ flex: 1 }}>
          <Typography variant="h5">{s.questionnaire?.name} · {s.userName}</Typography>
          <Typography variant="body2" color="text.secondary">{t("Started {at}", { at: when(s.startedAt) })}{s.endedAt ? ` · ${t("Ended {at}", { at: when(s.endedAt) })}` : ""} · {s.answered} / {s.total}</Typography>
        </Box>
        <Chip color={STATUS_COLOR[s.status]} label={t(STATUS_LABEL[s.status] || s.status)} />
        {s.live && <Chip color="error" label={t("Live now")} />}
        <Button onClick={() => navigate("/admin/interviews")}>{t("Back")}</Button>
      </Stack>
      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
      {s.status === "handoff" && <Alert severity="error" sx={{ mb: 2 }}>{t("The person asked for help or seemed to need it: {note}", { note: s.flag || "" })}</Alert>}
      {s.recordId && <Alert severity="success" sx={{ mb: 2 }}>{t("Saved as record {id} in {table}.", { id: s.recordId, table: s.questionnaire?.targetTable || "" })}</Alert>}
      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "1.3fr 1fr" }, gap: 2 }}>
        <Paper variant="outlined">
          <Typography variant="subtitle1" sx={{ p: 2, pb: 0 }}>{t("Answers")}</Typography>
          <Table size="small">
            <TableHead><TableRow><TableCell>{t("Question")}</TableCell><TableCell>{t("Answer")}</TableCell><TableCell>{t("How")}</TableCell></TableRow></TableHead>
            <TableBody>
              {questions.map((q, i) => {
                const a = s.answers?.[q.id];
                const missing = s.missing?.includes(q.id);
                if (!a && !missing) return null;
                return (
                  <TableRow key={q.id} sx={{ bgcolor: missing ? "error.50" : undefined }}>
                    <TableCell sx={{ width: "45%" }}>{i + 1}. {q.prompt}</TableCell>
                    <TableCell>
                      <b>{a ? a.display : t("Missing")}</b>
                      {a?.said && a.source === "voice" && <Typography variant="caption" color="text.secondary" sx={{ display: "block" }}>“{a.said}”</Typography>}
                    </TableCell>
                    <TableCell>
                      {a && <Chip size="small" variant="outlined" label={t(a.source)} />}
                      {a?.confidence !== undefined && a.source === "voice" && a.confidence < 0.7 && <Chip size="small" color="warning" label={t("unsure")} sx={{ ml: 0.5 }} />}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        </Paper>
        <Stack spacing={2}>
          <Paper variant="outlined" sx={{ p: 2 }}>
            <Typography variant="subtitle1" sx={{ mb: 1 }}>{t("Review")}</Typography>
            <TextField fullWidth multiline minRows={2} size="small" label={t("Note")} value={note} onChange={(e) => setNote(e.target.value)} sx={{ mb: 1 }} />
            <Stack direction="row" spacing={1}>
              <Button variant="contained" onClick={() => review("reviewed")}>{t("Mark reviewed")}</Button>
              <Button color="warning" onClick={() => review("needs_follow_up")}>{t("Needs follow-up")}</Button>
            </Stack>
          </Paper>
          <Paper variant="outlined" sx={{ p: 2, maxHeight: 520, overflowY: "auto" }}>
            <Typography variant="subtitle1" sx={{ mb: 1 }}>{t("Conversation")}</Typography>
            {(s.turns || []).map((tn, i) => (
              <Typography key={i} variant="body2" sx={{ mb: 0.75, color: tn.speaker === "agent" ? "text.primary" : "primary.main" }}>
                <b>{tn.speaker === "agent" ? t("Interviewer") : s.userName}:</b> {tn.text}
              </Typography>
            ))}
            {!s.turns?.length && <Typography variant="body2" color="text.secondary">{t("Nothing said yet.")}</Typography>}
          </Paper>
        </Stack>
      </Box>
    </Box>
  );
};
