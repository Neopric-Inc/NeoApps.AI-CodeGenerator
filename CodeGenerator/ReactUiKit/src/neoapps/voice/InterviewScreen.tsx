import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import {
  Alert, Box, Button, Chip, CircularProgress, Divider, IconButton, LinearProgress, Paper, Stack, TextField, Tooltip, Typography,
} from "@mui/material";
import { t } from "../i18n";
import CheckCircleOutline from "@mui/icons-material/CheckCircleOutlineOutlined";
import Close from "@mui/icons-material/Close";
import EditOutlined from "@mui/icons-material/EditOutlined";
import Forum from "@mui/icons-material/Forum";
import GraphicEq from "@mui/icons-material/GraphicEq";
import KeyboardOutlined from "@mui/icons-material/KeyboardOutlined";
import MicIcon from "@mui/icons-material/Mic";
import MicOff from "@mui/icons-material/MicOff";
import SmartToyOutlined from "@mui/icons-material/SmartToyOutlined";
import StopCircleOutlined from "@mui/icons-material/StopCircleOutlined";
import { QuestionInput } from "./QuestionInput";
import {
  browserCanListen, browserCanSpeak, browserListen, browserSpeak, browserStopSpeaking, Player, startMic, type Mic,
} from "./audio";
import { getSession, setAnswer, submitSession, voiceSocketUrl, type AnswerView, type Question, type Questionnaire, type Session } from "./voiceApi";

type Phase = "intro" | "connecting" | "live" | "done" | "submitted" | "handoff" | "stopped";
interface Line { who: "agent" | "person"; text: string }

/**
 * Taking an interview: the AI interviewer asks each question out loud while the screen shows it with its options. The person
 * answers by talking, tapping or typing; answers fill in as they go and can be changed before submitting.
 */
export const InterviewScreen: React.FC = () => {
  const { id } = useParams();
  const sessionId = Number(id);
  const navigate = useNavigate();
  const [session, setSession] = useState<Session>();
  const [qn, setQn] = useState<Questionnaire>();
  const [phase, setPhase] = useState<Phase>("intro");
  const [mode, setMode] = useState<"talk" | "type">("talk");
  const [speechMode, setSpeechMode] = useState<"server" | "browser">("browser");
  const [current, setCurrent] = useState<Question | null>(null);
  const [answers, setAnswers] = useState<Record<string, AnswerView>>({});
  const [progress, setProgress] = useState({ answered: 0, total: 0 });
  const [missing, setMissing] = useState<number[]>([]);
  const [lines, setLines] = useState<Line[]>([]);
  const [heard, setHeard] = useState("");
  const [thinking, setThinking] = useState(false);
  const [speaking, setSpeaking] = useState(false);
  const [muted, setMuted] = useState(false);
  const [typed, setTyped] = useState("");
  const [editing, setEditing] = useState<number | null>(null);
  const [error, setError] = useState<string>();
  const [result, setResult] = useState<string>();
  const [submitting, setSubmitting] = useState(false);

  const ws = useRef<WebSocket | null>(null);
  const player = useRef<Player | null>(null);
  const mic = useRef<Mic | null>(null);
  const listener = useRef<{ stop(): void; pause(p: boolean): void } | null>(null);
  const modeRef = useRef(mode); modeRef.current = mode;
  const speechRef = useRef(speechMode); speechRef.current = speechMode;
  const langRef = useRef("en-US");
  const captionsEnd = useRef<HTMLDivElement>(null);
  const typeBox = useRef<HTMLInputElement>(null);
  const [assist, setAssist] = useState<{ questionId: number; message: string } | null>(null);
  // the interviewer's last lines, to tell the person's words from the interviewer's voice picked up by the microphone
  const agentSaid = useRef<string[]>([]);
  const lastSpokeAt = useRef(0);

  const questions = qn?.questions || [];
  const byId = useMemo(() => Object.fromEntries(questions.map((q) => [q.id, q])), [questions]);

  useEffect(() => {
    getSession(sessionId).then((s) => {
      setSession(s); setQn(s.questionnaire); setAnswers(s.answers || {}); setMissing(s.missing || []);
      setProgress({ answered: s.answered, total: s.total });
      setCurrent(s.questionnaire?.questions?.find((q: Question) => q.id === s.currentQuestionId) || null);
      if (s.status === "submitted" || s.status === "reviewed") setPhase("submitted");
      if (s.status === "handoff") setPhase("handoff");
    }).catch((e) => setError(e.message));
  }, [sessionId]);

  useEffect(() => { captionsEnd.current?.scrollIntoView({ block: "nearest" }); }, [lines, heard]);

  const send = useCallback((m: any) => { if (ws.current?.readyState === WebSocket.OPEN) ws.current.send(JSON.stringify(m)); }, []);

  const stopAudio = useCallback(() => { player.current?.stop(); browserStopSpeaking(); setSpeaking(false); }, []);

  const hangUp = useCallback(() => {
    mic.current?.stop(); mic.current = null;
    listener.current?.stop(); listener.current = null;
    player.current?.close(); player.current = null;
    browserStopSpeaking();
    ws.current?.close(); ws.current = null;
  }, []);
  useEffect(() => hangUp, [hangUp]);

  const startListening = useCallback(async (server: boolean) => {
    if (modeRef.current !== "talk") return;
    try {
      if (server) {
        mic.current = await startMic((pcm) => { if (ws.current?.readyState === WebSocket.OPEN) ws.current.send(pcm); });
      } else if (browserCanListen()) {
        listener.current = browserListen(langRef.current,
          (p) => {
            if (isEcho(p, 2)) return;
            setHeard(p);
            if (agentTalking()) { stopAudio(); send({ t: "barge" }); }
          },
          (f) => {
            setHeard("");
            if (isEcho(f, 3)) return; // the browser heard the interviewer, not the person
            setLines((l) => [...l.slice(-30), { who: "person", text: f }]); // show what was heard
            send({ t: "said", text: f });
          },
          (m) => setError(m));
      } else {
        setError(t("This browser can't listen. You can tap or type your answers."));
        setMode("type");
      }
    } catch (e: any) {
      setError(e?.name === "NotAllowedError" ? t("Microphone permission was declined. You can tap or type your answers.") : e?.message || String(e));
      setMode("type");
    }
  }, [send]);

  const words = (t: string) => t.toLowerCase().match(/[\p{L}\p{N}']+/gu) || [];
  const isEcho = (text: string, minWords: number) => {
    const w = words(text);
    if (!w.length) return false;
    const recent = Date.now() - lastSpokeAt.current < 2500 || agentTalking();
    if (!recent) return false;
    // short: only an exact repeat of a line the interviewer just said ("Thank you." heard back), never "yes" or "two"
    if (w.length < minWords) return agentSaid.current.some((l) => words(l).join(" ") === w.join(" "));
    const agent = new Set(agentSaid.current.flatMap(words));
    return w.filter((x) => agent.has(x)).length >= w.length * 0.7;
  };
  const agentTalking = () => !!player.current?.playing || !!window.speechSynthesis?.speaking;

  const onMessage = useCallback((ev: MessageEvent) => {
    if (typeof ev.data !== "string") { player.current?.push(ev.data as ArrayBuffer); return; }
    const m = JSON.parse(ev.data);
    switch (m.t) {
      case "ready":
        setSpeechMode(m.speech); speechRef.current = m.speech;
        if (m.language) langRef.current = m.language;
        player.current = new Player(m.sampleRate || 22050);
        player.current.unlock();
        player.current.onIdle = () => setSpeaking(false);
        setAnswers(m.answers || {});
        setPhase("live");
        void startListening(m.speech === "server" && m.listen !== "browser");
        send({ t: "start" });
        break;
      case "question":
        setCurrent(m.question); setEditing(null);
        setAssist((a) => (a && a.questionId === m.question.id ? a : null));
        if (m.progress) setProgress(m.progress);
        break;
      case "agent":
        agentSaid.current = [...agentSaid.current.slice(-2), m.text];
        lastSpokeAt.current = Date.now();
        if (!m.repeat) setLines((l) => [...l.slice(-30), { who: "agent", text: m.text }]);
        if (m.speak && modeRef.current === "talk" && browserCanSpeak()) {
          setSpeaking(true);
          browserSpeak(m.text, langRef.current, () => { lastSpokeAt.current = Date.now(); if (!window.speechSynthesis.speaking) setSpeaking(false); });
        }
        break;
      case "audio-start": setSpeaking(true); lastSpokeAt.current = Date.now(); break;
      case "audio-end": lastSpokeAt.current = Date.now(); break;
      case "assist":
        setAssist({ questionId: m.questionId, message: m.message });
        setTimeout(() => typeBox.current?.focus(), 50);
        break;
      case "echo": break;
      case "stop-audio": stopAudio(); break;
      case "heard":
        if (m.final) { setHeard(""); setLines((l) => [...l.slice(-30), { who: "person", text: m.text }]); }
        else setHeard(m.text);
        break;
      case "state":
        setAnswers(m.answers || {}); setProgress(m.progress); setMissing(m.missing || []);
        break;
      case "thinking": setThinking(!!m.on); break;
      case "done": setPhase("done"); setCurrent(null); setMissing(m.missing || []); break;
      case "handoff": setPhase("handoff"); break;
      case "stopped": setPhase("stopped"); break;
      case "error":
        setError(m.message);
        if (m.speech === "browser") setSpeechMode("browser");
        if (m.listen === "browser" && mic.current) {
          // the server's speech-to-text stopped: listen with the browser instead
          mic.current.stop(); mic.current = null;
          void startListening(false);
        }
        break;
    }
  }, [send, startListening, stopAudio]);

  const connect = useCallback((m: "talk" | "type") => {
    setMode(m); modeRef.current = m;
    setError(undefined); setPhase("connecting");
    // created on this click, so the browser allows sound
    const p = new Player(22050); p.unlock(); player.current = p;
    const sock = new WebSocket(voiceSocketUrl(`Voice/sessions/${sessionId}/talk${m === "type" ? "?speech=browser" : ""}`));
    sock.binaryType = "arraybuffer";
    sock.onmessage = onMessage;
    sock.onerror = () => setError(t("The connection was interrupted."));
    sock.onclose = (e) => {
      if (e.code === 1006 && ws.current === sock) setError(t("The connection closed. Your answers are saved; reload to continue."));
      mic.current?.stop(); mic.current = null; listener.current?.stop(); listener.current = null;
    };
    ws.current = sock;
  }, [onMessage, sessionId]);

  const tap = (q: Question, value: any) => {
    stopAudio();
    if (ws.current?.readyState === WebSocket.OPEN) send({ t: "tap", questionId: q.id, value });
    else setAnswer(sessionId, q.id, value).then((r) => { setAnswers(r.answers || {}); setProgress({ answered: r.progress?.answered ?? 0, total: r.progress?.total ?? 0 }); }).catch((e) => setError(e.message));
    setEditing(null);
  };

  const sayTyped = () => {
    const text = typed.trim();
    if (!text) return;
    stopAudio();
    setLines((l) => [...l.slice(-30), { who: "person", text }]);
    send({ t: "said", text });
    setTyped("");
  };

  const toggleMute = () => {
    const m = !muted; setMuted(m);
    mic.current?.setMuted(m); listener.current?.pause(m);
  };

  const submit = async () => {
    setSubmitting(true); setError(undefined);
    try {
      const r = await submitSession(sessionId);
      hangUp();
      setResult(r.message); setPhase("submitted");
    } catch (e: any) {
      setError(e.message);
      getSession(sessionId).then((s) => { setMissing(s.missing || []); setAnswers(s.answers || {}); }).catch(() => undefined);
    } finally { setSubmitting(false); }
  };

  if (error && !qn) return <Alert severity="error">{error}</Alert>;
  if (!qn || !session) return <Box sx={{ p: 4, display: "grid", placeItems: "center" }}><CircularProgress /></Box>;

  const pct = progress.total ? Math.round((progress.answered / progress.total) * 100) : 0;
  const lastAgent = [...lines].reverse().find((l) => l.who === "agent");
  // answered so far and the current one; required ones still open are listed once all questions were asked
  const answeredList = questions.filter((q) => answers[q.id] || q.id === current?.id || (phase === "done" && missing.includes(q.id)));

  if (phase === "submitted")
    return (
      <Paper sx={{ p: 4, maxWidth: 640, mx: "auto", mt: 4, textAlign: "center" }}>
        <CheckCircleOutline color="success" sx={{ fontSize: 56 }} />
        <Typography variant="h5" sx={{ mt: 1 }}>{result || t("Thank you, your answers were sent.")}</Typography>
        <Button sx={{ mt: 3 }} onClick={() => navigate("/interviews")}>{t("Back to interviews")}</Button>
      </Paper>
    );

  if (phase === "intro" || phase === "connecting")
    return (
      <Paper sx={{ p: { xs: 3, md: 5 }, maxWidth: 720, mx: "auto", mt: 3 }}>
        <Typography variant="overline" color="text.secondary">{t("Interview")}</Typography>
        <Typography variant="h4" sx={{ mb: 1 }}>{qn.name}</Typography>
        {qn.purpose && <Typography color="text.secondary" sx={{ mb: 2 }}>{qn.purpose}</Typography>}
        <Alert severity="info" icon={<SmartToyOutlined />} sx={{ mb: 3 }}>
          {t("You'll be talking with an AI interviewer. It asks the questions out loud and shows them on screen; answer by talking, tapping the options or typing. What you say is turned into text and your answers are saved as you go; audio isn't kept. You can change any answer before you submit, and you can stop at any time.")}
        </Alert>
        {session.answered > 0 && <Typography sx={{ mb: 2 }}>{t("You've answered {n} questions so far.", { n: session.answered })}</Typography>}
        {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
        <Stack direction={{ xs: "column", sm: "row" }} spacing={1.5}>
          <Button size="large" variant="contained" startIcon={<MicIcon />} disabled={phase === "connecting"} onClick={() => connect("talk")}>
            {phase === "connecting" ? t("Connecting…") : session.answered > 0 ? t("Continue by talking") : t("Start talking")}
          </Button>
          <Button size="large" variant="outlined" startIcon={<KeyboardOutlined />} disabled={phase === "connecting"} onClick={() => connect("type")}>
            {t("Tap and type instead")}
          </Button>
        </Stack>
      </Paper>
    );

  return (
    <Box sx={{ maxWidth: 1200, mx: "auto" }}>
      <Stack direction="row" spacing={2} sx={{ alignItems: "center", mb: 1.5 }}>
        <Typography variant="h5" sx={{ flex: 1 }}>{qn.name}</Typography>
        <Chip size="small" icon={mode === "talk" ? <GraphicEq /> : <KeyboardOutlined />} label={mode === "talk" ? (speaking ? t("Speaking") : muted ? t("Muted") : t("Listening")) : t("Typing")}
          color={mode === "talk" && !muted ? "success" : "default"} variant={speaking ? "filled" : "outlined"} />
        <Typography variant="body2" color="text.secondary">{t("{a} of about {b}", { a: progress.answered, b: progress.total })}</Typography>
      </Stack>
      <LinearProgress variant="determinate" value={pct} sx={{ mb: 2, height: 6, borderRadius: 3 }} />
      {error && <Alert severity="warning" onClose={() => setError(undefined)} sx={{ mb: 2 }}>{error}</Alert>}
      {phase === "handoff" && <Alert severity="info" sx={{ mb: 2 }}>{t("Thank you. Someone from the team will follow up with you. Your answers so far are saved.")}</Alert>}
      {phase === "stopped" && <Alert severity="info" sx={{ mb: 2 }} action={<Button onClick={() => window.location.reload()}>{t("Continue")}</Button>}>{t("Stopped. Your answers so far are saved.")}</Alert>}

      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "minmax(0,1.6fr) minmax(280px,1fr)" }, gap: 2 }}>
        <Stack spacing={2}>
          {current && (
            <Paper sx={{ p: { xs: 2.5, md: 3.5 } }} elevation={2}>
              <Typography variant="overline" color="text.secondary">{t("Question {n}", { n: questions.findIndex((q) => q.id === current.id) + 1 })}{!current.required && ` · ${t("optional")}`}</Typography>
              <Typography variant="h5" sx={{ mb: current.help ? 1 : 2.5, fontWeight: 500 }}>{current.prompt}</Typography>
              {current.help && <Typography variant="body2" color="text.secondary" sx={{ mb: 2.5 }}>{current.help}</Typography>}
              {assist?.questionId === current.id && <Alert severity="info" sx={{ mb: 2 }}>{t(assist.message)}</Alert>}
              <QuestionInput question={current} value={answers[current.id]?.value} onAnswer={(v) => tap(current, v)} disabled={phase !== "live"} />
              <Stack direction="row" spacing={1} sx={{ mt: 2 }}>
                <Button size="small" onClick={() => send({ t: "skip", questionId: current.id })} disabled={phase !== "live"}>{t("Skip")}</Button>
                <Button size="small" onClick={() => send({ t: "goto", questionId: current.id })} disabled={phase !== "live"}>{t("Repeat")}</Button>
              </Stack>
            </Paper>
          )}
          {phase === "done" && (
            <Paper sx={{ p: 3 }} elevation={2}>
              <Typography variant="h6">{t("All done: please check your answers")}</Typography>
              <Typography color="text.secondary" sx={{ mb: 2 }}>{t("Change anything on the right, then submit.")}</Typography>
              {missing.length > 0 && <Alert severity="warning" sx={{ mb: 2 }}>{t("{n} required answers are still open.", { n: missing.length })}</Alert>}
              <Button variant="contained" size="large" onClick={submit} disabled={submitting || missing.length > 0}>{submitting ? t("Sending…") : t("Submit answers")}</Button>
            </Paper>
          )}

          <Paper variant="outlined" sx={{ p: 2 }}>
            <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 1 }}>
              <Forum fontSize="small" />
              <Typography variant="subtitle2" sx={{ flex: 1 }}>{t("Conversation")}</Typography>
              {thinking && <CircularProgress size={16} />}
            </Stack>
            <Box sx={{ maxHeight: 220, overflowY: "auto" }} aria-live="polite">
              {lines.map((l, i) => (
                <Typography key={i} variant="body2" sx={{ mb: 0.75, color: l.who === "agent" ? "text.primary" : "primary.main", fontWeight: l === lastAgent ? 500 : 400 }}>
                  <b>{l.who === "agent" ? t("Interviewer") : t("You")}:</b> {l.text}
                </Typography>
              ))}
              {heard && <Typography variant="body2" sx={{ color: "text.secondary", fontStyle: "italic" }}>{heard}…</Typography>}
              <div ref={captionsEnd} />
            </Box>
            <Divider sx={{ my: 1.5 }} />
            <Stack sx={{ alignItems: "center" }} direction="row" spacing={1}>
              {mode === "talk" && (
                <Tooltip title={muted ? t("Unmute") : t("Mute")}>
                  <IconButton onClick={toggleMute} color={muted ? "default" : "primary"}>{muted ? <MicOff /> : <MicIcon />}</IconButton>
                </Tooltip>
              )}
              {speaking && <Tooltip title={t("Stop talking")}><IconButton onClick={() => { stopAudio(); send({ t: "barge" }); }}><StopCircleOutlined /></IconButton></Tooltip>}
              <TextField size="small" fullWidth inputRef={typeBox} placeholder={t("Type an answer or a question")} value={typed} disabled={phase !== "live" && phase !== "done"}
                onChange={(e) => setTyped(e.target.value)} onKeyDown={(e) => { if (e.key === "Enter") sayTyped(); }} />
              <Button onClick={sayTyped} disabled={!typed.trim()}>{t("Send")}</Button>
            </Stack>
            {speechMode === "browser" && mode === "talk" && <Typography variant="caption" color="text.secondary">{t("Using this browser's speech.")}</Typography>}
          </Paper>
        </Stack>

        <Paper variant="outlined" sx={{ p: 2, alignSelf: "start", position: { md: "sticky" }, top: 16 }}>
          <Typography variant="subtitle2" sx={{ mb: 1 }}>{t("Your answers")}</Typography>
          {answeredList.length === 0 && <Typography variant="body2" color="text.secondary">{t("Answers appear here as you go.")}</Typography>}
          <Stack spacing={1} divider={<Divider flexItem />}>
            {answeredList.map((q) => {
              const a = answers[q.id];
              const open = editing === q.id;
              return (
                <Box key={q.id}>
                  <Stack sx={{ alignItems: "flex-start" }} direction="row" spacing={1}>
                    <Box sx={{ flex: 1, minWidth: 0 }}>
                      <Typography variant="caption" color="text.secondary" sx={{ display: "block" }}>{q.prompt}</Typography>
                      <Typography variant="body2" sx={{ fontWeight: 500, color: a ? (a.source === "skip" ? "text.secondary" : "text.primary") : q.id === current?.id ? "primary.main" : missing.includes(q.id) ? "error.main" : "text.disabled" }}>
                        {a ? a.display : q.id === current?.id ? t("Now") : t("Required")}
                        {a && a.confidence !== undefined && a.confidence < 0.7 && a.source === "voice" && <Chip size="small" label={t("check")} color="warning" sx={{ ml: 1, height: 18 }} />}
                      </Typography>
                    </Box>
                    {(a || missing.includes(q.id)) && (
                      <Tooltip title={t("Change")}><IconButton size="small" onClick={() => setEditing(open ? null : q.id)}>{open ? <Close fontSize="small" /> : <EditOutlined fontSize="small" />}</IconButton></Tooltip>
                    )}
                  </Stack>
                  {open && <Box sx={{ mt: 1 }}><QuestionInput size="small" question={byId[q.id]} value={a?.value} onAnswer={(v) => tap(q, v)} /></Box>}
                </Box>
              );
            })}
          </Stack>
        </Paper>
      </Box>
    </Box>
  );
};
