// Live dispatch board: dispatchers assign jobs to technicians; technicians move their jobs along.
// Every change reaches every open screen through the "dispatch" live room (ui.config.json live.tables).
import React, { useCallback, useEffect, useRef, useState } from "react";
import { Alert, Avatar, Box, Button, Chip, MenuItem, Paper, Stack, TextField, Typography } from "@mui/material";
import { listRecords, updateRecord } from "../neoapps/api";
import { useApp } from "../neoapps/AppContext";
import { joinRoom } from "../neoapps/live";

type Row = Record<string, any>;
const STATUS_COLOR: Record<string, string> = { Unassigned: "#64748b", Assigned: "#2563eb", "En route": "#d97706", "On site": "#7c3aed", Done: "#16a34a" };
const PRIORITY_COLOR: Record<string, string> = { Urgent: "#dc2626", Normal: "#0ea5e9", Low: "#94a3b8" };
const NEXT: Record<string, [string, string]> = { Assigned: ["En route", "Start driving"], "En route": ["On site", "I've arrived"], "On site": ["Done", "Mark job done"] };
const all = async (t: string) => { try { return (await listRecords(t, 1, 500)).records; } catch { return []; } };
const initials = (n: string) => n.split(" ").map(p => p[0]).join("").slice(0, 2);

export function DispatchBoard() {
  const { me } = useApp();
  const isTech = (me?.role_name || "") === "Technician";
  const [jobs, setJobs] = useState<Row[]>([]);
  const [techs, setTechs] = useState<Row[]>([]);
  const [customers, setCustomers] = useState<Record<number, Row>>({});
  const [live, setLive] = useState("connecting");
  const [flash, setFlash] = useState<Record<number, number>>({});
  const [toast, setToast] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const prev = useRef<Map<number, Row>>(new Map());

  const load = useCallback(async () => {
    const [j, t, c] = await Promise.all([all("jobs"), all("technicians"), all("customers")]);
    const changed: Record<number, number> = {};
    for (const r of j) { const o = prev.current.get(r.job_id); if (o && (o.job_status !== r.job_status || o.technician_id !== r.technician_id)) changed[r.job_id] = Date.now(); }
    if (prev.current.size && !Object.keys(changed).length && j.length > prev.current.size) j.filter(r => !prev.current.has(r.job_id)).forEach(r => { changed[r.job_id] = Date.now(); });
    prev.current = new Map(j.map(r => [r.job_id, r]));
    setJobs(j); setTechs(t); setCustomers(Object.fromEntries(c.map(r => [r.customer_id, r])));
    if (Object.keys(changed).length) {
      setFlash(f => ({ ...f, ...changed }));
      const r = j.find(x => changed[x.job_id]); const tech = t.find(x => x.technician_id === r?.technician_id);
      if (r) setToast(`${r.job_number} · ${r.job_status}${tech ? ` · ${tech.full_name}` : ""}`);
    }
  }, []);

  useEffect(() => {
    load(); let timer: any;
    const room = joinRoom("dispatch", { name: me?.username, onStatus: setLive, onChange: () => { clearTimeout(timer); timer = setTimeout(load, 30); } });
    return () => { clearTimeout(timer); room.close(); };
  }, [load, me?.username]);
  useEffect(() => { if (!toast) return; const t = setTimeout(() => setToast(null), 3500); return () => clearTimeout(t); }, [toast]);

  const save = async (id: number, data: Row) => {
    setError(null);
    const r: any = await updateRecord("jobs", id, data);
    if (r && r.code === 0) setError(r.message || "Refused");
  };

  const card = (j: Row, big = false) => {
    const c = customers[j.customer_id]; const hot = flash[j.job_id] && Date.now() - flash[j.job_id] < 2500;
    return (
      <Paper key={j.job_id} elevation={hot ? 6 : 0} sx={{ p: big ? 2.25 : 1.5, mb: 1.25, borderRadius: 2.5, border: "1px solid #e2e8f0", borderLeft: `5px solid ${PRIORITY_COLOR[j.priority] || "#94a3b8"}`,
        transition: "all .4s", transform: hot ? "scale(1.03)" : "none", boxShadow: hot ? "0 0 0 3px #fdba74" : undefined, opacity: j.job_status === "Done" ? 0.6 : 1, bgcolor: "#fff" }}>
        <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center", mb: 0.5 }}>
          <Typography variant="caption" sx={{ fontWeight: 700, color: "#64748b" }}>{j.job_number} · {j.time_window}</Typography>
          <Chip size="small" label={j.job_status} sx={{ bgcolor: STATUS_COLOR[j.job_status], color: "#fff", fontWeight: 700, height: 22 }} />
        </Stack>
        <Typography sx={{ fontWeight: 700, fontSize: big ? 18 : 14, lineHeight: 1.3 }}>{j.title}</Typography>
        <Typography variant="body2" color="text.secondary">{c?.customer_name} · {c?.address}</Typography>
        <Stack direction="row" spacing={0.75} sx={{ mt: 0.75 }}>
          <Chip size="small" variant="outlined" label={j.job_type} sx={{ height: 22 }} />
          {j.priority === "Urgent" && <Chip size="small" label="Urgent" sx={{ height: 22, bgcolor: "#fee2e2", color: "#b91c1c", fontWeight: 700 }} />}
        </Stack>
        {!isTech && j.job_status === "Unassigned" && (
          <TextField select size="small" fullWidth label="Assign to" value="" sx={{ mt: 1.25 }}
            onChange={e => save(j.job_id, { technician_id: Number(e.target.value), job_status: "Assigned" })}>
            {techs.map(t => <MenuItem key={t.technician_id} value={t.technician_id}>{t.full_name} · {t.skill}</MenuItem>)}
          </TextField>)}
        {isTech && NEXT[j.job_status] && (
          <Button fullWidth size="large" variant="contained" sx={{ mt: 1.5, py: 1.25, fontWeight: 700, bgcolor: STATUS_COLOR[NEXT[j.job_status][0]] }}
            onClick={() => save(j.job_id, { job_status: NEXT[j.job_status][0] })}>{NEXT[j.job_status][1]}</Button>)}
      </Paper>);
  };

  const header = (
    <Stack direction="row" sx={{ alignItems: "center", justifyContent: "space-between", mb: 2 }}>
      <Box><Typography variant="h5" sx={{ fontWeight: 800 }}>{isTech ? "My jobs today" : "Dispatch board"}</Typography>
        <Typography variant="body2" color="text.secondary">{isTech ? "Tap to update the office. They see it instantly." : "Assign a job and the technician's phone updates instantly."}</Typography></Box>
      <Chip label={live === "open" ? "● Live" : "Connecting…"} sx={{ bgcolor: live === "open" ? "#dcfce7" : "#f1f5f9", color: live === "open" ? "#15803d" : "#64748b", fontWeight: 700 }} />
    </Stack>);

  if (isTech) {
    const mine = jobs.filter(j => j.job_status !== "Done").concat(jobs.filter(j => j.job_status === "Done"));
    return (<Box sx={{ maxWidth: 520, mx: "auto", p: { xs: 1, md: 2 } }}>{header}
      {error && <Alert severity="error" sx={{ mb: 1.5 }}>{error}</Alert>}
      {mine.length ? mine.map(j => card(j, true)) : <Typography color="text.secondary">No jobs assigned yet.</Typography>}
      {toast && <Toast text={toast} />}</Box>);
  }
  const cols = [{ id: null as any, name: "Unassigned", sub: `${jobs.filter(j => !j.technician_id).length} waiting` }, ...techs.map(t => ({ id: t.technician_id, name: t.full_name, sub: t.skill }))];
  return (<Box sx={{ p: { xs: 1, md: 2 } }}>{header}
    {error && <Alert severity="error" sx={{ mb: 1.5 }} onClose={() => setError(null)}>{error}</Alert>}
    <Box sx={{ display: "grid", gridTemplateColumns: `repeat(${cols.length}, minmax(220px, 1fr))`, gap: 1.5, overflowX: "auto" }}>
      {cols.map(col => (
        <Box key={String(col.id)} sx={{ bgcolor: "#f1f5f9", borderRadius: 3, p: 1.25, minHeight: 420 }}>
          <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 1.25, px: 0.5 }}>
            <Avatar sx={{ width: 30, height: 30, fontSize: 13, bgcolor: col.id ? "#ea580c" : "#94a3b8" }}>{col.id ? initials(col.name) : "?"}</Avatar>
            <Box><Typography sx={{ fontWeight: 700, fontSize: 14 }}>{col.name}</Typography><Typography variant="caption" color="text.secondary">{col.sub}</Typography></Box>
          </Stack>
          {jobs.filter(j => (j.technician_id ?? null) === col.id).sort((a, b) => (a.job_status === "Done" ? 1 : 0) - (b.job_status === "Done" ? 1 : 0)).map(j => card(j))}
        </Box>))}
    </Box>
    {toast && <Toast text={toast} />}</Box>);
}

function Toast({ text }: { text: string }) {
  return <Paper sx={{ position: "fixed", bottom: 24, left: "50%", transform: "translateX(-50%)", px: 2.5, py: 1.25, bgcolor: "#0f172a", color: "#fff", borderRadius: 3, fontWeight: 600, zIndex: 2000 }}>{text}</Paper>;
}
