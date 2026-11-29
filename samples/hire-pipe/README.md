# HirePipe (Data, research and AI utilities)

A hiring pipeline: job openings, applications with résumés, referrals and stages.

- **Roles:** Recruiter (everything), Hiring Manager (reads jobs, moves applications and rates them; only they make offers).
- **Public application form (built in, no code):** Applications → **Share form** → fix the job, tick the job details to show
  above the form, turn on file uploads → post the link anywhere. Candidates need no account; their résumé is stored with the
  application (`ai.documentTables`) and recruiters get a notification.
- **Rules** (`ui.config.json`): a stage `lifecycle` (only the Hiring Manager moves Interview → Offer), email and URL formats,
  rating 1-5, job and email fixed after creation, notifications on new applications, audit log.

```bash
./neoapps new HirePipe --schema samples/hire-pipe/hire-pipe.sql --ui samples/hire-pipe/ui.config.json
```
