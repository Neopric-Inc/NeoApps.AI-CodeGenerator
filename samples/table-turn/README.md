# TableTurn (Hospitality and food)

Guests scan the QR code on their table and order from their phone without an account; the order appears on a live
kitchen board within a second, and servers are told when it's ready.

- **Roles:** Server, Kitchen, and `Public` for guests. Guests may only read the menu (available items only, via
  `readFilters`) and create an order and its items (`publicApi`). Prices are never sent by guests: totals are computed from
  the menu.
- **Rules** (`ui.config.json`): order `lifecycle` (New → Cooking → Ready → Served, or Cancelled), quantity validation 1-20,
  a notification to servers when an order is ready.
- **Live:** `"live": {"rooms": {"kitchen": "members"}, "tables": {"orders": "kitchen", ...}}`.
- **Screens:** `custom/GuestOrder.tsx` at `/t/<table>` (public, e.g. `/t/T2`; put that address in each table's QR code) and
  `custom/KitchenBoard.tsx` at `/kitchen`.

```bash
mkdir -p workspace/TableTurn && cp -r samples/table-turn/custom workspace/TableTurn/custom
./neoapps new TableTurn --schema samples/table-turn/table-turn.sql --ui samples/table-turn/ui.config.json
```

Add members `sam.server` (Server) and `kai.kitchen` (Kitchen).
