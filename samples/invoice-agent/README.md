# Invoice Agent (AI agents)

An accounts-payable inbox with an AI agent: drop in a vendor invoice (PDF or photo), click **Extract invoice**, and the
agent reads it and proposes the vendor (only when it's new), the invoice and every line with a GL account guess. Nothing
is saved until the clerk reviews the proposal and approves it; an approver then approves the invoice.

- **Roles:** AP Clerk (uploads, runs the agent, fixes rows, marks paid), Approver (approves or rejects).
- **AI** (`ui.config.json` `ai`): `documentTables: ["inbox_documents"]` (a Files panel on each inbox document),
  the `extract_invoice` workflow (targets vendors, invoices, invoice lines; checks that lines add up to the subtotal
  and subtotal + tax to the total, and writes any mismatch in `extraction_notes`), and the AP Agent assistant for questions
  such as "Which invoices are due in the next 14 days?".
- **Rules:** invoice `lifecycle` (To review → Approved or Rejected by the Approver → Paid by AP Clerk; paid invoices locked),
  approvers notified of new invoices.
- `sample-invoice.pdf` is a fictional invoice for trying it (`make-sample-invoice.py` makes it).

```bash
./neoapps new InvoiceAgent --schema samples/invoice-agent/invoice-agent.sql --ui samples/invoice-agent/ui.config.json
```

The agent runs when the API has an AI key (`ANTHROPIC_API_KEY`, or an OpenAI-compatible endpoint). On NeoApps Cloud the
owner sets it at `https://cloud.neoapps.ai/apps/<slug>/ai`; never put a key in files.
