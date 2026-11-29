// RoboOps: the robot fleet on a live 3D floor plan, field incidents, and model releases.
// Data comes through the normal API, so each role sees and does only what the app's rules allow (the server refuses
// the rest). The live room "fleet" (ui.config.json live.tables) tells every screen within a second when a robot,
// incident, model version or deployment changes; the screen then re-reads that table.
import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import * as THREE from "three";
import { OrbitControls } from "three/examples/jsm/controls/OrbitControls.js";
import { RoundedBoxGeometry } from "three/examples/jsm/geometries/RoundedBoxGeometry.js";
import { Alert, Box, Button, Chip, LinearProgress, MenuItem, Paper, Stack, TextField, ToggleButton, ToggleButtonGroup, Typography } from "@mui/material";
import { createRecord, listRecords, updateRecord } from "../neoapps/api";
import { useApp } from "../neoapps/AppContext";
import { joinRoom } from "../neoapps/live";

type Row = Record<string, any>;
type Data = { zones: Row[]; robots: Row[]; incidents: Row[]; model_versions: Row[]; deployments: Row[]; test_runs: Row[] };
type Look = "stop" | "fault" | "watch" | "running" | "charging" | "idle" | "maintenance";

const TABLES = ["zones", "robots", "incidents", "model_versions", "deployments", "test_runs"] as const;
const COLOR: Record<Look, string> = { stop: "#ef4444", fault: "#f97316", watch: "#eab308", running: "#14b8a6", charging: "#22c55e", idle: "#94a3b8", maintenance: "#a855f7" };
const LABEL: Record<Look, string> = { stop: "Safety stop", fault: "Fault", watch: "Observation", running: "Running", charging: "Charging", idle: "Idle", maintenance: "Maintenance" };
const ZONE_TINT: Record<string, string> = { Warehouse: "#dbeafe", Assembly: "#ede9fe", Charging: "#dcfce7", "Test track": "#fef3c7", Inspection: "#fce7f3" };
const PASS = 95;

const openIncidents = (d: Data, robotId: number) => d.incidents.filter(i => i.robot_id === robotId && i.incident_status !== "Closed");
function lookOf(d: Data, r: Row): Look {
  const open = openIncidents(d, r.robot_id);
  if (open.some(i => i.severity === "Safety stop")) return "stop";
  if (open.some(i => i.severity === "Fault")) return "fault";
  const s = String(r.robot_status || "").toLowerCase();
  if (open.length && s === "running") return "watch";
  return (["running", "charging", "idle", "maintenance"].includes(s) ? s : "idle") as Look;
}
const moving = (l: Look) => l === "running" || l === "watch";

async function all(table: string): Promise<Row[]> {
  try { return (await listRecords(table, 1, 1000)).records; } catch { return []; }
}

function label(text: string, size = 0.55, fg = "#0f172a", bg = "rgba(255,255,255,.92)"): THREE.Sprite {
  const c = document.createElement("canvas"); const ctx = c.getContext("2d")!;
  const font = "600 44px Inter, system-ui, sans-serif"; ctx.font = font;
  const w = Math.ceil(ctx.measureText(text).width) + 40; c.width = w; c.height = 64;
  ctx.font = font; ctx.fillStyle = bg; ctx.beginPath(); ctx.roundRect(2, 2, w - 4, 60, 30); ctx.fill();
  ctx.fillStyle = fg; ctx.textBaseline = "middle"; ctx.fillText(text, 20, 33);
  const tex = new THREE.CanvasTexture(c); tex.colorSpace = THREE.SRGBColorSpace;
  const s = new THREE.Sprite(new THREE.SpriteMaterial({ map: tex, depthTest: false, transparent: true }));
  s.scale.set((size * w) / 64, size, 1); s.renderOrder = 10; return s;
}

/** Each zone kind has a route robots follow (in zone-local metres). */
function routeFor(z: Row): THREE.CurvePath<THREE.Vector3> | null {
  const x = Number(z.plan_x), zz = Number(z.plan_z), w = Number(z.plan_w), d = Number(z.plan_d);
  const p = (a: number, b: number) => new THREE.Vector3(x + a, 0, zz + b);
  const path = new THREE.CurvePath<THREE.Vector3>();
  if (z.zone_kind === "Warehouse") {
    const pts = [p(2, 2), p(w - 2, 2), p(w - 2, d / 2), p(2, d / 2), p(2, d - 2), p(w - 2, d - 2), p(w - 2, d / 2 + 0.01), p(2, d / 2 + 0.01)];
    for (let i = 0; i < pts.length; i++) path.add(new THREE.LineCurve3(pts[i], pts[(i + 1) % pts.length]));
    return path;
  }
  if (z.zone_kind === "Test track") {
    const curve = new THREE.EllipseCurve(x + w / 2, zz + d / 2, w / 2 - 2, d / 2 - 1.6, 0, Math.PI * 2, false, 0);
    const pts = curve.getPoints(80).map(v => new THREE.Vector3(v.x, 0, v.y));
    for (let i = 0; i < pts.length - 1; i++) path.add(new THREE.LineCurve3(pts[i], pts[i + 1]));
    return path;
  }
  return null;
}

function robotMesh(type: string): { group: THREE.Group; ring: THREE.Mesh; joint?: THREE.Object3D } {
  const g = new THREE.Group();
  const white = new THREE.MeshStandardMaterial({ color: "#f8fafc", roughness: 0.35, metalness: 0.1 });
  const dark = new THREE.MeshStandardMaterial({ color: "#1e293b", roughness: 0.6 });
  const ringMat = new THREE.MeshStandardMaterial({ color: COLOR.running, emissive: COLOR.running, emissiveIntensity: 0.6 });
  let ring: THREE.Mesh; let joint: THREE.Object3D | undefined;
  if (type === "Robot arm") {
    const base = new THREE.Mesh(new THREE.CylinderGeometry(0.7, 0.85, 0.5, 32), white); base.position.y = 0.25; g.add(base);
    ring = new THREE.Mesh(new THREE.TorusGeometry(0.78, 0.06, 12, 48), ringMat); ring.rotation.x = Math.PI / 2; ring.position.y = 0.5; g.add(ring);
    const turret = new THREE.Group(); turret.position.y = 0.5; g.add(turret); joint = turret;
    const a1 = new THREE.Mesh(new RoundedBoxGeometry(0.4, 1.6, 0.4, 3, 0.12), white); a1.position.set(0, 0.8, 0); a1.rotation.z = -0.35; turret.add(a1);
    const elbow = new THREE.Mesh(new THREE.SphereGeometry(0.26, 24, 16), dark); elbow.position.set(0.52, 1.5, 0); turret.add(elbow);
    const a2 = new THREE.Mesh(new RoundedBoxGeometry(1.4, 0.3, 0.3, 3, 0.1), white); a2.position.set(1.15, 1.35, 0); a2.rotation.z = -0.3; turret.add(a2);
    const tool = new THREE.Mesh(new THREE.CylinderGeometry(0.12, 0.18, 0.4, 16), dark); tool.position.set(1.8, 1.05, 0); turret.add(tool);
  } else if (type === "Autonomous forklift") {
    const body = new THREE.Mesh(new RoundedBoxGeometry(1.6, 0.9, 1.1, 4, 0.15), white); body.position.y = 0.55; g.add(body);
    const mastMat = new THREE.MeshStandardMaterial({ color: "#f59e0b", roughness: 0.5 });
    for (const zz of [-0.35, 0.35]) { const m = new THREE.Mesh(new THREE.BoxGeometry(0.1, 1.9, 0.1), mastMat); m.position.set(0.85, 1.0, zz); g.add(m);
      const f = new THREE.Mesh(new THREE.BoxGeometry(1.1, 0.06, 0.14), dark); f.position.set(1.4, 0.15, zz); g.add(f); }
    ring = new THREE.Mesh(new THREE.BoxGeometry(1.62, 0.12, 1.12), ringMat); ring.position.y = 1.02; g.add(ring);
    const lidar = new THREE.Mesh(new THREE.CylinderGeometry(0.16, 0.16, 0.16, 24), dark); lidar.position.set(-0.4, 1.18, 0); g.add(lidar);
  } else {
    const body = new THREE.Mesh(new RoundedBoxGeometry(1.3, 0.42, 0.95, 4, 0.16), white); body.position.y = 0.3; g.add(body);
    ring = new THREE.Mesh(new RoundedBoxGeometry(1.32, 0.08, 0.97, 3, 0.04), ringMat); ring.position.y = 0.48; g.add(ring);
    const lidar = new THREE.Mesh(new THREE.CylinderGeometry(0.15, 0.17, 0.18, 24), dark); lidar.position.set(0.35, 0.6, 0); g.add(lidar);
    const deck = new THREE.Mesh(new THREE.BoxGeometry(0.8, 0.06, 0.7), new THREE.MeshStandardMaterial({ color: "#cbd5e1" })); deck.position.set(-0.15, 0.54, 0); g.add(deck);
  }
  g.traverse(o => { if ((o as THREE.Mesh).isMesh) { o.castShadow = true; o.receiveShadow = true; } });
  return { group: g, ring, joint };
}

interface Bot { group: THREE.Group; ring: THREE.Mesh; joint?: THREE.Object3D; label: THREE.Sprite; look: Look; route: THREE.CurvePath<THREE.Vector3> | null; t: number; home: THREE.Vector3; pulse: number }

export function RoboOps() {
  const { me } = useApp();
  const role = me?.is_admin && me.role_id === 1 ? "Program Manager" : me?.role_name || "";
  const [data, setData] = useState<Data | null>(null);
  const [view, setView] = useState<"fleet" | "releases">(() => (new URLSearchParams(window.location.search).get("view") === "releases" ? "releases" : "fleet"));
  const [selected, setSelected] = useState<number | null>(null);
  const [peers, setPeers] = useState(1);
  const [live, setLive] = useState<"connecting" | "open" | "closed">("connecting");
  const [sync, setSync] = useState<string | null>(null);
  const [toasts, setToasts] = useState<{ id: number; text: string; color: string }[]>([]);
  const [error, setError] = useState<{ key: string; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const wall = new URLSearchParams(window.location.search).get("wall") === "1";

  const load = useCallback(async (only?: string[]) => {
    const names = (only?.length ? TABLES.filter(t => only.includes(t)) : [...TABLES]) as string[];
    const rows = await Promise.all(names.map(all));
    setData(d => { const n: any = { ...(d || { zones: [], robots: [], incidents: [], model_versions: [], deployments: [], test_runs: [] }) }; names.forEach((k, i) => { n[k] = rows[i]; }); return n; });
  }, []);

  useEffect(() => {
    load();
    let timer: any; let at = 0; const pending = new Set<string>();
    const room = joinRoom("fleet", {
      name: me?.username, onStatus: setLive,
      onWelcome: (_m, others) => setPeers(others.length + 1), onJoin: () => setPeers(p => p + 1), onLeave: () => setPeers(p => Math.max(1, p - 1)),
      onChange: (table, _id, _a, t) => {
        at = at || t || Date.now(); pending.add(table); if (table === "model_versions") pending.add("test_runs");
        clearTimeout(timer);
        timer = setTimeout(async () => { const s = at; at = 0; const tl = [...pending]; pending.clear(); await load(tl); setSync(`Updated ${((Date.now() - s) / 1000).toFixed(2)} s after the change`); }, 30);
      },
    });
    return () => { clearTimeout(timer); room.close(); };
  }, [load, me?.username]);

  const looks = useMemo(() => { const m = new Map<number, Look>(); if (data) for (const r of data.robots) m.set(r.robot_id, lookOf(data, r)); return m; }, [data]);

  // toasts when a robot's state or a release changes (by anyone)
  const prev = useRef<{ looks: Map<number, Look>; rel: Map<number, string> } | null>(null);
  useEffect(() => {
    if (!data) return;
    const rel = new Map(data.model_versions.map(v => [v.model_version_id, v.release_status] as [number, string]));
    const before = prev.current; prev.current = { looks, rel };
    if (!before) return;
    const add: { id: number; text: string; color: string }[] = [];
    for (const [id, l] of looks) { const was = before.looks.get(id); if (was && was !== l) { const r = data.robots.find(x => x.robot_id === id); add.push({ id: Math.random(), text: `${r?.robot_code}: ${LABEL[l]}`, color: COLOR[l] }); } }
    for (const [id, s] of rel) { const was = before.rel.get(id); if (was && was !== s) { const v = data.model_versions.find(x => x.model_version_id === id); add.push({ id: Math.random(), text: `${v?.model_name} ${v?.version_label}: ${s}`, color: s === "Approved" ? COLOR.charging : "#64748b" }); } }
    if (add.length) { setToasts(t => [...t, ...add].slice(-3)); setTimeout(() => setToasts(t => t.filter(x => !add.includes(x))), 5000); }
  }, [looks, data]);

  // ------------------------------------------------------------------ 3D floor
  const host = useRef<HTMLDivElement>(null);
  const three = useRef<{ group: THREE.Group; bots: Map<number, Bot>; built: string; camera: THREE.PerspectiveCamera; renderer: THREE.WebGLRenderer; controls: OrbitControls } | null>(null);
  const selRef = useRef<number | null>(null); selRef.current = selected;

  useEffect(() => {
    if (view !== "fleet") return;
    const el = host.current!;
    const renderer = new THREE.WebGLRenderer({ antialias: true, preserveDrawingBuffer: true });
    renderer.setPixelRatio(Math.min(2, window.devicePixelRatio));
    renderer.shadowMap.enabled = true; renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    renderer.toneMapping = THREE.ACESFilmicToneMapping; renderer.toneMappingExposure = 1.05;
    el.appendChild(renderer.domElement);
    const scene = new THREE.Scene(); scene.background = new THREE.Color("#eef2f7"); scene.fog = new THREE.Fog("#eef2f7", 80, 160);
    const camera = new THREE.PerspectiveCamera(36, 1, 0.1, 400); camera.position.set(36, 26, 42);
    const viewDir = new THREE.Vector3(14, 26, 29).normalize();
    const controls = new OrbitControls(camera, renderer.domElement);
    controls.target.set(22, 0, 14); controls.enableDamping = true; controls.autoRotate = true; controls.autoRotateSpeed = 0.35; controls.maxPolarAngle = Math.PI * 0.44;
    scene.add(new THREE.HemisphereLight("#ffffff", "#cbd5e1", 1.4));
    const sun = new THREE.DirectionalLight("#ffffff", 1.8); sun.position.set(40, 60, 25); sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048); Object.assign(sun.shadow.camera, { left: -40, right: 40, top: 40, bottom: -40, near: 1, far: 160 }); sun.target.position.set(22, 0, 14);
    scene.add(sun, sun.target);
    const floor = new THREE.Mesh(new THREE.PlaneGeometry(200, 200), new THREE.MeshStandardMaterial({ color: "#f8fafc", roughness: 0.9 }));
    floor.rotation.x = -Math.PI / 2; floor.receiveShadow = true; scene.add(floor);
    const grid = new THREE.GridHelper(120, 60, "#e2e8f0", "#e2e8f0"); grid.position.set(22, 0.002, 14); scene.add(grid);
    const group = new THREE.Group(); scene.add(group);
    three.current = { group, bots: new Map(), built: "", camera, renderer, controls };
    // frame the whole site: closer on wide screens, further back on narrow ones (split screens, phones)
    const resize = () => { const w = el.clientWidth, h = el.clientHeight; renderer.setSize(w, h); camera.aspect = w / Math.max(1, h); camera.updateProjectionMatrix();
      const dist = camera.aspect >= 1.5 ? 44 : camera.aspect >= 1.05 ? 54 : 70; camera.position.copy(controls.target).addScaledVector(viewDir, dist); };
    const ro = new ResizeObserver(resize); ro.observe(el); resize();

    const ray = new THREE.Raycaster(); const pt = new THREE.Vector2(); let down = { x: 0, y: 0 }; let hovered: number | null = null;
    const pick = (ev: PointerEvent) => {
      const r = renderer.domElement.getBoundingClientRect(); pt.set(((ev.clientX - r.left) / r.width) * 2 - 1, -((ev.clientY - r.top) / r.height) * 2 + 1);
      ray.setFromCamera(pt, camera);
      for (const h of ray.intersectObjects([...three.current!.bots.values()].map(b => b.group), true)) { let o: THREE.Object3D | null = h.object; while (o && o.userData.robotId == null) o = o.parent; if (o) return o.userData.robotId as number; }
      return null;
    };
    const onMove = (e: PointerEvent) => { hovered = pick(e); renderer.domElement.style.cursor = hovered ? "pointer" : "grab"; };
    const onDown = (e: PointerEvent) => { down = { x: e.clientX, y: e.clientY }; controls.autoRotate = false; };
    const onUp = (e: PointerEvent) => { if (Math.hypot(e.clientX - down.x, e.clientY - down.y) < 5) setSelected(pick(e)); };
    renderer.domElement.addEventListener("pointermove", onMove); renderer.domElement.addEventListener("pointerdown", onDown); renderer.domElement.addEventListener("pointerup", onUp);

    (window as any).roboOps = {   // for automated tests and demo recordings
      screenPos: (id: number) => { const b = three.current?.bots.get(id); if (!b) return null; const p = b.group.position.clone().add(new THREE.Vector3(0, 0.6, 0)).project(camera);
        const r = renderer.domElement.getBoundingClientRect(); return { x: r.left + ((p.x + 1) / 2) * r.width, y: r.top + ((1 - p.y) / 2) * r.height }; },
      stopRotation: () => { controls.autoRotate = false; },
    };

    let raf = 0; const clock = new THREE.Clock(); const fwd = new THREE.Vector3();
    const tick = () => {
      const dt = Math.min(0.05, clock.getDelta()), t = clock.elapsedTime;
      for (const [id, b] of three.current!.bots) {
        if (b.route && moving(b.look)) {
          const len = b.route.getLength(); b.t = (b.t + (dt * 2.2) / len) % 1;
          const p = b.route.getPointAt(b.t); const q = b.route.getPointAt((b.t + 0.002) % 1);
          b.group.position.lerp(p, 0.5); fwd.subVectors(q, p);
          if (fwd.lengthSq() > 1e-6) { const yaw = Math.atan2(-fwd.z, fwd.x); b.group.rotation.y += ((yaw - b.group.rotation.y + Math.PI * 3) % (Math.PI * 2) - Math.PI) * 0.2; }
        } else if (!b.route) b.group.position.lerp(b.home, 0.2);
        if (b.joint) b.joint.rotation.y = moving(b.look) ? Math.sin(t * 0.9 + id) * 1.1 : b.joint.rotation.y;
        const m = b.ring.material as THREE.MeshStandardMaterial;
        const blink = b.look === "stop" ? 0.6 + 0.6 * Math.abs(Math.sin(t * 5)) : b.look === "charging" ? 0.4 + 0.4 * Math.abs(Math.sin(t * 2)) : 0.55;
        m.emissiveIntensity = (selRef.current === id || hovered === id ? 1.2 : blink) + b.pulse;
        b.pulse = Math.max(0, b.pulse - dt * 0.8);
        b.group.scale.setScalar(selRef.current === id ? 1.95 : 1.7);
        b.label.position.set(b.group.position.x, b.group.position.y + (b.group.userData.h || 1.4) * 1.7 + 0.5, b.group.position.z);
      }
      controls.update(); renderer.render(scene, camera); raf = requestAnimationFrame(tick);
    };
    tick();
    return () => { cancelAnimationFrame(raf); ro.disconnect(); controls.dispose(); renderer.dispose(); renderer.domElement.remove(); three.current = null; };
  }, [view]);

  useEffect(() => {
    const t3 = three.current; if (!t3 || !data || view !== "fleet") return;
    const key = JSON.stringify([data.zones.map(z => [z.zone_id, z.plan_x, z.plan_z, z.plan_w, z.plan_d, z.zone_kind]), data.robots.map(r => [r.robot_id, r.zone_id, r.robot_type])]);
    if (t3.built !== key) {
      t3.group.clear(); t3.bots.clear(); t3.built = key;
      for (const z of data.zones) {
        const x = Number(z.plan_x), zz = Number(z.plan_z), w = Number(z.plan_w), d = Number(z.plan_d);
        const plate = new THREE.Mesh(new THREE.BoxGeometry(w, 0.05, d), new THREE.MeshStandardMaterial({ color: ZONE_TINT[z.zone_kind] || "#e2e8f0", roughness: 0.8 }));
        plate.position.set(x + w / 2, 0.025, zz + d / 2); plate.receiveShadow = true; t3.group.add(plate);
        const edge = new THREE.LineSegments(new THREE.EdgesGeometry(new THREE.BoxGeometry(w, 0.05, d)), new THREE.LineBasicMaterial({ color: "#94a3b8" })); edge.position.copy(plate.position); t3.group.add(edge);
        const name = label(z.zone_name.toUpperCase(), 1.1, "#475569", "rgba(255,255,255,.0)"); name.position.set(x + 0.4 + z.zone_name.length * 0.32, 0.4, zz + d - 0.7); t3.group.add(name);
        const rack = new THREE.MeshStandardMaterial({ color: "#a5b4c8", roughness: 0.55, metalness: 0.2 }), box = new THREE.MeshStandardMaterial({ color: "#d6a76c", roughness: 0.8 });
        if (z.zone_kind === "Warehouse") for (const rz of [d / 4 + 0.6, (3 * d) / 4 - 0.6]) for (let i = 0; i < 4; i++) {
          const r = new THREE.Mesh(new THREE.BoxGeometry(4.2, 2.4, 1.6), rack); r.position.set(x + 4 + i * 5.4, 1.2, zz + rz); r.castShadow = r.receiveShadow = true; t3.group.add(r);
          for (let k = 0; k < 3; k++) { const b = new THREE.Mesh(new THREE.BoxGeometry(1.1, 0.7, 1.2), box); b.position.set(x + 2.7 + i * 5.4 + k * 1.3, 2.75, zz + rz); b.castShadow = true; t3.group.add(b); }
        }
        if (z.zone_kind === "Assembly") { const conv = new THREE.Mesh(new RoundedBoxGeometry(w - 3, 0.7, 1.4, 3, 0.1), new THREE.MeshStandardMaterial({ color: "#475569" })); conv.position.set(x + w / 2, 0.4, zz + d / 2 + 2); conv.castShadow = conv.receiveShadow = true; t3.group.add(conv); }
        if (z.zone_kind === "Charging") for (let i = 0; i < 4; i++) { const pad = new THREE.Mesh(new THREE.BoxGeometry(2.4, 0.06, 2.4), new THREE.MeshStandardMaterial({ color: "#86efac", emissive: "#22c55e", emissiveIntensity: 0.15 })); pad.position.set(x + 2 + i * 3.3, 0.06, zz + d / 2 + 0.4); t3.group.add(pad); }
        const route = routeFor(z);
        if (route) { const pts = route.getSpacedPoints(160).map(p => p.clone().setY(0.07)); const line = new THREE.Line(new THREE.BufferGeometry().setFromPoints(pts), new THREE.LineDashedMaterial({ color: "#0ea5e9", dashSize: 0.6, gapSize: 0.4 })); line.computeLineDistances(); t3.group.add(line); }
      }
      const byZone = new Map<number, Row[]>(); for (const r of data.robots) byZone.set(r.zone_id, [...(byZone.get(r.zone_id) || []), r]);
      for (const r of data.robots) {
        const z = data.zones.find(q => q.zone_id === r.zone_id); if (!z) continue;
        const { group, ring, joint } = robotMesh(r.robot_type); group.userData.robotId = r.robot_id; group.userData.h = r.robot_type === "Robot arm" ? 2.9 : r.robot_type === "Autonomous forklift" ? 2.4 : 1.4;
        const mates = byZone.get(r.zone_id)!; const i = mates.indexOf(r);
        const route = routeFor(z); const x = Number(z.plan_x), zz = Number(z.plan_z), w = Number(z.plan_w), d = Number(z.plan_d);
        const home = z.zone_kind === "Charging" ? new THREE.Vector3(x + 2 + i * 3.3, 0.06, zz + d / 2 + 0.4) : z.zone_kind === "Assembly" ? new THREE.Vector3(x + 3.5 + i * 6, 0, zz + d / 2 - 1.6) : new THREE.Vector3(x + w / 2, 0, zz + d / 2);
        const t = route ? i / mates.length : 0; group.position.copy(route ? route.getPointAt(t) : home);
        const look = lookOf(data, r); const m = ring.material as THREE.MeshStandardMaterial; m.color.set(COLOR[look]); m.emissive.set(COLOR[look]);
        const lab = label(r.robot_code, 1.0); t3.group.add(group, lab);
        t3.bots.set(r.robot_id, { group, ring, joint, label: lab, look, route, t, home, pulse: 0 });
      }
    } else for (const [id, b] of t3.bots) {
      const l = looks.get(id) || "idle";
      if (l !== b.look) { b.look = l; b.pulse = 1.2; const m = b.ring.material as THREE.MeshStandardMaterial; m.color.set(COLOR[l]); m.emissive.set(COLOR[l]); }
    }
  }, [data, looks, view]);

  // ------------------------------------------------------------------ actions
  const act = async (key: string, fn: () => Promise<any>, reload: string[]) => {
    setBusy(true); setError(null);
    try { const r = await fn(); if (r && typeof r === "object" && r.code === 0) setError({ key, text: r.message || "Not saved." }); await load(reload); }
    catch (e: any) { setError({ key, text: e?.message || String(e) }); }
    finally { setBusy(false); }
  };
  const can = {
    report: ["Operator", "Program Manager"].includes(role),
    deploy: ["Safety Lead", "Program Manager"].includes(role),
    close: ["Safety Lead", "Test Engineer", "Program Manager"].includes(role),
    approve: role === "Safety Lead",
    submit: ["ML Engineer", "Program Manager"].includes(role),
    test: ["Test Engineer", "Program Manager"].includes(role),
  };

  const robot = data?.robots.find(r => r.robot_id === selected);
  const zoneOf = (r?: Row) => data?.zones.find(z => z.zone_id === r?.zone_id);
  const current = (robotId: number) => {
    const latest = new Map<string, Row>();
    for (const dep of (data?.deployments || []).filter(x => x.robot_id === robotId && x.deployment_status === "Active").sort((a, b) => a.deployment_id - b.deployment_id)) {
      const v = data!.model_versions.find(m => m.model_version_id === dep.model_version_id); if (v) latest.set(v.task, v);
    }
    return [...latest.values()];
  };
  const counts = useMemo(() => { const c: Record<string, number> = {}; for (const l of looks.values()) c[l] = (c[l] || 0) + 1; return c; }, [looks]);
  const [incForm, setIncForm] = useState({ title: "", severity: "Safety stop" });
  const [depVersion, setDepVersion] = useState<string>("");
  const [testFor, setTestFor] = useState<{ id: number; rate: string } | null>(null);

  const statusChip = (l: Look) => <Chip size="small" label={LABEL[l]} sx={{ bgcolor: COLOR[l], color: "#fff", fontWeight: 700 }} />;

  const releasePanel = (
    <Box sx={{ flex: 1, overflowY: "auto", pr: 0.5 }}>
      <Stack direction="row" sx={{ alignItems: "baseline", justifyContent: "space-between", mb: 1.5 }}>
        <Typography variant="h5" sx={{ fontWeight: 700 }}>Model releases</Typography>
        <Typography variant="body2" color="text.secondary">Approval needs a regression pass rate of {PASS}% or more and a Safety Lead.</Typography>
      </Stack>
      <Box sx={{ display: "grid", gridTemplateColumns: wall ? "1fr" : "repeat(2, minmax(0, 1fr))", gap: 2 }}>
        {(data?.model_versions || []).map(v => {
          const rate = v.pass_rate == null ? null : Number(v.pass_rate);
          const ok = rate != null && rate >= PASS; const k = "v" + v.model_version_id;
          const runs = (data?.test_runs || []).filter(r => r.model_version_id === v.model_version_id).slice(-2);
          const sc = v.release_status === "Approved" ? "#16a34a" : v.release_status === "Candidate" ? "#d97706" : "#64748b";
          return (
            <Paper key={v.model_version_id} variant="outlined" sx={{ p: 2.25, borderRadius: 3, borderLeft: `5px solid ${sc}` }}>
              <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center" }}>
                <Typography variant="h6" sx={{ fontWeight: 700 }}>{v.model_name} <Box component="span" sx={{ color: "text.secondary", fontWeight: 500 }}>{v.version_label}</Box></Typography>
                <Chip size="small" label={v.release_status} sx={{ bgcolor: sc, color: "#fff", fontWeight: 700 }} />
              </Stack>
              <Typography variant="caption" color="text.secondary">{v.task} · {v.scenarios_run ? `${v.scenarios_run} scenarios` : "not tested yet"}</Typography>
              <Box sx={{ position: "relative", mt: 1.5, mb: 0.5 }}>
                <LinearProgress variant="determinate" value={rate ?? 0} sx={{ height: 10, borderRadius: 5, bgcolor: "#e2e8f0", "& .MuiLinearProgress-bar": { bgcolor: ok ? "#16a34a" : "#f97316" } }} />
                <Box sx={{ position: "absolute", left: `${PASS}%`, top: -4, bottom: -4, width: 2, bgcolor: "#0f172a" }} />
              </Box>
              <Typography variant="body2" sx={{ fontWeight: 600, color: rate == null ? "text.secondary" : ok ? "#15803d" : "#c2410c" }}>
                {rate == null ? "No regression result yet" : `Pass rate ${rate.toFixed(1)}% ${ok ? "≥" : "<"} ${PASS}%`}
              </Typography>
              {v.notes && <Typography variant="body2" color="text.secondary" sx={{ mt: 0.75 }}>{v.notes}</Typography>}
              {runs.length > 0 && <Typography variant="caption" color="text.secondary" sx={{ display: "block", mt: 0.75 }}>{runs.map(r => `${r.suite}: ${r.passed}/${r.scenarios} ${r.result_status.toLowerCase()}`).join(" · ")}</Typography>}
              {error?.key === k && <Alert severity="error" sx={{ mt: 1.5 }} onClose={() => setError(null)}>{error.text}</Alert>}
              <Stack direction="row" spacing={1} sx={{ mt: 1.5, flexWrap: "wrap", gap: 1 }}>
                {can.submit && v.release_status === "Draft" && <Button size="small" variant="outlined" disabled={busy} onClick={() => act(k, () => updateRecord("model_versions", v.model_version_id, { release_status: "Candidate" }), ["model_versions"])}>Submit for release</Button>}
                {can.test && v.release_status !== "Approved" && v.release_status !== "Retired" && (testFor?.id === v.model_version_id ? (
                  <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                    <TextField size="small" label="Pass rate %" value={testFor.rate} onChange={e => setTestFor({ id: v.model_version_id, rate: e.target.value })} sx={{ width: 120 }} />
                    <Button size="small" variant="contained" disabled={busy || !testFor.rate} onClick={() => act(k, async () => {
                      const r = Number(testFor.rate), n = Number(v.scenarios_run || 1200);
                      await createRecord("test_runs", { model_version_id: v.model_version_id, suite: "Simulation regression", scenarios: n, passed: Math.round((n * r) / 100), result_status: r >= PASS ? "Passed" : "Failed", run_date: new Date().toISOString().slice(0, 10) });
                      const res = await updateRecord("model_versions", v.model_version_id, { pass_rate: r, scenarios_run: n }); setTestFor(null); return res;
                    }, ["model_versions", "test_runs"])}>Save result</Button>
                  </Stack>) : <Button size="small" variant="outlined" onClick={() => setTestFor({ id: v.model_version_id, rate: "" })}>Record regression result</Button>)}
                {can.approve && v.release_status === "Candidate" && <Button size="small" variant="contained" color="success" disabled={busy} onClick={() => act(k, () => updateRecord("model_versions", v.model_version_id, { release_status: "Approved" }), ["model_versions"])}>Approve release</Button>}
              </Stack>
            </Paper>
          );
        })}
      </Box>
    </Box>
  );

  const fleetPanel = !robot ? (
    <>
      <Typography variant="h6" sx={{ fontWeight: 700 }}>Fleet</Typography>
      <Typography color="text.secondary" variant="body2" sx={{ mt: 0.5 }}>Click a robot to see its models, incidents and actions. Changes by anyone show here within a second.</Typography>
      <Box sx={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 1, mt: 2 }}>
        {(["running", "charging", "stop", "fault"] as Look[]).map(l => (
          <Paper key={l} variant="outlined" sx={{ p: 1.5, borderRadius: 2 }}>
            <Typography variant="h5" sx={{ fontWeight: 700, color: COLOR[l] }}>{counts[l] || 0}</Typography>
            <Typography variant="caption" color="text.secondary">{LABEL[l]}</Typography>
          </Paper>
        ))}
      </Box>
      <Typography variant="subtitle2" sx={{ mt: 2.5, mb: 1 }}>Open incidents</Typography>
      <Stack spacing={1}>
        {(data?.incidents || []).filter(i => i.incident_status !== "Closed").map(i => {
          const r = data!.robots.find(x => x.robot_id === i.robot_id);
          return <Paper key={i.incident_id} variant="outlined" sx={{ p: 1.25, cursor: "pointer", borderLeft: `4px solid ${i.severity === "Safety stop" ? COLOR.stop : i.severity === "Fault" ? COLOR.fault : COLOR.watch}` }} onClick={() => setSelected(i.robot_id)}>
            <Typography variant="body2" sx={{ fontWeight: 600 }}>{r?.robot_code} · {i.title}</Typography>
            <Typography variant="caption" color="text.secondary">{i.incident_number || `#${i.incident_id}`} · {i.severity} · {i.incident_status}</Typography>
          </Paper>;
        })}
      </Stack>
    </>
  ) : (
    <>
      <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center" }}>
        <Typography variant="overline" color="text.secondary">{zoneOf(robot)?.zone_name}</Typography>
        <Button size="small" onClick={() => setSelected(null)}>All robots</Button>
      </Stack>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
        <Typography variant="h5" sx={{ fontWeight: 700 }}>{robot.robot_code}</Typography>{statusChip(looks.get(robot.robot_id) || "idle")}
      </Stack>
      <Typography variant="body2" color="text.secondary">{robot.robot_type}</Typography>
      <Box sx={{ mt: 1.5 }}><Typography variant="caption" color="text.secondary">Battery {robot.battery_pct}%</Typography>
        <LinearProgress variant="determinate" value={Number(robot.battery_pct)} sx={{ height: 8, borderRadius: 4, bgcolor: "#e2e8f0", "& .MuiLinearProgress-bar": { bgcolor: robot.battery_pct < 30 ? "#f97316" : "#14b8a6" } }} /></Box>
      {error?.key === "robot" && <Alert severity="error" sx={{ mt: 2 }} onClose={() => setError(null)}>{error.text}</Alert>}

      <Typography variant="subtitle2" sx={{ mt: 2.25, mb: 0.75 }}>Running models</Typography>
      {current(robot.robot_id).length === 0 && <Typography variant="body2" color="text.secondary">None deployed.</Typography>}
      {current(robot.robot_id).map(v => <Typography key={v.model_version_id} variant="body2">{v.model_name} <b>{v.version_label}</b> <Box component="span" sx={{ color: "text.secondary" }}>· {v.task}</Box></Typography>)}
      {can.deploy && <Stack direction="row" spacing={1} sx={{ mt: 1 }}>
        <TextField size="small" select label="Deploy an approved model" value={depVersion} onChange={e => setDepVersion(e.target.value)} sx={{ flex: 1 }}>
          {(data?.model_versions || []).filter(v => v.release_status === "Approved").map(v => <MenuItem key={v.model_version_id} value={String(v.model_version_id)}>{v.model_name} {v.version_label}</MenuItem>)}
        </TextField>
        <Button variant="outlined" disabled={busy || !depVersion} onClick={() => act("robot", async () => { const r = await createRecord("deployments", { robot_id: robot.robot_id, model_version_id: Number(depVersion), deployed_on: new Date().toISOString().slice(0, 10), deployment_status: "Active" }); setDepVersion(""); return r; }, ["deployments"])}>Deploy</Button>
      </Stack>}

      <Typography variant="subtitle2" sx={{ mt: 2.25, mb: 0.75 }}>Open incidents ({data ? openIncidents(data, robot.robot_id).length : 0})</Typography>
      <Stack spacing={1}>
        {data && openIncidents(data, robot.robot_id).map(i => (
          <Paper key={i.incident_id} variant="outlined" sx={{ p: 1.5, borderLeft: `4px solid ${i.severity === "Safety stop" ? COLOR.stop : i.severity === "Fault" ? COLOR.fault : COLOR.watch}` }}>
            <Typography variant="body2" sx={{ fontWeight: 600 }}>{i.title}</Typography>
            <Typography variant="caption" color="text.secondary">{i.incident_number || `#${i.incident_id}`} · {i.severity} · {i.incident_status}</Typography>
            {can.close && <Box sx={{ mt: 1 }}><Button size="small" variant="contained" color={i.severity === "Safety stop" ? "error" : "success"} disabled={busy}
              onClick={() => act("robot", () => updateRecord("incidents", i.incident_id, { incident_status: "Closed", root_cause: "Reviewed and cleared." }), ["incidents"])}>
              {i.severity === "Safety stop" ? "Clear safety stop" : "Close incident"}</Button></Box>}
          </Paper>
        ))}
      </Stack>
      {can.report && <>
        <Typography variant="subtitle2" sx={{ mt: 2.25, mb: 1 }}>Report an incident</Typography>
        <Stack spacing={1.25}>
          <TextField size="small" label="What happened?" value={incForm.title} onChange={e => setIncForm({ ...incForm, title: e.target.value })} />
          <TextField size="small" select label="Severity" value={incForm.severity} onChange={e => setIncForm({ ...incForm, severity: e.target.value })}>
            {["Safety stop", "Fault", "Observation"].map(s => <MenuItem key={s} value={s}>{s}</MenuItem>)}
          </TextField>
          <Button variant="contained" color={incForm.severity === "Safety stop" ? "error" : "primary"} disabled={busy || !incForm.title.trim()}
            onClick={() => act("robot", async () => { const nav = current(robot.robot_id).find(v => v.task === "Navigation");
              const r = await createRecord("incidents", { robot_id: robot.robot_id, model_version_id: nav?.model_version_id ?? null, title: incForm.title, severity: incForm.severity, incident_status: "Open", details: "" });
              if (r?.code !== 0) setIncForm({ title: "", severity: "Safety stop" }); return r; }, ["incidents"])}>Report incident</Button>
        </Stack>
      </>}
    </>
  );

  return (
    <Box sx={wall ? { position: "fixed", inset: 0, zIndex: 1300, bgcolor: "#f1f5f9", p: 1.5, display: "flex", flexDirection: "column", gap: 1.25 }
                  : { display: "flex", flexDirection: "column", gap: 1.5, height: "calc(100vh - 150px)", minHeight: 560 }}>
      <Stack direction="row" sx={{ alignItems: "center", justifyContent: "space-between" }}>
        <ToggleButtonGroup size="small" exclusive value={view} onChange={(_, v) => v && setView(v)}>
          <ToggleButton value="fleet">Fleet</ToggleButton><ToggleButton value="releases">Releases</ToggleButton>
        </ToggleButtonGroup>
        <Stack direction="row" spacing={1.5} sx={{ alignItems: "center" }}>
          {sync && <Typography variant="caption" color="text.secondary">{sync}</Typography>}
          <Chip size="small" label={live === "open" ? `● Live · ${peers} ${peers === 1 ? "person" : "people"}` : live === "connecting" ? "Connecting…" : "Offline, retrying"}
            sx={{ bgcolor: live === "open" ? "#dcfce7" : "#e2e8f0", color: live === "open" ? "#15803d" : "#475569", fontWeight: 700 }} />
          <Typography variant="caption" color="text.secondary">{me?.username} · {role}</Typography>
        </Stack>
      </Stack>
      <Box sx={{ display: "flex", gap: 1.5, flex: 1, minHeight: 0 }}>
        {view === "fleet" ? (
          <>
            <Paper sx={{ position: "relative", flex: 1, overflow: "hidden", borderRadius: 3 }} elevation={0} variant="outlined">
              <Box ref={host} sx={{ position: "absolute", inset: 0 }} />
              <Stack direction="row" sx={{ position: "absolute", left: 12, top: 12, gap: 0.75, flexWrap: "wrap", maxWidth: "70%" }}>
                {(["running", "charging", "watch", "fault", "stop"] as Look[]).map(l => <Chip key={l} size="small" label={LABEL[l]}
                  icon={<Box component="span" sx={{ width: 10, height: 10, borderRadius: "50%", bgcolor: COLOR[l], ml: "8px !important" }} />} sx={{ bgcolor: "rgba(255,255,255,.9)", fontWeight: 600 }} />)}
              </Stack>
              <Stack spacing={1} sx={{ position: "absolute", left: 14, bottom: 14 }}>
                {toasts.map(t => <Paper key={t.id} sx={{ px: 1.5, py: 0.75, borderLeft: `4px solid ${t.color}` }}><Typography variant="body2" sx={{ fontWeight: 600 }}>{t.text}</Typography></Paper>)}
              </Stack>
            </Paper>
            <Paper variant="outlined" sx={{ width: wall ? 330 : 370, flexShrink: 0, p: 2.25, overflowY: "auto", borderRadius: 3 }}>{fleetPanel}</Paper>
          </>
        ) : (
          <Paper variant="outlined" sx={{ flex: 1, p: 2.5, borderRadius: 3, display: "flex", position: "relative" }}>
            {releasePanel}
            <Stack spacing={1} sx={{ position: "absolute", right: 16, bottom: 16 }}>
              {toasts.map(t => <Paper key={t.id} sx={{ px: 1.5, py: 0.75, borderLeft: `4px solid ${t.color}` }}><Typography variant="body2" sx={{ fontWeight: 600 }}>{t.text}</Typography></Paper>)}
            </Stack>
          </Paper>
        )}
      </Box>
    </Box>
  );
}
