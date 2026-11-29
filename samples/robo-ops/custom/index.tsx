import React from "react";
import { Extensions } from "../neoapps/extensions";
import { RoboOps } from "./RoboOps";

export const extensions: Extensions = {
  routes: [{ path: "/fleet", element: <RoboOps /> }],
  nav: [{ to: "/fleet", icon: "view_in_ar", label: "Fleet & releases" }],
};
