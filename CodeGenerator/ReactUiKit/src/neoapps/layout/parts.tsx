import React, { useContext, useEffect, useMemo, useRef, useState } from "react";
import { NavLink, useLocation, useNavigate } from "react-router-dom";
import {
  Avatar, BottomNavigation, BottomNavigationAction, Box, Chip, Dialog, Divider, Drawer, IconButton, InputBase, Link, List,
  ListItemButton, ListItemIcon, ListItemText, ListSubheader, Menu, MenuItem, Paper, Tooltip, Typography,
} from "@mui/material";
import MenuIcon from "@mui/icons-material/Menu";
import SearchIcon from "@mui/icons-material/Search";
import CloseIcon from "@mui/icons-material/Close";
import MoreHoriz from "@mui/icons-material/MoreHoriz";
import X from "@mui/icons-material/X";
import LinkedIn from "@mui/icons-material/LinkedIn";
import Facebook from "@mui/icons-material/Facebook";
import Instagram from "@mui/icons-material/Instagram";
import YouTube from "@mui/icons-material/YouTube";
import GitHub from "@mui/icons-material/GitHub";
import MailOutline from "@mui/icons-material/MailOutlined";
import { useApp } from "../AppContext";
import { Icon } from "../icons";
import { NotificationBell } from "../NotificationBell";
import { LanguagePicker } from "../i18n/LanguagePicker";
import { isRtl, t, tn, tx } from "../i18n";
import { LayoutConfig, LayoutLink, NavItem, NavSection } from "./types";
import { useMenuPages } from "./menuPages";

export interface LayoutState {
  nav: NavSection[];
  config: LayoutConfig;
  appName: string;
  active?: string;
  mobile: boolean;
  drawer: boolean;
  setDrawer: (open: boolean) => void;
}
export const LayoutContext = React.createContext<LayoutState | null>(null);
export const useLayout = () => useContext(LayoutContext)!;

/** The one menu link for this page: the longest link that is the path or a parent of it ("/r/tasks" for "/r/tasks/7"). */
const activeLink = (pathname: string, links: string[]) =>
  links.filter((to) => (to === "/" ? pathname === "/" : pathname === to || pathname.startsWith(to + "/"))).sort((a, b) => b.length - a.length)[0];

/** The menu for this person: main (dashboard, pages not in a group), the plan's groups, administration. */
export function useNavModel(): { nav: NavSection[]; active?: string } {
  const { config, menu, tables, me } = useApp();
  const { pathname } = useLocation();
  const hidden = new Set(config.hiddenPages || []);
  const pages = useMenuPages().filter((p) => !hidden.has(p.to));
  return useMemo(() => {
    const grouped = new Set(menu.flatMap((g) => g.items.filter((i) => i.startsWith("/"))));
    const raw: { id: string; title?: string; items: { to: string; icon: string; label: string }[] }[] = [];
    const resolve = (i: string) => {
      if (!i.startsWith("/")) return tables[i] ? { to: `/r/${i}`, icon: tables[i].icon, label: tables[i].label } : null;
      return pages.find((p) => p.to === i) || null;
    };
    raw.push({ id: "main", items: [{ to: "/", icon: "dashboard", label: t("Dashboard") }, ...pages.filter((p) => !grouped.has(p.to))] });
    for (const g of menu) {
      const items = g.items.map(resolve).filter(Boolean) as { to: string; icon: string; label: string }[];
      if (items.length) raw.push({ id: g.group, title: tx(g.group), items });
    }
    if (me?.is_admin)
      raw.push({ id: "admin", title: t("Administration"), items: [
        { to: "/admin/members", icon: "group_add", label: t("Members") },
        { to: "/admin/roles", icon: "security", label: t("Roles & permissions") },
        { to: "/admin/customize", icon: "palette", label: t("Customize UI") },
        ...((config as any)?.messaging ? [{ to: "/admin/messages", icon: "chat", label: t("Messages") }] : []),
        ...((config as any)?.voice !== false ? [{ to: "/admin/interviews", icon: "voice", label: t("Interviews") }] : []),
      ] });
    // health data safeguards: the access log, for administrators and the read-only Auditor role
    if (me?.can_audit) {
      const audit = { to: "/admin/audit", icon: "security", label: t("Access log") };
      const admin = raw.find((s) => s.id === "admin");
      if (admin) admin.items.push(audit); else raw.push({ id: "admin", title: t("Administration"), items: [audit] });
    }
    const active = activeLink(pathname, raw.flatMap((s) => s.items.map((i) => i.to)));
    const nav = raw.map((s) => ({ ...s, items: s.items.map((i) => ({ ...i, active: i.to === active })) }));
    return { nav, active };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [menu, tables, me, pathname, JSON.stringify(pages), config.hiddenPages, (config as any)?.messaging]);
}

const initials = (name: string) => name.replace(/[^\p{L}\p{N} ]/gu, "").split(/\s+/).filter(Boolean).map((w) => w[0]).join("").slice(0, 2).toUpperCase() || "A";

export const Brand: React.FC<{ compact?: boolean; color?: string }> = ({ compact, color }) => {
  const { config, appName } = useLayout();
  const b = config.brand || {};
  const dark = (config.style?.mode === "dark");
  const logo = (dark && b.logoDark) || b.logo;
  return (
    <Box component={NavLink as any} to="/" data-neoapps="brand" aria-label={appName}
      sx={{ display: "flex", alignItems: "center", gap: 1.25, color: color || "inherit", textDecoration: "none", minWidth: 0 }}>
      {logo
        ? <Box component="img" src={logo} alt="" sx={{ height: 32, maxWidth: compact ? 40 : 160, objectFit: "contain", flexShrink: 0 }} />
        : <Box sx={{ width: 32, height: 32, borderRadius: 1.5, bgcolor: "primary.main", color: "primary.contrastText", display: "grid", placeItems: "center", fontWeight: 800, fontSize: 13, flexShrink: 0 }}>{initials(appName)}</Box>}
      {!compact && !b.hideName && (
        <Box sx={{ minWidth: 0 }}>
          <Typography noWrap sx={{ fontWeight: 700, lineHeight: 1.2, fontFamily: "var(--neo-heading-font)" }}>{appName}</Typography>
          {b.tagline && <Typography noWrap variant="caption" sx={{ display: "block", opacity: 0.75, lineHeight: 1.2 }}>{tx(b.tagline)}</Typography>}
        </Box>
      )}
    </Box>
  );
};

export const AccountMenu: React.FC = () => {
  const { me, logout } = useApp();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  if (!me) return null;
  return (
    <>
      <IconButton onClick={(e) => setAnchor(e.currentTarget)} size="small" aria-label={t("Account")} data-neoapps="account">
        <Avatar sx={{ width: 32, height: 32, fontSize: 14, bgcolor: "primary.main", color: "primary.contrastText" }}>{me.username.slice(0, 1).toUpperCase()}</Avatar>
      </IconButton>
      <Menu anchorEl={anchor} open={!!anchor} onClose={() => setAnchor(null)} anchorOrigin={{ vertical: "bottom", horizontal: "right" }} transformOrigin={{ vertical: "top", horizontal: "right" }}>
        <MenuItem disabled><Typography variant="body2">{tn("Signed in as {name}", { name: <b>{me.username}</b> })}</Typography></MenuItem>
        <MenuItem disabled><Typography variant="body2">{tx(me.role_name) || t("Member")}</Typography></MenuItem>
        <Divider />
        <MenuItem onClick={() => { setAnchor(null); logout(); }}>{t("Sign out")}</MenuItem>
      </Menu>
    </>
  );
};

const ChatRuntime = React.lazy(() => import("../chat/CallOverlay").then((m) => ({ default: m.ChatRuntime })));

export const HeaderActions: React.FC<{ color?: string }> = ({ color }) => {
  const { me, config: appConfig } = useApp();
  const { config, mobile } = useLayout();
  const navigate = useNavigate();
  if (!me) return null;
  return (
    <Box data-neoapps="header-actions" sx={{ display: "flex", alignItems: "center", gap: 0.5, color: color || "inherit", "& .MuiIconButton-root": { color: "inherit" } }}>
      {!mobile && (config.header?.actions || []).map((a) => (
        <Chip key={a.href} clickable onClick={() => go(a.href, navigate)} label={tx(a.label)} icon={a.icon ? <Icon name={a.icon} /> : undefined}
          sx={{ mr: 0.5, fontWeight: 600, bgcolor: "secondary.main", color: "secondary.contrastText", "& .MuiChip-icon": { color: "inherit" } }} />
      ))}
      <Box data-neoapps="language"><LanguagePicker signedIn compact /></Box>
      {(appConfig as any).chat && <Box data-neoapps="chat"><React.Suspense fallback={null}><ChatRuntime /></React.Suspense></Box>}
      <Box data-neoapps="notifications"><NotificationBell /></Box>
      {!mobile && <Chip size="small" label={tx(me.role_name) || t("Member")} variant="outlined" sx={{ mx: 0.75, color: "inherit", borderColor: "currentColor", opacity: 0.85 }} />}
      <AccountMenu />
    </Box>
  );
};

const go = (href: string, navigate: (to: string) => void) => {
  if (/^https?:\/\//.test(href) || href.startsWith("mailto:")) window.open(href, "_blank", "noopener");
  else navigate(href);
};

/** Jump to any page this person can open (Ctrl/Cmd+K). */
export const Search: React.FC<{ variant?: "box" | "icon"; color?: string }> = ({ variant = "box", color }) => {
  const { nav } = useLayout();
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  const [q, setQ] = useState("");
  const [sel, setSel] = useState(0);
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") { e.preventDefault(); setOpen(true); } };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);
  const items = nav.flatMap((s) => s.items.map((i) => ({ ...i, section: s.title })));
  const found = items.filter((i) => !q.trim() || `${i.label} ${i.section || ""}`.toLowerCase().includes(q.trim().toLowerCase())).slice(0, 12);
  const pick = (i?: NavItem) => { if (!i) return; setOpen(false); setQ(""); navigate(i.to); };
  const isMac = typeof navigator !== "undefined" && /Mac|iPhone|iPad/.test(navigator.platform);
  return (
    <>
      {variant === "icon"
        ? <IconButton aria-label={t("Search")} onClick={() => setOpen(true)} sx={{ color: color || "inherit" }} data-neoapps="search"><SearchIcon /></IconButton>
        : (
          <Box component="button" type="button" onClick={() => setOpen(true)} data-neoapps="search"
            sx={{ display: "flex", alignItems: "center", gap: 1, px: 1.5, height: 36, minWidth: 200, maxWidth: 320, flex: "0 1 280px", borderRadius: 2, cursor: "pointer",
              border: 1, borderColor: "currentColor", bgcolor: "transparent", color: color || "inherit", opacity: 0.85, font: "inherit", textAlign: "left", "&:hover": { opacity: 1 } }}>
            <SearchIcon fontSize="small" />
            <Typography variant="body2" sx={{ flex: 1 }} noWrap>{t("Jump to…")}</Typography>
            <Typography variant="caption" sx={{ opacity: 0.8 }}>{isMac ? "⌘K" : "Ctrl K"}</Typography>
          </Box>
        )}
      <Dialog open={open} onClose={() => setOpen(false)} fullWidth maxWidth="sm" slotProps={{ paper: { sx: { position: "fixed", top: "12vh", m: 1 } } }}>
        <Box sx={{ display: "flex", alignItems: "center", gap: 1, px: 2, py: 1.25, borderBottom: 1, borderColor: "divider" }}>
          <SearchIcon color="action" />
          <InputBase autoFocus fullWidth placeholder={t("Jump to a page…")} value={q} inputProps={{ "aria-label": t("Jump to a page…") }}
            onChange={(e) => { setQ(e.target.value); setSel(0); }}
            onKeyDown={(e) => {
              if (e.key === "ArrowDown") { e.preventDefault(); setSel((s) => Math.min(s + 1, found.length - 1)); }
              if (e.key === "ArrowUp") { e.preventDefault(); setSel((s) => Math.max(s - 1, 0)); }
              if (e.key === "Enter") pick(found[sel]);
            }} />
          <IconButton size="small" onClick={() => setOpen(false)} aria-label={t("Close")}><CloseIcon fontSize="small" /></IconButton>
        </Box>
        <List dense sx={{ maxHeight: "50vh", overflowY: "auto" }}>
          {found.map((i, n) => (
            <ListItemButton key={i.to} selected={n === sel} onMouseEnter={() => setSel(n)} onClick={() => pick(i)}>
              <ListItemIcon sx={{ minWidth: 34 }}><Icon name={i.icon} /></ListItemIcon>
              <ListItemText primary={i.label} secondary={i.section} />
            </ListItemButton>
          ))}
          {found.length === 0 && <Typography sx={{ p: 2, color: "text.secondary" }}>{t("Nothing matches.")}</Typography>}
        </List>
      </Dialog>
    </>
  );
};

const TONE: Record<string, { bg: string; fg: string }> = {
  info: { bg: "#e7f0ff", fg: "#0b3a8c" }, warning: { bg: "#fff4d6", fg: "#6b4400" }, success: { bg: "#e3f7ea", fg: "#0d5b2b" }, brand: { bg: "", fg: "" },
};
export const Announcement: React.FC = () => {
  const { config } = useLayout();
  const navigate = useNavigate();
  const a = config.announcement;
  const key = "neoapps.announcement." + (a?.text || "");
  const [hidden, setHidden] = useState(() => { try { return !!a?.dismissible && localStorage.getItem(key) === "1"; } catch { return false; } });
  if (!a?.text || hidden) return null;
  const tone = TONE[a.tone || "brand"] || TONE.brand;
  const rtl = isRtl();
  const link = typeof a.link === "string" ? { label: "", href: a.link } : a.link;
  return (
    <Box data-neoapps="announcement" role="status"
      sx={{ px: 2, py: 0.75, display: "flex", alignItems: "center", justifyContent: "center", gap: 1.5, fontSize: 14, textAlign: "center",
        bgcolor: tone.bg || "primary.dark", color: tone.fg || "primary.contrastText" }}>
      <span>{tx(a.text)}</span>
      {link && <Link component="button" onClick={() => go(link.href, navigate)} sx={{ color: "inherit", fontWeight: 700, textDecorationColor: "currentColor", minHeight: 32, px: 0.5, whiteSpace: "nowrap" }}>{tx(link.label || "Learn more")} <Box component="span" aria-hidden sx={{ display: "inline-block", transform: rtl ? "scaleX(-1)" : undefined }}>→</Box></Link>}
      {a.dismissible && (
        <IconButton aria-label={t("Dismiss")} sx={{ color: "inherit", ml: 1, p: 0.75 }} onClick={() => { setHidden(true); try { localStorage.setItem(key, "1"); } catch { /* private mode */ } }}>
          <CloseIcon fontSize="small" />
        </IconButton>
      )}
    </Box>
  );
};

const SOCIAL: Record<string, React.ElementType> = { x: X, twitter: X, linkedin: LinkedIn, facebook: Facebook, instagram: Instagram, youtube: YouTube, github: GitHub, mail: MailOutline, email: MailOutline };
const FooterLink: React.FC<{ l: LayoutLink }> = ({ l }) => {
  const navigate = useNavigate();
  const external = /^https?:\/\//.test(l.href) || l.href.startsWith("mailto:");
  return external
    ? <Link href={l.href} target={l.href.startsWith("mailto:") ? undefined : "_blank"} rel="noopener noreferrer" underline="hover" color="inherit">{tx(l.label)}</Link>
    : <Link component="button" onClick={() => navigate(l.href)} underline="hover" color="inherit" sx={{ font: "inherit", textAlign: "inherit" }}>{tx(l.label)}</Link>;
};
/** The line every generated app carries at the foot of its pages (app, visitor pages, sign-in). */
export const Credit: React.FC<{ sx?: any }> = ({ sx }) => (
  <Box data-neoapps="credit" sx={{ fontSize: 12, color: "text.secondary", textAlign: "center", py: 1.5, px: 2, ...sx }}>
    Built by <Link href="https://neoapps.ai" target="_blank" rel="noopener" underline="hover" color="inherit" sx={{ fontWeight: 600 }}>NeoApps.AI</Link>
    {" · A Neopric Inc. product by Kaival Patel, Canada"}
  </Box>
);

export const Footer: React.FC = () => {
  const { config, appName } = useLayout();
  const f = config.footer;
  if (!f) return <Box component="footer" data-neoapps="footer" sx={{ mt: "auto" }}><Credit /></Box>;
  return (
    <Box component="footer" data-neoapps="footer" sx={{ mt: "auto", borderTop: 1, borderColor: "divider", bgcolor: "background.paper", color: "text.secondary", px: { xs: 2, md: 4 }, py: 3, fontSize: 14 }}>
      {f.columns?.length ? (
        <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr 1fr", md: `repeat(${Math.min(f.columns.length, 5)}, 1fr)` }, gap: 3, mb: 3 }}>
          {f.columns.map((c) => (
            <Box key={c.title}>
              <Typography variant="subtitle2" sx={{ color: "text.primary", fontWeight: 700, mb: 1 }}>{tx(c.title)}</Typography>
              <Box sx={{ display: "flex", flexDirection: "column", gap: 0.75, alignItems: "flex-start" }}>{c.links.map((l) => <FooterLink key={l.href + l.label} l={l} />)}</Box>
            </Box>
          ))}
        </Box>
      ) : null}
      <Box sx={{ display: "flex", flexWrap: "wrap", alignItems: "center", gap: 2, justifyContent: "space-between" }}>
        <span>{tx(f.text || "") || `© ${new Date().getFullYear()} ${appName}`}</span>
        <Box sx={{ display: "flex", flexWrap: "wrap", gap: 2, alignItems: "center" }}>
          {(f.links || []).map((l) => <FooterLink key={l.href + l.label} l={l} />)}
          {(f.social || []).map((s) => {
            const I = SOCIAL[(s.icon || s.label).toLowerCase()] || MailOutline;
            return <IconButton key={s.href} size="small" component="a" href={s.href} target="_blank" rel="noopener noreferrer" aria-label={tx(s.label)} sx={{ color: "inherit" }}><I fontSize="small" /></IconButton>;
          })}
        </Box>
      </Box>
      <Credit sx={{ pb: 0, pt: 2.5 }} />
    </Box>
  );
};

const SECTION_HEAD = { lineHeight: "32px", fontSize: 11, textTransform: "uppercase" as const, letterSpacing: 0.6, bgcolor: "transparent", color: "inherit", opacity: 0.7 };

/** The menu as a vertical list (sidebar, drawer). `collapsed`: icons only with tooltips (rail). */
export const SideNav: React.FC<{ sections?: NavSection[]; collapsed?: boolean; onNavigate?: () => void }> = ({ sections, collapsed, onNavigate }) => {
  const { nav, setDrawer } = useLayout();
  const done = () => { setDrawer(false); onNavigate?.(); };
  return (
    <Box data-neoapps="nav" component="nav" aria-label={t("Main menu")} sx={{ py: 1 }}>
      {(sections || nav).map((s) => (
        <List key={s.id} dense disablePadding sx={{ mb: 0.5 }}
          subheader={s.title && !collapsed ? <ListSubheader sx={SECTION_HEAD}>{s.title}</ListSubheader> : undefined}>
          {collapsed && s.title && <Divider sx={{ my: 0.75, mx: 1.5, borderColor: "currentColor", opacity: 0.15 }} />}
          {s.items.map((i) => {
            const btn = (
              <ListItemButton key={i.to} component={NavLink as any} to={i.to} end={i.to === "/"} selected={i.active} onClick={done} aria-current={i.active ? "page" : undefined}
                aria-label={collapsed ? i.label : undefined}
                sx={{ borderRadius: 1.5, mx: 1, my: 0.25, py: 0.75, minHeight: 40, justifyContent: collapsed ? "center" : "flex-start", color: "inherit",
                  "&.Mui-selected": { bgcolor: "primary.main", color: "primary.contrastText", "& .MuiListItemIcon-root": { color: "inherit" }, "&:hover": { bgcolor: "primary.dark" } } }}>
                <ListItemIcon sx={{ minWidth: collapsed ? 0 : 34, color: "inherit", opacity: i.active ? 1 : 0.85 }}><Icon name={i.icon} /></ListItemIcon>
                {!collapsed && <ListItemText primary={i.label} slotProps={{ primary: { noWrap: true, sx: { fontSize: 14, fontWeight: i.active ? 600 : 500 } } }} />}
              </ListItemButton>
            );
            return collapsed ? <Tooltip key={i.to} title={i.label} placement="right">{btn}</Tooltip> : btn;
          })}
        </List>
      ))}
    </Box>
  );
};

/** On phones: the menu button (drawer) or, with layout.mobile.nav "bottom", a tab bar with More. */
export const MobileNav: React.FC = () => {
  const { nav, config, drawer, setDrawer, mobile } = useLayout();
  const navigate = useNavigate();
  if (!mobile) return null;
  const all = nav.flatMap((s) => s.items);
  if (config.mobile?.nav === "bottom") {
    const wanted = config.mobile.tabs?.length ? config.mobile.tabs : all.slice(0, 4).map((i) => i.to);
    const tabs = wanted.map((to) => all.find((i) => i.to === to)).filter(Boolean).slice(0, 4) as NavItem[];
    const current = tabs.find((x) => x.active)?.to ?? (drawer ? "more" : false);
    return (
      <>
        <Paper data-neoapps="bottom-nav" elevation={8} sx={{ position: "fixed", left: 0, right: 0, bottom: 0, zIndex: (th) => th.zIndex.appBar, pb: "env(safe-area-inset-bottom)" }}>
          <BottomNavigation showLabels value={current} onChange={(_, v) => (v === "more" ? setDrawer(true) : navigate(v))}>
            {tabs.map((x) => <BottomNavigationAction key={x.to} value={x.to} label={x.label} icon={<Icon name={x.icon} />} sx={{ minWidth: 0, "& .MuiBottomNavigationAction-label": { fontSize: 11, whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis", maxWidth: "100%" } }} />)}
            <BottomNavigationAction value="more" label={t("More")} icon={<MoreHoriz />} data-neoapps="nav-toggle" />
          </BottomNavigation>
        </Paper>
        <MenuDrawer />
      </>
    );
  }
  return (
    <>
      <IconButton edge="start" onClick={() => setDrawer(true)} aria-label={t("Open menu")} data-neoapps="nav-toggle" sx={{ color: "inherit", mr: 0.5 }}><MenuIcon /></IconButton>
      <MenuDrawer />
    </>
  );
};

const MenuDrawer: React.FC = () => {
  const { drawer, setDrawer, config } = useLayout();
  const s = sidebarColors(config);
  return (
    <Drawer open={drawer} onClose={() => setDrawer(false)} slotProps={{ paper: { sx: { width: 288, maxWidth: "85vw", bgcolor: s.bg, color: s.fg } } }}>
      <Box sx={{ display: "flex", alignItems: "center", justifyContent: "space-between", px: 2, minHeight: 64 }}>
        <Brand />
        <IconButton onClick={() => setDrawer(false)} aria-label={t("Close menu")} sx={{ color: "inherit" }}><CloseIcon /></IconButton>
      </Box>
      <Divider sx={{ borderColor: "currentColor", opacity: 0.15 }} />
      <Box sx={{ px: 1.5, pt: 1.5 }}><Search /></Box>
      <SideNav />
    </Drawer>
  );
};

/** Colours of the header and sidebar styles (also used by custom layouts through the theme). */
export function headerColors(c: LayoutConfig): { bg: string; fg: string; border: boolean; blur?: boolean } {
  switch (c.header?.style) {
    case "dark": return { bg: "#111827", fg: "#f9fafb", border: false };
    case "primary": return { bg: "var(--neo-primary)", fg: "var(--neo-primary-contrast)", border: false };
    case "gradient": return { bg: "linear-gradient(100deg, var(--neo-primary-dark) 0%, var(--neo-primary) 100%)", fg: "var(--neo-primary-contrast)", border: false };
    case "glass": return { bg: c.style?.mode === "dark" ? "rgba(17,24,39,0.72)" : "rgba(255,255,255,0.72)", fg: "inherit", border: true, blur: true };
    default: return { bg: "var(--neo-paper)", fg: "inherit", border: true };
  }
}
export function sidebarColors(c: LayoutConfig): { bg: string; fg: string } {
  switch (c.sidebar?.style) {
    case "dark": return { bg: "#0f172a", fg: "#e2e8f0" };
    case "primary": return { bg: "var(--neo-primary-dark)", fg: "#ffffff" };
    default: return { bg: "var(--neo-paper)", fg: "inherit" };
  }
}

export const useRefWidth = () => {
  const ref = useRef<HTMLDivElement>(null);
  const [w, setW] = useState(0);
  useEffect(() => {
    if (!ref.current) return;
    const ro = new ResizeObserver(([e]) => setW(e.contentRect.width));
    ro.observe(ref.current);
    return () => ro.disconnect();
  }, []);
  return [ref, w] as const;
};
