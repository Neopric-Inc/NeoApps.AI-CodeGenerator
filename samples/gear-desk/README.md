# GearDesk (Team operations)

Borrow team equipment (laptops, cameras, projectors) and always know where everything is.

- **Roles:** Employee (sees and requests only their own loans), IT (fulfils requests, checks equipment in and out),
  IT Lead (also retires equipment, manages staff, reads the audit log).
- **Rules** (`ui.config.json`): `rowScopes` (an employee reaches only their own loans and staff row), loan and equipment
  `lifecycles` (only the IT Lead can retire equipment, even admins can't skip it), due-back date validation, loan numbers
  `LOAN-00001`, asset tags fixed after creation, audit log including refused attempts.

```bash
./neoapps new GearDesk --schema samples/gear-desk/gear-desk.sql --ui samples/gear-desk/ui.config.json
```

Add members `sam.dev` (Employee) and `ivy.it` (IT): their sign-in names match `staff.login_username` in the sample data.
