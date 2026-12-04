import React, { useEffect, useRef, useState } from "react";
import { Avatar, Badge, Box, Button, Dialog, IconButton, Snackbar, Stack, Tooltip, Typography } from "@mui/material";
import CallEnd from "@mui/icons-material/CallEnd";
import Call from "@mui/icons-material/Call";
import Videocam from "@mui/icons-material/Videocam";
import VideocamOff from "@mui/icons-material/VideocamOff";
import Mic from "@mui/icons-material/Mic";
import MicOff from "@mui/icons-material/MicOff";
import ChatOutlined from "@mui/icons-material/ChatOutlined";
import { useNavigate } from "react-router-dom";
import { t } from "../i18n";
import { clearRing, startChat, totalUnread, useChat } from "./chatClient";
import { declineCall, joinCall, leaveCall, toggleCamera, toggleMute, useCall } from "./calls";

const initials = (name: string) => name.split(/[\s._@-]+/).filter(Boolean).slice(0, 2).map((s) => s[0]!.toUpperCase()).join("") || "?";

const Tile: React.FC<{ stream: MediaStream | null; name: string; muted?: boolean; mirror?: boolean; showVideo: boolean; state?: string }> = ({ stream, name, muted, mirror, showVideo, state }) => {
  const ref = useRef<HTMLVideoElement>(null);
  useEffect(() => { if (ref.current && ref.current.srcObject !== stream) ref.current.srcObject = stream; }, [stream]);
  const hasVideo = showVideo && !!stream?.getVideoTracks().some((v) => v.enabled && v.readyState === "live");
  return (
    <Box data-neoapps="call-tile" sx={{ position: "relative", bgcolor: "#1d1f24", borderRadius: 2, overflow: "hidden", minHeight: 160, display: "grid", placeItems: "center" }}>
      {/* audio of others plays through this element even when there is no picture */}
      <video ref={ref} autoPlay playsInline muted={muted} style={{ width: "100%", height: "100%", objectFit: "cover", transform: mirror ? "scaleX(-1)" : undefined, display: hasVideo ? "block" : "none", position: hasVideo ? "static" : "absolute" }} />
      {!hasVideo && <Avatar sx={{ width: 72, height: 72, fontSize: 28, bgcolor: "primary.main" }}>{initials(name)}</Avatar>}
      <Typography variant="caption" sx={{ position: "absolute", left: 8, bottom: 6, color: "#fff", bgcolor: "rgba(0,0,0,.45)", px: 1, borderRadius: 1 }}>
        {name}{state && state !== "connected" ? ` · ${state === "new" || state === "connecting" ? t("Connecting…") : t(state)}` : ""}
      </Typography>
    </Box>
  );
};

/** Plays a soft two-tone ring while a call is coming in (Web Audio, no file). */
function useRingtone(on: boolean) {
  useEffect(() => {
    if (!on) return;
    let ctx: AudioContext | null = null;
    try { ctx = new AudioContext(); } catch { return; }
    const beep = () => {
      if (!ctx) return;
      for (const [f, at] of [[880, 0], [660, 0.25]] as const) {
        const o = ctx.createOscillator(); const g = ctx.createGain();
        o.frequency.value = f; g.gain.setValueAtTime(0.0001, ctx.currentTime + at);
        g.gain.exponentialRampToValueAtTime(0.15, ctx.currentTime + at + 0.03);
        g.gain.exponentialRampToValueAtTime(0.0001, ctx.currentTime + at + 0.22);
        o.connect(g).connect(ctx.destination); o.start(ctx.currentTime + at); o.stop(ctx.currentTime + at + 0.25);
      }
    };
    beep();
    const id = setInterval(beep, 2000);
    return () => { clearInterval(id); ctx?.close().catch(() => undefined); };
  }, [on]);
}

/** The chat button in the header (unread count), incoming calls and the call screen. Mounted once, when chat is on. */
export const ChatRuntime: React.FC = () => {
  const navigate = useNavigate();
  const unread = useChat(totalUnread);
  const ring = useChat((s) => s.ring);
  const conversations = useChat((s) => s.conversations);
  const call = useCall();
  const [err, setErr] = useState<string>();
  useEffect(() => { startChat(); }, []);
  useRingtone(!!ring && call.phase === "idle");
  useEffect(() => { // ask once for desktop notifications, on the first click anywhere (browsers need a gesture)
    if (typeof Notification === "undefined" || Notification.permission !== "default") return;
    const ask = () => { Notification.requestPermission().catch(() => undefined); };
    window.addEventListener("click", ask, { once: true });
    return () => window.removeEventListener("click", ask);
  }, []);

  const conv = conversations.find((c) => c.id === call.conversationId);
  const ringConv = ring ? conversations.find((c) => c.id === ring.conversationId) : undefined;
  const accept = async (video: boolean) => {
    if (!ring) return;
    const r = ring; clearRing();
    try { await joinCall(r.callId, r.conversationId, video); } catch (e: any) { setErr(t(e.message)); }
  };
  const decline = () => { if (ring) declineCall(ring.callId); clearRing(); };
  const n = call.remotes.length + 1;
  const cols = n <= 1 ? 1 : 2;

  return (
    <>
      <Tooltip title={t("Chat")}>
        <IconButton data-neoapps="chat-button" onClick={() => navigate("/chat")} aria-label={t("Chat")}>
          <Badge badgeContent={unread} color="error" max={99}><ChatOutlined /></Badge>
        </IconButton>
      </Tooltip>

      <Dialog open={!!ring && call.phase === "idle"} onClose={decline} data-neoapps="incoming-call">
        <Box sx={{ p: 3, textAlign: "center", minWidth: 300 }}>
          <Avatar sx={{ width: 64, height: 64, mx: "auto", mb: 1.5, bgcolor: "primary.main" }}>{initials(ring?.from.name || "")}</Avatar>
          <Typography variant="h6">{ring?.from.name}</Typography>
          <Typography color="text.secondary" sx={{ mb: 2.5 }}>
            {ring?.video ? t("Video call") : t("Voice call")}{ringConv?.isGroup ? ` · ${ringConv.title}` : ""}
          </Typography>
          <Stack direction="row" spacing={1.5} sx={{ justifyContent: "center" }}>
            <Button variant="contained" color="error" startIcon={<CallEnd />} onClick={decline}>{t("Decline")}</Button>
            <Button variant="contained" color="success" startIcon={<Call />} onClick={() => accept(false)} data-neoapps="accept-voice">{t("Answer")}</Button>
            {ring?.video && <Button variant="contained" color="success" startIcon={<Videocam />} onClick={() => accept(true)} data-neoapps="accept-video">{t("Video")}</Button>}
          </Stack>
        </Box>
      </Dialog>

      <Dialog fullScreen open={call.phase === "starting" || call.phase === "in-call"} data-neoapps="call-screen"
        slotProps={{ paper: { sx: { bgcolor: "#111317", color: "#fff" } } }}>
        <Box sx={{ display: "flex", flexDirection: "column", height: "100%", p: { xs: 1, sm: 2 } }}>
          <Typography sx={{ textAlign: "center", mb: 1, opacity: 0.85 }}>
            {conv?.title || t("Call")} · {call.phase === "starting" ? t("Starting…") : call.remotes.length === 0 ? t("Ringing…") : t("{n} in the call", { n })}
          </Typography>
          <Box sx={{ flex: 1, display: "grid", gap: 1, gridTemplateColumns: { xs: "1fr", sm: `repeat(${cols}, 1fr)` }, gridAutoRows: "1fr", minHeight: 0 }}>
            <Tile stream={call.local} name={t("You")} muted mirror showVideo={call.video && !call.cameraOff} />
            {call.remotes.map((r) => <Tile key={r.conn} stream={r.stream} name={r.name || "…"} showVideo state={r.state} />)}
          </Box>
          <Stack direction="row" spacing={2} sx={{ justifyContent: "center", py: 2 }}>
            <Tooltip title={call.muted ? t("Unmute") : t("Mute")}>
              <IconButton data-neoapps="call-mute" onClick={toggleMute} sx={{ bgcolor: call.muted ? "#fff" : "rgba(255,255,255,.15)", color: call.muted ? "#111" : "#fff", "&:hover": { bgcolor: "rgba(255,255,255,.3)" } }}>
                {call.muted ? <MicOff /> : <Mic />}
              </IconButton>
            </Tooltip>
            {call.video && (
              <Tooltip title={call.cameraOff ? t("Turn camera on") : t("Turn camera off")}>
                <IconButton data-neoapps="call-camera" onClick={toggleCamera} sx={{ bgcolor: call.cameraOff ? "#fff" : "rgba(255,255,255,.15)", color: call.cameraOff ? "#111" : "#fff", "&:hover": { bgcolor: "rgba(255,255,255,.3)" } }}>
                  {call.cameraOff ? <VideocamOff /> : <Videocam />}
                </IconButton>
              </Tooltip>
            )}
            <Tooltip title={t("Leave call")}>
              <IconButton data-neoapps="call-leave" onClick={leaveCall} sx={{ bgcolor: "error.main", color: "#fff", "&:hover": { bgcolor: "error.dark" } }}><CallEnd /></IconButton>
            </Tooltip>
          </Stack>
        </Box>
      </Dialog>

      <Snackbar open={!!err || call.phase === "full"} autoHideDuration={5000} onClose={() => setErr(undefined)}
        message={err || (call.error ? t(call.error) : "")} />
    </>
  );
};
