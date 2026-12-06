import { IdleSignOut } from "./IdleSignOut";
import React, { useEffect, useMemo, useState } from "react";
import { Outlet } from "react-router-dom";
import { Box, useMediaQuery, useTheme } from "@mui/material";
import { useApp } from "./AppContext";
import { extensions } from "./customExtensions";
import { Breadcrumbs } from "./Breadcrumbs";
import { tx, useT } from "./i18n";
import { LayoutConfig, LayoutProps } from "./layout/types";
import { AccountMenu, Announcement, Brand, Credit, Footer, HeaderActions, LayoutContext, MobileNav, Search, SideNav, useNavModel } from "./layout/parts";
import { PRESETS } from "./layout/presets";
import { installLayoutCheck } from "./layout/check";
export { useMenuPages } from "./layout/menuPages";
export type { MenuPage } from "./layout/menuPages";

/**
 * The frame around every signed-in page. ui.config "layout" picks a preset (sidebar, top, top+sidebar, rail) and its
 * look; custom/index.tsx may export `extensions.layout` (the whole frame) or `extensions.footer`. Every layout gets the
 * menu already filtered to what this person may open, and the built-in parts (account, language, bell, search).
 */
export const Shell: React.FC = () => {
  const { config, schema, me } = useApp();
  const theme = useTheme();
  const { rtl } = useT();
  const mobile = !useMediaQuery(theme.breakpoints.up("md"));
  const [drawer, setDrawer] = useState(false);
  const layout: LayoutConfig = ((config as any).layout || {}) as LayoutConfig;
  const appName = tx(config.appName) || schema.app;
  const { nav, active } = useNavModel();
  useEffect(() => { installLayoutCheck(); }, []);
  useEffect(() => { if (!mobile) setDrawer(false); }, [mobile]);

  const parts = useMemo<LayoutProps["parts"]>(() => ({
    Brand, HeaderActions, AccountMenu, Search, Announcement, SideNav, MobileNav,
    // an app's own footer keeps the NeoApps.AI line under it
    Footer: extensions.footer ? (() => { const F = extensions.footer as React.FC; return <><F /><Credit /></>; }) : Footer,
  }), []);
  const content = (
    <>
      {layout.content?.breadcrumbs !== false && <Breadcrumbs />}
      <Outlet />
    </>
  );
  const props: LayoutProps = { nav, content, appName, config: layout, me, active, mobile, rtl, parts };
  const Layout = (extensions.layout as React.FC<LayoutProps>) || PRESETS[layout.nav || "sidebar"] || PRESETS.sidebar;
  return (
    <LayoutContext.Provider value={{ nav, config: layout, appName, active, mobile, drawer, setDrawer }}>
      <Box data-neoapps="frame" data-layout={extensions.layout ? "custom" : layout.nav || "sidebar"} sx={{ minHeight: "100vh", background: "var(--neo-page-bg)" }}>
        <Layout {...props} />
        <IdleSignOut />
      </Box>
    </LayoutContext.Provider>
  );
};
