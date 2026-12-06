import React, { useEffect, useMemo, useState } from "react";
import {
  Alert, Box, Button, Chip, FormControlLabel, IconButton, InputAdornment, MenuItem, Paper, Stack, Switch, TextField, Tooltip, Typography,
} from "@mui/material";
import ContentCopy from "@mui/icons-material/ContentCopy";
import { api, apiBase } from "../api";
import { t } from "../i18n";

/**
 * Admin > Sign-in: single sign-on with the company's identity provider (OpenID Connect: Microsoft Entra, Google Workspace,
 * Okta, Auth0, Keycloak...). The admin copies the sign-in address into the provider and pastes back the issuer, client ID and
 * client secret. Optional: allowed email domains, a default role for people signing in for the first time, and "SSO only".
 */
interface Sso {
  enabled: boolean; issuer?: string; client_id?: string; has_secret?: boolean; button_label?: string; allowed_domains?: string;
  default_role_id?: number | null; sso_only?: boolean; linked_members?: number;
}
interface Role { role_id: number; role_name: string; is_admin?: boolean }

const PROVIDERS: { id: string; name: string; issuer: string; label: string; help: string }[] = [
  { id: "entra", name: "Microsoft Entra ID", issuer: "https://login.microsoftonline.com/<tenant id>/v2.0", label: "Sign in with Microsoft",
    help: "Entra admin center > App registrations > New registration. Add the sign-in address below as a Web redirect URI, then create a client secret under Certificates & secrets. The tenant ID and client ID are on the Overview page." },
  { id: "google", name: "Google Workspace", issuer: "https://accounts.google.com", label: "Sign in with Google",
    help: "Google Cloud console > APIs & Services > Credentials > Create OAuth client ID (Web application). Add the sign-in address below as an authorized redirect URI. Set the allowed domain below to your Workspace domain." },
  { id: "okta", name: "Okta", issuer: "https://<your org>.okta.com", label: "Sign in with Okta",
    help: "Okta admin > Applications > Create App Integration > OIDC, Web Application. Add the sign-in address below as a sign-in redirect URI, then assign people or groups to the app." },
  { id: "other", name: "Other (OpenID Connect)", issuer: "https://", label: "Sign in with SSO",
    help: "Any provider that supports OpenID Connect: create a web application with the authorization code flow, add the sign-in address below as its redirect URI, and paste its issuer, client ID and client secret here." },
];

/** Which provider an issuer belongs to, by its host name (never by a substring of the whole address). */
const providerOf = (issuer?: string): string => {
  if (!issuer) return "entra";
  let host = "";
  try { host = new URL(issuer).hostname.toLowerCase(); } catch { return "other"; }
  const isOrUnder = (domain: string) => host === domain || host.endsWith("." + domain);
  if (host === "login.microsoftonline.com") return "entra";
  if (host === "accounts.google.com") return "google";
  if (isOrUnder("okta.com") || isOrUnder("oktapreview.com")) return "okta";
  return "other";
};

export const SignIn: React.FC = () => {
  const [s, setS] = useState<Sso>({ enabled: false });
  const [roles, setRoles] = useState<Role[]>([]);
  const [secret, setSecret] = useState("");
  const [provider, setProvider] = useState("entra");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const [saved, setSaved] = useState<string>();
  const [copied, setCopied] = useState(false);
  const callback = useMemo(() => new URL(apiBase() + "public/sso/callback", window.location.href).toString(), []);
  const p = PROVIDERS.find((x) => x.id === provider) || PROVIDERS[3];

  useEffect(() => {
    api<Sso>("GET", "Access/sso").then((d) => {
      setS(d);
      setProvider(providerOf(d.issuer));
    }).catch((e) => setError(e.message));
    api<any>("GET", "Access/roles").then((d) => setRoles((d?.document || d || []).filter((r: Role) => !r.is_admin && r.role_name.toLowerCase() !== "public"))).catch(() => setRoles([]));
  }, []);

  const set = (patch: Partial<Sso>) => { setS((x) => ({ ...x, ...patch })); setSaved(undefined); };
  const pickProvider = (id: string) => {
    setProvider(id);
    const q = PROVIDERS.find((x) => x.id === id)!;
    set({ issuer: s.issuer && !s.issuer.includes("<") ? s.issuer : q.issuer, button_label: q.label });
  };
  const save = async (enabled: boolean) => {
    setBusy(true); setError(undefined); setSaved(undefined);
    try {
      const d = await api<Sso>("PUT", "Access/sso", { ...s, enabled, client_secret: secret || undefined, default_role_id: s.default_role_id || null });
      setS(d); setSecret("");
      setSaved(enabled ? t("Saved. Single sign-on is on: try it in a private window before switching passwords off.") : t("Saved. Single sign-on is off."));
    } catch (e: any) { setError(e.message); } finally { setBusy(false); }
  };

  return (
    <Box sx={{ maxWidth: 760 }}>
      <Typography variant="h5" sx={{ fontWeight: 700, mb: 0.5 }}>{t("Sign-in")}</Typography>
      <Typography variant="body2" sx={{ color: "text.secondary", mb: 3 }}>
        {t("Let people sign in with the work account they already use. What they may do still comes from Members and Roles.")}
      </Typography>
      <Paper variant="outlined" sx={{ p: 3, borderRadius: 3 }}>
        <Stack spacing={2.5}>
          <Stack direction="row" sx={{ alignItems: "center", justifyContent: "space-between" }}>
            <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>{t("Single sign-on")}</Typography>
            <Chip size="small" color={s.enabled ? "success" : "default"} label={s.enabled ? t("On") : t("Off")} />
          </Stack>
          <TextField select label={t("Provider")} value={provider} onChange={(e) => pickProvider(e.target.value)} fullWidth>
            {PROVIDERS.map((x) => <MenuItem key={x.id} value={x.id}>{x.name}</MenuItem>)}
          </TextField>
          <Alert severity="info" icon={false}>{t(p.help)}</Alert>
          <TextField label={t("Sign-in address (redirect URI)")} value={callback} fullWidth
            slotProps={{ input: { readOnly: true, endAdornment: (
              <InputAdornment position="end">
                <Tooltip title={copied ? t("Copied") : t("Copy")}>
                  <IconButton onClick={() => { navigator.clipboard?.writeText(callback); setCopied(true); setTimeout(() => setCopied(false), 1500); }}><ContentCopy fontSize="small" /></IconButton>
                </Tooltip>
              </InputAdornment>) } }} />
          <TextField label={t("Issuer")} placeholder={p.issuer} value={s.issuer || ""} onChange={(e) => set({ issuer: e.target.value })} fullWidth
            helperText={provider === "entra" ? t("Replace <tenant id> with your directory (tenant) ID.") : undefined} />
          <TextField label={t("Client ID")} value={s.client_id || ""} onChange={(e) => set({ client_id: e.target.value })} fullWidth />
          <TextField label={t("Client secret")} type="password" value={secret} onChange={(e) => { setSecret(e.target.value); setSaved(undefined); }} fullWidth
            autoComplete="new-password" helperText={s.has_secret ? t("Saved and hidden. Leave empty to keep it.") : t("Stored encrypted and never shown again.")} />
          <TextField label={t("Button label")} value={s.button_label || ""} placeholder={p.label} onChange={(e) => set({ button_label: e.target.value })} fullWidth />

          <Typography variant="subtitle2" sx={{ fontWeight: 600, pt: 1 }}>{t("Optional")}</Typography>
          <TextField label={t("Allowed email domains")} placeholder="acme.com, acme.co.uk" value={s.allowed_domains || ""}
            onChange={(e) => set({ allowed_domains: e.target.value })} fullWidth helperText={t("Only these domains may sign in. Empty = any account the provider lets in.")} />
          <TextField select label={t("Role for people signing in for the first time")} value={s.default_role_id || 0}
            onChange={(e) => set({ default_role_id: Number(e.target.value) || null })} fullWidth
            helperText={t("None = only people already in Members (or invited) can sign in.")}>
            <MenuItem value={0}>{t("None: invite people first")}</MenuItem>
            {roles.map((r) => <MenuItem key={r.role_id} value={r.role_id}>{r.role_name}</MenuItem>)}
          </TextField>
          <FormControlLabel control={<Switch checked={!!s.sso_only} onChange={(e) => set({ sso_only: e.target.checked })} />}
            label={<Box><Typography variant="body2">{t("Single sign-on only")}</Typography>
              <Typography variant="caption" sx={{ color: "text.secondary" }}>{t("Hides the password form. Administrators keep their password as a way in if the provider is down.")}</Typography></Box>} />

          {error && <Alert severity="error">{error}</Alert>}
          {saved && <Alert severity="success">{saved}</Alert>}
          <Stack direction="row" spacing={1.5}>
            <Button variant="contained" disabled={busy} onClick={() => save(true)}>{s.enabled ? t("Save") : t("Save and turn on")}</Button>
            {s.enabled && <Button color="inherit" disabled={busy} onClick={() => save(false)}>{t("Turn off")}</Button>}
          </Stack>
          {!!s.linked_members && <Typography variant="caption" sx={{ color: "text.secondary" }}>{t("{n} members have signed in with single sign-on.", { n: s.linked_members })}</Typography>}
        </Stack>
      </Paper>
    </Box>
  );
};
