import { Alert, Box, CircularProgress, Fade, Typography } from "@mui/material";
import { t } from "./i18n";
import { useWaking } from "./waking";

/** "Starting up" note while a sleeping serverless app wakes (see waking.ts). */
export function WakingNotice() {
  const on = useWaking();
  return (
    <Fade in={on} unmountOnExit>
      <Alert severity="info" icon={<CircularProgress size={18} />} role="status"
        sx={{ position: "fixed", top: 12, left: "50%", transform: "translateX(-50%)", zIndex: 2000, boxShadow: 3 }}>
        {t("Starting up. This takes a few seconds after a quiet spell.")}
      </Alert>
    </Fade>
  );
}

/** Full-page loading state that says why it's slow when the server is waking. */
export function LoadingScreen() {
  const on = useWaking();
  return (
    <Box sx={{ minHeight: "100vh", display: "grid", placeItems: "center", textAlign: "center" }}>
      <Box>
        <CircularProgress />
        {on && <Typography sx={{ mt: 2 }} color="text.secondary">{t("Starting up. This takes a few seconds after a quiet spell.")}</Typography>}
      </Box>
    </Box>
  );
}
