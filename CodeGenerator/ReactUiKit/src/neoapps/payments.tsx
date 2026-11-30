import React, { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Alert, Box, Button, Card, CardContent, Chip, Paper, Typography } from "@mui/material";
import CreditCard from "@mui/icons-material/CreditCard";
import { api, publicApi } from "./api";
import { useApp } from "./AppContext";
import { t, tx } from "./i18n";

/**
 * Card payments (ui.config.json "payments", docs/PAYMENTS.md). The app holds no payment key: NeoApps Cloud opens the
 * checkout page on the owner's own Stripe account, and marks the order paid when the payment completes.
 *
 * In custom screens (a storefront):
 *   const pay = usePayments();                       // { online, pickup, testMode }
 *   await startCheckout(orderId);                    // visitors and members: goes to the card payment page
 */

export interface PaymentsStatus { enabled: boolean; online: boolean; pickup: boolean; testMode?: boolean; currency?: string }

let cached: Promise<PaymentsStatus> | null = null;
/** What the store offers: card payment online, pay at pickup, test mode. Cached per page load. */
export function paymentsStatus(): Promise<PaymentsStatus> {
  cached ??= publicApi<PaymentsStatus>("GET", "payments/status").catch(() => ({ enabled: false, online: false, pickup: false }));
  return cached;
}

export function usePayments(): PaymentsStatus | null {
  const [s, setS] = useState<PaymentsStatus | null>(null);
  useEffect(() => { paymentsStatus().then(setS); }, []);
  return s;
}

/** Opens the card payment page for one order (the amount comes from the order in the database). */
export async function startCheckout(orderId: string | number, signedIn = false): Promise<void> {
  const r = signedIn
    ? await api<{ url: string }>("POST", "payments/checkout", { id: String(orderId) })
    : await publicApi<{ url: string }>("POST", "payments/checkout", { id: String(orderId) });
  window.location.href = r.url;
}

/** Record page of the payments table: "Pay by card" while the order is unpaid. */
export const PayButton: React.FC<{ table: string; record: Record<string, any> }> = ({ table, record }) => {
  const { config, tables } = useApp();
  const p = (config as any).payments;
  const s = usePayments();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  if (!p || p.table !== table || !s?.online) return null;
  const state = record[p.status];
  const paidStates = [p.paid || "Paid", p.refunded].filter(Boolean);
  if (paidStates.includes(state) || (Array.isArray(p.payable) && p.payable.length > 0 && !p.payable.includes(state))) return null;
  const id = record[tables[table]?.schema.columns.find((c) => c.isPrimaryKey)?.name || "id"];
  return (
    <>
      <Button variant="contained" startIcon={<CreditCard />} disabled={busy} onClick={async () => {
        setBusy(true); setError(undefined);
        try { await startCheckout(id, true); } catch (e: any) { setError(e.message); setBusy(false); }
      }}>{t("Pay by card")}{s.testMode ? ` (${t("test")})` : ""}</Button>
      {error && <Alert severity="error" sx={{ width: "100%" }}>{error}</Alert>}
    </>
  );
};

/** Dashboard, administrators: whether the store takes card payments, and the button to connect Stripe. */
export const PaymentsCard: React.FC = () => {
  const { config, me } = useApp();
  const [s, setS] = useState<any>();
  useEffect(() => {
    if (!(config as any).payments || !me?.is_admin) return;
    api<any>("GET", "payments/setup").then(setS).catch(() => setS(undefined));
  }, [config, me]);
  if (!s?.enabled || !me?.is_admin) return null;
  const chip = s.online ? <Chip size="small" color={s.testMode ? "warning" : "success"} label={s.testMode ? t("Test mode") : t("Live")} />
    : <Chip size="small" label={t("Not connected")} />;
  return (
    <Card variant="outlined" sx={{ borderRadius: 2, mb: 3 }}>
      <CardContent sx={{ display: "flex", alignItems: "center", gap: 2, flexWrap: "wrap" }}>
        <CreditCard color="action" />
        <Box sx={{ flex: 1, minWidth: 220 }}>
          <Typography sx={{ fontWeight: 600 }}>{t("Card payments")} {chip}</Typography>
          <Typography variant="body2" color="text.secondary">
            {s.online ? t("Customers can pay by card. Money goes to your bank account.")
              : s.cloud === false ? tx(s.message)
              : s.needs ? tx(s.needs)
              : s.pickup ? t("Customers pay at pickup. Connect your bank account to take card payments too (about 5 minutes).")
              : t("Connect your bank account to take card payments (about 5 minutes).")}
          </Typography>
        </Box>
        {s.page && <Button variant={s.online ? "outlined" : "contained"} href={s.page} target="_blank" rel="noopener">{s.online ? t("Manage payments") : t("Set up payments")}</Button>}
      </CardContent>
    </Card>
  );
};

/** /pay/done: where customers land after the card payment page. */
export const PayDonePage: React.FC = () => {
  const { config } = useApp();
  const [params] = useSearchParams();
  const cancelled = params.get("cancelled") === "1";
  const name = tx((config as any)?.appName) || "";
  return (
    <Box sx={{ minHeight: "100vh", display: "grid", placeItems: "center", p: 2 }}>
      <Paper variant="outlined" sx={{ p: 4, maxWidth: 440, borderRadius: 3, textAlign: "center" }}>
        <Typography variant="h5" sx={{ fontWeight: 700, mb: 1 }}>{cancelled ? t("Payment cancelled") : t("Thank you!")}</Typography>
        <Typography color="text.secondary" sx={{ mb: 3 }}>
          {cancelled ? t("Nothing was charged. You can go back and try again.") : t("Your payment went through. You'll get a receipt by email.")}
        </Typography>
        <Button variant="contained" href="/">{name ? t("Back to {app}", { app: name }) : t("Back")}</Button>
      </Paper>
    </Box>
  );
};
