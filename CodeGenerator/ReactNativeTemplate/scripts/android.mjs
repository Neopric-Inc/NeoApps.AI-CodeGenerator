// Compiles the Android app on this machine (no Expo build service): native project from app.json (expo prebuild),
// then Gradle. Needs Java 17 and the Android SDK (ANDROID_HOME). Signs with the app's upload key when
// ORG_GRADLE_PROJECT_NEOAPPS_UPLOAD_STORE_FILE etc. are set (plugins/withReleaseSigning.js), else with a debug key.
// Writes android-report.json like check-report.json: ok, the artifact path, and every problem as
// {step, file, line, column, code, message}. Exit 0 = built.
//   node scripts/android.mjs            an .apk to install directly
//   node scripts/android.mjs --aab      an .aab for Google Play
import { spawnSync } from "node:child_process";
import { existsSync, writeFileSync } from "node:fs";
import { join, relative } from "node:path";

const root = process.cwd();
const aab = process.argv.includes("--aab");
const steps = [];
const tail = (s, n = 30) => s.trim().split("\n").filter(Boolean).slice(-n).join("\n");
const rel = (f) => (f.startsWith(root) ? relative(root, f) : f);

function run(name, cmd, args, cwd, parse) {
  const t0 = Date.now();
  const r = spawnSync(cmd, args, { cwd, encoding: "utf8", maxBuffer: 256 * 1024 * 1024,
    env: { ...process.env, CI: "1", EXPO_NO_TELEMETRY: "1", NODE_ENV: "production" } });
  const out = `${r.stdout || ""}\n${r.stderr || ""}`;
  const errors = r.status === 0 ? [] : parse(out);
  if (r.status !== 0 && !errors.length) errors.push({ message: tail(out) });
  steps.push({ name, ok: r.status === 0, ms: Date.now() - t0, errors: errors.map((e) => ({ step: name, ...e })) });
  return r.status === 0;
}

function parseGradle(out) {
  const list = [];
  // Kotlin: e: file:///abs/File.kt:12:5 message
  for (const m of out.matchAll(/^e: (?:file:\/\/)?(\/[^\s:]+\.kt):(\d+):(\d+) (.+)$/gm))
    list.push({ file: rel(m[1]), line: +m[2], column: +m[3], code: "KOTLIN", message: m[4] });
  // Java: /abs/File.java:12: error: message
  for (const m of out.matchAll(/^(\/[^\s:]+\.java):(\d+): error: (.+)$/gm))
    list.push({ file: rel(m[1]), line: +m[2], code: "JAVA", message: m[3] });
  // the JavaScript bundle built inside Gradle (Metro)
  for (const m of out.matchAll(/(SyntaxError|Error):\s+(\/[^\n:]+\.(?:tsx?|jsx?)):\s*([^\n]*?)\s*\((\d+):(\d+)\)/g))
    list.push({ file: rel(m[2]), line: +m[4], column: +m[5], code: m[1], message: m[3] });
  for (const m of out.matchAll(/Unable to resolve module ([^\s]+) from ([^\s:]+)/g))
    list.push({ file: rel(m[2]), code: "UNRESOLVED", message: `Can't find module ${m[1]}` });
  // Gradle's own summary: "* What went wrong:" ... "* Try:"
  for (const m of out.matchAll(/\* What went wrong:\n([\s\S]*?)\n\s*\n\* Try:/g))
    list.push({ code: "GRADLE", message: m[1].trim().split("\n").slice(0, 12).join("\n") });
  return list;
}

const node = process.execPath;
const expo = join(root, "node_modules/expo/bin/cli");
if (!process.env.ANDROID_HOME && !process.env.ANDROID_SDK_ROOT)
  steps.push({ name: "setup", ok: false, ms: 0, errors: [{ step: "setup", code: "NO_SDK", message: "ANDROID_HOME is not set: install the Android SDK (or use the NeoApps Android builder image)." }] });
else if (run("prebuild", node, [expo, "prebuild", "--platform", "android", "--no-install", "--clean"], root, (o) => [{ code: "PREBUILD", message: tail(o) }])) {
  const task = aab ? ":app:bundleRelease" : ":app:assembleRelease";
  run("gradle", join(root, "android", "gradlew"), [task, "--no-daemon", "--console=plain", "--warning-mode=none", "-Dorg.gradle.jvmargs=-Xmx3g"], join(root, "android"), parseGradle);
}

const artifact = aab ? "android/app/build/outputs/bundle/release/app-release.aab" : "android/app/build/outputs/apk/release/app-release.apk";
const errors = steps.flatMap((s) => s.errors);
const built = errors.length === 0 && existsSync(join(root, artifact));
const signed = !!process.env.ORG_GRADLE_PROJECT_NEOAPPS_UPLOAD_STORE_FILE;
const report = { ok: built, artifact: built ? artifact : null, signedWith: signed ? "upload key" : "debug key (testing only)",
  builtAt: new Date().toISOString(), steps: steps.map(({ errors: e, ...s }) => ({ ...s, problems: e.length })), errors };
writeFileSync(join(root, "android-report.json"), JSON.stringify(report, null, 2));
for (const s of steps) console.log(`${s.ok ? "ok  " : "FAIL"} ${s.name} (${(s.ms / 1000).toFixed(0)} s)`);
for (const e of errors.slice(0, 30)) console.log(`  ${e.file ?? ""}${e.line ? `:${e.line}` : ""} ${e.code ?? ""} ${e.message}`);
console.log(built ? `Built ${artifact} (${report.signedWith}).` : `${errors.length} problem(s); details in android-report.json`);
process.exit(built ? 0 : 1);
