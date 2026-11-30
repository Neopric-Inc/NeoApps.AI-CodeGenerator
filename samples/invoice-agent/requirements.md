# Invoice Agent

**Goal.** Accounts payable drops vendor invoices (PDF or photo) into an inbox; an AI agent reads each one and proposes the
vendor, the invoice and its lines; a clerk checks the proposal; an approver approves.

**Users & roles.** AP Clerk (uploads, runs the agent, fixes rows, marks paid). Approver (approves or rejects). Administrator.

**What it tracks.** Inbox documents (title, received, status, the file). Vendors (name, tax number, email, terms).
Invoices (vendor, number, dates, currency, subtotal, tax, total, status, extraction notes). Invoice lines (description,
quantity, unit price, amount, GL account).

**Rules.** Nothing is created until the clerk approves the agent's proposal. Invoices: To review → Approved/Rejected
(Approver) → Paid (AP Clerk); paid invoices are locked. Approvers are notified of new invoices.

**AI.** Extract invoice workflow on inbox documents; AP Agent answers questions over invoices and documents.

**Changelog.** 2026-11-29 v1.
