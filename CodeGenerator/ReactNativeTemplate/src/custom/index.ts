// App-specific native screens (replaced by workspace/<App>/mobile-custom/ when it exists).
// Each screen is added to every tab's stack (navigation.navigate("<name>", params)); screens with a title are listed under More.
import type React from "react";

export interface MobileExtensions {
  screens?: { name: string; title?: string; component: React.ComponentType<any> }[];
}

export const extensions: MobileExtensions = {};
