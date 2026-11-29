import React, { useEffect, useState } from "react";
import { NavLink, useNavigate } from "react-router-dom";
import { Box, Button, Chip, ClickAwayListener, Paper, Popper, Typography, useMediaQuery } from "@mui/material";
import ExpandMore from "@mui/icons-material/ExpandMore";
import History from "@mui/icons-material/History";
import { Icon } from "../neoapps/icons";
import { LayoutProps, NavItem } from "../neoapps/layout";
import { t } from "../neoapps/i18n";

/**
 * Harbor Health's own frame: dark utility bar, white menu bar with an "All departments" mega menu, a hero strip for the
 * current section, a three-column body (section menu · page · recently opened) and a multi-column footer. Everything
 * comes from props: the menu is already filtered to what the person may open, and the built-in parts keep sign-in,
 * notifications, languages and search working.
 */
export const HarborLayout: React.FC<LayoutProps> = ({ nav, content, parts, mobile, config }) => {
  const { Brand, HeaderActions, Search, Footer, Announcement, SideNav, MobileNav } = parts;
  const wide = useMediaQuery("(min-width:1400px)");
  const navigate = useNavigate();
  const all = nav.flatMap((s) => s.items.map((i) => ({ ...i, section: s })));
  const current = all.find((i) => i.active);
  const section = current?.section || nav[0];
  const recent = useRecent(current);
  const [mega, setMega] = useState<HTMLElement | null>(null);
  const bottom = mobile && config.mobile?.nav === "bottom";

  return (
    <Box sx={{ minHeight: "100vh", display: "flex", flexDirection: "column", bgcolor: "#f3f6f8" }}>
      <Box component="header" data-neoapps="header" sx={{ position: "sticky", top: 0, zIndex: 1100, boxShadow: "0 2px 12px rgba(8,30,45,.12)" }}>
        <Announcement />
        {/* utility bar */}
        <Box sx={{ bgcolor: "#0b1f2a", color: "#e6f1f5", display: "flex", alignItems: "center", gap: { xs: 1, md: 2 }, px: { xs: 1.5, md: 3 }, height: { xs: 56, md: 60 } }}>
          {mobile && !bottom && <MobileNav />}
          <Brand compact={mobile} color="#ffffff" />
          <Box sx={{ flex: 1 }} />
          {!mobile && <Search color="#e6f1f5" />}
          {mobile && <Search variant="icon" color="#e6f1f5" />}
          {!mobile && (
            <Button variant="contained" color="secondary" onClick={() => navigate("/r/appointments")} sx={{ color: "#1b1300", fontWeight: 700, whiteSpace: "nowrap" }}>
              {t("New appointment")}
            </Button>
          )}
          <HeaderActions color="#e6f1f5" />
        </Box>
        {/* menu bar */}
        {!mobile && (
          <Box component="nav" data-neoapps="nav" aria-label={t("Main menu")} sx={{ bgcolor: "#ffffff", color: "#0b1f2a", display: "flex", alignItems: "center", gap: 0.5, px: 3, height: 48, borderBottom: "1px solid #dbe5ea" }}>
            {nav[0]?.items.map((i) => <BarLink key={i.to} item={i} />)}
            <Button onClick={(e) => setMega(mega ? null : e.currentTarget)} endIcon={<ExpandMore />} sx={{ color: "#0b1f2a", fontWeight: 700 }} aria-expanded={!!mega}>
              {t("All departments")}
            </Button>
            <Popper open={!!mega} anchorEl={mega} placement="bottom-start" sx={{ zIndex: 1300 }}>
              <ClickAwayListener onClickAway={() => setMega(null)}>
                <Paper data-neoapps="mega-menu" elevation={10} sx={{ mt: 1, p: 3, borderRadius: 3, width: "min(1040px, 94vw)", display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(220px, 1fr))", gap: 3 }}>
                  {nav.filter((s) => s.title).map((s) => (
                    <Box key={s.id}>
                      <Typography variant="overline" sx={{ fontWeight: 800, color: "#0e7490" }}>{s.title}</Typography>
                      {s.items.map((i) => (
                        <Box key={i.to} component="button" type="button" onClick={() => { setMega(null); navigate(i.to); }}
                          sx={{ display: "flex", gap: 1.25, alignItems: "center", width: "100%", textAlign: "start", border: 0, bgcolor: i.active ? "#e0f2f7" : "transparent", color: "#0b1f2a", font: "inherit", fontSize: 14, py: 0.9, px: 1, borderRadius: 1.5, cursor: "pointer", "&:hover": { bgcolor: "#eef5f8" } }}>
                          <Icon name={i.icon} />{i.label}
                        </Box>
                      ))}
                    </Box>
                  ))}
                </Paper>
              </ClickAwayListener>
            </Popper>
          </Box>
        )}
      </Box>

      {/* hero strip */}
      <Box sx={{ background: "linear-gradient(110deg, #0e7490 0%, #155e75 55%, #164e63 100%)", color: "#ffffff", px: { xs: 2, md: 3 }, py: { xs: 1.5, md: 2.5 } }}>
        <Typography variant="overline" sx={{ opacity: 0.85, letterSpacing: 1.2 }}>{section?.title || t("Home")}</Typography>
        <Typography variant={mobile ? "h6" : "h5"} sx={{ fontWeight: 800, lineHeight: 1.2 }}>{current?.label || t("Dashboard")}</Typography>
      </Box>

      {/* three-column body */}
      <Box sx={{ flex: 1, display: "flex", gap: 3, px: { xs: 0, md: 3 }, py: { xs: 0, md: 3 }, alignItems: "flex-start" }}>
        {!mobile && section && (
          <Paper component="aside" data-neoapps="sidebar" variant="outlined" sx={{ width: 240, flexShrink: 0, borderRadius: 3, position: "sticky", top: 132, bgcolor: "#ffffff", color: "#0b1f2a" }}>
            <Typography variant="overline" sx={{ display: "block", px: 2.5, pt: 1.5, fontWeight: 800, color: "#0e7490" }}>{section.title || t("Home")}</Typography>
            <SideNav sections={[{ ...section, title: undefined }]} />
          </Paper>
        )}
        <Box component="main" data-neoapps="content" id="main" sx={{ flex: 1, minWidth: 0, bgcolor: { xs: "transparent", md: "#ffffff" }, borderRadius: 3, p: { xs: 2, md: 3 }, border: { md: "1px solid #dbe5ea" }, pb: bottom ? 10 : undefined }}>
          {content}
        </Box>
        {wide && (
          <Paper component="aside" variant="outlined" data-neoapps="recent" sx={{ width: 260, flexShrink: 0, borderRadius: 3, p: 2, position: "sticky", top: 132, bgcolor: "#ffffff", color: "#0b1f2a" }}>
            <Typography sx={{ fontWeight: 800, display: "flex", alignItems: "center", gap: 1, mb: 1 }}><History fontSize="small" />{t("Recently opened")}</Typography>
            {recent.length === 0 && <Typography variant="body2" sx={{ color: "#4b6472" }}>{t("Pages you open appear here.")}</Typography>}
            {recent.map((r) => (
              <Chip key={r.to} icon={<Icon name={r.icon} />} label={r.label} onClick={() => navigate(r.to)} sx={{ m: 0.5, maxWidth: "100%" }} />
            ))}
          </Paper>
        )}
      </Box>
      <Box sx={{ pb: bottom ? 7 : 0 }}><Footer /></Box>
      {bottom && <MobileNav />}
    </Box>
  );
};

const BarLink: React.FC<{ item: NavItem }> = ({ item }) => (
  <Button component={NavLink as any} to={item.to} end={item.to === "/"} aria-current={item.active ? "page" : undefined}
    sx={{ color: "#0b1f2a", fontWeight: item.active ? 800 : 500, borderBottom: 3, borderColor: item.active ? "#0e7490" : "transparent", borderRadius: 0, height: 48, whiteSpace: "nowrap" }}>
    {item.label}
  </Button>
);

/** The last 6 pages opened (this browser only). */
function useRecent(current?: NavItem) {
  const read = () => { try { return JSON.parse(localStorage.getItem("harbor.recent") || "[]") as NavItem[]; } catch { return []; } };
  const [list, setList] = useState<NavItem[]>(read);
  useEffect(() => {
    if (!current) return;
    const next = [current, ...read().filter((x) => x.to !== current.to)].slice(0, 6);
    try { localStorage.setItem("harbor.recent", JSON.stringify(next)); } catch { /* private mode */ }
    setList(next);
  }, [current?.to]);
  return list;
}
