# RenoBudget (Personal)

A home renovation budget: rooms with budgets, contractors and every expense, for a couple sharing one app.

- **Custom dashboard panel:** `custom/RoomBudgets.tsx` (`extensions.dashboardTop`) shows paid spending against each room's
  budget and turns red when a room goes over.
- **Two languages:** `i18n` with English and French, including the app's own words (tables, fields, statuses and the custom
  panel through `t()`). Each person picks their language in the top bar; it is saved per person.
- **Rules:** amounts above zero, contractor ratings 1-5.

```bash
mkdir -p workspace/RenoBudget && cp -r samples/reno-budget/custom workspace/RenoBudget/custom
./neoapps new RenoBudget --schema samples/reno-budget/reno-budget.sql --ui samples/reno-budget/ui.config.json
```
