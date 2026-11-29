# Harbor Health: a clinic network with its own design

Stress test and example for custom layouts: 15 tables in 5 menu groups, long page names, two limited roles,
English, French and Arabic (right-to-left).

- `custom/HarborLayout.tsx`: a hand-made frame (dark utility bar, menu bar with an "All departments" mega menu, a hero
  strip with the current page, section menu · page · recently opened, footer with columns and social links). It receives
  `LayoutProps` and places the built-in parts, so sign-in, notifications, language and search keep working.
- `custom/BookPage.tsx`: a visitor page at `/book` wrapped in `PublicLayout` (website-style header from `layout.public`).
- `ui.config.json` `layout`: announcement, footer, phone bottom tabs, public links.

```bash
mkdir -p workspace/HarborHealth && cp -r samples/harbor-health/custom workspace/HarborHealth/
./neoapps new HarborHealth --schema samples/harbor-health/harbor-health.sql --ui samples/harbor-health/ui.config.json --deploy
./neoapps layout-check HarborHealth --rtl --public /book
```

See docs/LAYOUT.md.
