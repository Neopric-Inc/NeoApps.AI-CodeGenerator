// Build check for the generated phone app, written for an AI to read and fix: runs the type check, then bundles the
// app for Android and iPhone exactly as a store build would (Metro), and writes check-report.json with every problem
// as {step, file, line, column, code, message}. Exit code 0 = ready to build, 1 = problems found.
//   node scripts/check.mjs            all steps
//   node scripts/check.mjs --fast     type check only
import { spawnSync } from "node:child_process";
import { existsSync, mkdirSync, rmSync, writeFileSync } from "node:fs";
import { join, relative } from "node:path";

const root = process.cwd();
const fast = process.argv.includes("--fast");
const steps = [];

function run(name, cmd, args, parse) {
  const t0 = Date.now();
  const r = spawnSync(cmd, args, { cwd: root, encoding: "utf8", maxBuffer: 64 * 1024 * 1024, env: { ...process.env, CI: "1", EXPO_NO_TELEMETRY: "1", EXPO_OFFLINE: "1" } });
  const out = `${r.stdout || ""}\n${r.stderr || ""}`;
  const errors = r.status === 0 ? [] : parse(out);
  if (r.status !== 0 && errors.length === 0) errors.push({ message: tail(out) });
  steps.push({ name, ok: r.status === 0, ms: Date.now() - t0, errors: errors.map((e) => ({ step: name, ...e })) });
  return r.status === 0;
}

const tail = (s) => s.trim().split("\n").filter(Boolean).slice(-25).join("\n");
const rel = (f) => (f ? relative(root, join(root, f)).replace(/\\/g, "/") : undefined);

// src/neoapps/screens/X.tsx(12,5): error TS2322: Type ...
function parseTsc(out) {
  const list = [];
  for (const line of out.split("\n")) {
    const m = line.match(/^(.+?)\((\d+),(\d+)\): error (TS\d+): (.*)$/);
    if (m) list.push({ file: rel(m[1]), line: +m[2], column: +m[3], code: m[4], message: m[5] });
    else if (list.length && /^\s{2,}\S/.test(line)) list[list.length - 1].message += " " + line.trim();
  }
  return list;
}

// Metro: "SyntaxError: /abs/path/File.tsx: Unexpected token (12:5)" or "Unable to resolve module x from /abs/File.tsx"
function parseMetro(out) {
  const list = [];
  for (const m of out.matchAll(/(SyntaxError|TransformError|Error):\s+([^\n:]+\.(?:tsx?|jsx?|json)):\s*([^\n]*?)\s*\((\d+):(\d+)\)/g))
    list.push({ file: relative(root, m[2]), line: +m[4], column: +m[5], code: m[1], message: m[3] });
  for (const m of out.matchAll(/Unable to resolve module ([^\s]+) from ([^\s:]+)(?::\s*([^\n]*))?/g))
    list.push({ file: relative(root, m[2]), code: "UNRESOLVED", message: `Can't find module ${m[1]}${m[3] ? ": " + m[3] : ""}` });
  return list;
}

run("typecheck", process.execPath, [join(root, "node_modules/typescript/bin/tsc"), "--noEmit", "--pretty", "false"], parseTsc);
if (!fast) {
  run("config", process.execPath, [join(root, "node_modules/expo/bin/cli"), "config", "--json", "--type", "public"], (o) => [{ code: "CONFIG", message: tail(o) }]);
  for (const platform of ["android", "ios"]) {
    const dir = join(root, ".check", platform);
    rmSync(dir, { recursive: true, force: true });
    mkdirSync(dir, { recursive: true });
    run(`bundle-${platform}`, process.execPath, [join(root, "node_modules/expo/bin/cli"), "export", "--platform", platform, "--output-dir", dir, "--no-minify"], parseMetro);
  }
}

const errors = steps.flatMap((s) => s.errors);
const report = { ok: errors.length === 0, checkedAt: new Date().toISOString(), steps: steps.map(({ errors: e, ...s }) => ({ ...s, problems: e.length })), errors };
writeFileSync(join(root, "check-report.json"), JSON.stringify(report, null, 2));
for (const s of steps) console.log(`${s.ok ? "ok  " : "FAIL"} ${s.name} (${(s.ms / 1000).toFixed(1)} s)`);
for (const e of errors.slice(0, 40)) console.log(`  ${e.file ?? ""}${e.line ? `:${e.line}:${e.column}` : ""} ${e.code ?? ""} ${e.message}`);
console.log(report.ok ? "Ready to build." : `${errors.length} problem(s); details in check-report.json`);
process.exit(report.ok ? 0 : 1);
