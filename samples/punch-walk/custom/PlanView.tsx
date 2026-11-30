// Floor plan with every punch item as a pin, coloured by status. Architects click the plan to drop a new item;
// a trade sees only its own pins (row scope) and marks them fixed. Changes reach every open plan within a second
// (live room "site", ui.config.json live.tables).
import React, { useCallback, useEffect, useState } from "react";
import { Alert, Box, Button, Chip, MenuItem, Paper, Stack, TextField, Typography, useMediaQuery } from "@mui/material";
import { createRecord, listRecords, updateRecord } from "../neoapps/api";
import { useApp } from "../neoapps/AppContext";
import { joinRoom } from "../neoapps/live";

type Row = Record<string, any>;
const all = async (t: string) => { try { return (await listRecords(t, 1, 1000)).records as Row[]; } catch { return []; } };
const COLOR: Record<string, string> = { Open: "#dc2626", Fixed: "#f59e0b", Verified: "#16a34a" };

// rooms of the plan, in a 100 x 62 box
const ROOMS: [string, number, number, number, number][] = [
  ["Operatory 1", 2, 2, 24, 26], ["Operatory 2", 26, 2, 24, 26], ["Lab", 50, 2, 14, 26], ["Sterilization", 64, 2, 22, 26], ["Office", 86, 2, 12, 26],
  ["Corridor", 2, 28, 96, 10],
  ["Staff room", 2, 38, 30, 22], ["Waiting room", 32, 38, 40, 22], ["Reception", 72, 38, 26, 22],
];

export function PlanView() {
  const { me } = useApp() as any;
  const architect = ["Architect", "Administrator"].includes(me?.role_name || "Administrator");
  const phone = useMediaQuery("(max-width:900px)");
  const [items, setItems] = useState<Row[]>([]);
  const [trades, setTrades] = useState<Row[]>([]);
  const [visit, setVisit] = useState<Row | null>(null);
  const [sel, setSel] = useState<Row | null>(null);
  const [draft, setDraft] = useState<Row | null>(null);
  const [flash, setFlash] = useState<Record<number, number>>({});
  const [live, setLive] = useState("connecting");
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    const [i, t, v] = await Promise.all([all("punch_items"), all("trades"), all("site_visits")]);
    setItems((old) => {
      const changed: Record<number, number> = {};
      for (const r of i) { const o = old.find((x) => x.punch_item_id === r.punch_item_id); if (old.length && (!o || o.item_status !== r.item_status)) changed[r.punch_item_id] = Date.now(); }
      if (Object.keys(changed).length) setFlash((f) => ({ ...f, ...changed }));
      return i;
    });
    setTrades(t); setVisit(v.sort((a, b) => b.site_visit_id - a.site_visit_id)[0] || null);
    setSel((s) => (s ? i.find((x) => x.punch_item_id === s.punch_item_id) || null : s));
  }, []);

  useEffect(() => {
    load(); let timer: any;
    const room = joinRoom("site", { name: me?.username, onStatus: setLive, onChange: () => { clearTimeout(timer); timer = setTimeout(load, 120); } });
    return () => { clearTimeout(timer); room.close(); };
  }, [load, me?.username]);

  // on phones the details sit under the plan: bring them into view when a pin is chosen or one is being added
  useEffect(() => {
    if (phone && (sel || draft)) setTimeout(() => document.getElementById("punch-detail")?.scrollIntoView({ behavior: "smooth", block: "center" }), 50);
  }, [phone, sel?.punch_item_id, !!draft]);

  const tradeName = (id: number) => trades.find((t) => t.trade_id === id)?.trade_name || "";
  const roomAt = (x: number, y: number) => ROOMS.find(([, rx, ry, w, h]) => x >= rx && x <= rx + w && y >= ry && y <= ry + h)?.[0] || "Corridor";

  const clickPlan = (e: React.MouseEvent<SVGSVGElement>) => {
    if (!architect || !visit) return;
    const r = e.currentTarget.getBoundingClientRect();
    const x = ((e.clientX - r.left) / r.width) * 100, y = ((e.clientY - r.top) / r.height) * 62;
    setSel(null);
    setDraft({ plan_x: +x.toFixed(2), plan_y: +((y / 62) * 100).toFixed(2), room: roomAt(x, y), title: "", trade_id: trades[0]?.trade_id, priority: "Normal" });
  };

  const save = async () => {
    if (!draft?.title) return;
    setError(null);
    const r: any = await createRecord("punch_items", { ...draft, site_visit_id: visit!.site_visit_id, item_status: "Open" });
    if (r && r.code === 0) setError(r.message); else setDraft(null);
  };
  const setStatus = async (row: Row, s: string) => {
    setError(null);
    const r: any = await updateRecord("punch_items", row.punch_item_id, { item_status: s });
    if (r && r.code === 0) setError(r.message || "Not allowed");
  };

  const counts = Object.fromEntries(["Open", "Fixed", "Verified"].map((s) => [s, items.filter((i) => i.item_status === s).length]));

  return (
    <Box>
      <Stack direction="row" sx={{ alignItems: "center", gap: 1, mb: 2, flexWrap: "wrap" }}>
        <Box sx={{ flex: 1, minWidth: 200 }}>
          <Typography variant="h5" sx={{ fontWeight: 800 }}>Floor plan · {visit?.level_name || "Level 2"}</Typography>
          <Typography sx={{ color: "text.secondary", fontSize: 14 }}>{architect ? "Click the plan to add a punch item." : "Your trade's items. Tap a pin to mark it fixed."}</Typography>
        </Box>
        {Object.entries(counts).map(([s, n]) => <Chip key={s} label={`${s} ${n}`} sx={{ bgcolor: COLOR[s], color: "#fff", fontWeight: 700 }} />)}
        <Chip size="small" variant="outlined" label={live === "open" ? "Live" : live} color={live === "open" ? "success" : "default"} />
      </Stack>
      {error && <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>{error}</Alert>}
      <Box sx={{ display: "grid", gridTemplateColumns: phone ? "1fr" : "1fr 320px", gap: 2, alignItems: "start" }}>
        <Paper variant="outlined" sx={{ p: 1, borderRadius: 3, bgcolor: "#f8fafc" }}>
          <svg viewBox="0 0 100 62" style={{ width: "100%", display: "block", cursor: architect ? "crosshair" : "default" }} onClick={clickPlan}>
            <rect x="1" y="1" width="98" height="60" fill="#fff" stroke="#334155" strokeWidth="0.8" />
            {ROOMS.map(([n, x, y, w, h]) => (
              <g key={n}>
                <rect x={x} y={y} width={w} height={h} fill="none" stroke="#94a3b8" strokeWidth="0.35" />
                <text x={x + 1.2} y={y + 3.2} fontSize="2" fill="#64748b" fontFamily="Inter, sans-serif">{n}</text>
              </g>))}
            {items.map((i) => {
              const x = Number(i.plan_x), y = (Number(i.plan_y) / 100) * 62;
              const hot = flash[i.punch_item_id] && Date.now() - flash[i.punch_item_id] < 3000;
              const on = sel?.punch_item_id === i.punch_item_id;
              return (
                <g key={i.punch_item_id} style={{ cursor: "pointer" }} onClick={(e) => { e.stopPropagation(); setDraft(null); setSel(i); }}>
                  {hot && <circle cx={x} cy={y} r="4.5" fill={COLOR[i.item_status]} opacity="0.25"><animate attributeName="r" from="2" to="6" dur="0.9s" repeatCount="3" /></circle>}
                  <circle cx={x} cy={y} r={on ? 2.6 : 2.1} fill={COLOR[i.item_status]} stroke="#fff" strokeWidth={on ? 0.8 : 0.5} />
                  <text x={x} y={y + 0.75} fontSize="2" fill="#fff" textAnchor="middle" fontWeight="700" fontFamily="Inter, sans-serif">{i.punch_item_id}</text>
                </g>);
            })}
            {draft && <circle cx={draft.plan_x} cy={(draft.plan_y / 100) * 62} r="2.1" fill="#1d4ed8" stroke="#fff" strokeWidth="0.5" />}
          </svg>
        </Paper>
        <Box id="punch-detail">
          {draft && (
            <Paper variant="outlined" sx={{ p: 2, borderRadius: 3 }}>
              <Typography sx={{ fontWeight: 800, mb: 1.5 }}>New item · {draft.room}</Typography>
              <Stack sx={{ gap: 1.5 }}>
                <TextField size="small" label="What needs fixing" value={draft.title} onChange={(e) => setDraft({ ...draft, title: e.target.value })} autoFocus />
                <TextField size="small" select label="Trade" value={draft.trade_id || ""} onChange={(e) => setDraft({ ...draft, trade_id: Number(e.target.value) })}>
                  {trades.map((t) => <MenuItem key={t.trade_id} value={t.trade_id}>{t.trade_name} · {t.company}</MenuItem>)}
                </TextField>
                <TextField size="small" select label="Priority" value={draft.priority} onChange={(e) => setDraft({ ...draft, priority: e.target.value })}>
                  {["High", "Normal", "Low"].map((p) => <MenuItem key={p} value={p}>{p}</MenuItem>)}
                </TextField>
                <Stack direction="row" sx={{ gap: 1 }}>
                  <Button variant="contained" onClick={save} disabled={!draft.title}>Add to punch list</Button>
                  <Button onClick={() => setDraft(null)}>Cancel</Button>
                </Stack>
              </Stack>
            </Paper>)}
          {sel && !draft && (
            <Paper variant="outlined" sx={{ p: 2, borderRadius: 3, borderTop: `4px solid ${COLOR[sel.item_status]}` }}>
              <Typography sx={{ color: "text.secondary", fontSize: 13 }}>#{sel.punch_item_id} · {sel.room} · {tradeName(sel.trade_id)}</Typography>
              <Typography sx={{ fontWeight: 800, fontSize: 18, my: 0.5 }}>{sel.title}</Typography>
              <Stack direction="row" sx={{ gap: 1, mb: 1.5 }}>
                <Chip size="small" label={sel.item_status} sx={{ bgcolor: COLOR[sel.item_status], color: "#fff" }} />
                <Chip size="small" label={`${sel.priority} priority`} variant="outlined" />
              </Stack>
              {sel.fix_note && <Typography sx={{ fontSize: 14, mb: 1.5 }}>Fix note: {sel.fix_note}</Typography>}
              <Stack direction="row" sx={{ gap: 1 }}>
                {sel.item_status === "Open" && <Button variant="contained" color="warning" onClick={() => setStatus(sel, "Fixed")}>Mark fixed</Button>}
                {sel.item_status === "Fixed" && architect && <>
                  <Button variant="contained" color="success" onClick={() => setStatus(sel, "Verified")}>Verify</Button>
                  <Button onClick={() => setStatus(sel, "Open")}>Reopen</Button></>}
              </Stack>
            </Paper>)}
          {!sel && !draft && (
            <Paper variant="outlined" sx={{ p: 2, borderRadius: 3 }}>
              <Typography sx={{ fontWeight: 800, mb: 1 }}>{items.length} items</Typography>
              {trades.filter((t) => items.some((i) => i.trade_id === t.trade_id)).map((t) => (
                <Stack key={t.trade_id} direction="row" sx={{ justifyContent: "space-between", py: 0.5 }}>
                  <Typography>{t.trade_name}</Typography>
                  <Typography sx={{ color: "text.secondary" }}>{items.filter((i) => i.trade_id === t.trade_id && i.item_status !== "Verified").length} to close</Typography>
                </Stack>))}
            </Paper>)}
        </Box>
      </Box>
    </Box>
  );
}
