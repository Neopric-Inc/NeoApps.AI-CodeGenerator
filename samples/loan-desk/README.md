# LoanDesk (Industry apps)

Loan applications with approval limits and escalation, for a lender or credit union.

- **Roles:** Loan Officer (creates and submits applications), Underwriter (approves within their own limit),
  Credit Committee (approves what is escalated).
- **Rules** (`ui.config.json`): each underwriter's `approval_limit` comes from their row (`actorProfile`). Approving above it
  routes the application to Escalated instead (`check` + `otherwise`); only the committee approves escalated ones. Amount
  and applicant are fixed after creation, statuses are recorded in `application_status_history`, application numbers
  `LN-2026-00001`, field validation (credit score 300-900, minimum loan), audit log.

```bash
./neoapps new LoanDesk --schema samples/loan-desk/loan-desk.sql --ui samples/loan-desk/ui.config.json
```

Then add members (Members page) with the roles above, and set `login_username` on the underwriters' rows to their
sign-in names (`priya.uw` has a $50,000 limit in the sample data).
