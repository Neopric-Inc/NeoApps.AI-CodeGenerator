// Budget by room, above the dashboard cards: paid and planned spending against each room's budget.
import React, { useEffect, useState } from "react";
import { Box, Paper, Stack, Typography } from "@mui/material";
import { listRecords } from "../neoapps/api";
import { t } from "../neoapps/i18n";

const money = (n: number) => n.toLocaleString(undefined, { style: "currency", currency: "USD", maximumFractionDigits: 0 });
const all = async (tb: string) => { try { return (await listRecords(tb, 1, 1000)).records; } catch { return []; } };

export function RoomBudgets() {
  const [rooms, setRooms] = useState<any[]>([]);
  const [spent, setSpent] = useState<Record<number, number>>({});
  useEffect(() => { (async () => {
    const [r, e] = await Promise.all([all("rooms"), all("expenses")]);
    const s: Record<number, number> = {};
    for (const x of e) if (x.expense_status !== "Planned") s[x.room_id] = (s[x.room_id] || 0) + Number(x.amount || 0);
    setRooms(r); setSpent(s);
  })(); }, []);
  if (!rooms.length) return null;
  return (
    <Paper variant="outlined" sx={{ p: 2.5, mb: 2.5, borderRadius: 3 }}>
      <Typography variant="h6" sx={{ fontWeight: 700, mb: 1.5 }}>{t("Budget by room")}</Typography>
      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "1fr 1fr" }, gap: 2 }}>
        {rooms.map(r => {
          const used = spent[r.room_id] || 0; const budget = Number(r.budget) || 0; const pct = budget ? (used / budget) * 100 : 0;
          const color = pct > 100 ? "#dc2626" : pct > 85 ? "#f59e0b" : "#16a34a";
          return (
            <Box key={r.room_id}>
              <Stack direction="row" sx={{ justifyContent: "space-between", mb: 0.5 }}>
                <Typography sx={{ fontWeight: 600 }}>{r.room_name}</Typography>
                <Typography variant="body2" sx={{ color: pct > 100 ? "#dc2626" : "text.secondary", fontWeight: pct > 100 ? 700 : 400 }}>
                  {pct > 100 ? `${money(used - budget)} ${t("over budget")}` : `${money(budget - used)} ${t("left")}`}</Typography>
              </Stack>
              <Box sx={{ height: 12, borderRadius: 6, bgcolor: "#f1f5f9", overflow: "hidden" }}>
                <Box sx={{ height: "100%", width: `${Math.min(pct, 100)}%`, bgcolor: color, borderRadius: 6, transition: "width .8s" }} />
              </Box>
              <Typography variant="caption" color="text.secondary">{money(used)} {t("spent of")} {money(budget)}</Typography>
            </Box>);
        })}
      </Box>
    </Paper>);
}
