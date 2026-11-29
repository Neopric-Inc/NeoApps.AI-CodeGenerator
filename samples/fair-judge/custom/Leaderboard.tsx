// Live leaderboard for the fair: average judge score per project, updated the moment a judge saves a score.
// Judges only receive their own scores (row scope), so the full board is meant for organizers and the hall screen.
import React, { useCallback, useEffect, useRef, useState } from "react";
import { Box, Chip, Paper, Stack, Typography } from "@mui/material";
import { listRecords } from "../neoapps/api";
import { useApp } from "../neoapps/AppContext";
import { joinRoom } from "../neoapps/live";

type Row = Record<string, any>;
const all = async (t: string) => { try { return (await listRecords(t, 1, 1000)).records; } catch { return []; } };
const MEDAL = ["#f59e0b", "#94a3b8", "#b45309"];

export function Leaderboard() {
  const { me } = useApp();
  const [projects, setProjects] = useState<Row[]>([]);
  const [scores, setScores] = useState<Row[]>([]);
  const [live, setLive] = useState("connecting");
  const [hot, setHot] = useState<number | null>(null);
  const prevRank = useRef<Map<number, number>>(new Map());
  const [moved, setMoved] = useState<Record<number, number>>({});

  const load = useCallback(async (changedId?: number) => {
    const [p, s] = await Promise.all([all("projects"), all("scores")]);
    setProjects(p); setScores(s);
    if (changedId) { const sc = s.find(x => x.score_id === Number(changedId)); if (sc) { setHot(sc.project_id); setTimeout(() => setHot(null), 3000); } }
  }, []);
  useEffect(() => {
    load(); let timer: any;
    const room = joinRoom("fair", { name: me?.username, onStatus: setLive, onChange: (_t, id) => { clearTimeout(timer); timer = setTimeout(() => load(id), 30); } });
    return () => { clearTimeout(timer); room.close(); };
  }, [load, me?.username]);

  const rows: Row[] = projects.map((p): Row => {
    const mine = scores.filter(s => s.project_id === p.project_id);
    const avg = mine.length ? mine.reduce((a, s) => a + Number(s.creativity) + Number(s.scientific_method) + Number(s.presentation), 0) / mine.length : 0;
    return { ...p, avg, n: mine.length };
  }).sort((a, b) => b.avg - a.avg);
  useEffect(() => {
    const m: Record<number, number> = {};
    rows.forEach((r, i) => { const before = prevRank.current.get(r.project_id); if (before !== undefined && before !== i) m[r.project_id] = before - i; });
    if (Object.keys(m).length) { setMoved(m); setTimeout(() => setMoved({}), 3500); }
    prevRank.current = new Map(rows.map((r, i) => [r.project_id, i]));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [scores]);

  return (
    <Box sx={{ p: { xs: 1, md: 2.5 }, maxWidth: 1100, mx: "auto" }}>
      <Stack direction="row" sx={{ alignItems: "center", justifyContent: "space-between", mb: 2 }}>
        <Box><Typography variant="h4" sx={{ fontWeight: 800 }}>Science Fair 2026</Typography>
          <Typography color="text.secondary">Average judge score out of 30 · {scores.length} scores in</Typography></Box>
        <Chip label={live === "open" ? "● Live" : "Connecting…"} sx={{ bgcolor: live === "open" ? "#dcfce7" : "#f1f5f9", color: live === "open" ? "#15803d" : "#64748b", fontWeight: 700 }} />
      </Stack>
      {rows.map((r, i) => (
        <Paper key={r.project_id} elevation={0} sx={{ mb: 1, p: 1.25, px: 2, borderRadius: 3, display: "flex", alignItems: "center", gap: 2, border: "1px solid #e2e8f0",
          transition: "all .5s", bgcolor: hot === r.project_id ? "#ecfeff" : "#fff", boxShadow: hot === r.project_id ? "0 0 0 3px #22d3ee" : "none" }}>
          <Box sx={{ width: 40, height: 40, borderRadius: "50%", display: "grid", placeItems: "center", fontWeight: 800, color: i < 3 ? "#fff" : "#334155", bgcolor: i < 3 ? MEDAL[i] : "#f1f5f9", flexShrink: 0 }}>{i + 1}</Box>
          <Box sx={{ flex: 1, minWidth: 0 }}>
            <Typography sx={{ fontWeight: 700, whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" }}>{r.title}</Typography>
            <Typography variant="body2" color="text.secondary">{r.project_code} · {r.students} · {r.category}</Typography>
          </Box>
          {moved[r.project_id] > 0 && <Chip size="small" label={`▲ ${moved[r.project_id]}`} sx={{ bgcolor: "#dcfce7", color: "#15803d", fontWeight: 800 }} />}
          <Box sx={{ width: 220, display: { xs: "none", sm: "block" } }}>
            <Box sx={{ height: 10, borderRadius: 5, bgcolor: "#e2e8f0", overflow: "hidden" }}><Box sx={{ height: "100%", width: `${(r.avg / 30) * 100}%`, bgcolor: "#0891b2", transition: "width .8s" }} /></Box>
          </Box>
          <Box sx={{ textAlign: "right", width: 80 }}><Typography sx={{ fontWeight: 800, fontSize: 22 }}>{r.n ? r.avg.toFixed(1) : "–"}</Typography>
            <Typography variant="caption" color="text.secondary">{r.n} {r.n === 1 ? "judge" : "judges"}</Typography></Box>
        </Paper>))}
    </Box>);
}
