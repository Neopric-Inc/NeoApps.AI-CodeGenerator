# PunchWalk (Construction and property)

Punch lists on the floor plan: on the walk-through the architect clicks the plan to drop an item and assigns a trade; the
trade's contractor sees only their own items on their phone, marks them fixed, and the architect verifies.

- **Roles:** Architect, Subcontractor (linked to a trade by `trades.login_username`).
- **Rules** (`ui.config.json`): `rowScopes` by `trade_id`, `editableFields` (subcontractors change only status and fix
  note), item `lifecycle` (Open → Fixed → Verified, or back to Open; verified items are locked), a notification to the
  architect when an item is fixed.
- **Live:** `"live": {"rooms": {"site": "members"}, "tables": {"punch_items": "site"}}`; pins change colour on every open plan.
- **Screen:** `custom/PlanView.tsx` at `/plan`: an SVG floor plan with a pin per item (`plan_x`, `plan_y` in percent).
  Replace the `ROOMS` list with your own plan.

```bash
mkdir -p workspace/PunchWalk && cp -r samples/punch-walk/custom workspace/PunchWalk/custom
./neoapps new PunchWalk --schema samples/punch-walk/punch-walk.sql --ui samples/punch-walk/ui.config.json
```

Add members `ava.architect` (Architect), `dana.drywall` and `eli.electric` (Subcontractor; they match trades in the sample data).
