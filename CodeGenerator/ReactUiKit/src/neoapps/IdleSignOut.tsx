import React, { useEffect, useRef, useState } from "react";
import { Alert, Button, Snackbar } from "@mui/material";
import { api } from "./api";
import { useApp } from "./AppContext";
import { t } from "./i18n";

const ACTIVITY = ["pointerdown", "keydown", "wheel", "touchstart", "scroll"] as const;

/**
 * Health apps (me.idle_minutes): the session lasts that long and is extended while the person works, so an unattended
 * screen signs out by itself. A minute before, a notice offers to stay signed in. The server enforces it too: sessions it
 * issues expire after the same minutes unless renewed (POST /Token/refresh).
 */
export const IdleSignOut: React.FC = () => {
  const { me, logout } = useApp();
  const minutes = (me as any)?.idle_minutes as number | undefined;
  const lastActive = useRef(Date.now());
  const lastRefresh = useRef(Date.now());
  const [warn, setWarn] = useState(false);

  useEffect(() => {
    if (!minutes) return;
    const mark = () => { lastActive.current = Date.now(); };
    ACTIVITY.forEach((e) => window.addEventListener(e, mark, { passive: true }));
    const tick = window.setInterval(() => {
      const idle = Date.now() - lastActive.current, limit = minutes * 60_000;
      if (idle >= limit) {
        window.clearInterval(tick);
        try { sessionStorage.setItem("neoapps:signedOut", "idle"); } catch { /* storage off */ }
        logout();
        return;
      }
      setWarn(idle >= limit - 60_000);
      // active in the last minutes: renew the session before it runs out (at most every 2 minutes)
      if (idle < 60_000 && Date.now() - lastRefresh.current > 120_000) {
        lastRefresh.current = Date.now();
        api("POST", "Token/refresh").catch(() => undefined);
      }
    }, 10_000);
    return () => { window.clearInterval(tick); ACTIVITY.forEach((e) => window.removeEventListener(e, mark)); };
  }, [minutes, logout]);

  if (!minutes) return null;
  return (
    <Snackbar open={warn} anchorOrigin={{ vertical: "bottom", horizontal: "center" }}>
      <Alert severity="warning" variant="filled" action={
        <Button color="inherit" size="small" onClick={() => {
          lastActive.current = Date.now(); lastRefresh.current = Date.now(); setWarn(false);
          api("POST", "Token/refresh").catch(() => undefined);
        }}>{t("Stay signed in")}</Button>}>
        {t("You'll be signed out in a minute for inactivity.")}
      </Alert>
    </Snackbar>
  );
};
