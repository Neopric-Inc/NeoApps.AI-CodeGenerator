# Layouts: menu position, header, footer and your own design

Every generated app has a frame around its pages: the menu, a header with search, language, notifications and the
account menu, and an optional announcement bar and footer. By default the menu is a left sidebar. You can change the
frame in two ways, and an AI assistant (Claude, Codex) can do both from a description or a screenshot of your website.

## 1. Settings (no code): `layout` in ui.config.json

```json
"layout": {
  "nav": "top",                         // sidebar (default) | top | top+sidebar | rail
  "megaMenu": true,                     // top: one "All pages" panel with every menu group in columns
  "brand": { "logo": "/logo.svg", "tagline": "Care network" },
  "header": { "style": "gradient", "search": true, "height": 72, "actions": [{ "label": "Help", "href": "https://help.example.com" }] },
  "sidebar": { "style": "dark", "width": 260, "collapsible": true },
  "announcement": { "text": "Flu clinics open Saturday", "link": { "label": "Book", "href": "/r/appointments" }, "tone": "brand", "dismissible": true },
  "footer": { "text": "© 2026 Harbor Health", "columns": [{ "title": "Help", "links": [{ "label": "Guides", "href": "https://..." }] }],
              "social": [{ "label": "linkedin", "href": "https://linkedin.com/company/..." }] },
  "content": { "width": "boxed", "breadcrumbs": true },
  "style": { "mode": "light", "font": "Manrope", "headingFont": "Fraunces", "radius": 12, "density": "compact" },
  "mobile": { "nav": "bottom", "tabs": ["/", "/r/patients", "/r/appointments"] },
  "public": { "links": [{ "label": "Clinics", "href": "/book#clinics" }], "cta": { "label": "Staff sign in", "href": "/login" } }
}
```

| Menu | What it looks like |
|---|---|
| `sidebar` | Left sidebar with groups; collapses to icons. Right side in right-to-left languages. |
| `top` | Menu bar under the brand; groups become dropdowns (or one mega menu); items that don't fit go under More. |
| `top+sidebar` | Groups as tabs across the top; the pages of the current group in a sidebar. Good for many tables. |
| `rail` | A narrow bar of icons with tooltips. |

On phones the menu is a drawer (`mobile.nav: "drawer"`) or bottom tabs (`"bottom"`, up to 4 plus More). Header and
sidebar text colours are chosen for contrast; in dark mode a dark brand colour is lightened so it stays readable.
`./neoapps preview <App>` reports unknown settings, bad links and values out of range.

## 2. Your own design: `extensions.layout`

For a design the settings can't make, write a layout component in `workspace/<App>/custom/` and export it:

```tsx
import { LayoutProps } from "../neoapps/layout";

export const MyLayout: React.FC<LayoutProps> = ({ nav, content, parts, mobile }) => (
  <>
    <header data-neoapps="header">
      {mobile && <parts.MobileNav />}<parts.Brand /><parts.Search /><parts.HeaderActions />
    </header>
    {!mobile && <aside data-neoapps="sidebar"><parts.SideNav sections={nav} /></aside>}
    <main data-neoapps="content">{content}</main>
    <parts.Footer />
  </>
);
// custom/index.tsx:  export const extensions = { layout: MyLayout };
```

- `nav`: menu sections (`{ id, title, items: [{ to, icon, label, active }] }`) already limited to what the signed-in
  person may open. `content`: the current page; render it once.
- `parts`: `Brand`, `HeaderActions` (language, notifications, role, account menu), `AccountMenu`, `Search` (Ctrl/Cmd+K),
  `Footer`, `Announcement`, `SideNav`, `MobileNav`. Use them so sign-in, sign-out, languages and notifications keep working.
- `extensions.footer` replaces only the footer.
- Visitor pages (`publicRoutes`) wrap themselves in `<PublicLayout>` for a website-style header and footer (`layout.public`).

Full example: `samples/harbor-health/custom/HarborLayout.tsx` (utility bar, mega menu, hero strip, three columns, footer).

## Checking the result

```bash
./neoapps layout-check <App> [--rtl] [--public /book] [--pages /,/r/patients] [--url https://...]
```

Opens the running app at desktop, tablet and phone sizes, signed in as the admin (or `NEOAPPS_LAYOUT_USER` /
`NEOAPPS_LAYOUT_PASSWORD` from the environment), and reports errors (no account menu, menu unreachable on phones, page
scrolls sideways, unreadable text) and warnings (small tap targets, header taller than 30% of the screen, no language
picker or bell). Screenshots and `report.json` go to `workspace/<App>/layout-check/`. Exit code 1 on errors.
Needs `pip install playwright && python3 -m playwright install chromium`.

In a browser, add `?layoutCheck=1` to any address for the same report on the page, `?lang=ar` to open it right-to-left
for that visit, or call `window.__neoappsLayoutCheck()` in the console.
