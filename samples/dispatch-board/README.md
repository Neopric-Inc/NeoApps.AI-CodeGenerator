# DispatchBoard (Live boards, maps and 3D)

A live dispatch board for a field service team: dispatchers assign jobs, technicians update them from their phones, and
every open screen changes within a second.

- **Roles:** Dispatcher (assigns and manages jobs), Technician (sees only their own jobs, changes only status and notes).
- **Rules** (`ui.config.json`): `rowScopes` by `technician_id`, `editableFields`, a job `lifecycle`
  (Unassigned → Assigned → En route → On site → Done), a technician required once assigned, job numbers `JOB-0001`, audit log.
- **Live:** `"live": {"rooms": {"dispatch": "members"}, "tables": {"jobs": "dispatch", ...}}`. Screens re-read changed
  jobs through the API, so a technician never receives other technicians' jobs.
- **Screen:** `custom/DispatchBoard.tsx` at `/board`: a board with a column per technician for dispatchers, and a
  phone-sized "My jobs today" list with one big button per step for technicians.

```bash
mkdir -p workspace/DispatchBoard && cp -r samples/dispatch-board/custom workspace/DispatchBoard/custom
./neoapps new DispatchBoard --schema samples/dispatch-board/dispatch-board.sql --ui samples/dispatch-board/ui.config.json
```

Add members `dina.dispatch` (Dispatcher) and `maya.tech` (Technician; matches a technician in the sample data).
