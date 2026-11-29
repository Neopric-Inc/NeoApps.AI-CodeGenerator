# FairJudge (Education, communities and events)

Science fair judging with a live leaderboard for the hall screen.

- **Roles:** Judge (scores only the projects assigned to them, sees only their own scores), Organizer (everything).
- **Rules** (`ui.config.json`): `allowedReferences` through `judge_assignments` (the project picker offers only a judge's
  assigned projects, and the API refuses others), `rowScopes` (judges see their own scores), scores 1-10, project and judge
  fixed after a score is saved, audit log.
- **Live:** `"live": {"rooms": {"fair": "members"}, "tables": {"scores": "fair"}}`; `custom/Leaderboard.tsx` at `/leaderboard`
  ranks projects by average score and highlights the one that just changed.

```bash
mkdir -p workspace/FairJudge && cp -r samples/fair-judge/custom workspace/FairJudge/custom
./neoapps new FairJudge --schema samples/fair-judge/fair-judge.sql --ui samples/fair-judge/ui.config.json
```

Add members `maria.judge` (Judge; assigned P-03, P-05 and P-07 in the sample data) and `olivia.org` (Organizer).
