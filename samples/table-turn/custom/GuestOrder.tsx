// Public page behind each table's QR code: /t/T3. Guests see the menu (available items only) and order without an account.
// They can only create an order and its items; prices and totals come from the menu on the kitchen side.
import React, { useEffect, useMemo, useState } from "react";
import { useParams } from "react-router-dom";
import { Alert, Box, Button, Chip, IconButton, Paper, Stack, TextField, Typography } from "@mui/material";
import Add from "@mui/icons-material/Add";
import Remove from "@mui/icons-material/Remove";
import CheckCircle from "@mui/icons-material/CheckCircle";
import { publicApi } from "../neoapps/api";

type Row = Record<string, any>;
const money = (n: number) => `$${n.toFixed(2)}`;

export function GuestOrder() {
  const { label = "" } = useParams();
  const [table, setTable] = useState<Row | null>(null);
  const [cats, setCats] = useState<Row[]>([]);
  const [items, setItems] = useState<Row[]>([]);
  const [cart, setCart] = useState<Record<number, number>>({});
  const [name, setName] = useState("");
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    (async () => {
      try {
        const [t, c, m] = await Promise.all([publicApi("GET", "dining_tables"), publicApi("GET", "menu_categories"), publicApi("GET", "menu_items")]);
        setTable((t.records as Row[]).find((r) => String(r.table_label).toLowerCase() === label.toLowerCase()) || null);
        setCats((c.records as Row[]).sort((a, b) => a.sort_order - b.sort_order));
        setItems((m.records as Row[]).sort((a, b) => a.menu_item_id - b.menu_item_id));
      } catch (e: any) { setError(e.message); }
    })();
  }, [label]);

  const count = Object.values(cart).reduce((a, b) => a + b, 0);
  const total = useMemo(() => items.reduce((s, i) => s + (cart[i.menu_item_id] || 0) * Number(i.price), 0), [cart, items]);
  const add = (id: number, d: number) => setCart((c) => { const n = Math.max(0, Math.min(20, (c[id] || 0) + d)); const x = { ...c, [id]: n }; if (!n) delete x[id]; return x; });

  const send = async () => {
    if (!table) return;
    setBusy(true); setError(null);
    try {
      const o = await publicApi<{ id: number }>("POST", "orders", { dining_table_id: table.dining_table_id, guest_name: name || null });
      for (const [id, q] of Object.entries(cart)) await publicApi("POST", "order_items", { order_id: o.id, menu_item_id: Number(id), quantity: q });
      setDone(o.id); setCart({});
    } catch (e: any) { setError(e.message); } finally { setBusy(false); }
  };

  const shell = (children: React.ReactNode) => (
    <Box sx={{ minHeight: "100vh", bgcolor: "#fbf7f2", color: "#2b1d0e" }}>
      <Box sx={{ background: "linear-gradient(135deg,#92400e,#b45309)", color: "#fff", px: 2.5, pt: 3, pb: 2.5 }}>
        <Typography sx={{ fontSize: 13, letterSpacing: 1.5, opacity: 0.85, textTransform: "uppercase" }}>The Wharf Kitchen</Typography>
        <Typography variant="h5" sx={{ fontWeight: 800 }}>{table ? `Table ${table.table_label}` : "Menu"}</Typography>
        <Typography sx={{ fontSize: 14, opacity: 0.9 }}>Order here. We'll bring it to your table.</Typography>
      </Box>
      <Box sx={{ maxWidth: 560, mx: "auto", px: 2, py: 2, pb: 14 }}>{children}</Box>
    </Box>
  );

  if (done) return shell(
    <Paper sx={{ p: 4, textAlign: "center", borderRadius: 4 }} elevation={0}>
      <CheckCircle sx={{ fontSize: 64, color: "#15803d" }} />
      <Typography variant="h5" sx={{ fontWeight: 800, mt: 1 }}>Order #{done} sent</Typography>
      <Typography sx={{ color: "#6b5640", mt: 1 }}>The kitchen has it. Your server will bring it to table {table?.table_label}.</Typography>
      <Button sx={{ mt: 3 }} variant="outlined" onClick={() => setDone(null)}>Order something else</Button>
    </Paper>);

  if (!error && items.length && !table) return shell(<Alert severity="warning">We couldn't find table "{label}". Please ask your server.</Alert>);

  return shell(<>
    {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
    {cats.map((c) => {
      const list = items.filter((i) => i.menu_category_id === c.menu_category_id);
      if (!list.length) return null;
      return (
        <Box key={c.menu_category_id} sx={{ mb: 2.5 }}>
          <Typography sx={{ fontWeight: 800, fontSize: 18, mb: 1 }}>{c.category_name}</Typography>
          {list.map((i) => (
            <Paper key={i.menu_item_id} elevation={0} sx={{ p: 1.75, mb: 1, borderRadius: 3, border: "1px solid #eadfce", display: "flex", gap: 1.5, alignItems: "center" }}>
              <Box sx={{ flex: 1, minWidth: 0 }}>
                <Typography sx={{ fontWeight: 700 }}>{i.item_name}</Typography>
                <Typography sx={{ fontSize: 13, color: "#6b5640" }}>{i.description}</Typography>
                <Typography sx={{ fontWeight: 700, mt: 0.25 }}>{money(Number(i.price))}</Typography>
              </Box>
              {cart[i.menu_item_id] ? (
                <Stack direction="row" sx={{ alignItems: "center" }}>
                  <IconButton aria-label={`Fewer ${i.item_name}`} onClick={() => add(i.menu_item_id, -1)}><Remove /></IconButton>
                  <Typography sx={{ fontWeight: 800, minWidth: 18, textAlign: "center" }}>{cart[i.menu_item_id]}</Typography>
                  <IconButton aria-label={`More ${i.item_name}`} onClick={() => add(i.menu_item_id, 1)}><Add /></IconButton>
                </Stack>
              ) : <Button variant="outlined" onClick={() => add(i.menu_item_id, 1)} sx={{ borderRadius: 99, minWidth: 64 }}>Add</Button>}
            </Paper>))}
        </Box>);
    })}
    {count > 0 && (
      <Paper elevation={12} sx={{ position: "fixed", left: 0, right: 0, bottom: 0, p: 2, borderRadius: "18px 18px 0 0" }}>
        <Box sx={{ maxWidth: 560, mx: "auto" }}>
          <Stack direction="row" sx={{ gap: 1, mb: 1.5, flexWrap: "wrap" }}>
            {items.filter((i) => cart[i.menu_item_id]).map((i) => <Chip key={i.menu_item_id} label={`${cart[i.menu_item_id]} × ${i.item_name}`} />)}
          </Stack>
          <Stack direction="row" sx={{ gap: 1.5 }}>
            <TextField size="small" placeholder="Your name (optional)" slotProps={{ htmlInput: { "aria-label": "Your name (optional)" } }} value={name} onChange={(e) => setName(e.target.value)} sx={{ flex: 1 }} />
            <Button variant="contained" size="large" disabled={busy} onClick={send} sx={{ borderRadius: 99, px: 3, whiteSpace: "nowrap" }}>
              {busy ? "Sending…" : `Order ${count} · ${money(total)}`}
            </Button>
          </Stack>
        </Box>
      </Paper>)}
  </>);
}
