# PermitTrack (Developers)

Building permits and inspections for a municipality, used both in the app and from other systems through the REST API.

- **Roles:** Clerk (applicants and permits), Inspector (records inspections), Building Official (approves and issues).
- **Rules** (`ui.config.json`): a permit `lifecycle` whose Approved → Issued step `requires` a passed Final inspection (even
  admins can't skip it), status history written automatically (`permit_status_history`), inspections and history
  append-only, permit numbers `PRM-2026-00001`, audit log.
- **API:** every table has REST endpoints with Swagger docs (`/swagger` in Development). The same rules apply to API calls:
  `api-demo.sh` signs in, tries to issue a permit (refused with a readable message), posts the final inspection as the
  inspector, issues the permit and reads the history.

```bash
./neoapps new PermitTrack --schema samples/permit-track/permit-track.sql --ui samples/permit-track/ui.config.json
```
