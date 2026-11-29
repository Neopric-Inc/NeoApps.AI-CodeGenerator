import React, { useCallback, useEffect, useState } from "react";
import {
  Alert, Box, Button, Chip, MenuItem, Paper, Stack, Tab, Table, TableBody, TableCell, TableHead, TableRow, Tabs, TextField, Typography,
} from "@mui/material";
import { api } from "../api";
import { t } from "../i18n";

/**
 * Admin > Messages: customer messaging (ui.config.json "messaging"). Mode (test or live), which channels are ready and what
 * is missing, a test send, every message sent or queued with its status, and replies from customers.
 */
const STATUS_COLOR: Record<string, "default" | "info" | "success" | "warning" | "error"> = {
  queued: "info", sent: "success", delivered: "success", test: "default", blocked: "warning", failed: "error",
};
const CHANNEL_LABEL: Record<string, string> = { email: "Email", sms: "SMS", whatsapp: "WhatsApp" };
const when = (s?: string) => (s ? new Date(s).toLocaleString() : "");

export const Messages: React.FC = () => {
  const [status, setStatus] = useState<any>();
  const [tab, setTab] = useState(0);
  const [log, setLog] = useState<any>({ records: [], total: 0 });
  const [inbound, setInbound] = useState<any>({ records: [], total: 0 });
  const [filter, setFilter] = useState({ status: "", channel: "" });
  const [page, setPage] = useState(1);
  const [test, setTest] = useState({ channel: "email", to: "", text: "" });
  const [testResult, setTestResult] = useState<{ ok: boolean; message: string }>();
  const [error, setError] = useState<string>();

  const load = useCallback(async () => {
    try {
      setStatus(await api<any>("GET", "Messaging/status"));
      const q = new URLSearchParams({ page: String(page), pageSize: "25" });
      if (filter.status) q.set("status", filter.status);
      if (filter.channel) q.set("channel", filter.channel);
      setLog(await api<any>("GET", `Messaging/log?${q}`));
      setInbound(await api<any>("GET", "Messaging/inbound?pageSize=50"));
    } catch (e: any) { setError(e.message); }
  }, [page, filter]);
  useEffect(() => { load(); }, [load]);

  const sendTest = async () => {
    setTestResult(undefined);
    try { setTestResult(await api<any>("POST", "Messaging/test", test)); load(); }
    catch (e: any) { setTestResult({ ok: false, message: e.message }); }
  };

  if (status && !status.configured)
    return (
      <Box sx={{ p: 3, maxWidth: 760 }}>
        <Typography variant="h5" sx={{ fontWeight: 700, mb: 1 }}>{t("Customer messages")}</Typography>
        <Alert severity="info">{t("Messaging isn't set up for this app. Ask your assistant to add customer messages (email, SMS or WhatsApp) to the app plan.")}</Alert>
      </Box>
    );

  return (
    <Box sx={{ p: { xs: 1.5, md: 3 } }}>
      <Stack direction="row" spacing={1.5} sx={{ alignItems: "center", mb: 2 }}>
        <Typography variant="h5" sx={{ fontWeight: 700 }}>{t("Customer messages")}</Typography>
        {status && <Chip size="small" color={status.live ? "success" : "warning"} label={status.live ? t("Live") : t("Test mode")} sx={{ fontWeight: 700 }} />}
      </Stack>
      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
      {status && !status.live && (
        <Alert severity="warning" sx={{ mb: 2 }}>
          {t("Test mode: messages go only to the test addresses in the app plan (messaging.testTo), marked as tests. Set \"live\": true when you're ready.")}
        </Alert>
      )}
      {status?.problems?.length > 0 && <Alert severity="error" sx={{ mb: 2 }}>{status.problems.join("; ")}</Alert>}

      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "repeat(3, 1fr)" }, gap: 1.5, mb: 2 }}>
        {status && Object.entries(status.channels || {}).map(([ch, c]: [string, any]) => (
          <Paper key={ch} variant="outlined" sx={{ p: 2, borderRadius: 2 }}>
            <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center", mb: 0.5 }}>
              <Typography sx={{ fontWeight: 700 }}>{t(CHANNEL_LABEL[ch])}</Typography>
              <Chip size="small" color={c.ready ? "success" : "default"} label={c.ready ? t("Ready") : t("Not set up")} />
            </Stack>
            <Typography variant="body2" color="text.secondary">{c.ready ? (c.testTo ? `${t("Test copies to")} ${c.testTo}` : t("Set up")) : c.missing}</Typography>
          </Paper>
        ))}
      </Box>
      {status && (
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          {t("Sent today")}: <b>{status.sentToday ?? 0}</b> / {status.dailyLimit} · {t("Last 7 days")}: {Object.entries(status.last7Days || {}).map(([k, v]) => `${t(k)} ${v}`).join(", ") || "0"}
          {status.webhooks && <><br />{t("Twilio incoming and status webhooks")}: {status.webhooks.twilioIncoming} · {status.webhooks.twilioStatus}<br />{t("WhatsApp (Meta) webhook")}: {status.webhooks.whatsappMeta}</>}
        </Typography>
      )}

      <Paper variant="outlined" sx={{ p: 2, borderRadius: 2, mb: 2 }}>
        <Typography sx={{ fontWeight: 700, mb: 1 }}>{t("Send a test")}</Typography>
        <Stack direction={{ xs: "column", sm: "row" }} spacing={1}>
          <TextField select size="small" label={t("Channel")} value={test.channel} onChange={(e) => setTest({ ...test, channel: e.target.value })} sx={{ minWidth: 140 }}>
            {Object.keys(CHANNEL_LABEL).map((c) => <MenuItem key={c} value={c}>{t(CHANNEL_LABEL[c])}</MenuItem>)}
          </TextField>
          <TextField size="small" label={test.channel === "email" ? t("Email address") : t("Phone number (+1...)")} value={test.to} onChange={(e) => setTest({ ...test, to: e.target.value })} sx={{ flex: 1 }} />
          <TextField size="small" label={t("Message (optional)")} value={test.text} onChange={(e) => setTest({ ...test, text: e.target.value })} sx={{ flex: 2 }} />
          <Button variant="contained" disabled={!test.to.trim()} onClick={sendTest}>{t("Send test")}</Button>
        </Stack>
        {testResult && <Alert severity={testResult.ok ? "success" : "error"} sx={{ mt: 1 }}>{testResult.message}</Alert>}
      </Paper>

      <Tabs value={tab} onChange={(_, v) => setTab(v)} sx={{ mb: 1 }}>
        <Tab label={`${t("Sent and queued")} (${log.total})`} />
        <Tab label={`${t("Replies")} (${inbound.total})`} />
      </Tabs>
      {tab === 0 && (
        <Paper variant="outlined" sx={{ borderRadius: 2, overflowX: "auto" }}>
          <Stack direction="row" spacing={1} sx={{ p: 1.5 }}>
            <TextField select size="small" label={t("Status")} value={filter.status} onChange={(e) => { setPage(1); setFilter({ ...filter, status: e.target.value }); }} sx={{ minWidth: 150 }}>
              <MenuItem value="">{t("All")}</MenuItem>
              {Object.keys(STATUS_COLOR).map((s) => <MenuItem key={s} value={s}>{t(s)}</MenuItem>)}
            </TextField>
            <TextField select size="small" label={t("Channel")} value={filter.channel} onChange={(e) => { setPage(1); setFilter({ ...filter, channel: e.target.value }); }} sx={{ minWidth: 150 }}>
              <MenuItem value="">{t("All")}</MenuItem>
              {Object.keys(CHANNEL_LABEL).map((c) => <MenuItem key={c} value={c}>{t(CHANNEL_LABEL[c])}</MenuItem>)}
            </TextField>
          </Stack>
          <Table size="small">
            <TableHead><TableRow>
              <TableCell>{t("When")}</TableCell><TableCell>{t("Channel")}</TableCell><TableCell>{t("To")}</TableCell>
              <TableCell>{t("Message")}</TableCell><TableCell>{t("Status")}</TableCell><TableCell>{t("Record")}</TableCell>
            </TableRow></TableHead>
            <TableBody>
              {log.records.map((m: any) => (
                <TableRow key={m.message_log_id}>
                  <TableCell sx={{ whiteSpace: "nowrap" }}>{when(m.sent_at || m.createdAt)}</TableCell>
                  <TableCell>{t(CHANNEL_LABEL[m.channel] || m.channel)}</TableCell>
                  <TableCell>{m.to_address}{m.sent_to && m.sent_to !== m.to_address ? <Typography variant="caption" color="text.secondary" sx={{ display: "block" }}>{t("test copy to")} {m.sent_to}</Typography> : null}</TableCell>
                  <TableCell sx={{ maxWidth: 380 }}>
                    {m.subject && <b>{m.subject}<br /></b>}
                    <Typography variant="body2" color="text.secondary" sx={{ overflow: "hidden", textOverflow: "ellipsis", display: "-webkit-box", WebkitLineClamp: 2, WebkitBoxOrient: "vertical" }}>{m.body || m.rule_id}</Typography>
                  </TableCell>
                  <TableCell>
                    <Chip size="small" color={STATUS_COLOR[m.status] || "default"} label={t(m.status)} />
                    {m.error && <Typography variant="caption" color="text.secondary" sx={{ display: "block", maxWidth: 260 }}>{m.error}</Typography>}
                  </TableCell>
                  <TableCell>{m.table_name && m.record_id ? <a href={`/r/${m.table_name}/${m.record_id}`}>{m.table_name} #{m.record_id}</a> : ""}</TableCell>
                </TableRow>
              ))}
              {log.records.length === 0 && <TableRow><TableCell colSpan={6} sx={{ textAlign: "center", py: 4, color: "text.secondary" }}>{t("No messages yet.")}</TableCell></TableRow>}
            </TableBody>
          </Table>
          {log.total > 25 && (
            <Stack direction="row" spacing={1} sx={{ p: 1.5, justifyContent: "flex-end" }}>
              <Button size="small" disabled={page === 1} onClick={() => setPage(page - 1)}>{t("Previous")}</Button>
              <Button size="small" disabled={page * 25 >= log.total} onClick={() => setPage(page + 1)}>{t("Next")}</Button>
            </Stack>
          )}
        </Paper>
      )}
      {tab === 1 && (
        <Paper variant="outlined" sx={{ borderRadius: 2, overflowX: "auto" }}>
          <Table size="small">
            <TableHead><TableRow><TableCell>{t("When")}</TableCell><TableCell>{t("Channel")}</TableCell><TableCell>{t("From")}</TableCell><TableCell>{t("Message")}</TableCell><TableCell>{t("Customer")}</TableCell></TableRow></TableHead>
            <TableBody>
              {inbound.records.map((m: any) => (
                <TableRow key={m.message_inbound_id}>
                  <TableCell sx={{ whiteSpace: "nowrap" }}>{when(m.createdAt)}</TableCell>
                  <TableCell>{t(CHANNEL_LABEL[m.channel] || m.channel)}</TableCell>
                  <TableCell>{m.from_address}</TableCell>
                  <TableCell>{m.body}</TableCell>
                  <TableCell>{m.contact_table && m.contact_id ? <a href={`/r/${m.contact_table}/${m.contact_id}`}>{m.contact_table} #{m.contact_id}</a> : t("Unknown number")}</TableCell>
                </TableRow>
              ))}
              {inbound.records.length === 0 && <TableRow><TableCell colSpan={5} sx={{ textAlign: "center", py: 4, color: "text.secondary" }}>{t("No replies yet.")}</TableCell></TableRow>}
            </TableBody>
          </Table>
        </Paper>
      )}
    </Box>
  );
};
