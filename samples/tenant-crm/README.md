# TenantCRM (Platform and SaaS ideas)

A CRM you can sell to many companies: one app, one database, each company's data kept apart, with plan limits.

- **Roles:** Sales Rep (accounts, contacts and deals of their own company). Members get a company (tenant) in Admin > Members.
- **Rules** (`ui.config.json`): `tenancy` on `tenant_id` (every read filtered, the column forced from the sign-in on every
  write, foreign keys must stay inside the company; forms don't ask for it), `limits` (contacts per company from its active
  subscription: the free plan stops at 5), a deal stage `lifecycle`, email format, audit log.
- Verified with `./neoapps test TenantCRM` (tenant isolation on every table): 23/23 passed.

```bash
./neoapps new TenantCRM --schema samples/tenant-crm/tenant-crm.sql --ui samples/tenant-crm/ui.config.json
```

Add members `nina.northwind` (tenant 1, Business plan) and `ben.bluepeak` (tenant 2, Free plan), both Sales Rep.
