# RoboOps

## Goal
One place for a robotics team to see the fleet live, handle field incidents safely, and release ML models with evidence.

## Users & roles
- **Operator:** sees the fleet, updates robot status, reports incidents.
- **Test Engineer:** records test results (pass rate), investigates and closes non-safety incidents.
- **ML Engineer:** submits model versions for release.
- **Safety Lead:** the only role that approves releases and closes safety stops; deploys approved models.
- **Program Manager:** admin (but can't approve releases or close safety stops either).

## What it tracks
Zones, robots, model versions, test runs, incidents (INC-2026-0001), deployments, audit log.

## Rules
- A release can be approved only with a regression pass rate of at least 95%, and only by a Safety Lead.
- Only approved model versions can be deployed.
- A robot with an open safety stop shows red and halts on the map until a Safety Lead closes it.
- Severity and the robot of an incident can't be changed after reporting; test runs are append-only.
- Every change and refused attempt is in the audit log. Screens update within a second for everyone.

## Changelog
- 2026-11-29 v1: first version.
