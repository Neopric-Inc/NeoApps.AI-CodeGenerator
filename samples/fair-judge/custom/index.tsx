import React from "react";
import { Extensions } from "../neoapps/extensions";
import { Leaderboard } from "./Leaderboard";

export const extensions: Extensions = {
  routes: [{ path: "/leaderboard", element: <Leaderboard /> }],
  nav: [{ to: "/leaderboard", icon: "leaderboard", label: "Live leaderboard" }],
};
