import { defineConfig, type Plugin } from "vite";
import react from "@vitejs/plugin-react";
import fs from "node:fs";
import path from "node:path";

/** MediaPipe (on-device vision) needs its WebAssembly engine next to the app. Copy it into the build only when a screen
 *  actually imports @mediapipe/tasks-vision, so apps that don't use it stay small. Served from /mediapipe/wasm/. */
function mediapipeWasm(): Plugin {
  const dir = path.resolve(__dirname, "node_modules/@mediapipe/tasks-vision/wasm");
  return {
    name: "neoapps-mediapipe-wasm",
    apply: "build",
    generateBundle() {
      const used = [...this.getModuleIds()].some((id) => id.includes("@mediapipe/tasks-vision"));
      if (!used || !fs.existsSync(dir)) return;
      // FilesetResolver.forVisionTasks loads the non-module build by default; skip the *_module_* copy (~15 MB)
      for (const f of fs.readdirSync(dir).filter((f) => !f.includes("_module_")))
        this.emitFile({ type: "asset", fileName: `mediapipe/wasm/${f}`, source: fs.readFileSync(path.join(dir, f)) });
    },
  };
}

// REACT_APP_* variables (.env or the environment) are exposed as import.meta.env.REACT_APP_*.
export default defineConfig({
  plugins: [react(), mediapipeWasm()],
  envPrefix: ["VITE_", "REACT_APP_"],
  resolve: { alias: { neoapps: path.resolve(__dirname, "src/neoapps"), custom: path.resolve(__dirname, "src/custom") } },
  build: { outDir: "build", chunkSizeWarningLimit: 2000 },
  server: { port: 3100 },
  preview: { port: 3100 },
});
