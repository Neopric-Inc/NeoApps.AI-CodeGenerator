import React from "react";
import { Extensions } from "../neoapps/extensions";
import { DispatchBoard } from "./DispatchBoard";

export const extensions: Extensions = {
  routes: [{ path: "/board", element: <DispatchBoard /> }],
  nav: [{ to: "/board", icon: "view_kanban", label: "Live board" }],
};
