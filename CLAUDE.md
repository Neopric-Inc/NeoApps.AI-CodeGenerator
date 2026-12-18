# NeoApps.AI Code Generator: instructions for Claude

This repo turns a MySQL schema into an app: a .NET 10 Web API plus a React admin UI. You'll usually be asked to
**generate an app from someone's requirements**, or to **work on the generator itself**.

## Generating an app from requirements

Work in the app's planning folder `workspace/<App>/` (git-ignored): `requirements.md`, `schema.sql`, `ui.config.json`.

1. **Collect requirements with the user.** Users often don't know exactly what they want yet, so help them shape it.
   Ask in short rounds (2-4 questions each, with multiple-choice options where the tool exists), starting from what they
   already said: the goal and who uses it; the things to track and their key details; how those things relate; who may
   do what; the screens and dashboard numbers they care about; and whether they want AI (questions over documents,
   questions over their data, or AI that creates records). Suggest sensible defaults, and don't ask about what you can
   assume. If the user just wants it built, assume and state your assumptions.
   Keep **`requirements.md`** as the living record, in plain language for the user: Goal · Users & roles · What it
   tracks (with key details) · How things relate · Screens & dashboard · AI · Assumptions · Open questions ·
   Changelog (one dated line per version).
2. **Write the schema.** Follow the rules from `./neoapps guidelines` (also in `src/NeoApps.Mcp/Tools/SchemaGuidelines.cs`):
   - every table: `<singular>_id INT AUTO_INCREMENT PRIMARY KEY` plus the audit columns
     `createdBy, modifiedBy VARCHAR(255) NOT NULL`, `createdAt, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP`,
     `isActive TINYINT(1) NOT NULL DEFAULT '1'`
   - lowercase snake_case names, `FOREIGN KEY ... REFERENCES`, 3-15 tables
   - **never** reuse a built-in table name: `roles`, `users`, `entities`, `permissionmatrix`, `messagequeue`,
     `s3bucket`, `s3bucket_folders`, `dnd_ui_versions`, `project_dnd_ui_versions`, `workflow`, `workflows`,
     `workflows_projects`, `workflow_builds`, `workflow_runs`, `workflow_deployments`, `workflow_triggers`,
     `workflow_trigger_conditions`, `ai_files`, `ai_chunks`, `ai_conversations`, `ai_messages`, `ai_runs`, `versioninfo`, `user_tenants`, `login_attempts`, `user_security`, `number_sequences`, `background_jobs`, `background_job_events`, `job_schedules`, `user_notifications`, `user_notification_settings`, `message_log`, `message_optouts`, `message_inbound`, `share_links`, `member_invites`, `user_emails`, `login_codes`, `user_preferences`, `voice_questionnaires`, `voice_questions`, `voice_sessions`, `voice_answers`, `voice_turns`, `chat_conversations`, `chat_members`, `chat_messages`, `access_audit`, `access_audit_head`, `user_mfa` (use e.g. `members`, `automation_runs`)
   - avoid names that collide with native controller names. Use `job_postings` for hiring so the generated controller does not overwrite Background Jobs.
     The full list (checked by `./neoapps preview`): `access`, `ai`, `aggregate`, `chat`, `fileupload`, `guard`, `jobs`, `live`,
     `messaging`, `notifications`, `payments`, `public`, `shares`, `token`, `voice`, `audit` (e.g. `fee_payments`, `app_notifications`)
   - plain `CREATE TABLE` / `INSERT` only: no `CREATE DATABASE`, `USE`, `DELIMITER`, procedures
   Save it as `workspace/<App>/schema.sql` (copy it to `samples/` if it should be committed).
   **Existing database** (MySQL, PostgreSQL, SQL Server, SQLite): don't write the schema by hand. Have the user
   `export NEOAPPS_SOURCE_DB='postgres://user:pass@host:5432/db'` in their own terminal (never ask for the password in
   chat), run `./neoapps import-db <App> map` (SQLite: `--from file.sqlite`; MCP: `neoapps_import_db`), review
   `import.map.json` with them (rename, `"skip": true` for tables they don't need), preview and `new` as below, then
   `./neoapps import-db <App> copy` (ids kept, re-runnable). Big or public databases: `import-db <App> tables --search …`, then
   `map --only T1,T2 --filters f.json` (row conditions/limits); tell the user the result's `notice`. Source changed: `map`,
   `evolve`, `copy`. See `docs/IMPORT-DB.md`.
3. **Design the UI.** Read the [NeoApps UI design skill](.agents/skills/neoapps-ui-design/SKILL.md) for public pages, admin screens, forms, CMS, or visual themes.
   Plan separate entry paths for visitors and staff when both exist, then write `workspace/<App>/ui.config.json` following `neoapps_ui_config_guide`
   (`src/NeoApps.Mcp/Tools/UiConfigTools.cs`). It sets menu groups, labels, select options and colours for
   status/type columns, list columns, form order, dashboard cards, theme, and `roles` matching how the user described
   who does what. Model enum-like columns as VARCHAR in the schema and give them options here.
   **Preview before generating:** `./neoapps preview <App>` (MCP: `neoapps_preview_app`) checks the plan and writes
   `workspace/<App>/preview.html`, a one-page visual with a data-model diagram, every screen's list and form fields, a
   who-can-do-what matrix, the AI features, and issues to fix. Fix the issues, then show the page to the user
   (publish it as an artifact if you can, otherwise send the file) together with a short plain-language summary, and
   iterate. When the user approves, run `./neoapps preview <App> --save` to record the version (`history/vN/`).
   **Generate:** `./neoapps new <App> --schema workspace/<App>/schema.sql --ui workspace/<App>/ui.config.json` (App = PascalCase identifier, e.g. `TodoApp`).
   Add `--deploy` to build and run it in Docker, and `--template dnd` for the drag-and-drop designer UI (it generates
   components per table: very large schemas, e.g. 100+ tables, exceed the CRA type checker's memory; use the admin UI for those).
   **Custom screens:** if the user needs something the schema-driven UI can't do (a personal summary page, a calculation,
   a one-click action), write it in `workspace/<App>/custom/index.tsx` (exports `extensions`: `routes`, `nav`,
   `dashboardTop`, `recordActions`; example `samples/splitshare/custom`). It is copied into the app on every generate. Custom screens can import only the packages
   pinned in the UI template (`CodeGenerator/ReactTsTemplate3/ReactTsProject/package.json`), now including Meta's Astryx design system
   (`@astryxdesign/core`, `@astryxdesign/theme-neutral`, `@stylexjs/stylex`), `@phosphor-icons/react`, `react-aria-components`, `motion` (animation: `motion/react`) and
   Google's MediaPipe on-device AI (`@mediapipe/tasks-*`, via the helpers `src/neoapps/vision.ts` for camera and photos and
   `src/neoapps/mediapipe/{text,audio,llm,retrieval,decision}.ts`; each engine is bundled only when a screen imports it).
   **Native phone app** (iPhone and Android): `./neoapps mobile <App>` (MCP: `neoapps_mobile_app`) writes `Mobile_Output`
   (React Native, Expo) from the same schema and ui.config, then checks it (type check + Android and iPhone bundles) and
   lists every problem as `{file, line, message, edit?}`: fix and run again until `ok`. Custom phone screens:
   `workspace/<App>/mobile-custom/` (example `samples/gear-desk/mobile-custom`). Store builds use the customer's own
   accounts (`npx eas build`). See `docs/MOBILE.md`.
   **Public pages** (a shop, a booking or contact form for people without a login): add a `Public` role in ui.config.json
   `roles` granting only what visitors need (e.g. `{"products": "r", "orders": "c"}`; never `*`), and pages in
   `custom/index.tsx` `publicRoutes` that call `publicApi(...)`. The generic `v1/api/public/{table}` API exposes only tables
   also listed in `publicApi` (e.g. `{"products": "r", "contact_messages": "c"}`); tables a custom checkout writes (orders)
   stay out of it so visitors can't write them directly. Visitors run as that role through DataGuard (hidden fields,
   read filters, validations apply; rate-limited per IP, `Api:PublicRequestsPerMinute`). Custom public endpoints: route
   `v1/api/public/...`, `[AllowAnonymous]`, `[EnableRateLimiting("public")]`, queries inside
   `using (DataGuard.RunAs(DataGuard.PublicCaller(HttpContext)))`; prices and totals always from the database.
   **Sharing (built in, no code):** members get **Share form** on list pages (a form anyone with the link, or only members,
   can fill in; can show the linked record and its files above it, and accept file uploads such as resumes) and **Share** on
   records (chosen fields of one record). Admins get **Invite link** in Members (a role; by email it sends single-use links
   that sign people in with no password, then they sign in with an emailed code). So a contact form, "apply with a resume"
   (applications table with job_id: Share form with the job fixed, details shown, files on, notify on create) or "let my
   team in" needs no Public role, custom page or code. Details, security model and APIs: `docs/SHARING.md`.
   **Health data (HIPAA safeguards):** `"compliance": {"hipaa": true}` in ui.config.json: append-only, hash-chained access log
   of every view, list, change, export, download, AI question and sign-in (Admin > Access log; read-only `Auditor` role), two-step sign-in
   with an authenticator app (`mfaOptionalRoles` e.g. `["Patient"]`), sign-out after 15 idle minutes (`idleMinutes`), shared
   NeoApps relays off (the app needs its own AI key and email sender), HSTS. Never call an app "HIPAA compliant". See `docs/HIPAA.md`.
   **Live rooms and 3D** (multiplayer games, presence, live cursors, chat, instant refresh): declare rooms in ui.config.json
   `"live": {"rooms": {"arena": "public", "team": "members"}, "maxPeers": 16}` and use `joinRoom()` from `src/neoapps/live.ts`
   in custom screens (example `samples/space-arena`: Three.js multiplayer dogfight with Web Audio; a WebSocket at `/v1/api/live/{room}` relaying JSON up to 4 KB, 60 a second per player; `arena-<code>`
   = separate matches; nothing stored). Add `"tables": {"tickets": "facility"}` to `live` and the server tells that room when a row changes (by anyone: screens, API, AI, jobs);
   screens get `onChange(table, id, action)` and re-read through the API, so no data leaks past the person's access (examples `samples/facility-map`: 3D facility map; `samples/robo-ops`: robot fleet and model release gates). Rooms live in the API process, so apps with live rooms run as one copy. Custom
   screens can import `three` (Three.js) for 3D; Web Audio needs no package.
   **Voice interviews (built in, no config):** structured interviews taken by talking with an AI interviewer (full duplex:
   the person can interrupt), tapping options or typing, with live answers, branching ("only ask if"), required questions,
   review and an optional record created on submit. Put the questionnaires in ui.config.json `"voice": {"questionnaires": [...]}`
   (they appear in the app by themselves; example `samples/voice-intake`, 40 questions with branching); admins can also edit them in
   Admin > Interviews; members take them from Interviews. Speech runs on Azure Speech (`SPEECH_KEY` + `SPEECH_REGION`, used first when set) or NVIDIA (`NVIDIA_API_KEY`, the AI key when the AI is on
   NVIDIA's API, or NeoApps Cloud's relay for demo-AI apps), otherwise in the browser. Admin > Interviews > Test voice service checks it from the server. A questionnaire can set `"language"`.
   So a voice intake, screening or survey needs no tables, custom screen or code. `"voice": false` turns it off. Details: `docs/VOICE.md`.
   **Team chat and calls (built in):** `"chat": true` in ui.config.json gives members WhatsApp-style direct and group chat
   (read receipts, typing, online, bell notifications) and voice/video calls of up to 4 people (WebRTC between browsers;
   `{"calls": false}` = chat only). Don't model message tables. Apps with chat run as one copy. Strict networks need TURN
   (secret settings `CLOUDFLARE_TURN_KEY_ID` + `CLOUDFLARE_TURN_API_TOKEN`, or `CHAT_TURN_URLS`/`_USERNAME`/`_CREDENTIAL`). See `docs/CHAT.md`.
   **AI:** if the app needs document Q&A, "ask your data", or AI-driven record creation, add an `ai` section to the
   ui.json (assistant instructions, `documentTables`, `tools`, `workflows`; see the guide) instead of modelling chat
   tables. It runs on the Claude API when the API process has `ANTHROPIC_API_KEY` set (never put the key in files).
   **Background jobs:** for long-running work (AI workflows already use it; imports, batch runs, anything that should
   pause for a person's approval), write a `JobHandler` subclass in `workspace/<App>/custom-api/*.cs` (namespace
   `nkv.MicroService.API.Custom`, replaced by the app name; example `samples/custom-api-example/`). It runs on the
   RabbitMQ worker as the user who started it (`DataGuard.RunAs`), reports progress (`ctx.Progress`), can pause
   (`ctx.AwaitApproval`) and resume (`ResumeAsync`). **Scheduled runs** (every 14 days, daily reminders, nightly jobs) go in ui.config.json `jobs.schedules` (AI workflow per row, a reminder, or a job kind; see the guide): they work on serverless cloud apps too (Service Bus scheduled wake-ups). API: `POST /v1/api/Jobs {kind, input}`, `GET /Jobs/{id}/events?after=N`
   (long-poll), `POST /Jobs/{id}/approve|reject|cancel`, `GET /Jobs`, `GET /Jobs/{id}/files/{name}`. UI: `src/neoapps/jobs/`
   (`startJob`, `useJobFeed`, `<JobFeed/>`, `<JobFiles/>`). Jobs attach evidence with `ctx.AttachFile` (shown inline).
   NuGet packages and Playwright browsers: `custom-api/packages.json` (`{"packages": {...}, "browsers": ["chromium"]}`);
   browser example `samples/custom-api-browser/` (restrict hosts with `Browser:AllowedHosts`).
   **Customer messages** (email, SMS, WhatsApp to people who aren't members: confirmations, reminders, overdue notices):
   add `messaging` to ui.config.json (contacts table with email/phone and consent columns, message rules on a status
   change or a `jobs.schedules` entry with `"message"`; see the guide and `docs/MESSAGING.md`). Starts in test mode
   (`"live": false`, copies to `testTo`). Keys are secret settings, never in files or chat: `SMTP_PASSWORD`,
   `TWILIO_ACCOUNT_SID`/`TWILIO_AUTH_TOKEN`, `WHATSAPP_TOKEN`/`WHATSAPP_APP_SECRET`/`WHATSAPP_VERIFY_TOKEN` (cloud:
   `https://cloud.neoapps.ai/apps/<slug>/secrets`). WhatsApp and marketing need opt-in; STOP and unsubscribe are automatic.
   Admin > Messages shows status, webhooks, a test send and the log.
   **Payments** (a shop, bookings, invoices paid by card and/or at pickup): add `payments` to ui.config.json (orders table,
   total and status columns, `online`/`pickup`; see the guide and `docs/PAYMENTS.md`). No Stripe keys and no code: on
   NeoApps Cloud the owner clicks **Set up payments** on the dashboard and fills in Stripe's form; storefronts call
   `startCheckout(id)` from `src/neoapps/payments`. The amount always comes from the database. NeoApps keeps 1% of card payments.
   **Layout and design:** the menu is a left sidebar by default. For a menu across the top, a dark sidebar, icons only,
   a footer, an announcement bar, fonts, phone bottom tabs or the user's own website look, add `layout` to ui.config.json
   (`nav`: sidebar | top | top+sidebar | rail; header, sidebar, brand, footer, style, mobile, public; see the guide). For a
   design the settings can't make, write `extensions.layout` in `custom/index.tsx` (receives `LayoutProps`: nav already
   filtered by permissions, the page, and built-in parts; always place `parts.HeaderActions` and, on phones,
   `parts.MobileNav`); example `samples/harbor-health`. Then run `./neoapps layout-check <App> [--rtl] [--public /page]`,
   look at the screenshots in `workspace/<App>/layout-check/` and fix what it reports. See `docs/LAYOUT.md`.
   **Languages:** for apps used in more than one language, add `i18n` to ui.config.json (`default`, `languages`,
   `translations` of the app's own words keyed by the English text shown; see the guide). Built-in screens are already
   translated into 42 languages (right-to-left included), each user picks theirs (saved per user), and browser page
   translation is switched off. `./neoapps preview` lists app words still missing a translation per language.
   Custom screens use `t()` from `src/neoapps/i18n`.
   **Data rules:** for multi-tenant apps, customer portals (customers see only their own rows), status workflows, approvals,
   audit trails, domain events, SLAs, plan limits, field validation (formats, ranges, date order, totals) or automatic numbers (INV-2026-00001), add the `tenancy`, `rowScopes`, `hiddenFields`, `editableFields`, `readFilters`, `lifecycles`, `validations`, `numbering`, `immutable`, `audit`, `outbox`, `jobs` and `limits` sections to ui.config.json (see the guide).
   Rules that depend on the person (ABAC): `actorProfile` (each person's row), lifecycle step `check` (approval limits and
   escalation: `{"column": "amount", "lte": {"me": "approval_limit"}}`), step `otherwise` (when the check fails, move the record to that state, e.g. `"Escalated"`, instead of refusing), step `creates` (an invoice on approval, once),
   `allowedReferences` (only assigned, active projects in pickers and on save) and `budgets` (monthly totals per person,
   checked under a row lock). Refused writes, and changes aimed at records outside the person's scope, are audited as `<table>.denied`. `samples/auditdesk/acceptance-test.sh` exercises all of them.
   Use these sections instead of hand-writing checks: the generated API enforces them on every query (`Utility/DataGuard*.cs`). After deploying,
   run `./neoapps test <App>` and report the result (tenant isolation per table, row scopes, append-only tables, lifecycle steps).
4. **When requirements change** (they will): add a changelog line to `requirements.md`, update the schema and UI config,
   and run `./neoapps preview <App>`. It opens with **What changed since the last version**: tables and columns added,
   removed or changed, relations, role permissions, AI workflows and the menu, with changes highlighted in the diagram.
   Confirm with the user, then apply it **keeping the data**: `./neoapps evolve <App> --name "<change>" --plan` shows the
   migration (show it to the user; mention anything under `skipped` or `warnings`), and `./neoapps evolve <App> --name "<change>"`
   writes `workspace/<App>/migrations/M<ts>_<Name>.cs` (FluentMigrator, Up/Down), backs up, migrates, grants new tables to
   existing roles, regenerates API + UI and saves the version (MCP: `neoapps_evolve_app`). Drops need `--allow-destructive`;
   renames need a hint (`--renames file.json`: `{"old_table":"new_table","table.old_col":"new_col"}`). The generated API
   applies pending migrations on startup, so a deploy moves other databases forward in place.
   Only use `./neoapps new` again when the user wants a fresh database (it resets test data; existing migrations are
   baselined). UI-only changes (labels, options, menu, list columns) can use `./neoapps ui <App> --set changes.json`.
5. **Going live:** `./neoapps deploy <App> --target cloud --region us|ca` (MCP: `neoapps_deploy_app` with `target: "cloud"`).
   If this computer isn't signed in, it opens cloud.neoapps.ai in the browser (sign up or sign in, pick a plan, approve) and the job
   log shows the link and code: show both to the user while the job waits (`./neoapps cloud login` does the same on its own).
   Ask the user which region their data must live in on the first cloud deploy; it is fixed after that.
   If the result has `checkoutUrl`, show it and deploy again after payment. Sign-in: tell the user the result's `signIn` line (the app's
   admin is their own NeoApps login); never show the local admin password for the cloud app. If it doesn't work:
   `./neoapps cloud reset-admin <App>` (MCP: `neoapps_cloud_reset_admin`). Users who don't want to install anything can use the
   connector `https://cloud.neoapps.ai/mcp` instead (builds run on NeoApps servers). See `docs/CLOUD.md`.
   AI keys for a cloud app: send the user to `https://cloud.neoapps.ai/apps/<slug>/ai` (signed in to NeoApps, they pick Anthropic or an
   OpenAI-compatible endpoint and paste the key there; it is tested, kept only on the app's server and never shown again). Technical
   users can instead run `./neoapps cloud env set <App> ANTHROPIC_API_KEY` in their own terminal. Never ask for a key in the chat; if one
   is pasted, tell them to revoke it and create a new one.
6. **Report back:** web URL, Swagger URL, admin username/password (printed by the command and kept in
   `workspace/<App>/project.json`), and where the code is (`1_<ticks>/<App>/DotNet_Output/solution/<App>` and
   `.../ReactTs_Output3`).

### Environments

| Situation | What to do |
|---|---|
| Docker available (user's Mac/PC) | `./neoapps new ... --deploy`. Shared MySQL (3307), Redis and RabbitMQ start automatically. |
| No Docker (Claude Code cloud session, CI) | `sudo ./scripts/sandbox-deps.sh` once, then `export NEOAPPS_SKIP_INFRA=true NEOAPPS_MYSQL_PORT=3306` before `./neoapps new ...` (without `--deploy`). Run the app as shown below. |
| User's machine, not cloned yet | `curl -fsSL https://raw.githubusercontent.com/Neopric-Inc/NeoApps.AI-CodeGenerator/main/install.sh \| bash` installs to `~/.neoapps`, puts `neoapps` on PATH and registers the MCP server with Claude Code / Claude Desktop (`./scripts/setup.sh` does the same for an existing clone). The same operations are exposed as `neoapps_*` tools. |

Running a generated app without Docker:

```bash
cd 1_*/<App>/DotNet_Output/solution/<App>/<App>.API
ASPNETCORE_URLS=http://0.0.0.0:5100 dotnet run            # GET /health, /swagger
cd ../../../../ReactTs_Output3                            # .env already points at the API port
npm install && npm run build && npm run preview                # Vite; serves build/ on :3100
```

Production settings of a generated API (`appsettings.json`, override with env vars such as `Cors__AllowedOrigins`):
`Cors:AllowedOrigins` (set to the generated UI's origin; any origin only in Development), `Swagger:Enabled` (Swagger is on
in Development only), `Api:MaxPageSize` (default 1000), `Api:MinThreads` (64), `Logging:LogSql` (off). Unexpected errors return a generic message
with a reference (the `X-Correlation-Id` header) and are logged server-side; `/health/ready` checks MySQL, Redis and RabbitMQ.
`--deploy` runs the API in Production with the UI origin allowed and Swagger on for local use.
Sign-in protection (`Auth` in appsettings): lockout after `MaxFailedLogins` failures for `LockoutMinutes`, per-IP rate limit
(`LoginsPerMinutePerIp`), password rules (`MinPasswordLength`, letters + digits), access tokens of `TokenMinutes` (8h).
Sign-out (`POST /Access/logout`), password/role/active changes and `POST /Access/members/{id}/sign-out` end existing sessions
(checked per request, 30s cache per API instance); `POST /Access/members/{id}/unlock` clears a lockout; `PUT /Access/me/password`.
Tests that sign in many users quickly need a higher `Auth__LoginsPerMinutePerIp`.

Pass the key to the API from the environment, e.g. `set -a; . ~/secrets/anthropic.env; set +a` before `dotnet run`
(`--deploy` forwards `ANTHROPIC_API_KEY` into the container). AI endpoints: `/v1/api/Ai/status`, `files`, `ask`,
`conversations`, `workflows/{id}/preview|apply`.

Login: `POST /v1/api/Token {"username","password"}` → `document.accessToken`. Use it as a Bearer token on `/v1/api/<Table>`.
The web UI never holds the token: `/Token` also sets an HttpOnly `neoapps_session` cookie (requests with the
`X-NeoApps-Client` header get no token in the body; cookie-authenticated writes need that header). With `--deploy` the UI
calls the API on its own origin (nginx proxies `/v1/api/`) and the API port is published on 127.0.0.1 only.
Rows are owner-scoped (`createdBy`/`modifiedBy` hold the workspace owner); sample rows in schema.sql are assigned to the owner when the database is first set up, whatever `createdBy` they were written with.
Who really created or last changed a row is in `created_by_user`/`modified_by_user` (`<user> via AI` for AI writes, `system` for jobs):
added to every app table automatically and stamped by DataGuard on every write, so don't put them in schema.sql.

### Verify before you say it works

- `./neoapps new` exits 0 and `backendWarnings` / `frontendWarnings` are empty.
- The generated solution builds: `dotnet build <App>.sln`. The UI builds: `npm run build`.
- `/health` returns ok, login returns a token, and one create + list call succeeds.
- When the app has a `layout` or a custom layout: `./neoapps layout-check <App>` reports no errors.
- When ui.config.json has data rules: `./neoapps test <App>` passes (writes workspace/<App>/guard-test-report.json).
- `GET /v1/api/Access/me` returns the admin's permissions. Log into the UI and open a list page and a form.
- When the app has AI workflows or custom jobs: start one (`POST /v1/api/Jobs`), follow `GET /Jobs/{id}/events` until
  `awaiting_approval` or `completed`, and approve it. Without a real key, set `AI__BaseUrl` to a stand-in server.

## Working on the generator

- `CodeGenerator/`: generator (.NET 10 console app). `Program.cs` is the backend generator and `Reactjs/Functions.cs`
  the frontend one. Both are large legacy files built on string templates, so make surgical edits.
- Templates: `CodeGenerator/DotNetMySQLTemplate/` (`*.txt` snippets plus `solution/nkv.MicroService`, renamed per app) and
  `CodeGenerator/ReactTsTemplate{1..4}/` (1 = drag-and-drop, 3 = admin UI: React 19 + MUI 9 + Vite; `.env` `REACT_APP_*`
  values are read as `import.meta.env.REACT_APP_*`).
- `CodeGenerator/Infrastructure/`: config loading (`--config` JSON or the legacy `PARAMETER` env var), `SchemaReader`
  (always scoped to `DATABASE()`), `MySqlScript` (statement splitter), `ProcessRunner`.
- `CodeGenerator/ReactUiKit/`: the schema-driven admin UI copied into every admin frontend (`src/neoapps/*`).
  `Infrastructure/UiKit.cs` installs it and writes `public/schema.json` (from the DB) and `public/ui.config.json`,
  and seeds roles. The old per-table components are removed from the admin UI output. `src/custom/` is the
  extension point for app-specific screens (empty by default; replaced by `workspace/<App>/custom/` when present).
- Migrations: `src/NeoApps.Mcp/Services/SchemaMigrations.cs` diffs `information_schema` against the parsed schema.sql
  (`AppPreview.Parse`) and renders the FluentMigrator class; `MigrationRunner.cs` builds `src/NeoApps.Migrator` with the
  app's migrations compiled in. Helpers used by generated migrations (`GrantNewTable`, `EnsureRole`, `AddToSavedMenu`,
  `WithAuditColumns`...) and the startup runner live in the template's `<App>.API/Migrations/MigrationSupport.cs`
  (namespace `NeoApps.Migrations`, shared with the migrator). `versioninfo` is FluentMigrator's history table and is
  excluded from code generation.
- RBAC: `AccessController` (template API) serves `/v1/api/Access/me`, members, roles, the permission grid and the
  saved UI config. Role templates are `permissionmatrix` rows with `user_id IS NULL`, and members get copies.
  Passwords use BCrypt (`Utility/PasswordHasher.cs`).
- `src/NeoApps.Mcp/`: MCP server and CLI (`Cli.cs`). Both use the same services; the generator runs as a child process.
- Build: `dotnet build NeoApps.slnx`. **Test any generator change by generating an app and building it**
  (`./neoapps new TestApp --schema samples/todo-app/todo-app.sql`, then build the generated `.sln` and run `npm run build`).
- The generator reads templates relative to `CodeGenerator/` and writes apps to `../1_<ticks>/`. Never commit
  `1_*/` or `workspace/` (both are git-ignored).
- MySQL must run with `lower_case_table_names=1`: generated SQL mixes the casing of table names.
- Data rules live in the template's `Utility/DataGuard.cs` (tenancy, SQL choke point: every generated command runs through
  `DataGuard.Apply`/`DataGuard.NonQuery`), `DataGuard.Scopes.cs` (row scopes), `DataGuard.Rules.cs` (lifecycles, immutability, audit, outbox, limits, SLA), `DataGuard.Validation.cs` (field validations), `DataGuard.Numbering.cs` (numbering) and
  `GuardJobs*.cs` (outbox publisher, deadline job). Any new data-access code must execute through them.
- Background jobs live in the template's `<App>.API/Jobs/` (`JobHandler`, `JobStore` = MySQL tables `background_jobs` /
  `background_job_events`, schedules in `job_schedules`; `JobQueue` = RabbitMQ, `JobSignals` = Redis pub/sub, `JobWorker` = hosted consumer) and
  `Controllers/JobsController.cs`; they're registered in `startup.txt` (the generated Startup.cs comes from it, not from
  the solution folder). Code outside a web request must run inside `DataGuard.RunAs(caller)`: otherwise `DataGuard.Current`
  is null and queries are not scoped. `workspace/<App>/custom-api/` is copied by `NeoAppsTools.CopyCustomApi`, which also writes
  its `packages.json` into the API csproj (`<ItemGroup Label="custom-api">`) and the browser install step into the API
  Dockerfile (between `# >>> custom-api browsers` markers; `Program.cs` handles `--install-browsers` before building the host).
- Never commit credentials. Generated apps get a random JWT secret, and S3 keys come from env vars.
