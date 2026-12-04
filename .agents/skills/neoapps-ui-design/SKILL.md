---
name: neoapps-ui-design
description: Design rules and runtime checks for NeoApps apps. Read before planning or changing public pages, admin screens, forms, CMS-style content, custom screens or visual themes.
---

# NeoApps UI design

NeoApps apps serve client portals, approval trackers and regulated workflows (healthcare, finance, compliance). The UI must look deliberate and stay honest. Work through the four parts below in order, then run the checks in part 5 before you report UI work complete.

## 1. Plan the entry paths first

- Write down who arrives where. Visitors without an account get **public pages** (`publicRoutes` in `custom/index.tsx`, a `Public` role, `publicApi`, or a built-in **Share form**). Staff and members get the **signed-in app** (menu, lists, forms, dashboard). When both exist, plan both paths separately: different first screen, different call to action, different data access.
- One page, one job: for each public page decide one audience, one offer and one primary call to action before writing anything.
- Prefer what is built in before writing code: Share form (contact, apply, request), Share on a record, Invite link, the dashboard cards, `layout` settings. Write a custom screen only for what these can't do.

## 2. Use the built-in screens through settings, not rewrites

The lists, forms, record pages, dashboard, admin pages and app frame come from the NeoApps UI kit (React 19 + MUI, `src/neoapps/*`). Change them through `ui.config.json` (see `neoapps_ui_config_guide`), never by editing generated files:

- **Theme and frame:** `layout` (`nav`, `header`, `sidebar`, `brand`, `footer`, `mobile`, `public`) and `layout.style` (`mode`, `font`, `headingFont`, `radius`, `density`, `background`), `theme.primary` / `theme.secondary`.
- **Fonts:** set `layout.style.font` (and optionally `headingFont`) to `Geist`, `Manrope` or `Poppins` (Google Fonts, loaded by the kit). Use a monospace font only for IDs, codes and timestamps. Don't choose Inter, Roboto or Arial.
- **Screens:** labels, list columns, form order and sections, select options and colours for status/type columns, dashboard cards, menu groups.
- **CMS-style content** (pages, posts, FAQs, announcements staff edit): model it as tables with a status column (`Draft`, `Published`) and a lifecycle, edit it in the built-in screens, and render only published rows on public pages through `publicApi` with a read filter.

## 3. Custom screens and public pages

Custom code lives in `workspace/<App>/custom/index.tsx` (exports `extensions`: `routes`, `nav`, `publicRoutes`, `dashboardTop`, `recordActions`, `layout`). Call the API only through `src/neoapps/api` (`listRecords`, `createRecord`, `publicApi`, ...): it carries the person's access rules.

### Approved npm packages

Custom screens can import only packages pinned in the UI template (`CodeGenerator/ReactTsTemplate3/ReactTsProject/package.json`), locally and on NeoApps Cloud: React 19, MUI 9 (with `@mui/icons-material`, `@mui/x-charts`), react-router, date-fns, leaflet/react-leaflet, FullCalendar, jsPDF, three, and these design packages:

| Package | Version | Use |
|---|---|---|
| `@astryxdesign/core` | 0.7.17 | Meta's Astryx design system (MIT, beta): accessible React 19 components. |
| `@astryxdesign/theme-neutral` | 0.7.17 | Astryx theme tokens and fonts. |
| `@stylexjs/stylex` | 0.19.2 | Astryx runtime (peer). |
| `@phosphor-icons/react` | 2.1.10 | Icons, when a screen doesn't use the MUI icons. One icon library per app. |
| `react-aria-components` | 1.23.0 | Accessible primitives (combobox, date range, tree) for custom widgets. |
| `@mediapipe/tasks-vision` | 1.3.0 | Google MediaPipe (Apache-2.0): on-device camera vision. Use through `src/neoapps/vision.ts`. |

Unused packages add nothing to the app's bundle. To approve another package, add it to the template's `package.json` and `package-lock.json` with an exact, reviewed version in a generator PR, then rebuild the cloud builder. Tailwind isn't part of the UI build, so components that rely on Tailwind classes (for example BoardUI blocks) won't render styled.

### Astryx in a custom screen

- Import `@astryxdesign/core/astryx.css` and `@astryxdesign/theme-neutral/theme.css` once in `custom/index.tsx`, and wrap the screen in `<Theme theme={neutralTheme}>` (`@astryxdesign/core/theme`, `@astryxdesign/theme-neutral/built`). Don't import `reset.css`: the rest of the app is MUI.
- Never guess props. Check them first: `npx @astryxdesign/cli component <Name>` (or `npx @astryxdesign/cli build "<what you're building>"` for a starting template). The UI build type-checks every prop (for example `Text type` is `body | large | label | supporting | code | display-1..3`), so a guessed prop fails `npm run build`.
- Use Astryx components directly; don't wrap them in extra abstraction layers. Don't mix Astryx and MUI controls inside one screen.

### Camera vision with MediaPipe

For screens that react to the camera: count exercise reps from pose, detect a raised hand or gesture, check a face is centred for a
check-in photo, count or label items on a shelf. Use the helper, not MediaPipe directly:

```tsx
import { useCamera, startVision, drawPoints } from "../neoapps/vision";
const [on, setOn] = useState(false);                       // turn the camera on only after the person clicks
const { videoRef, ready, error } = useCamera(on);
const canvas = useRef<HTMLCanvasElement>(null);
useEffect(() => ready ? startVision("pose", videoRef.current!, (r) => {
  drawPoints(canvas.current!, videoRef.current!, r.landmarks);  // r.landmarks: one array of points per person
}) : undefined, [ready]);
```

- Kinds: `hands`, `face`, `pose` (landmark points), `objects` (boxes with labels), `labels` (what the image shows).
- Frames are processed in the browser; nothing is uploaded. The model file downloads once from Google's model storage (pass
  `{ model: "/models/x.task" }` to serve your own from the app's `public/` folder).
- Ask before turning the camera on, say what it's for, and offer a way to continue without it. Save results (a count, a label,
  pass/fail), never camera images, unless the person explicitly takes a photo to attach.
- Don't build features that identify people from their face or infer sensitive traits (health, emotion, age, ethnicity).
- The camera needs https (cloud apps have it) and the person's permission; show `error` from `useCamera` when it fails.
- The engine (~20 MB) is copied into the build only when a screen imports `../neoapps/vision`, so other apps stay small.

## 4. Visual and content rules (custom screens and public pages)

**Layout and geometry**
- Spacing only from: 0, 2, 4, 6, 8, 12, 16, 20, 24, 32, 48, 64, 96 px.
- Nested corners: `inner radius = max(0, outer radius - gap)` (a 12 px card with 8 px padding gets 4 px inner corners).
- Clean surfaces: no decorative background gradients, no one-sided accent borders on cards (`border-left: 4px`). Use a 1 px full border, the theme's surface colours and whitespace.

**Colour and type**
- No hard-coded hex colours in components: use the MUI theme palette (`theme.palette.*`) or Astryx tokens, so light, dark and the customer's brand all work.
- Clear hierarchy (heading, title, body, label, caption). No italics. Avoid orphaned single words in headings. Numbers, money and counters use tabular figures (`font-variant-numeric: tabular-nums`).

**Motion**
- 150 to 250 ms with `cubic-bezier(0.22, 1, 0.36, 1)` for drawers, dialogs and state changes. No bouncy springs. Respect `prefers-reduced-motion`.

**Every data view has four states**
1. Loading: a skeleton shaped like the final table, form or card (not only a spinner).
2. Empty: why it's empty, plus one action to create or import the first record.
3. Error: inline field errors, and a message with a retry for failed requests.
4. Interaction: visible hover, active, disabled and keyboard focus (`:focus-visible`) on everything clickable; `aria-label` on icon-only buttons.

**Copy and data**
- Plain words. No hype: never "revolutionize", "supercharge", "streamline", "effortless", "game-changing", "next-gen".
- Never invent metrics, testimonials, customer logos or compliance certifications. Proof sections show only real, permitted evidence.
- Sample rows in `schema.sql` must be realistic for the domain (real-looking intake statuses, approval amounts, dates), never "Test User", "Item 1" or lorem ipsum.
- Public landing pages follow: hero (one offer, one primary action) → benefits → how it works → proof (real only) → FAQ → final call to action.

## 5. Runtime checks before you say it's done

Run these and fix what they report; mention anything you couldn't check.

1. `./neoapps preview <App>`: no issues listed (table names, roles, public access, translations).
2. Generate, then build the UI: `npm run build` in the app's `ReactTs_Output3` (type-checks custom screens and package props).
3. `./neoapps layout-check <App>` (add `--public /page` for each public page, `--rtl` for right-to-left languages): no errors; look at the desktop, tablet and phone screenshots in `workspace/<App>/layout-check/`.
4. Open the app: sign in as the admin and as one non-admin role; open every custom screen and public page; check the browser console has no errors, the four states above appear, keyboard focus is visible, and nothing overflows at phone width.
5. If the theme supports dark mode, check one custom screen in dark mode.
