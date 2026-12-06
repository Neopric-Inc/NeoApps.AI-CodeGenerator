import React, { useCallback, useEffect, useState } from "react";
import {
  Alert, Box, Button, Chip, CircularProgress, MenuItem, Pagination, Paper, Stack, Table, TableBody, TableCell, TableHead, TableRow,
  TextField, Tooltip, Typography,
} from "@mui/material";
import { api, apiBase } from "../api";
import { t } from "../i18n";

/**
 * Access log (health data safeguards): who viewed, listed, searched, changed, exported or downloaded which record, AI
 * questions, sign-ins and permission changes. For administrators and the read-only Auditor role. The log is append-only
 * and chained: "Verify log" re-computes every entry, so a change made around the app shows up.
 */
interface Row { id: number; at: string; actor?: string; role?: string; ip?: string; action: string; table?: string; record?: string; details?: any }
interface Status {
  entries: number; appendOnly: boolean; https: boolean; sharedServicesOff: boolean; aiReady: boolean;
  database: { engine: string; encryptedAtRest?: string | null; encryptedInTransit?: string | null };
}

const ACTIONS = ["view", "list", "search", "create", "update", "delete", "export", "print", "download", "upload", "ai", "sign_in", "sign_in_failed", "sign_out", "admin", "verify"];
const COLOR: Record<string, "default" | "primary" | "success" | "warning" | "error" | "info"> = {
  view: "default", list: "default", search: "default", create: "success", update: "info", delete: "error", export: "warning", print: "warning",
  download: "warning", ai: "primary", sign_in: "default", sign_in_failed: "error", admin: "primary",
};

const records = (n: number) => (n === 1 ? t("1 record") : t("{n} records", { n }));

function summary(r: Row): string {
  const d = r.details || {};
  if (d.changes) return Object.keys(d.changes).slice(0, 4).join(", ") + (Object.keys(d.changes).length > 4 ? "…" : "");
  if (Array.isArray(d.ids)) return records(d.count ?? d.ids.length) + (d.search ? ` · "${d.search}"` : "");
  if (d.question) return String(d.question);
  if (d.change) return String(d.change);
  if (d.filters !== undefined) return String(d.filters || t("all entries"));
  if (d.count !== undefined) return records(d.count);
  return "";
}

const Check: React.FC<{ ok: boolean | null | undefined; label: string; hint?: string }> = ({ ok, label, hint }) => (
  <Tooltip title={hint || ""}><Chip size="small" variant="outlined" color={ok ? "success" : ok === false ? "warning" : "default"} label={`${ok ? "✓" : ok === false ? "!" : "?"} ${label}`} /></Tooltip>
);

export const Audit: React.FC = () => {
  const [f, setF] = useState({ actor: "", table: "", record: "", action: "", from: "", to: "" });
  const [rows, setRows] = useState<Row[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [status, setStatus] = useState<Status>();
  const [verify, setVerify] = useState<{ ok: boolean; entries: number; problem?: string }>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const query = useCallback((p: number) => {
    const q = new URLSearchParams();
    Object.entries(f).forEach(([k, v]) => v && q.set(k, v));
    q.set("page", String(p)); q.set("size", "50");
    return q;
  }, [f]);
  const load = useCallback((p = 1) => {
    setBusy(true); setError(undefined);
    api<{ total: number; rows: Row[] }>("GET", "Audit?" + query(p).toString())
      .then((d) => { setRows(d.rows); setTotal(d.total); setPage(p); })
      .catch((e) => setError(e.message)).finally(() => setBusy(false));
  }, [query]);
  useEffect(() => { load(1); api<Status>("GET", "Audit/status").then(setStatus).catch(() => undefined); }, []); // eslint-disable-line react-hooks/exhaustive-deps

  const set = (k: keyof typeof f) => (e: React.ChangeEvent<HTMLInputElement>) => setF((x) => ({ ...x, [k]: e.target.value }));
  const exportUrl = new URL(apiBase() + "Audit/export?" + (() => { const q = query(1); q.delete("page"); q.delete("size"); return q.toString(); })(), window.location.href).toString();

  return (
    <Box>
      <Typography variant="h5" sx={{ fontWeight: 700, mb: 0.5 }}>{t("Access log")}</Typography>
      <Typography variant="body2" sx={{ color: "text.secondary", mb: 2 }}>
        {t("Who opened, listed, changed, exported or downloaded which record, and when. Entries can't be changed or removed and are kept for at least 6 years.")}
      </Typography>
      {status && (
        <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: "wrap", mb: 2 }}>
          <Check ok={status.https} label={t("HTTPS (TLS 1.2+)")} hint={t("This page was reached over an encrypted connection.")} />
          <Check ok={status.database.encryptedInTransit ? status.database.encryptedInTransit.startsWith("on") : null} label={t("Database connection encrypted")} />
          <Check ok={status.database.encryptedAtRest === undefined || status.database.encryptedAtRest === null ? null : status.database.encryptedAtRest === "on"} label={t("Database encrypted at rest")}
            hint={status.database.encryptedAtRest ? undefined : t("Set by the database server: on for NeoApps Cloud (AES-256). Check your own server's disk or database encryption.")} />
          <Check ok={status.appendOnly} label={t("Log append-only")} />
          <Check ok={status.sharedServicesOff} label={t("Shared NeoApps relays off")} hint={t("Demo AI, NeoApps speech and the email relay are not used: the app uses its own services.")} />
          <Chip size="small" variant="outlined" label={t("{n} entries", { n: status.entries })} />
        </Stack>
      )}
      <Paper variant="outlined" sx={{ p: 2, borderRadius: 3, mb: 2 }}>
        <Stack direction={{ xs: "column", md: "row" }} spacing={1.5} useFlexGap sx={{ flexWrap: "wrap" }}>
          <TextField size="small" label={t("Person")} value={f.actor} onChange={set("actor")} />
          <TextField size="small" label={t("Table")} value={f.table} onChange={set("table")} sx={{ width: 150 }} />
          <TextField size="small" label={t("Record ID")} value={f.record} onChange={set("record")} sx={{ width: 120 }} />
          <TextField size="small" select label={t("Action")} value={f.action} onChange={set("action")} sx={{ width: 150 }}>
            <MenuItem value="">{t("Any")}</MenuItem>
            {ACTIONS.map((a) => <MenuItem key={a} value={a}>{a.replace(/_/g, " ")}</MenuItem>)}
          </TextField>
          <TextField size="small" type="date" label={t("From")} value={f.from} onChange={set("from")} slotProps={{ inputLabel: { shrink: true } }} />
          <TextField size="small" type="date" label={t("To")} value={f.to} onChange={set("to")} slotProps={{ inputLabel: { shrink: true } }} />
          <Button variant="contained" onClick={() => load(1)} disabled={busy}>{t("Search")}</Button>
          <Button variant="outlined" href={exportUrl} target="_blank" rel="noopener">{t("Export CSV")}</Button>
          <Button color="inherit" disabled={busy} onClick={() => {
            setVerify(undefined);
            api<{ ok: boolean; entries: number; problem?: string }>("GET", "Audit/verify").then(setVerify).catch((e) => setError(e.message));
          }}>{t("Verify log")}</Button>
        </Stack>
      </Paper>
      {verify && <Alert severity={verify.ok ? "success" : "error"} sx={{ mb: 2 }} onClose={() => setVerify(undefined)}>
        {verify.ok ? t("All {n} entries are intact.", { n: verify.entries }) : verify.problem}
      </Alert>}
      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
      <Paper variant="outlined" sx={{ borderRadius: 3, overflowX: "auto" }}>
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>{t("When")}</TableCell><TableCell>{t("Person")}</TableCell><TableCell>{t("Action")}</TableCell>
              <TableCell>{t("Record")}</TableCell><TableCell>{t("Details")}</TableCell><TableCell>{t("IP")}</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {busy && rows.length === 0 && <TableRow><TableCell colSpan={6} align="center"><CircularProgress size={22} /></TableCell></TableRow>}
            {!busy && rows.length === 0 && <TableRow><TableCell colSpan={6} align="center" sx={{ color: "text.secondary" }}>{t("No entries match.")}</TableCell></TableRow>}
            {rows.map((r) => (
              <TableRow key={r.id} hover>
                <TableCell sx={{ whiteSpace: "nowrap" }}>{new Date(r.at).toLocaleString()}</TableCell>
                <TableCell>{r.actor || "—"}{r.role && <Typography variant="caption" sx={{ display: "block", color: "text.secondary" }}>{r.role}</Typography>}</TableCell>
                <TableCell><Chip size="small" color={COLOR[r.action] || "default"} label={r.action.replace(/_/g, " ")} /></TableCell>
                <TableCell sx={{ whiteSpace: "nowrap" }}>{r.table ? `${r.table}${r.record ? " #" + r.record : ""}` : "—"}</TableCell>
                <TableCell sx={{ maxWidth: 380, overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap" }} title={r.details ? JSON.stringify(r.details) : ""}>{summary(r)}</TableCell>
                <TableCell sx={{ color: "text.secondary", whiteSpace: "nowrap" }}>{r.ip || ""}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </Paper>
      {total > 50 && <Stack sx={{ alignItems: "center", mt: 2 }}><Pagination count={Math.ceil(total / 50)} page={page} onChange={(_, p) => load(p)} /></Stack>}
    </Box>
  );
};
