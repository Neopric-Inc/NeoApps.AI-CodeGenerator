import { defineConfig, type Plugin } from "vite";
import react from "@vitejs/plugin-react";
import fs from "node:fs";
import path from "node:path";

/** MediaPipe (on-device vision, text, audio, LLM, retrieval, decision) needs its WebAssembly engine next to the app. For
 *  each @mediapipe/tasks-* package a screen actually imports, copy that package's engine into the build (served from
 *  /mediapipe/<name>/); apps that don't use MediaPipe stay small. The "_module_" copies aren't loaded by default. */
function mediapipeWasm(): Plugin {
  const packages = ["vision", "text", "audio", "genai", "retrieval", "decision"];
  return {
    name: "neoapps-mediapipe-wasm",
    apply: "build",
    generateBundle() {
      const ids = [...this.getModuleIds()];
      for (const name of packages) {
        if (!ids.some((id) => id.includes(`@mediapipe/tasks-${name}/`) || id.endsWith(`@mediapipe/tasks-${name}`))) continue;
        const dir = path.resolve(__dirname, `node_modules/@mediapipe/tasks-${name}/wasm`);
        if (!fs.existsSync(dir)) continue;
        for (const f of fs.readdirSync(dir).filter((f) => !f.includes("_module_")))
          this.emitFile({ type: "asset", fileName: `mediapipe/${name}/${f}`, source: fs.readFileSync(path.join(dir, f)) });
      }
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
