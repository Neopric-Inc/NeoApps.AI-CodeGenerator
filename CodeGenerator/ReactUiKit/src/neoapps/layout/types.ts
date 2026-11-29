import React from "react";
import { Me } from "../types";

/**
 * ui.config.json "layout": the frame around every signed-in page (menu, header, footer, look). An app's AI assistant
 * writes it; nothing here needs code. For a frame the presets can't make, custom/index.tsx exports
 * `extensions.layout` (a component receiving LayoutProps), or just `header` / `footer` to replace one region.
 */
export interface LayoutLink { label: string; href: string; icon?: string }
export interface LayoutConfig {
  /** Where the menu lives: "sidebar" (default), "top" (header menu, groups as dropdowns), "top+sidebar" (sections in the
   *  header, their pages in a sidebar) or "rail" (narrow icon bar). */
  nav?: "sidebar" | "top" | "top+sidebar" | "rail";
  /** Top menu only: groups open one wide panel with every group in columns instead of a dropdown each. */
  megaMenu?: boolean;
  brand?: { logo?: string; logoDark?: string; tagline?: string; hideName?: boolean };
  header?: {
    style?: "light" | "dark" | "primary" | "gradient" | "glass";
    sticky?: boolean;           // default true
    search?: boolean;           // jump-to box (also Ctrl/Cmd+K); default true
    height?: number;            // px, 56-96
    actions?: LayoutLink[];     // buttons on the right, e.g. {"label": "New booking", "href": "/r/bookings?new=1"}
  };
  sidebar?: { style?: "light" | "dark" | "primary"; width?: number; collapsible?: boolean };
  announcement?: { text: string; link?: LayoutLink | string; tone?: "info" | "warning" | "success" | "brand"; dismissible?: boolean };
  footer?: {
    text?: string;              // e.g. "© 2026 Harbor Health"
    links?: LayoutLink[];
    columns?: { title: string; links: LayoutLink[] }[];
    social?: LayoutLink[];      // icon: "x", "linkedin", "facebook", "instagram", "youtube", "github", "mail"
  };
  content?: { width?: "full" | "wide" | "boxed"; breadcrumbs?: boolean };
  style?: {
    mode?: "light" | "dark";
    font?: string;              // "Inter", "system", "serif", "rounded", "mono" or any Google Fonts family
    headingFont?: string;
    radius?: number;            // 0-24
    density?: "comfortable" | "compact";
    background?: string;        // page background: a colour or CSS gradient
  };
  mobile?: { nav?: "drawer" | "bottom"; tabs?: string[] };   // bottom: up to 4 links ("/", "/r/bookings", ...) + More
  /** Pages for visitors (custom publicRoutes) wrapped in <PublicLayout>: website-style header and footer. */
  public?: { links?: LayoutLink[]; cta?: LayoutLink; footer?: boolean };
}

export interface NavItem { to: string; icon: string; label: string; active: boolean }
export interface NavSection { id: string; title?: string; items: NavItem[] }

/** What a layout gets: everything already filtered to what this person may open. */
export interface LayoutProps {
  /** The menu: sections in order (main, the plan's menu groups, administration), only allowed pages. */
  nav: NavSection[];
  /** The page being shown (breadcrumbs included when content.breadcrumbs isn't false). */
  content: React.ReactNode;
  appName: string;
  config: LayoutConfig;
  me: Me | null;
  /** The menu link of the current page. */
  active?: string;
  /** < 900 px wide. */
  mobile: boolean;
  rtl: boolean;
  /** Built-in pieces to place anywhere: they keep sign-in, notifications, languages and search working. */
  parts: {
    Brand: React.FC<{ compact?: boolean; color?: string }>;
    HeaderActions: React.FC<{ color?: string }>;      // language, bell, role, account menu
    AccountMenu: React.FC;
    Search: React.FC<{ variant?: "box" | "icon"; color?: string }>;
    Footer: React.FC;
    Announcement: React.FC;
    SideNav: React.FC<{ sections?: NavSection[]; collapsed?: boolean; onNavigate?: () => void }>;
    MobileNav: React.FC;                              // the drawer button or bottom tabs (from layout.mobile)
  };
}
