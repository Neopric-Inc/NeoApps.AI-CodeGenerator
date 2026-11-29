/**
 * Checks the rendered frame the way a careful reviewer would, so an AI assistant that wrote ui.config "layout" or a
 * custom layout can fix problems before anyone sees them. Run it in the browser console with
 * `window.__neoappsLayoutCheck()`, open any page with `?layoutCheck=1` for an on-page report, or use
 * `./neoapps layout-check <App>` (desktop, tablet and phone screenshots plus this report).
 */
export interface LayoutIssue { severity: "error" | "warning"; check: string; message: string; element?: string }
export interface LayoutReport { width: number; height: number; issues: LayoutIssue[]; regions: Record<string, boolean> }

const visible = (el: Element | null): el is HTMLElement => {
  if (!el) return false;
  const r = (el as HTMLElement).getBoundingClientRect();
  const s = getComputedStyle(el as HTMLElement);
  return r.width > 0 && r.height > 0 && s.visibility !== "hidden" && s.display !== "none" && Number(s.opacity) > 0.05;
};
const q = (sel: string) => Array.from(document.querySelectorAll(sel)).find(visible) as HTMLElement | undefined;
const describe = (el: Element) => {
  const tag = el.tagName.toLowerCase();
  const id = (el as HTMLElement).dataset?.neoapps ? `[data-neoapps=${(el as HTMLElement).dataset.neoapps}]` : "";
  const text = (el.textContent || "").trim().replace(/\s+/g, " ").slice(0, 40);
  return `${tag}${id}${text ? ` "${text}"` : ""}`;
};

type RGBA = [number, number, number, number];
const parse = (c: string): RGBA | null => {
  const m = c.match(/rgba?\(([^)]+)\)/);
  if (!m) return null;
  const p = m[1].split(/[\s,/]+/).filter(Boolean).map(Number);
  return [p[0], p[1], p[2], p.length > 3 ? p[3] : 1];
};
const lum = ([r, g, b]: RGBA) => {
  const f = (v: number) => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); };
  return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b);
};
const ratio = (a: RGBA, b: RGBA) => { const [x, y] = [lum(a), lum(b)].sort((m, n) => n - m); return (x + 0.05) / (y + 0.05); };
/** The colours behind an element: the first ancestor with an opaque background (a gradient gives every stop). */
const backgrounds = (el: HTMLElement | null): RGBA[] => {
  for (let e = el; e; e = e.parentElement) {
    const s = getComputedStyle(e);
    const c = parse(s.backgroundColor);
    if (c && c[3] > 0.6) return [c];
    const stops = (s.backgroundImage.match(/rgba?\([^)]+\)/g) || []).map(parse).filter((x): x is RGBA => !!x && x[3] > 0.6);
    if (stops.length) return stops;
  }
  return [[255, 255, 255, 1]];
};

export function runLayoutCheck(): LayoutReport {
  const issues: LayoutIssue[] = [];
  const add = (severity: LayoutIssue["severity"], check: string, message: string, el?: Element) => issues.push({ severity, check, message, element: el ? describe(el) : undefined });
  const w = window.innerWidth, h = window.innerHeight, phone = w < 900;
  const regions: Record<string, boolean> = {};
  for (const r of ["content", "account", "language", "notifications", "brand", "header", "footer", "nav", "nav-toggle", "bottom-nav", "search", "sidebar", "nav-sections"])
    regions[r] = !!q(`[data-neoapps="${r}"]`);

  // 1. the pieces that keep the app usable (public pages: visitors aren't signed in, so no account menu or bell)
  const isPublic = !!q('[data-layout="public"]');
  if (!regions.content) add("error", "regions", "The page content isn't shown (no element with data-neoapps=\"content\"). Render props.content.");
  if (!isPublic && document.querySelector("[data-neoapps=\"account\"]") == null) add("error", "regions", "No account menu: people can't see who is signed in or sign out. Place parts.HeaderActions or parts.AccountMenu.");
  if (document.querySelector("[data-neoapps=\"language\"]") == null) add("warning", "regions", "No language picker. Place parts.HeaderActions (it includes it).");
  if (!isPublic && document.querySelector("[data-neoapps=\"notifications\"]") == null) add("warning", "regions", "No notification bell. Place parts.HeaderActions (it includes it).");
  const menuReachable = phone ? regions["nav-toggle"] || regions["bottom-nav"] || regions.nav : regions.nav || regions["nav-sections"] || regions.sidebar || regions["nav-toggle"];
  if (!menuReachable) add("error", "navigation", phone ? "On a phone there is no way to open the menu: show parts.MobileNav." : "The menu isn't visible: place parts.SideNav or a top menu.");

  // 2. nothing wider than the screen
  const doc = document.documentElement;
  if (doc.scrollWidth > w + 1) {
    const wide = Array.from(document.querySelectorAll("body *")).filter((e) => { const r = e.getBoundingClientRect(); return visible(e) && (r.right > w + 1 || r.left < -1) && r.width > 0; })
      .sort((a, b) => b.getBoundingClientRect().width - a.getBoundingClientRect().width).slice(0, 3);
    add("error", "overflow", `The page scrolls sideways (${doc.scrollWidth}px content on a ${w}px screen).`, wide[0]);
  }

  // 3. readable text in the frame (header, sidebar, menus, footer, announcement)
  const frame = Array.from(document.querySelectorAll("[data-neoapps=header], [data-neoapps=sidebar], [data-neoapps=nav], [data-neoapps=footer], [data-neoapps=announcement], [data-neoapps=bottom-nav], [data-neoapps=nav-sections]"));
  const seen = new Set<Element>();
  let lowContrast = 0;
  for (const root of frame)
    for (const el of Array.from(root.querySelectorAll("a, button, span, p, h1, h2, h3, h6, li, .MuiTypography-root"))) {
      if (seen.has(el) || !visible(el)) continue;
      seen.add(el);
      const own = Array.from(el.childNodes).some((n) => n.nodeType === 3 && (n.textContent || "").trim().length > 1);
      if (!own) continue;
      const s = getComputedStyle(el as HTMLElement);
      const fg = parse(s.color);
      if (!fg) continue;
      const size = parseFloat(s.fontSize), bold = Number(s.fontWeight) >= 700;
      const needed = size >= 24 || (size >= 18.66 && bold) ? 3 : 4.5;
      const opacity = Number(s.opacity) || 1, a = fg[3] * opacity;
      const r = Math.min(...backgrounds(el as HTMLElement).map((bg) => ratio([fg[0] * a + bg[0] * (1 - a), fg[1] * a + bg[1] * (1 - a), fg[2] * a + bg[2] * (1 - a), 1], bg)));
      if (r < needed && lowContrast++ < 5) add(r < 3 ? "error" : "warning", "contrast", `Text is hard to read: contrast ${r.toFixed(2)}:1, needs ${needed}:1.`, el);
    }

  // 4. on phones, things you tap are big enough
  if (phone)
    for (const el of Array.from(document.querySelectorAll("[data-neoapps=header] button, [data-neoapps=header] a, [data-neoapps=bottom-nav] button")).filter(visible).slice(0, 40)) {
      const r = el.getBoundingClientRect();
      if (r.width < 32 || r.height < 32) { add("warning", "tap-size", `Hard to tap on a phone (${Math.round(r.width)}×${Math.round(r.height)}px, aim for 40×40).`, el); break; }
    }

  // 5. the header leaves room for the page
  const header = q("[data-neoapps=header]");
  if (header && header.getBoundingClientRect().height > h * 0.3) add("warning", "header", `The header takes ${Math.round(header.getBoundingClientRect().height)}px of a ${h}px screen.`, header);
  return { width: w, height: h, issues, regions };
}

declare global { interface Window { __neoappsLayoutCheck?: () => LayoutReport } }

/** Installs window.__neoappsLayoutCheck and, with ?layoutCheck=1, an on-page report. */
export function installLayoutCheck() {
  window.__neoappsLayoutCheck = runLayoutCheck;
  if (!new URLSearchParams(window.location.search).has("layoutCheck")) return;
  setTimeout(() => {
    const report = runLayoutCheck();
    console.info("[neoapps] layout check", report);
    const box = document.createElement("div");
    box.setAttribute("data-neoapps", "layout-report");
    box.style.cssText = "position:fixed;right:12px;bottom:12px;z-index:99999;max-width:440px;max-height:60vh;overflow:auto;background:#111827;color:#f9fafb;font:13px/1.45 system-ui,sans-serif;padding:12px 14px;border-radius:10px;box-shadow:0 10px 30px rgba(0,0,0,.35)";
    const esc = (s: string) => s.replace(/[&<>]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;" }[c] as string));
    box.innerHTML = `<b>Layout check · ${report.width}×${report.height}</b><br>` + (report.issues.length
      ? report.issues.map((i) => `<div style="margin-top:6px"><span style="color:${i.severity === "error" ? "#fca5a5" : "#fcd34d"}">${i.severity}</span> ${esc(i.check)}: ${esc(i.message)}${i.element ? `<br><span style="opacity:.7">${esc(i.element)}</span>` : ""}</div>`).join("")
      : `<div style="margin-top:6px;color:#86efac">No issues found.</div>`);
    document.body.appendChild(box);
  }, 1800);
}
