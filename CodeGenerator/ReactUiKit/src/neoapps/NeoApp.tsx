import React, { useEffect, useMemo, useRef, useState } from "react";
import createCache from "@emotion/cache";
import { CacheProvider } from "@emotion/react";
import { prefixer } from "stylis";
import rtlPlugin from "stylis-plugin-rtl";
import { BrowserRouter, matchPath, Navigate, Route, Routes, useLocation } from "react-router-dom";
import { Alert, Box, CircularProgress, CssBaseline } from "@mui/material";
import { createTheme, ThemeProvider, getContrastRatio, lighten } from "@mui/material/styles";
import { AppProvider, useApp } from "./AppContext";
import { Customize } from "./admin/Customize";
import { Messages } from "./admin/Messages";
import { Audit } from "./admin/Audit";
import { Members } from "./admin/Members";
import { Roles } from "./admin/Roles";
import { Assistant } from "./ai/Assistant";
import { JobsPage } from "./jobs/JobsPage";
// voice interviews load on first use (audio, editor), so other screens stay light
const InterviewsPage = React.lazy(() => import("./voice/InterviewsPage").then((m) => ({ default: m.InterviewsPage })));
const InterviewScreen = React.lazy(() => import("./voice/InterviewScreen").then((m) => ({ default: m.InterviewScreen })));
const VoiceAdmin = React.lazy(() => import("./voice/VoiceAdmin").then((m) => ({ default: m.VoiceAdmin })));
const SessionView = React.lazy(() => import("./voice/VoiceAdmin").then((m) => ({ default: m.SessionView })));
const QuestionnaireEditor = React.lazy(() => import("./voice/QuestionnaireEditor").then((m) => ({ default: m.QuestionnaireEditor })));
const ChatPage = React.lazy(() => import("./chat/ChatPage").then((m) => ({ default: m.ChatPage })));
const Lazy: React.FC<{ children: React.ReactNode }> = ({ children }) => <React.Suspense fallback={<CircularProgress sx={{ m: 4 }} />}>{children}</React.Suspense>;
import { Dashboard } from "./Dashboard";
import { Login } from "./Login";
import { registerServiceWorker } from "./pwa";
import { LoadingScreen, WakingNotice } from "./Waking";
import { SignatureDialog } from "./SignatureDialog";
import { RecordPage } from "./RecordPage";
import { ResourcePage } from "./ResourcePage";
import { Shell } from "./Shell";
import { SharedLinkPage } from "./SharedLinkPage";
import { JoinPage } from "./JoinPage";
import { PayDonePage } from "./payments";
import { extensions } from "./customExtensions";
import { api } from "./api";
import { t, initialLanguage, matchLanguage, savedLanguage, setAppI18n, setLanguage, useT } from "./i18n";

registerServiceWorker();

// Page translators (Google, Edge) rewrite text nodes React owns, and React then throws when it updates them.
// The app translates itself and opts out (translate="no"); this keeps it working if a translator runs anyway.
if (typeof Node === "function" && Node.prototype && !(Node.prototype as any).__neoappsSafe) {
  const remove = Node.prototype.removeChild;
  Node.prototype.removeChild = function <T extends Node>(this: Node, child: T): T {
    if (child.parentNode !== this) return child;
    return remove.call(this, child) as T;
  };
  const insert = Node.prototype.insertBefore;
  Node.prototype.insertBefore = function <T extends Node>(this: Node, node: T, ref: Node | null): T {
    if (ref && ref.parentNode !== this) return node;
    return insert.call(this, node, ref) as T;
  };
  (Node.prototype as any).__neoappsSafe = true;
}

const caches = {
  ltr: createCache({ key: "mui", prepend: true }),
  rtl: createCache({ key: "muirtl", prepend: true, stylisPlugins: [prefixer, rtlPlugin] }),
};

const FONT_STACKS: Record<string, string> = {
  system: 'system-ui, -apple-system, "Segoe UI", Roboto, "Noto Sans", Helvetica, Arial, sans-serif',
  serif: '"Source Serif 4", Georgia, "Times New Roman", serif',
  rounded: '"Nunito", "Segoe UI", Roboto, sans-serif',
  mono: '"JetBrains Mono", ui-monospace, SFMono-Regular, Menlo, monospace',
};
const GOOGLE_FOR: Record<string, string> = { serif: "Source Serif 4", rounded: "Nunito", mono: "JetBrains Mono" };
/** A font named in ui.config layout.style: a stack for the keywords, else a Google Fonts family (loaded once). */
function fontStack(name?: string): string {
  const fallback = '"Segoe UI", "Noto Sans", Roboto, Helvetica, Arial, sans-serif';
  if (!name || name === "Inter") { loadFont("Inter"); return `"Inter", ${fallback}`; }
  if (FONT_STACKS[name]) { if (GOOGLE_FOR[name]) loadFont(GOOGLE_FOR[name]); return FONT_STACKS[name]; }
  if (!/^[A-Za-z0-9 ]{2,40}$/.test(name)) return `"Inter", ${fallback}`;
  loadFont(name);
  return `"${name}", ${fallback}`;
}
function loadFont(family: string) {
  if (typeof document === "undefined" || document.querySelector(`link[data-font="${family}"]`)) return;
  const l = document.createElement("link");
  l.rel = "stylesheet"; l.dataset.font = family;
  l.href = `https://fonts.googleapis.com/css2?family=${encodeURIComponent(family).replace(/%20/g, "+")}:wght@400;500;600;700;800&display=swap`;
  document.head.appendChild(l);
}

/** In dark mode a dark brand colour is lightened until links and buttons in it stay readable on the dark page. */
function readableOn(color: string, dark: boolean): string {
  if (!dark) return color;
  try { let c = color; for (let i = 0; i < 6 && getContrastRatio(c, "#111827") < 4.5; i++) c = lighten(color, 0.15 * (i + 1)); return c; } catch { return color; }
}

const Themed: React.FC<{ children?: React.ReactNode }> = ({ children }) => {
  const { config } = useApp();
  const { rtl, language } = useT();
  const style = ((config as any).layout?.style || {}) as { mode?: string; font?: string; headingFont?: string; radius?: number; density?: string; background?: string };
  const styleKey = JSON.stringify(style);
  const theme = useMemo(() => {
    const dark = style.mode === "dark";
    const compact = style.density === "compact";
    const body = fontStack(style.font);
    const heading = style.headingFont ? fontStack(style.headingFont) : body;
    const radius = Math.max(0, Math.min(24, style.radius ?? 8));
    const base = createTheme({
      direction: rtl ? "rtl" : "ltr",
      palette: {
        mode: dark ? "dark" : "light", contrastThreshold: 4.5,
        primary: { main: readableOn(config.theme?.primary || (dark ? "#7c9cff" : "#3b5bdb"), dark) },
        secondary: { main: config.theme?.secondary || "#0ca678" },
        background: dark ? { default: "#0b1220", paper: "#111827" } : { default: "#f8f9fb", paper: "#ffffff" },
      },
      shape: { borderRadius: radius },
      spacing: compact ? 6 : 8,
      typography: {
        fontFamily: body, fontSize: compact ? 13 : 14,
        h1: { fontFamily: heading }, h2: { fontFamily: heading }, h3: { fontFamily: heading }, h4: { fontFamily: heading, fontWeight: 700 }, h5: { fontFamily: heading, fontWeight: 700 }, h6: { fontFamily: heading },
        button: { textTransform: "none", fontWeight: 600 },
      },
    });
    return createTheme(base, {
      components: {
        MuiButton: { defaultProps: { disableElevation: true, ...(compact ? { size: "small" } : {}) } },
        ...(compact ? { MuiTextField: { defaultProps: { size: "small" } }, MuiTable: { defaultProps: { size: "small" } }, MuiIconButton: { defaultProps: { size: "small" } } } : {}),
        MuiCssBaseline: { styleOverrides: { ":root": {
          "--neo-primary": base.palette.primary.main, "--neo-primary-dark": base.palette.primary.dark, "--neo-primary-contrast": base.palette.primary.contrastText,
          "--neo-secondary": base.palette.secondary.main, "--neo-paper": base.palette.background.paper,
          "--neo-page-bg": style.background || base.palette.background.default, "--neo-heading-font": heading,
        } } },
        // texts inside MUI components, in the user's language
        MuiTablePagination: { defaultProps: {
          labelRowsPerPage: t("Rows per page:"),
          labelDisplayedRows: ({ from, to, count }: any) => count !== -1 ? t("{from}–{to} of {count}", { from, to, count }) : t("{from}–{to} of more than {to}", { from, to }),
          getItemAriaLabel: (type: string) => (type === "next" ? t("Go to next page") : type === "previous" ? t("Go to previous page") : type === "first" ? t("Go to first page") : t("Go to last page")),
        } },
        MuiAutocomplete: { defaultProps: { noOptionsText: t("No options"), clearText: t("Clear"), openText: t("Open"), closeText: t("Close"), loadingText: t("Loading…") } },
      },
    });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [config.theme?.primary, config.theme?.secondary, rtl, language, styleKey]);
  return <CacheProvider value={rtl ? caches.rtl : caches.ltr}><ThemeProvider theme={theme}><CssBaseline />{children}</ThemeProvider></CacheProvider>;
};

/**
 * Picks the language before anything shows: the signed-in user's saved choice, else this browser's, else the
 * browser languages, else the app default (ui.config "i18n.default"). Children re-mount when the language changes.
 */
const Language: React.FC<{ children?: React.ReactNode }> = ({ children }) => {
  const { config, me } = useApp();
  const { language } = useT();
  const [ready, setReady] = useState(false);
  const i18n = (config as any).i18n;
  const i18nKey = JSON.stringify(i18n ?? null);
  const synced = useRef<number | null>(null);
  useEffect(() => {
    setAppI18n(i18n);
    // ?lang=ar opens the app in that language for this visit only (layout checks, shared links)
    const forced = matchLanguage(new URLSearchParams(window.location.search).get("lang"));
    const mine = matchLanguage(me?.language);
    setLanguage(forced || mine || initialLanguage(), !forced && !!mine).finally(() => setReady(true));
    // a choice made before signing in (on the sign-in page) becomes the user's saved language
    if (me && !me.language && savedLanguage() && synced.current !== me.user_id) {
      synced.current = me.user_id;
      api("PUT", "Access/me/language", { language: savedLanguage() }).catch(() => undefined);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [i18nKey, me?.user_id, me?.language]);
  if (!ready) return null;
  return <React.Fragment key={language}>{children}</React.Fragment>;
};

const AdminOnly: React.FC<{ element: React.JSX.Element }> = ({ element }) => {
  const { me } = useApp();
  return me?.is_admin ? element : <Alert severity="info">{t("Administrators only.")}</Alert>;
};

const AuditorOnly: React.FC<{ element: React.JSX.Element }> = ({ element }) => {
  const { me } = useApp();
  return me?.can_audit ? element : <Alert severity="info">{t("Administrators and auditors only.")}</Alert>;
};

const Routed: React.FC = () => {
  const { loading, me, error, wasSignedIn } = useApp();
  const location = useLocation();
  // pages for visitors without sign-in: shown as they are, no sign-in, no app shell
  // share links (like Google Forms): open without the app shell; "members only" links ask for sign-in on the page
  if (matchPath({ path: "/f/:token", end: true }, location.pathname))
    return <Routes><Route path="/f/:token" element={<SharedLinkPage />} /></Routes>;
  // invite links: choose a username and password, join with the invite's role
  if (matchPath({ path: "/join/:token", end: true }, location.pathname))
    return <Routes><Route path="/join/:token" element={<JoinPage />} /></Routes>;
  const publicRoutes = extensions.publicRoutes || [];
  if (publicRoutes.some((r) => matchPath({ path: r.path, end: true }, location.pathname)))
    return <Routes>{publicRoutes.map((r) => <Route key={r.path} path={r.path} element={r.element} />)}</Routes>;
  // back from the card payment page (ui.config "payments"); custom publicRoutes may replace it
  if (matchPath({ path: "/pay/done", end: true }, location.pathname))
    return <Routes><Route path="/pay/done" element={<PayDonePage />} /></Routes>;
  // not signed in here last time: the sign-in page shows at once, while the server wakes in the background
  if (loading) return wasSignedIn ? <LoadingScreen /> : <><WakingNotice /><Login /></>;
  if (!me) return <><WakingNotice /><Login /></>;
  return (
    <>
      <WakingNotice />
      {error && <Alert severity="error">{error}</Alert>}
      <SignatureDialog />
      <Routes>
        <Route element={<Shell />}>
          <Route path="/" element={<Dashboard />} />
          <Route path="/dashboard" element={<Navigate to="/" replace />} />
          <Route path="/assistant" element={<Assistant />} />
          <Route path="/jobs" element={<JobsPage />} />
          <Route path="/chat" element={<Lazy><ChatPage /></Lazy>} />
          <Route path="/chat/:id" element={<Lazy><ChatPage /></Lazy>} />
          <Route path="/interviews" element={<Lazy><InterviewsPage /></Lazy>} />
          <Route path="/interviews/:id" element={<Lazy><InterviewScreen /></Lazy>} />
          {(extensions.routes || []).map((r) => <Route key={r.path} path={r.path} element={r.element} />)}
          <Route path="/r/:table" element={<ResourcePage />} />
          <Route path="/r/:table/:id" element={<RecordPage />} />
          <Route path="/admin/members" element={<AdminOnly element={<Members />} />} />
          <Route path="/admin/roles" element={<AdminOnly element={<Roles />} />} />
          <Route path="/admin/customize" element={<AdminOnly element={<Customize />} />} />
          <Route path="/admin/messages" element={<AdminOnly element={<Messages />} />} />
          <Route path="/admin/audit" element={<AuditorOnly element={<Audit />} />} />
          <Route path="/admin/interviews" element={<AdminOnly element={<Lazy><VoiceAdmin /></Lazy>} />} />
          <Route path="/admin/interviews/q/:id" element={<AdminOnly element={<Lazy><QuestionnaireEditor /></Lazy>} />} />
          <Route path="/admin/interviews/s/:id" element={<AdminOnly element={<Lazy><SessionView /></Lazy>} />} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Route>
      </Routes>
    </>
  );
};

/** Root of the generated app UI (schema-driven, configured by ui.config.json and the in-app Customize screen). */
export const NeoApp: React.FC = () => (
  <AppProvider>
    <Themed>
      <Language>
        <BrowserRouter>
          <Routed />
        </BrowserRouter>
      </Language>
    </Themed>
  </AppProvider>
);

export default NeoApp;
