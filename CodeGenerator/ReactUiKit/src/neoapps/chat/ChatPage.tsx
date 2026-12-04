import React, { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import {
  Alert, Avatar, AvatarGroup, Badge, Box, Button, Checkbox, Chip, Dialog, DialogActions, DialogContent, DialogTitle, IconButton,
  InputAdornment, List, ListItemAvatar, ListItemButton, ListItemText, Paper, Stack, TextField, Tooltip, Typography, useMediaQuery,
} from "@mui/material";
import { useTheme } from "@mui/material/styles";
import ArrowBack from "@mui/icons-material/ArrowBack";
import Call from "@mui/icons-material/Call";
import Videocam from "@mui/icons-material/Videocam";
import Send from "@mui/icons-material/Send";
import Search from "@mui/icons-material/Search";
import EditOutlined from "@mui/icons-material/EditOutlined";
import PersonAddOutlined from "@mui/icons-material/PersonAddOutlined";
import DoneAll from "@mui/icons-material/DoneAll";
import Done from "@mui/icons-material/Done";
import { useNavigate, useParams } from "react-router-dom";
import { useApp } from "../AppContext";
import { t } from "../i18n";
import {
  changeConversation, Conversation, createConversation, loadMessages, markRead, Message, people, Person, sendMessage,
  sendTyping, setOpenConversation, useChat, onChatMessage,
} from "./chatClient";
import { joinCall, startCall, useCall } from "./calls";

const initials = (name: string) => name.split(/[\s._@-]+/).filter(Boolean).slice(0, 2).map((s) => s[0]!.toUpperCase()).join("") || "?";
const time = (iso: string) => {
  const d = new Date(iso);
  const today = new Date();
  return d.toDateString() === today.toDateString() ? d.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" }) : d.toLocaleDateString([], { month: "short", day: "numeric" });
};
const dayLabel = (iso: string) => {
  const d = new Date(iso); const today = new Date(); const y = new Date(Date.now() - 864e5);
  if (d.toDateString() === today.toDateString()) return t("Today");
  if (d.toDateString() === y.toDateString()) return t("Yesterday");
  return d.toLocaleDateString([], { weekday: "long", month: "long", day: "numeric" });
};

/** Pick people for a new conversation (one = direct chat, more = group) or to add to a group. */
const PeopleDialog: React.FC<{ open: boolean; title: string; exclude?: number[]; group?: boolean; onClose: () => void; onDone: (ids: number[], name?: string) => Promise<void> }> =
  ({ open, title, exclude = [], group, onClose, onDone }) => {
    const [list, setList] = useState<Person[]>([]);
    const [q, setQ] = useState("");
    const [picked, setPicked] = useState<number[]>([]);
    const [name, setName] = useState("");
    const [err, setErr] = useState<string>();
    const [busy, setBusy] = useState(false);
    useEffect(() => { if (open) { setPicked([]); setName(""); setErr(undefined); setQ(""); people().then(setList).catch((e) => setErr(e.message)); } }, [open]);
    const shown = list.filter((p) => !p.you && !exclude.includes(p.id) && p.name.toLowerCase().includes(q.toLowerCase()));
    const toggle = (id: number) => setPicked((x) => (x.includes(id) ? x.filter((y) => y !== id) : [...x, id]));
    const done = async () => {
      setBusy(true);
      try { await onDone(picked, name.trim() || undefined); onClose(); } catch (e: any) { setErr(e.message); } finally { setBusy(false); }
    };
    return (
      <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
        <DialogTitle>{title}</DialogTitle>
        <DialogContent>
          {err && <Alert severity="error" sx={{ mb: 1 }}>{err}</Alert>}
          <TextField fullWidth size="small" autoFocus placeholder={t("Search people")} value={q} onChange={(e) => setQ(e.target.value)}
            slotProps={{ input: { startAdornment: <InputAdornment position="start"><Search fontSize="small" /></InputAdornment> } }} />
          <List dense sx={{ maxHeight: 320, overflow: "auto", mt: 1 }}>
            {shown.map((p) => (
              <ListItemButton key={p.id} onClick={() => toggle(p.id)} data-neoapps="person">
                <Checkbox edge="start" size="small" checked={picked.includes(p.id)} tabIndex={-1} />
                <ListItemAvatar><Badge color="success" variant="dot" invisible={!p.online} overlap="circular"><Avatar sx={{ width: 32, height: 32 }}>{initials(p.name)}</Avatar></Badge></ListItemAvatar>
                <ListItemText primary={p.name} secondary={p.online ? t("Online") : undefined} />
              </ListItemButton>
            ))}
            {shown.length === 0 && <Typography color="text.secondary" sx={{ p: 2 }}>{t("No one to show.")}</Typography>}
          </List>
          {group && picked.length > 1 && <TextField fullWidth size="small" label={t("Group name (optional)")} value={name} onChange={(e) => setName(e.target.value)} sx={{ mt: 1 }} />}
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>{t("Cancel")}</Button>
          <Button variant="contained" disabled={picked.length === 0 || busy} onClick={done} data-neoapps="people-done">
            {group ? (picked.length > 1 ? t("Create group") : t("Start chat")) : t("Add")}
          </Button>
        </DialogActions>
      </Dialog>
    );
  };

const ConversationList: React.FC<{ selected?: number; onPick: (id: number) => void; onNew: () => void }> = ({ selected, onPick, onNew }) => {
  const conversations = useChat((s) => s.conversations);
  const loaded = useChat((s) => s.loaded);
  const online = useChat((s) => s.online);
  const meId = useChat((s) => s.me?.id);
  const typing = useChat((s) => s.typing);
  const [q, setQ] = useState("");
  const shown = conversations.filter((c) => c.title.toLowerCase().includes(q.toLowerCase()));
  return (
    <Box sx={{ display: "flex", flexDirection: "column", height: "100%" }}>
      <Stack direction="row" spacing={1} sx={{ p: 1.5, alignItems: "center" }}>
        <TextField fullWidth size="small" placeholder={t("Search chats")} value={q} onChange={(e) => setQ(e.target.value)}
          slotProps={{ input: { startAdornment: <InputAdornment position="start"><Search fontSize="small" /></InputAdornment> } }} />
        <Tooltip title={t("New chat")}><IconButton onClick={onNew} color="primary" data-neoapps="new-chat"><EditOutlined /></IconButton></Tooltip>
      </Stack>
      <List sx={{ flex: 1, overflow: "auto", py: 0 }}>
        {shown.map((c) => {
          const other = c.members.find((m) => m.id !== meId);
          const isOnline = !c.isGroup && other ? online.has(other.id) : false;
          const typers = (typing[c.id] || []).filter((x) => x.until > Date.now());
          const preview = typers.length ? t("typing…") : c.last ? `${c.isGroup && c.last.kind === "text" ? (c.last.userId === meId ? t("You") : c.last.userName) + ": " : ""}${c.last.body}` : t("No messages yet");
          return (
            <ListItemButton key={c.id} selected={c.id === selected} onClick={() => onPick(c.id)} data-neoapps="conversation" data-unread={c.unread}>
              <ListItemAvatar>
                <Badge color="success" variant="dot" invisible={!isOnline} overlap="circular" anchorOrigin={{ vertical: "bottom", horizontal: "right" }}>
                  <Avatar>{initials(c.title)}</Avatar>
                </Badge>
              </ListItemAvatar>
              <ListItemText
                primary={<Stack direction="row" sx={{ justifyContent: "space-between", gap: 1 }}><Typography noWrap sx={{ fontWeight: c.unread ? 700 : 500 }}>{c.title}</Typography><Typography variant="caption" color="text.secondary" sx={{ flexShrink: 0 }}>{c.last ? time(c.last.at) : ""}</Typography></Stack>}
                secondary={<Stack direction="row" sx={{ justifyContent: "space-between", gap: 1, alignItems: "center" }} component="span">
                  <Typography component="span" variant="body2" noWrap color={typers.length ? "success.main" : "text.secondary"}>{c.call ? `📞 ${t("Call in progress")}` : preview}</Typography>
                  {c.unread > 0 && <Chip component="span" size="small" color="primary" label={c.unread} sx={{ height: 20, minWidth: 20 }} data-neoapps="unread" />}
                </Stack>}
                slotProps={{ secondary: { component: "div" } }}
              />
            </ListItemButton>
          );
        })}
        {loaded && conversations.length === 0 && (
          <Box sx={{ p: 3, textAlign: "center" }}>
            <Typography color="text.secondary" sx={{ mb: 1.5 }}>{t("No chats yet.")}</Typography>
            <Button variant="outlined" onClick={onNew}>{t("Start a chat")}</Button>
          </Box>
        )}
      </List>
    </Box>
  );
};

const Thread: React.FC<{ conv: Conversation; onBack?: () => void }> = ({ conv, onBack }) => {
  const meId = useChat((s) => s.me?.id);
  const calls = useChat((s) => s.calls);
  const online = useChat((s) => s.online);
  const typingAll = useChat((s) => s.typing[conv.id]);
  const typing = (typingAll || []).filter((x) => x.until > Date.now());
  const call = useCall();
  const [messages, setMessages] = useState<Message[]>([]);
  const [more, setMore] = useState(false);
  const [text, setText] = useState("");
  const [err, setErr] = useState<string>();
  const [adding, setAdding] = useState(false);
  const scroller = useRef<HTMLDivElement>(null);
  const stick = useRef(true);

  useEffect(() => {
    setMessages([]); setErr(undefined);
    setOpenConversation(conv.id);
    loadMessages(conv.id).then((m) => { setMessages(m); setMore(m.length === 50); stick.current = true; }).catch((e) => setErr(e.message));
    const off = onChatMessage((m) => {
      if (m.t === "message" && m.message.conversationId === conv.id)
        setMessages((xs) => (xs.some((x) => x.id === m.message.id) ? xs : [...xs, m.message]));
    });
    return () => { off(); setOpenConversation(null); };
  }, [conv.id]);

  // read receipts: everything shown is read while the tab is visible
  const lastId = messages.length ? messages[messages.length - 1]!.id : 0;
  useEffect(() => {
    const mark = () => { if (lastId && document.visibilityState === "visible" && (conv.readUpTo[String(meId)] || 0) < lastId) markRead(conv.id, lastId); };
    mark();
    document.addEventListener("visibilitychange", mark);
    return () => document.removeEventListener("visibilitychange", mark);
  }, [lastId, conv.id, meId, conv.readUpTo]);

  useLayoutEffect(() => {
    const el = scroller.current;
    if (el && stick.current) el.scrollTop = el.scrollHeight;
  }, [messages, typing.length]);

  const older = async () => {
    const el = scroller.current; const h = el?.scrollHeight || 0;
    const m = await loadMessages(conv.id, messages[0]?.id);
    stick.current = false;
    setMessages((xs) => [...m, ...xs]); setMore(m.length === 50);
    requestAnimationFrame(() => { if (el) el.scrollTop = el.scrollHeight - h; });
  };

  const submit = async () => {
    const body = text.trim();
    if (!body) return;
    setText(""); stick.current = true;
    try {
      const m = await sendMessage(conv.id, body);
      setMessages((xs) => (xs.some((x) => x.id === m.id) ? xs : [...xs, m]));
    } catch (e: any) { setErr(e.message); setText(body); }
  };

  const others = conv.members.filter((m) => m.id !== meId);
  const status = conv.isGroup ? others.map((m) => m.name).join(", ")
    : others[0] && online.has(others[0].id) ? t("Online") : t("Offline");
  const readBy = (m: Message) => others.filter((o) => (conv.readUpTo[String(o.id)] || 0) >= m.id).length;
  const tooBig = conv.members.length > 4;
  const inThisCall = call.conversationId === conv.id && call.phase !== "idle";
  const begin = async (video: boolean) => {
    setErr(undefined);
    try { conv.call ? await joinCall(conv.call.callId, conv.id, video) : await startCall(conv.id, video); } catch (e: any) { setErr(t(e.message)); }
  };

  return (
    <Box sx={{ display: "flex", flexDirection: "column", height: "100%", minWidth: 0 }}>
      <Stack direction="row" spacing={1} sx={{ p: 1.25, alignItems: "center", borderBottom: 1, borderColor: "divider" }}>
        {onBack && <IconButton onClick={onBack} aria-label={t("Back")}><ArrowBack /></IconButton>}
        {conv.isGroup
          ? <AvatarGroup max={3} sx={{ display: { xs: "none", sm: "flex" }, "& .MuiAvatar-root": { width: 32, height: 32, fontSize: 13 } }}>{others.map((m) => <Avatar key={m.id}>{initials(m.name)}</Avatar>)}</AvatarGroup>
          : <Avatar>{initials(conv.title)}</Avatar>}
        <Box sx={{ flex: 1, minWidth: 0 }}>
          <Typography noWrap sx={{ fontWeight: 600 }} data-neoapps="thread-title">{conv.title}</Typography>
          <Typography variant="caption" noWrap color={typing.length ? "success.main" : "text.secondary"} sx={{ display: "block" }} data-neoapps="thread-status">
            {typing.length ? (conv.isGroup ? t("{name} is typing…", { name: typing.map((x) => x.name).join(", ") }) : t("typing…")) : status}
          </Typography>
        </Box>
        {conv.isGroup && <Tooltip title={t("Add people")}><IconButton onClick={() => setAdding(true)}><PersonAddOutlined /></IconButton></Tooltip>}
        {calls && conv.call && !inThisCall && (
          <Button size="small" variant="contained" color="success" startIcon={<Call />} onClick={() => begin(conv.call!.video)} data-neoapps="join-call">
            {t("Join ({n})", { n: conv.call.count })}
          </Button>
        )}
        {calls && !conv.call && (
          <>
            <Tooltip title={tooBig ? t("Calls are for up to 4 people") : t("Voice call")}><span>
              <IconButton disabled={tooBig || call.phase !== "idle"} onClick={() => begin(false)} data-neoapps="voice-call"><Call /></IconButton></span></Tooltip>
            <Tooltip title={tooBig ? t("Calls are for up to 4 people") : t("Video call")}><span>
              <IconButton disabled={tooBig || call.phase !== "idle"} onClick={() => begin(true)} data-neoapps="video-call"><Videocam /></IconButton></span></Tooltip>
          </>
        )}
      </Stack>
      {err && <Alert severity="error" onClose={() => setErr(undefined)} sx={{ m: 1 }}>{err}</Alert>}
      <Box ref={scroller} onScroll={(e) => { const el = e.currentTarget; stick.current = el.scrollHeight - el.scrollTop - el.clientHeight < 80; }}
        sx={{ flex: 1, overflow: "auto", px: { xs: 1, sm: 2 }, py: 1.5, bgcolor: "action.hover" }} data-neoapps="messages">
        {more && <Box sx={{ textAlign: "center", mb: 1 }}><Button size="small" onClick={older}>{t("Older messages")}</Button></Box>}
        {messages.map((m, i) => {
          const prev = messages[i - 1];
          const newDay = !prev || new Date(prev.at).toDateString() !== new Date(m.at).toDateString();
          const mine = m.userId === meId;
          const showName = conv.isGroup && !mine && m.kind === "text" && (!prev || prev.userId !== m.userId || prev.kind !== "text" || newDay);
          const read = mine ? readBy(m) : 0;
          return (
            <React.Fragment key={m.id}>
              {newDay && <Box sx={{ textAlign: "center", my: 1 }}><Chip size="small" label={dayLabel(m.at)} /></Box>}
              {m.kind !== "text" ? (
                <Box sx={{ textAlign: "center", my: 0.75 }}>
                  <Chip size="small" variant="outlined" icon={m.kind === "call" ? <Call fontSize="small" /> : undefined}
                    label={`${m.kind === "call" && (m.body === "Voice call" || m.body === "Video call") ? `${m.userName}: ` : ""}${t(m.body)} · ${time(m.at)}`} data-neoapps="event" />
                </Box>
              ) : (
                <Box sx={{ display: "flex", justifyContent: mine ? "flex-end" : "flex-start", mb: 0.5 }}>
                  <Paper elevation={0} data-neoapps="message" data-mine={mine ? "1" : "0"}
                    sx={{ px: 1.25, py: 0.75, maxWidth: "75%", borderRadius: 2, bgcolor: mine ? "primary.main" : "background.paper", color: mine ? "primary.contrastText" : "text.primary",
                      borderTopRightRadius: mine ? 4 : undefined, borderTopLeftRadius: mine ? undefined : 4 }}>
                    {showName && <Typography variant="caption" sx={{ fontWeight: 700, display: "block", color: "primary.main" }}>{m.userName}</Typography>}
                    <Typography variant="body2" sx={{ whiteSpace: "pre-wrap", overflowWrap: "anywhere" }}>{m.body}</Typography>
                    <Stack direction="row" spacing={0.5} sx={{ justifyContent: "flex-end", alignItems: "center", opacity: 0.75 }}>
                      <Typography variant="caption" sx={{ fontSize: 11 }}>{time(m.at)}</Typography>
                      {mine && (read >= others.length && others.length > 0
                        ? <Tooltip title={t("Read")}><DoneAll sx={{ fontSize: 15, color: mine ? "#9be7ff" : "info.main" }} data-neoapps="read" /></Tooltip>
                        : conv.isGroup && read > 0
                          ? <Tooltip title={t("Read by {n}", { n: read })}><DoneAll sx={{ fontSize: 15 }} /></Tooltip>
                          : <Tooltip title={t("Sent")}><Done sx={{ fontSize: 15 }} data-neoapps="sent" /></Tooltip>)}
                    </Stack>
                  </Paper>
                </Box>
              )}
            </React.Fragment>
          );
        })}
        {messages.length === 0 && !err && <Typography color="text.secondary" sx={{ textAlign: "center", mt: 4 }}>{t("Say hello 👋")}</Typography>}
      </Box>
      <Stack direction="row" spacing={1} sx={{ p: 1, alignItems: "flex-end", borderTop: 1, borderColor: "divider" }}>
        <TextField fullWidth multiline maxRows={5} size="small" placeholder={t("Write a message")} value={text} data-neoapps="composer"
          onChange={(e) => { setText(e.target.value); if (e.target.value) sendTyping(conv.id); }}
          onKeyDown={(e) => { if (e.key === "Enter" && !e.shiftKey && !e.nativeEvent.isComposing) { e.preventDefault(); submit(); } }} />
        <IconButton color="primary" onClick={submit} disabled={!text.trim()} aria-label={t("Send")} data-neoapps="send"><Send /></IconButton>
      </Stack>
      <PeopleDialog open={adding} title={t("Add people")} exclude={conv.members.map((m) => m.id)} onClose={() => setAdding(false)}
        onDone={async (ids) => { await changeConversation(conv.id, { addUserIds: ids }); }} />
    </Box>
  );
};

/** Team chat: conversations on the left, the open one on the right (one at a time on phones). */
export const ChatPage: React.FC = () => {
  const { config } = useApp();
  const { id } = useParams();
  const navigate = useNavigate();
  const theme = useTheme();
  const phone = useMediaQuery(theme.breakpoints.down("md"));
  const conversations = useChat((s) => s.conversations);
  const loaded = useChat((s) => s.loaded);
  const [picking, setPicking] = useState(false);
  const selected = id ? Number(id) : undefined;
  const conv = useMemo(() => conversations.find((c) => c.id === selected), [conversations, selected]);
  if (!(config as any).chat) return <Alert severity="info">{t("Chat isn't turned on for this app.")}</Alert>;
  const open = (cid: number) => navigate(`/chat/${cid}`);
  return (
    <Paper variant="outlined" data-neoapps="chat" sx={{ display: "flex", height: { xs: "calc(100dvh - 140px)", md: "calc(100dvh - 150px)" }, minHeight: 420, overflow: "hidden" }}>
      {(!phone || !selected) && (
        <Box sx={{ width: phone ? "100%" : 340, flexShrink: 0, borderRight: phone ? 0 : 1, borderColor: "divider" }}>
          <ConversationList selected={selected} onPick={open} onNew={() => setPicking(true)} />
        </Box>
      )}
      {(!phone || selected) && (
        <Box sx={{ flex: 1, minWidth: 0 }}>
          {conv ? <Thread key={conv.id} conv={conv} onBack={phone ? () => navigate("/chat") : undefined} />
            : <Box sx={{ height: "100%", display: "grid", placeItems: "center", color: "text.secondary", p: 3, textAlign: "center" }}>
                {selected && loaded ? t("This conversation isn't available.") : t("Pick a chat, or start a new one.")}
              </Box>}
        </Box>
      )}
      <PeopleDialog open={picking} group title={t("New chat")} onClose={() => setPicking(false)}
        onDone={async (ids, name) => { const c = await createConversation(ids, name); open(c.id); }} />
    </Paper>
  );
};
