import React from "react";
import { Extensions } from "../neoapps/extensions";
import { KitchenBoard } from "./KitchenBoard";
import { GuestOrder } from "./GuestOrder";

export const extensions: Extensions = {
  routes: [{ path: "/kitchen", element: <KitchenBoard /> }],
  nav: [{ to: "/kitchen", icon: "bolt", label: "Kitchen board" }],
  // the QR code on each table opens /t/<table label>, e.g. /t/T3 (no sign-in)
  publicRoutes: [{ path: "/t/:label", element: <GuestOrder /> }],
};
