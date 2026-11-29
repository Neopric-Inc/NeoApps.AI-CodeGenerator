# ShopCheck (Small business and field operations)

Digital vehicle inspections for an auto repair shop. The customer approves the work from their phone through a share
link, with no account.

- **Roles:** Technician (records inspections and findings, moves an inspection to Ready for review), Service Advisor
  (everything, shares inspections with customers, reads the audit log).
- **Sharing (built in, no code):** on an inspection, **Share** → keep only "Your decision" and "Note for the shop" → the
  customer's link can change just those two fields of that one inspection. The change is recorded as
  "<advisor> via share link" and the advisor is notified.
- **Rules** (`ui.config.json`): `editableFields` for technicians, an inspection `lifecycle`, a note required when the
  customer declines, inspection numbers `INSP-00001`, audit log.

```bash
./neoapps new ShopCheck --schema samples/shop-check/shop-check.sql --ui samples/shop-check/ui.config.json
```
