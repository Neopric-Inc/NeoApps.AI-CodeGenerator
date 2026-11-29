import React from "react";
import { Extensions } from "../neoapps/extensions";
import { HarborLayout } from "./HarborLayout";
import { Today } from "./Today";
import { BookPage } from "./BookPage";

/**
 * Harbor Health brings its own frame (HarborLayout) instead of a preset. The pages, the menu (filtered by role), sign-in,
 * notifications, languages and search all keep working because the layout only places what it receives.
 * To try a preset instead, remove `layout` here and set "layout": {"nav": "top"} (or sidebar, top+sidebar, rail) in ui.config.json.
 */
export const extensions: Extensions = {
  routes: [{ path: "/today", element: <Today /> }],
  nav: [{ to: "/today", icon: "event", label: "Today" }],
  publicRoutes: [{ path: "/book", element: <BookPage /> }],
  layout: HarborLayout,
};
