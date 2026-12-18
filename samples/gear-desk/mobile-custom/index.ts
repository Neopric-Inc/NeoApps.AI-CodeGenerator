// Gear Desk phone extras: loans due back in the next 7 days.
import type React from "react";
import { DueSoonScreen } from "./DueSoon";

export interface MobileExtensions {
  screens?: { name: string; title?: string; component: React.ComponentType<any> }[];
}

export const extensions: MobileExtensions = {
  screens: [{ name: "DueSoon", title: "Due back soon", component: DueSoonScreen }],
};
