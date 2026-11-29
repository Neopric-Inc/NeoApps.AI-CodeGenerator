import React, { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { Box, Button, Drawer, IconButton, List, ListItemButton, ListItemText, useMediaQuery, useTheme } from "@mui/material";
import MenuIcon from "@mui/icons-material/Menu";
import { useApp } from "../AppContext";
import { tx, t } from "../i18n";
import { LanguagePicker } from "../i18n/LanguagePicker";
import { Brand, Footer, LayoutContext, headerColors, Announcement } from "./parts";
import { LayoutConfig, LayoutLink } from "./types";
import { installLayoutCheck } from "./check";

/**
 * Website-style frame for visitor pages (custom publicRoutes): brand, links and a call to action from
 * ui.config "layout.public", the layout's announcement and footer. Use: <PublicLayout><MyShopPage /></PublicLayout>.
 */
export const PublicLayout: React.FC<{ children?: React.ReactNode }> = ({ children }) => {
  const { config, schema } = useApp();
  const layout: LayoutConfig = ((config as any)?.layout || {}) as LayoutConfig;
  const theme = useTheme();
  const mobile = !useMediaQuery(theme.breakpoints.up("md"));
  const [drawer, setDrawer] = useState(false);
  const navigate = useNavigate();
  const appName = tx(config?.appName) || schema?.app || "";
  const pub = layout.public || {};
  const h = headerColors(layout);
  const go = (l: LayoutLink) => (/^https?:\/\//.test(l.href) ? window.open(l.href, "_blank", "noopener") : navigate(l.href));
  useEffect(() => { installLayoutCheck(); }, []);
  return (
    <LayoutContext.Provider value={{ nav: [], config: layout, appName, mobile, drawer, setDrawer }}>
      <Box data-neoapps="frame" data-layout="public" sx={{ minHeight: "100vh", display: "flex", flexDirection: "column" }}>
        <Box data-neoapps="header" component="header" sx={{ position: "sticky", top: 0, zIndex: 10 }}>
          <Announcement />
          <Box sx={{ height: 68, display: "flex", alignItems: "center", gap: 2, px: { xs: 2, md: 4 }, background: h.bg, color: h.fg, borderBottom: h.border ? 1 : 0, borderColor: "divider", backdropFilter: h.blur ? "blur(14px)" : undefined }}>
            <Brand />
            <Box component="nav" data-neoapps="nav" sx={{ flex: 1, display: mobile ? "none" : "flex", gap: 0.5, justifyContent: "center" }}>
              {(pub.links || []).map((l) => <Button key={l.href} onClick={() => go(l)} sx={{ color: "inherit", fontWeight: 500 }}>{tx(l.label)}</Button>)}
            </Box>
            {mobile && <Box sx={{ flex: 1 }} />}
            <Box data-neoapps="language"><LanguagePicker compact /></Box>
            {pub.cta && !mobile && <Button variant="contained" color="secondary" onClick={() => go(pub.cta!)}>{tx(pub.cta.label)}</Button>}
            {mobile && (pub.links?.length || pub.cta) && (
              <IconButton onClick={() => setDrawer(true)} aria-label={t("Open menu")} data-neoapps="nav-toggle" sx={{ color: "inherit" }}><MenuIcon /></IconButton>
            )}
          </Box>
        </Box>
        <Drawer anchor="right" open={drawer} onClose={() => setDrawer(false)}>
          <List sx={{ width: 260 }}>
            {[...(pub.links || []), ...(pub.cta ? [pub.cta] : [])].map((l) => (
              <ListItemButton key={l.href} onClick={() => { setDrawer(false); go(l); }}><ListItemText primary={tx(l.label)} /></ListItemButton>
            ))}
          </List>
        </Drawer>
        <Box component="main" data-neoapps="content" sx={{ flex: 1 }}>{children}</Box>
        {pub.footer !== false && <Footer />}
      </Box>
    </LayoutContext.Provider>
  );
};
