# ClientPulse (Client services and agencies)

A client portal for an agency: projects, weekly status updates and deliverables that clients approve.

- **Roles:** Account Manager (everything), Client (their own company's projects, updates and deliverables).
- **Rules** (`ui.config.json`): `rowScopes` by `client_id` (clients reach only their own rows, through projects to updates
  and deliverables), `hiddenFields` (clients never receive a project's budget or internal notes), `editableFields` (clients
  change only the approval status and feedback), a deliverable `lifecycle` (only the client approves), feedback required
  when changes are requested, audit log.

```bash
./neoapps new ClientPulse --schema samples/client-pulse/client-pulse.sql --ui samples/client-pulse/ui.config.json
```

Add members `alex.am` (Account Manager) and `emma.harbour` (Client): `emma.harbour` matches a client contact in the
sample data.
