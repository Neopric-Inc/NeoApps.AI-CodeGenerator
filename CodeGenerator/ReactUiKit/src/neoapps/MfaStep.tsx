import React, { useEffect, useState } from "react";
import { Alert, Box, Button, Stack, TextField, Typography } from "@mui/material";
import QRCode from "qrcode";
import { api } from "./api";
import { copyText, downloadText } from "./clipboard";
import { t } from "./i18n";

/** What the server answers when two-step sign-in comes next (health apps, or people who turned it on). */
export interface MfaChallenge { mfa: "verify" | "setup"; ticket: string }

export const isMfaChallenge = (d: any): d is MfaChallenge => !!d && (d.mfa === "verify" || d.mfa === "setup") && typeof d.ticket === "string";

/**
 * The second sign-in step: set up an authenticator app (QR code or key, then a code; recovery codes shown once), or enter
 * the 6-digit code from it (or a recovery code). Calls onDone once the session cookie is set.
 */
export const MfaStep: React.FC<{ challenge: MfaChallenge; onDone: () => void | Promise<void>; onCancel?: () => void }> = ({ challenge, onDone, onCancel }) => {
  const [setup, setSetup] = useState<{ key: string; uri: string; qr?: string }>();
  const [code, setCode] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const [recovery, setRecovery] = useState<string[]>();
  const [useRecovery, setUseRecovery] = useState(false);
  const [copied, setCopied] = useState<boolean>();

  useEffect(() => {
    if (challenge.mfa !== "setup") return;
    api<any>("POST", "Token/mfa/setup", { ticket: challenge.ticket })
      .then(async (r) => {
        const d = r?.document || r;
        let qr: string | undefined;
        try { qr = await QRCode.toDataURL(d.uri, { margin: 1, width: 200 }); } catch { qr = undefined; }
        setSetup({ key: d.key, uri: d.uri, qr });
      })
      .catch((e) => setError(e.message));
  }, [challenge]);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true); setError(undefined);
    try {
      const r = await api<any>("POST", "Token/mfa", { ticket: challenge.ticket, code: code.trim() });
      const d = r?.document || r;
      if (Array.isArray(d?.recoveryCodes) && d.recoveryCodes.length) setRecovery(d.recoveryCodes);
      else await onDone();
    } catch (err: any) { setError(err.message); setCode(""); } finally { setBusy(false); }
  };

  if (recovery)
    return (
      <Box>
        <Typography variant="h6" sx={{ fontWeight: 700, mb: 1 }}>{t("Save your recovery codes")}</Typography>
        <Typography variant="body2" sx={{ color: "text.secondary", mb: 2 }}>
          {t("If you lose your phone, each of these codes signs you in once. Keep them somewhere safe: they won't be shown again.")}
        </Typography>
        <Box sx={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 1, fontFamily: "monospace", fontSize: 15, p: 2, borderRadius: 2, bgcolor: "action.hover", mb: 2 }}>
          {recovery.map((c) => <span key={c}>{c}</span>)}
        </Box>
        {copied === false && <Alert severity="warning" sx={{ mb: 1.5 }}>{t("Couldn't copy. Use Download, or write the codes down.")}</Alert>}
        <Stack direction="row" spacing={1}>
          <Button variant="outlined" onClick={async () => { const ok = await copyText(recovery.join("\n")); setCopied(ok); setTimeout(() => setCopied(undefined), 2500); }}>
            {copied ? t("Copied") : t("Copy")}
          </Button>
          <Button variant="outlined" onClick={() => downloadText("recovery-codes.txt", recovery.join("\n") + "\n")}>{t("Download")}</Button>
          <Button variant="contained" sx={{ flex: 1 }} onClick={() => onDone()}>{t("I've saved them")}</Button>
        </Stack>
      </Box>
    );

  return (
    <Box component="form" onSubmit={submit}>
      <Typography variant="h6" sx={{ fontWeight: 700, mb: 1 }}>{challenge.mfa === "setup" ? t("Set up two-step sign-in") : t("Two-step sign-in")}</Typography>
      {challenge.mfa === "setup" ? (
        <>
          <Typography variant="body2" sx={{ color: "text.secondary", mb: 2 }}>
            {t("This app protects health data. Scan the code with an authenticator app (Microsoft Authenticator, Google Authenticator, 1Password...), then enter the 6-digit code it shows.")}
          </Typography>
          {setup?.qr && <Box component="img" src={setup.qr} alt={t("QR code for your authenticator app")} sx={{ display: "block", mx: "auto", mb: 1.5, width: 200, height: 200, borderRadius: 1, bgcolor: "#fff" }} />}
          {setup && (
            <Typography variant="caption" sx={{ display: "block", textAlign: "center", color: "text.secondary", mb: 2 }}>
              {t("Can't scan? Enter this key:")} <Box component="span" sx={{ fontFamily: "monospace", fontWeight: 600, wordBreak: "break-all" }}>{setup.key.replace(/(.{4})/g, "$1 ").trim()}</Box>
              {" · "}<a href={setup.uri}>{t("Open in authenticator app")}</a>
            </Typography>
          )}
        </>
      ) : (
        <Typography variant="body2" sx={{ color: "text.secondary", mb: 2 }}>
          {useRecovery ? t("Enter one of your recovery codes.") : t("Enter the 6-digit code from your authenticator app.")}
        </Typography>
      )}
      <TextField
        autoFocus fullWidth label={useRecovery ? t("Recovery code") : t("Code")} value={code} onChange={(e) => setCode(e.target.value)}
        slotProps={{ htmlInput: useRecovery ? { autoComplete: "off" } : { inputMode: "numeric", autoComplete: "one-time-code", maxLength: 6, pattern: "[0-9]*" } }}
      />
      {error && <Alert severity="error" sx={{ mt: 1.5 }}>{error}</Alert>}
      <Button type="submit" variant="contained" fullWidth size="large" sx={{ mt: 2 }} disabled={busy || (!useRecovery && code.trim().length !== 6)}>
        {challenge.mfa === "setup" ? t("Turn on and sign in") : t("Sign in")}
      </Button>
      <Stack direction="row" sx={{ justifyContent: "space-between", mt: 1 }}>
        {challenge.mfa === "verify"
          ? <Button size="small" onClick={() => { setUseRecovery((x) => !x); setCode(""); setError(undefined); }}>{useRecovery ? t("Use the app code") : t("Use a recovery code")}</Button>
          : <span />}
        {onCancel && <Button size="small" color="inherit" onClick={onCancel}>{t("Cancel")}</Button>}
      </Stack>
      {challenge.mfa === "verify" && (
        <Typography variant="caption" sx={{ display: "block", color: "text.secondary", mt: 1 }}>{t("Lost your phone and codes? An administrator can reset two-step sign-in for you.")}</Typography>
      )}
    </Box>
  );
};
