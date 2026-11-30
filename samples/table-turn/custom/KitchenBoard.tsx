// Live kitchen board: every order in columns New / Cooking / Ready. A guest's order appears within a second
// (live room "kitchen", ui.config.json live.tables); one tap moves it on. Totals are computed from menu prices.
import React, { useCallback, useEffect, useRef, useState } from "react";
import { Alert, Box, Button, Chip, Paper, Stack, Typography } from "@mui/material";
import { listRecords, updateRecord } from "../neoapps/api";
import { useApp } from "../neoapps/AppContext";
import { joinRoom } from "../neoapps/live";

type Row = Record<string, any>;
const all = async (t: string) => { try { return (await listRecords(t, 1, 1000)).records as Row[]; } catch { return []; } };
const COLS: [string, string, string][] = [["New", "#2563eb", "Start cooking"], ["Cooking", "#d97706", "Ready"], ["Ready", "#16a34a", "Served"]];
const NEXT: Record<string, string> = { New: "Cooking", Cooking: "Ready", Ready: "Served" };
const ago = (d: string) => { const m = Math.max(0, Math.round((Date.now() - new Date(d.endsWith("Z") ? d : d + "Z").getTime()) / 60000)); return m < 1 ? "just now" : `${m} min`; };

export function KitchenBoard() {
  const { me, can } = useApp() as any;
  const [orders, setOrders] = useState<Row[]>([]);
  const [lines, setLines] = useState<Row[]>([]);
  const [menu, setMenu] = useState<Record<number, Row>>({});
  const [tables, setTables] = useState<Record<number, Row>>({});
  const [live, setLive] = useState("connecting");
  const [fresh, setFresh] = useState<Record<number, number>>({});
  const [error, setError] = useState<string | null>(null);
  const known = useRef<Set<number> | null>(null);

  const load = useCallback(async () => {
    const [o, l, m, t] = await Promise.all([all("orders"), all("order_items"), all("menu_items"), all("dining_tables")]);
    if (known.current) { const n = o.filter((r) => !known.current!.has(r.order_id)); if (n.length) setFresh((f) => ({ ...f, ...Object.fromEntries(n.map((r) => [r.order_id, Date.now()])) })); }
    known.current = new Set(o.map((r) => r.order_id));
    setOrders(o); setLines(l); setMenu(Object.fromEntries(m.map((r) => [r.menu_item_id, r]))); setTables(Object.fromEntries(t.map((r) => [r.dining_table_id, r])));
  }, []);

  useEffect(() => {
    load(); let timer: any;
    const room = joinRoom("kitchen", { name: me?.username, onStatus: setLive, onChange: () => { clearTimeout(timer); timer = setTimeout(load, 150); } });
    const tick = setInterval(() => setFresh((f) => ({ ...f })), 30000);
    return () => { clearTimeout(timer); clearInterval(tick); room.close(); };
  }, [load, me?.username]);

  const move = async (o: Row) => {
    setError(null);
    const r: any = await updateRecord("orders", o.order_id, { order_status: NEXT[o.order_status] });
    if (r && r.code === 0) setError(r.message || "Not allowed");
    load(); // the live room also tells every other screen
  };

  return (
    <Box>
      <Stack direction="row" sx={{ alignItems: "center", gap: 1.5, mb: 2 }}>
        <Typography variant="h5" sx={{ fontWeight: 800, flex: 1 }}>Kitchen board</Typography>
        <Chip size="small" label={live === "open" ? "Live" : live} color={live === "open" ? "success" : "default"} />
      </Stack>
      {error && <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>{error}</Alert>}
      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "repeat(3, 1fr)" }, gap: 2 }}>
        {COLS.map(([status, color, action]) => {
          const list = orders.filter((o) => o.order_status === status).sort((a, b) => a.order_id - b.order_id);
          return (
            <Box key={status} sx={{ bgcolor: "action.hover", borderRadius: 3, p: 1.5, minHeight: 300 }}>
              <Stack direction="row" sx={{ alignItems: "center", gap: 1, mb: 1.5 }}>
                <Box sx={{ width: 10, height: 10, borderRadius: 9, bgcolor: color }} />
                <Typography sx={{ fontWeight: 800 }}>{status}</Typography>
                <Chip size="small" label={list.length} />
              </Stack>
              {list.map((o) => {
                const ls = lines.filter((l) => l.order_id === o.order_id);
                const total = ls.reduce((s, l) => s + l.quantity * Number(menu[l.menu_item_id]?.price || 0), 0);
                const hot = fresh[o.order_id] && Date.now() - fresh[o.order_id] < 4000;
                return (
                  <Paper key={o.order_id} elevation={hot ? 8 : 0} sx={{ p: 1.75, mb: 1.25, borderRadius: 2.5, borderTop: `4px solid ${color}`, transition: "all .4s", boxShadow: hot ? "0 0 0 3px #fbbf24" : undefined, transform: hot ? "scale(1.02)" : "none" }}>
                    <Stack direction="row" sx={{ alignItems: "baseline", gap: 1 }}>
                      <Typography sx={{ fontWeight: 800, fontSize: 18 }}>{tables[o.dining_table_id]?.table_label || "?"}</Typography>
                      <Typography sx={{ color: "text.secondary", flex: 1 }}>#{o.order_id}{o.guest_name ? ` · ${o.guest_name}` : ""}</Typography>
                      <Typography sx={{ fontSize: 12, color: "text.secondary" }}>{ago(o.createdAt)}</Typography>
                    </Stack>
                    <Box sx={{ my: 1 }}>
                      {ls.map((l) => <Typography key={l.order_item_id} sx={{ fontSize: 15 }}><b>{l.quantity}×</b> {menu[l.menu_item_id]?.item_name || "…"}{menu[l.menu_item_id]?.station === "Bar" ? "  🍺" : ""}</Typography>)}
                    </Box>
                    <Stack direction="row" sx={{ alignItems: "center" }}>
                      <Typography sx={{ flex: 1, fontWeight: 700 }}>${total.toFixed(2)}</Typography>
                      <Button size="small" variant="contained" onClick={() => move(o)} sx={{ bgcolor: color }}>{action}</Button>
                    </Stack>
                  </Paper>);
              })}
            </Box>);
        })}
      </Box>
    </Box>
  );
}
