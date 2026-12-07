# Health data safeguards (HIPAA)

Apps that keep patient data (protected health information) turn on the safeguards in ui.config.json:

```json
"compliance": { "hipaa": true, "mfaOptionalRoles": ["Patient"], "idleMinutes": 15 }
```

(`mfaOptionalRoles` and `idleMinutes` are optional.)

They are technical safeguards that support a customer's HIPAA program. They don't make an app "HIPAA compliant" by
themselves: that also takes a Business Associate Agreement (BAA) between NeoApps and the customer (and Microsoft's, which
covers Azure), the customer's own policies, risk analysis, access reviews and staff training.

NeoApps signs a BAA for apps on NeoApps Cloud: email info@neopric.com with "BAA" in the subject.

## What the switch does

| Safeguard | How |
|---|---|
| Access log | Every record opened (`view`), list and search (`list`/`search`, with the ids returned), create, update and delete (with the values changed), export, print, file download and upload, AI question, sign-in, failed sign-in, sign-out, and member, role and settings change: who, role, when (UTC), IP, table, record. Built-in table `access_audit`. |
| Can't be changed | Database triggers refuse UPDATE and DELETE on `access_audit`. Each entry carries the SHA-256 of the one before it (`prev_hash`, `entry_hash`; head in `access_audit_head`), so **Verify log** finds any entry changed, removed or inserted around the app, including by someone with full database rights who drops the triggers or empties the table. |
| Retention | The app never removes entries: they are kept at least 6 years (HIPAA's documentation retention period) and as long as the database. |
| Who reads it | **Admin > Access log**: administrators and the read-only **Auditor** role (created automatically, no access to records unless granted). In multi-tenant apps only platform-level members. Reading or exporting the log is itself logged. |
| Two-step sign-in | Everyone signs in with a password (or emailed code, or invite) **and** a 6-digit code from an authenticator app (TOTP, RFC 6238). Set up at the first sign-in with a QR code; 10 one-time recovery codes are shown once. Codes work once; wrong codes count toward the lockout. Administrators reset it in Members (lost phone). Roles listed in `"mfaOptionalRoles"` (e.g. `["Patient"]`) may skip it; `"mfa": false` turns it off. Table `user_mfa` (secret encrypted). |
| Automatic sign-out | After 15 minutes without activity (`"idleMinutes"`, 5-60). Sessions expire on the server after that long and are renewed while the person works; a notice a minute before offers to stay signed in. |
| No shared relays | NeoApps Cloud's demo AI, NeoApps speech and the email relay are off: the app uses its own AI key, speech key and sender (SMTP or Azure Communication Services), under the customer's own agreements. |
| Encryption in transit | HTTPS only on NeoApps Cloud (HTTP redirects); TLS 1.2+ to the database, file storage and queue; `Strict-Transport-Security` on every HTTPS response; TLS 1.2/1.3 only when the API serves HTTPS itself. |
| Encryption at rest | NeoApps Cloud (serverless): Azure SQL transparent data encryption and Azure Storage encryption, AES-256, including backups. Self-hosted: the customer's database and disk encryption. Admin > Access log shows what the app can check. |

## APIs

`GET /v1/api/Audit?actor=&table=&record=&action=&from=&to=&page=&size=` · `GET /Audit/export` (CSV) · `GET /Audit/verify` ·
`GET /Audit/status` · `POST /Audit/event {action: "export"|"print", table, count}` (any member; the UI calls it after an export).
Two-step sign-in: `POST /Token` (and the emailed-code and invite sign-ins) answer `{mfa: "setup"|"verify", ticket}` instead of a session;
`POST /Token/mfa/setup {ticket}` → `{key, uri}`; `POST /Token/mfa {ticket, code}` → session (+ `recoveryCodes` once);
`POST /Access/members/{id}/mfa/reset` (admin). `POST /Token/refresh` renews an active session.
Entries reach the log within about half a second (one background writer per API copy, in order, under a row lock).

## Self-hosting checklist

HTTPS with TLS 1.2+ in front of the app; MySQL with TLS and encrypted storage (or Azure SQL / SQL Server with TDE); backups
encrypted and access-controlled; the database user allowed to create triggers (otherwise Admin > Access log warns that the
log is not append-only); the app's own AI, speech and email keys.
