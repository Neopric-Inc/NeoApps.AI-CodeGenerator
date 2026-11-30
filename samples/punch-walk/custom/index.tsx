import React from "react";
import { Extensions } from "../neoapps/extensions";
import { PlanView } from "./PlanView";

export const extensions: Extensions = {
  routes: [{ path: "/plan", element: <PlanView /> }],
  nav: [{ to: "/plan", icon: "home", label: "Floor plan" }],
};
