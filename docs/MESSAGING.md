# Customer messaging: email, SMS and WhatsApp

Messages to people who are **not app members**: customers, patients, parents, applicants. Booking confirmations,
reminders, overdue notices, review requests. (Members are told through `notifications`: the bell and member email.)

It is configuration only: the assistant writes the `messaging` section of `ui.config.json`, the user adds provider keys as
secret settings, and every generated app already has the engine (`Utility/DataGuard.Messaging.cs`, `Utility/Messaging.cs`,
`Controllers/MessagingController.cs`, Admin > Messages in the UI).

## The plan

```json
"messaging": {
  "live": false,
  "testTo": { "email": "owner@example.com", "sms": "+15065550100", "whatsapp": "+15065550100" },
  "dailyLimit": 300,
  "quietHours": { "from": "21:00", "to": "08:00", "timezone": "America/Toronto" },
  "email": { "from": "Acme <hello@acme.com>", "replyTo": "help@acme.com", "smtpHost": "smtp.sendgrid.net", "smtpPort": 587, "smtpUser": "apikey" },
  "sms": { "from": "+15065550100" },
  "whatsapp": { "provider": "twilio", "from": "+15065550100" },
  "contacts": [ { "table": "customers", "email": "email", "phone": "phone", "name": "full_name",
                  "consent": { "whatsapp": "whatsapp_opt_in", "sms": "sms_marketing_opt_in" } } ],
  "messages": [
    { "id": "booking_confirmed", "table": "bookings", "when": { "to": "Confirmed" }, "to": "customer_id",
      "channels": ["email", "sms", "whatsapp"], "subject": "Booking {booking_number} confirmed",
      "body": "Hi {customer.full_name}, see you on {start_date}.",
      "whatsapp": { "template": "HX...", "params": ["{customer.full_name}", "{start_date}"] } },
    { "id": "invoice_overdue", "table": "invoices", "when": { "on": "schedule" }, "to": "customer_id",
      "channels": ["email"], "subject": "Invoice {id} is overdue", "body": "Hi {customer.full_name}, ..." }
  ]
},
"jobs": { "schedules": [ { "id": "overdue_daily", "every": "1d", "at": "09:00", "message": "invoice_overdue",
                           "forEach": { "where": { "invoice_status": "Overdue" } } } ] }
```

- **When:** like notifications (`{"to": state}`, `{"changed": column}`, `{"on": "create"}`), or `{"on": "schedule"}` with a
  `jobs.schedules` entry that has `"message"` (each matching row at most once per run day).
- **To:** `"self"` when the rule's table is a contacts table, else the column pointing at one. `{customer.full_name}` reads
  through `customer_id`.
- **Channels:** every listed channel the contact has an address for (`"firstAvailable": true` sends only the first).
  Phone numbers are normalized to E.164 (10-digit numbers get +1).

## Keys (secret settings, never in the plan or a chat)

| Channel | Plan | Secret settings |
|---|---|---|
| Email | `email.from`, `smtpHost`, `smtpPort`, `smtpUser` (`"ssl": false` only for local tests) | `SMTP_PASSWORD` |
| SMS | `sms.from` (Twilio number or Messaging Service SID `MG...`) | `TWILIO_ACCOUNT_SID`, `TWILIO_AUTH_TOKEN` |
| WhatsApp via Twilio | `whatsapp: {provider: "twilio", from}`; templates are Content SIDs (`HX...`) | the Twilio keys |
| WhatsApp via Meta | `whatsapp: {provider: "meta", phoneNumberId}`; templates by name + `language` | `WHATSAPP_TOKEN`, `WHATSAPP_APP_SECRET`, `WHATSAPP_VERIFY_TOKEN` |

On NeoApps Cloud the user adds them on `cloud.neoapps.ai/apps/<slug>/secrets`. Customer email always uses the app's own
sender: the NeoApps relay only sends sign-in and member emails, so one app can't hurt every app's delivery.

## Safety built in

- **Test mode** until `"live": true`: messages go only to `testTo`, prefixed `[Test, for <real address>]`; channels without
  a test address are logged as `test` and not sent.
- **Consent:** an opt-out always wins (STOP / UNSUBSCRIBE / CANCEL / END / QUIT replies, the email unsubscribe link;
  START / UNSTOP undoes a STOP). WhatsApp and `"kind": "marketing"` also need the contact's consent column to be true.
  Blocked messages are logged with the reason.
- **WhatsApp:** official Business Platform only (Twilio or Meta Cloud API). Free text only within 24 hours of the
  customer's last message; otherwise the approved template.
- **Email:** HTML + text, `List-Unsubscribe` and one-click `List-Unsubscribe-Post` (RFC 8058); the link opens a page with a
  button (link scanners don't unsubscribe anyone). Needs the app's public address (`Notifications:AppUrl`).
- **Limits:** `dailyLimit` (default 300 a day; the rest waits for tomorrow), `quietHours` (held until they end), up to 5
  attempts with backoff; provider refusals (bad number, 4xx) fail at once without retrying.
- **Log:** every message in `message_log` (status queued / sent / delivered / failed / blocked / test), replies in
  `message_inbound` (linked to the contact by phone), opt-outs in `message_optouts`.

## Webhooks (shown in Admin > Messages)

| Provider | URL | Verified by |
|---|---|---|
| Twilio "A message comes in" (SMS and WhatsApp numbers) | `/v1/api/public/messaging/twilio` | `X-Twilio-Signature` with `TWILIO_AUTH_TOKEN` |
| Twilio status (set on every message automatically) | `/v1/api/public/messaging/twilio/status` | same |
| Meta WhatsApp | `/v1/api/public/messaging/whatsapp` (GET verify, POST events) | `WHATSAPP_VERIFY_TOKEN`, `X-Hub-Signature-256` with `WHATSAPP_APP_SECRET` |
| Email unsubscribe | `/v1/api/public/messaging/unsubscribe` | HMAC-signed link |

Unsigned webhook requests get 403.

## Admin API

`GET /v1/api/Messaging/status` (mode, channels ready / what's missing, today's count, webhooks), `GET /Messaging/log`
(`table`, `record`, `contactTable`, `contactId`, `status`, `channel`, paging), `GET /Messaging/inbound`,
`POST /Messaging/test {channel, to, text}` (sends now in any mode), `POST /Messaging/send {message, recordId}`.
Administrators only; tenant users see their tenant's messages.

## Testing without real providers

`Messaging:TwilioBaseUrl` and `Messaging:WhatsAppBaseUrl` point the app at stand-in servers, and an SMTP server on
localhost with `"ssl": false` takes the email.
