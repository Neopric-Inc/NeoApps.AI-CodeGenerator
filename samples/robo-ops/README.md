# RoboOps

Operations for a robotics team: a live 3D map of the fleet (AMRs, forklifts, arms) moving through warehouse, assembly,
charging and test-track zones, plus the ML model releases those robots run. It shows how robotics, automotive and industrial
automation teams can use NeoApps for the work around the robots: experiment and model registry, regression tracking, release
gates, fleet and test ops, incidents and audit. Real-time control and model training stay in the team's own stack.

- **Roles:** Operator (robot status, reports incidents), Test Engineer (records regression runs, investigates incidents),
  ML Engineer (submits model versions), Safety Lead (the only role that approves a release or clears a safety stop),
  Program Manager (oversight, deploys, but can't approve releases or clear a safety stop).
- **Rules** (`ui.config.json`): `editableFields` per role; a `model_versions` lifecycle whose Approved step needs the Safety
  Lead and `pass_rate >= 95`; an `incidents` lifecycle where only the Safety Lead closes a safety stop; deployments may only
  reference Approved models (`allowedReferences`); test runs and the audit log are append-only (`immutable`); severity and
  robot fixed after creation; incident numbers `INC-2026-0001`; audit of every change and refusal.
- **Live:** `"live": {"rooms": {"fleet": "members"}, "tables": {"robots": "fleet", "incidents": "fleet", ...}}`. Any
  committed change reaches every open screen; measured locally at about 15 ms from save to signal.
- **Screen:** `custom/RoboOps.tsx` (Three.js + `joinRoom()`), at `/fleet`, with Fleet and Releases views
  (`?view=releases`); `?wall=1` fills the screen for a control-room TV.

```bash
mkdir -p workspace/RoboOps && cp -r samples/robo-ops/custom workspace/RoboOps/custom
./neoapps new RoboOps --schema samples/robo-ops/robo-ops.sql --ui samples/robo-ops/ui.config.json
ADMIN_U=... ADMIN_P=... API=http://localhost:5131/v1/api python3 samples/robo-ops/acceptance-test.py
```

The acceptance script creates `maria.ops` (Operator), `tom.test` (Test Engineer), `lena.ml` (ML Engineer), `sam.safety`
(Safety Lead) and `pat.pm` (Program Manager) and runs 23 checks, including the release gate, the safety-stop rule and the
live signal arriving within a second. It changes data, so run it on a fresh database.
