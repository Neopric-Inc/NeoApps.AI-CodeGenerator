import React, { useMemo, useState } from "react";
import { NavLink, useNavigate } from "react-router-dom";
import { Box, Button, Divider, IconButton, Menu, MenuItem, Paper, Popper, Tooltip, Typography, ClickAwayListener, Grow } from "@mui/material";
import ExpandMore from "@mui/icons-material/ExpandMore";
import ChevronLeft from "@mui/icons-material/ChevronLeft";
import ChevronRight from "@mui/icons-material/ChevronRight";
import { Icon } from "../icons";
import { t } from "../i18n";
import { LayoutProps, NavItem, NavSection } from "./types";
import { headerColors, sidebarColors, useLayout, useRefWidth } from "./parts";

const contentMax = (w?: string) => (w === "boxed" ? 1200 : w === "wide" ? 1440 : "none");

/** The top bar every preset uses: announcement, then a header with whatever goes left / middle / right. */
const TopBar: React.FC<{ p: LayoutProps; left?: React.ReactNode; middle?: React.ReactNode; offsetLeft?: number | string }> = ({ p, left, middle, offsetLeft }) => {
  const h = headerColors(p.config);
  const sticky = p.config.header?.sticky !== false;
  const { Announcement, HeaderActions, Search, MobileNav } = p.parts;
  const height = Math.min(96, Math.max(56, p.config.header?.height || 64));
  return (
    <Box data-neoapps="header" component="header" sx={{ position: sticky ? "sticky" : "relative", top: 0, zIndex: (th) => th.zIndex.appBar, ml: offsetLeft }}>
      <Announcement />
      <Box sx={{ height, display: "flex", alignItems: "center", gap: { xs: 1, md: 2 }, px: { xs: 1.5, md: 2.5 }, background: h.bg, color: h.fg,
        borderBottom: h.border ? 1 : 0, borderColor: "divider", backdropFilter: h.blur ? "saturate(180%) blur(14px)" : undefined, boxShadow: h.border ? undefined : "0 1px 0 rgba(0,0,0,.08)" }}>
        {p.mobile && p.config.mobile?.nav !== "bottom" && <MobileNav />}
        {left}
        <Box sx={{ flex: 1, minWidth: 0, display: "flex", alignItems: "center", alignSelf: "stretch" }}>{middle}</Box>
        {p.config.header?.search !== false && <Search variant={p.mobile || middle ? "icon" : "box"} />}
        <HeaderActions />
      </Box>
    </Box>
  );
};

const Main: React.FC<{ p: LayoutProps }> = ({ p }) => {
  const bottom = p.mobile && p.config.mobile?.nav === "bottom";
  return (
    <Box sx={{ flex: 1, minWidth: 0, display: "flex", flexDirection: "column" }}>
      <Box component="main" data-neoapps="content" id="main" sx={{ flex: 1, width: "100%", maxWidth: contentMax(p.config.content?.width), mx: "auto", p: { xs: 2, md: 3 }, pb: bottom ? 10 : undefined }}>
        {p.content}
      </Box>
      <Box sx={{ pb: bottom ? 7 : 0 }}><p.parts.Footer /></Box>
      {bottom && <p.parts.MobileNav />}
    </Box>
  );
};

const SkipLink = () => (
  <Box component="a" href="#main" sx={{ position: "absolute", left: -9999, top: 8, zIndex: 2000, bgcolor: "background.paper", px: 2, py: 1, borderRadius: 1, "&:focus": { left: 8 } }}>
    {t("Skip to content")}
  </Box>
);

/** Classic app: menu in a left sidebar (collapsible to icons). */
export const SidebarLayout: React.FC<LayoutProps> = (p) => {
  const s = sidebarColors(p.config);
  const wide = Math.min(320, Math.max(200, p.config.sidebar?.width || 248));
  const [collapsed, setCollapsed] = useState(() => { try { return localStorage.getItem("neoapps.sidebar.collapsed") === "1"; } catch { return false; } });
  const w = p.mobile ? 0 : collapsed ? 72 : wide;
  const toggle = () => { setCollapsed(!collapsed); try { localStorage.setItem("neoapps.sidebar.collapsed", collapsed ? "0" : "1"); } catch { /* ignore */ } };
  return (
    <Box sx={{ display: "flex", minHeight: "100vh" }}>
      <SkipLink />
      {!p.mobile && (
        <Box component="aside" data-neoapps="sidebar" sx={{ width: w, flexShrink: 0, position: "fixed", insetInlineStart: 0, top: 0, bottom: 0, bgcolor: s.bg, color: s.fg,
          borderInlineEnd: 1, borderColor: "divider", display: "flex", flexDirection: "column", transition: "width .2s", zIndex: (th) => th.zIndex.appBar + 1 }}>
          <Box sx={{ minHeight: 64, display: "flex", alignItems: "center", px: collapsed ? 1.5 : 2, justifyContent: collapsed ? "center" : "space-between" }}>
            <p.parts.Brand compact={collapsed} />
          </Box>
          <Divider sx={{ borderColor: "currentColor", opacity: 0.12 }} />
          <Box sx={{ flex: 1, overflowY: "auto" }}><p.parts.SideNav collapsed={collapsed} /></Box>
          {p.config.sidebar?.collapsible !== false && (
            <IconButton onClick={toggle} aria-label={collapsed ? t("Expand menu") : t("Collapse menu")} sx={{ color: "inherit", m: 1, alignSelf: collapsed ? "center" : "flex-end" }}>
              {(collapsed !== p.rtl) ? <ChevronRight /> : <ChevronLeft />}
            </IconButton>
          )}
        </Box>
      )}
      <Box sx={{ flex: 1, minWidth: 0, display: "flex", flexDirection: "column", ml: `${w}px`, /* the RTL style plugin flips this */ transition: "margin .2s" }}>
        <TopBar p={p} left={p.mobile ? <p.parts.Brand compact /> : undefined} />
        <Main p={p} />
      </Box>
    </Box>
  );
};

/** Narrow icon bar with tooltips. */
export const RailLayout: React.FC<LayoutProps> = (p) => {
  const s = sidebarColors(p.config);
  return (
    <Box sx={{ display: "flex", minHeight: "100vh" }}>
      <SkipLink />
      {!p.mobile && (
        <Box component="aside" data-neoapps="sidebar" sx={{ width: 72, flexShrink: 0, position: "fixed", insetInlineStart: 0, top: 0, bottom: 0, bgcolor: s.bg, color: s.fg,
          borderInlineEnd: 1, borderColor: "divider", overflowY: "auto", zIndex: (th) => th.zIndex.appBar + 1 }}>
          <Box sx={{ minHeight: 64, display: "grid", placeItems: "center" }}><p.parts.Brand compact /></Box>
          <p.parts.SideNav collapsed />
        </Box>
      )}
      <Box sx={{ flex: 1, minWidth: 0, display: "flex", flexDirection: "column", ml: p.mobile ? 0 : "72px" /* flipped in RTL */ }}>
        <TopBar p={p} left={<p.parts.Brand compact={p.mobile} />} />
        <Main p={p} />
      </Box>
    </Box>
  );
};

const itemWidth = (label: string) => Math.min(220, label.length * 7.6 + 46);

/** One header entry: a link, a dropdown of a group, or (mega) a panel with every group in columns. */
const TopEntry: React.FC<{ section: NavSection; color: string }> = ({ section, color }) => {
  const navigate = useNavigate();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const active = section.items.some((i) => i.active);
  if (section.items.length === 1 && !section.title) return <TopLink item={section.items[0]} />;
  return (
    <>
      <Button onClick={(e) => setAnchor(e.currentTarget)} endIcon={<ExpandMore />} aria-haspopup="menu" aria-expanded={!!anchor}
        sx={{ color, fontWeight: active ? 700 : 500, whiteSpace: "nowrap", px: 1.25, borderRadius: 1.5, flexShrink: 0, position: "relative",
          "&::after": active ? { content: '""', position: "absolute", left: 10, right: 10, bottom: 2, height: 2, borderRadius: 1, bgcolor: "currentColor" } : undefined }}>
        {section.title || t("Menu")}
      </Button>
      <Menu anchorEl={anchor} open={!!anchor} onClose={() => setAnchor(null)}>
        {section.items.map((i) => (
          <MenuItem key={i.to} selected={i.active} onClick={() => { setAnchor(null); navigate(i.to); }} sx={{ gap: 1.25, minWidth: 220 }}>
            <Icon name={i.icon} />{i.label}
          </MenuItem>
        ))}
      </Menu>
    </>
  );
};

const TopLink: React.FC<{ item: NavItem }> = ({ item }) => (
  <Button component={NavLink as any} to={item.to} end={item.to === "/"} aria-current={item.active ? "page" : undefined}
    sx={{ color: "inherit", fontWeight: item.active ? 700 : 500, whiteSpace: "nowrap", px: 1.25, borderRadius: 1.5, flexShrink: 0, position: "relative",
      "&::after": item.active ? { content: '""', position: "absolute", left: 10, right: 10, bottom: 2, height: 2, borderRadius: 1, bgcolor: "currentColor" } : undefined }}>
    {item.label}
  </Button>
);

/** The whole menu in one panel, a column per group. */
const MegaMenu: React.FC<{ nav: NavSection[] }> = ({ nav }) => {
  const navigate = useNavigate();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const groups = nav.filter((s) => s.title);
  const active = groups.some((s) => s.items.some((i) => i.active));
  return (
    <>
      <Button onClick={(e) => setAnchor(anchor ? null : e.currentTarget)} endIcon={<ExpandMore />} aria-haspopup="true" aria-expanded={!!anchor}
        sx={{ color: "inherit", fontWeight: active ? 700 : 500, whiteSpace: "nowrap", px: 1.25, flexShrink: 0 }}>{t("All pages")}</Button>
      <Popper open={!!anchor} anchorEl={anchor} placement="bottom-start" transition sx={{ zIndex: 1300 }}>
        {({ TransitionProps }) => (
          <Grow {...TransitionProps}>
            <Paper elevation={8} data-neoapps="mega-menu" sx={{ mt: 1, p: 2.5, borderRadius: 3, maxWidth: "min(960px, 96vw)", maxHeight: "70vh", overflowY: "auto" }}>
              <ClickAwayListener onClickAway={() => setAnchor(null)}>
                <Box sx={{ display: "grid", gridTemplateColumns: `repeat(${Math.min(groups.length, 4)}, minmax(190px, 1fr))`, gap: 2.5 }}>
                  {groups.map((g) => (
                    <Box key={g.id}>
                      <Typography variant="overline" sx={{ color: "text.secondary", fontWeight: 700 }}>{g.title}</Typography>
                      {g.items.map((i) => (
                        <Box key={i.to} component="button" type="button" onClick={() => { setAnchor(null); navigate(i.to); }}
                          sx={{ display: "flex", alignItems: "center", gap: 1.25, width: "100%", border: 0, bgcolor: i.active ? "action.selected" : "transparent", color: "text.primary",
                            font: "inherit", fontSize: 14, textAlign: "start", py: 0.9, px: 1, borderRadius: 1.5, cursor: "pointer", "&:hover": { bgcolor: "action.hover" } }}>
                          <Icon name={i.icon} />{i.label}
                        </Box>
                      ))}
                    </Box>
                  ))}
                </Box>
              </ClickAwayListener>
            </Paper>
          </Grow>
        )}
      </Popper>
    </>
  );
};

/** Website-style: the menu in the header; groups are dropdowns (or one mega menu); what doesn't fit goes under More. */
export const TopLayout: React.FC<LayoutProps> = (p) => {
  const [ref, width] = useRefWidth();
  const h = headerColors(p.config);
  const navigate = useNavigate();
  const [more, setMore] = useState<HTMLElement | null>(null);
  const entries = useMemo(() => {
    const main = p.nav.find((s) => s.id === "main");
    const list: { key: string; w: number; node: React.ReactNode; items: NavItem[] }[] = [];
    for (const i of main?.items || []) list.push({ key: i.to, w: itemWidth(i.label), node: <TopLink item={i} />, items: [i] });
    if (p.config.megaMenu) {
      if (p.nav.some((s) => s.title)) list.push({ key: "mega", w: 130, node: <MegaMenu nav={p.nav} />, items: [] });
    } else for (const s of p.nav.filter((x) => x.title)) list.push({ key: s.id, w: itemWidth(s.title || "") + 20, node: <TopEntry section={s} color="inherit" />, items: s.items });
    return list;
  }, [p.nav, p.config.megaMenu]);
  let used = 0; const shown: typeof entries = []; const rest: typeof entries = [];
  for (const e of entries) { if (width && used + e.w > width - 90 && shown.length) rest.push(e); else { shown.push(e); used += e.w; } }
  const restItems = rest.flatMap((e) => e.items);
  return (
    <Box sx={{ minHeight: "100vh", display: "flex", flexDirection: "column" }}>
      <SkipLink />
      <TopBar p={p} left={<p.parts.Brand compact={p.mobile} />} middle={!p.mobile && (
        <Box ref={ref} component="nav" data-neoapps="nav" aria-label={t("Main menu")} sx={{ display: "flex", alignItems: "center", gap: 0.25, flex: 1, minWidth: 0, overflow: "hidden", color: h.fg, px: 1 }}>
          {shown.map((e) => <React.Fragment key={e.key}>{e.node}</React.Fragment>)}
          {rest.length > 0 && (
            <>
              <Button onClick={(e) => setMore(e.currentTarget)} endIcon={<ExpandMore />} sx={{ color: "inherit", flexShrink: 0 }} data-neoapps="nav-more">{t("More")}</Button>
              <Menu anchorEl={more} open={!!more} onClose={() => setMore(null)}>
                {restItems.map((i) => <MenuItem key={i.to} selected={i.active} onClick={() => { setMore(null); navigate(i.to); }} sx={{ gap: 1.25 }}><Icon name={i.icon} />{i.label}</MenuItem>)}
              </Menu>
            </>
          )}
        </Box>
      )} />
      <Main p={p} />
    </Box>
  );
};

/** Sections in the header as tabs; the pages of the chosen section in a sidebar. */
export const TopSidebarLayout: React.FC<LayoutProps> = (p) => {
  const navigate = useNavigate();
  const s = sidebarColors(p.config);
  const current = p.nav.find((x) => x.items.some((i) => i.active)) || p.nav[0];
  const [picked, setPicked] = useState<string | null>(null);
  const section = p.nav.find((x) => x.id === picked) || current;
  const w = Math.min(300, Math.max(200, p.config.sidebar?.width || 232));
  return (
    <Box sx={{ minHeight: "100vh", display: "flex", flexDirection: "column" }}>
      <SkipLink />
      <TopBar p={p} left={<p.parts.Brand compact={p.mobile} />} middle={!p.mobile && (
        <Box component="nav" data-neoapps="nav-sections" aria-label={t("Sections")} sx={{ display: "flex", alignItems: "stretch", alignSelf: "stretch", gap: 0.5, overflowX: "auto", px: 1, scrollbarWidth: "none" }}>
          {p.nav.map((x) => {
            const on = x.id === section?.id;
            return (
              <Button key={x.id} onClick={() => { setPicked(x.id); if (!x.items.some((i) => i.active)) navigate(x.items[0].to); }} aria-current={on ? "true" : undefined}
                sx={{ color: "inherit", borderRadius: 0, whiteSpace: "nowrap", px: 1.5, fontWeight: on ? 700 : 500, borderBottom: 3, borderColor: on ? "currentColor" : "transparent", flexShrink: 0 }}>
                {x.title || t("Home")}
              </Button>
            );
          })}
        </Box>
      )} />
      <Box sx={{ flex: 1, display: "flex", minHeight: 0 }}>
        {!p.mobile && section && (
          <Box component="aside" data-neoapps="sidebar" sx={{ width: w, flexShrink: 0, bgcolor: s.bg, color: s.fg, borderInlineEnd: 1, borderColor: "divider" }}>
            <Box sx={{ position: "sticky", top: 64 }}>
              <Typography variant="overline" sx={{ display: "block", px: 2.5, pt: 2, opacity: 0.7, fontWeight: 700 }}>{section.title || t("Home")}</Typography>
              <p.parts.SideNav sections={[{ ...section, title: undefined }]} />
            </Box>
          </Box>
        )}
        <Main p={p} />
      </Box>
    </Box>
  );
};

export const PRESETS: Record<string, React.FC<LayoutProps>> = {
  sidebar: SidebarLayout, top: TopLayout, "top+sidebar": TopSidebarLayout, rail: RailLayout,
};

/** For custom layouts: a quick tooltip-wrapped icon link. */
export const IconLink: React.FC<{ item: NavItem }> = ({ item }) => (
  <Tooltip title={item.label}><IconButton component={NavLink as any} to={item.to} aria-label={item.label} sx={{ color: "inherit", opacity: item.active ? 1 : 0.75 }}><Icon name={item.icon} /></IconButton></Tooltip>
);
export { useLayout };
