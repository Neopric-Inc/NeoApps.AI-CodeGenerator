using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;

namespace NeoApps.Mcp.Tools;

/// <summary>Reading, merging and documenting ui.config.json, the file that shapes the generated admin UI.</summary>
internal static class UiConfigTools
{
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static JsonObject? Read(string file) =>
        File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file), documentOptions: Lenient) as JsonObject : null;

    public static string Normalize(string json) => Parse(json).ToJsonString(Pretty);

    /// <summary>RFC 7386-style merge: objects merge recursively, null deletes, everything else replaces.</summary>
    public static string Merge(JsonObject? current, string changes)
    {
        var target = current ?? new JsonObject();
        MergeInto(target, Parse(changes));
        return target.ToJsonString(Pretty);
    }

    private static void MergeInto(JsonObject target, JsonObject patch)
    {
        foreach (var (key, value) in patch.ToList())
        {
            if (value is null) { target.Remove(key); continue; }
            if (value is JsonObject po && target[key] is JsonObject to) { MergeInto(to, po); continue; }
            target[key] = value.DeepClone();
        }
    }

    private static JsonObject Parse(string json)
    {
        try
        {
            return JsonNode.Parse(json, documentOptions: Lenient) as JsonObject
                ?? throw new McpException("ui config must be a JSON object.");
        }
        catch (JsonException ex)
        {
            throw new McpException("Invalid JSON for ui config: " + ex.Message);
        }
    }

    /// <summary>table -> "col:type, col->ref, ..." from the generated public/schema.json, so Claude can plan changes.</summary>
    public static object? SchemaSummary(string? frontendPath)
    {
        var file = frontendPath is null ? null : Path.Combine(frontendPath, "public", "schema.json");
        if (file is null || !File.Exists(file)) return null;
        var schema = JsonNode.Parse(File.ReadAllText(file))!;
        return schema["tables"]!.AsArray().ToDictionary(
            t => t!["name"]!.GetValue<string>(),
            t => string.Join(", ", t!["columns"]!.AsArray().Select(c =>
                c!["name"]!.GetValue<string>() + (c["references"] is JsonObject r ? "->" + r["table"] : ":" + c["columnType"]))));
    }

    public const string Guide = """
        ui.config.json shapes the generated admin UI. Everything is optional: without it the UI infers labels, widgets,
        list columns, display names for related records, child tables and menu icons from the schema.
        Admins can also edit it in the running app (Admin > Customize UI); that saved copy overrides the file.

        {
          "appName": "Research Site OS",
          "tagline": "Studies, documents and startup in one place",
          "theme": { "primary": "#1f6feb", "secondary": "#0ca678" },
          "menu": [                                   // sidebar groups, in order; unlisted tables go under "More"
            { "group": "Studies", "items": ["studies", "visits", "assessments", "/progress"] },   // "/..." = a page (custom screen, "/assistant", "/jobs")
            { "group": "Documents", "items": ["documents", "source_documents"] }
          ],
          "scopePicker": { "table": "studies" },     // lists of tables with a FK to studies get a "Study" picker (?scope=ID)
          "dashboard": { "cards": [ { "table": "studies", "label": "Active studies" },          // row count
                                    { "table": "studies", "label": "Total budget", "sum": "budget_amount",  // or a total,
                                      "where": { "status": "enrolling" }, "format": "currency", "currencyCode": "USD" } ], // optionally filtered
                         "recentTable": "documents" },
          "roles": {                                  // seeded when the database is created (c=create r=read u=update d=delete)
            "Coordinator": { "*": "r", "documents": "cru", "visits": "cru" },
            "Viewer": { "*": "r" }
          },                                          // default roles if omitted: Member {"*":"cru"}, Viewer {"*":"r"}
                                                      // "Public": visitors without sign-in (a shop, a public form), e.g.
                                                      //   "Public": { "products": "r", "orders": "c", "order_lines": "c" }
                                                      // only the tables listed ("*" is ignored); none = nothing public; not with tenancy.
                                                      // Generic API GET/POST v1/api/public/{table} only for tables also in
                                                      //   "publicApi": { "products": "r", "contact_messages": "c" }
                                                      // Never list tables that custom checkout writes (orders): visitors could
                                                      // write them directly. hiddenFields/readFilters for "Public" apply.
                                                      // Pages: extensions.publicRoutes + publicApi() (Custom screens).
          "live": { "rooms": { "arena": "public" },   // live rooms (WebSocket relay) for multiplayer games, presence,
                    "maxPeers": 16 },                 // chat: "public" = no sign-in, "members" = signed in. Custom
                                                      // screens use joinRoom() from src/neoapps/live.ts; "arena-x1"
                                                      // = a separate match. Apps with live rooms run as one copy.
                                                      // Custom screens may import "three" for 3D.
                                                      // "tables": { "tickets": "facility" } = the server tells room
                                                      // "facility" when a tickets row changes (anyone, API, AI, jobs):
                                                      // joinRoom(..., { onChange: (table, id, action) => reload() }).
                                                      // Only table/id/action are sent; re-read through the API.
          "sharing": true,                            // share links, on by default: members with "create" on a table get "Share form"
                                                      // (a link anyone can fill in, or members only; expiry, max responses, close,
                                                      // new link) and with "update" a record "Share" (chosen fields of that one
                                                      // record). A simple contact/request form needs no Public role or custom page:
                                                      // tell the user to use Share form. false turns sharing off.
                                                      // A form can show the linked record (a job and its files) above it
                                                      // and accept files (a resume). Job posting + apply = applications
                                                      // table with job_id; list applications in ai.documentTables.
          "voice": { "questionnaires": [ {            // voice interviews (built in; Admin > Interviews; members: Interviews): an AI interviewer
            "name": "Pre-visit intake",               // asks each question out loud while the screen shows it with its options; people talk
            "purpose": "...", "intro": "...",         // (they can interrupt), tap or type. intro: say it's an AI and what is saved.
            "tone": "Warm, calm, plain words",        // closing: last words. language: "en-US" (default), "es-ES", "fr-CA"...
            "targetTable": "patient_intakes",         // optional: on submit, a record is created as the person (their permissions apply)
            "questions": [                            // kind: text | number (min, max, unit) | yesno | choice | multi (options) | scale (min, max) | date
              { "code": "symptom", "prompt": "What's your main concern?", "kind": "choice", "options": ["Pain", "Fever", "Other"], "targetColumn": "main_symptom" },
              { "code": "pain", "prompt": "How bad is the pain?", "kind": "scale", "min": 0, "max": 10, "askIf": { "q": "symptom", "eq": "Pain" },
                "help": "0 means no pain.", "targetColumn": "pain_level" }   // askIf: eq, ne, in, gte, lte, answered; all/any. required defaults to true
            ] } ] },                                  // They appear in the app by themselves. Don't model questionnaire/answer tables. "voice": false = off.
          "chat": true,                               // team chat (built in, off by default): direct and group messages between members,
                                                      // read receipts, typing, online status, and voice/video calls of up to 4 people
                                                      // (browser to browser). {"calls": false} = chat only. Don't model message tables.
                                                      // Apps with chat run as one copy. Strict office networks need a TURN relay
                                                      // (secret settings CLOUDFLARE_TURN_KEY_ID + CLOUDFLARE_TURN_API_TOKEN).
          "mobile": true,                             // NeoApps Cloud: also build an Android phone app (same screens, same login) after
                                                      // every publish; install page with a QR code at cloud.neoapps.ai/apps/<slug>/phone.
                                                      // Business plan. On your own computer: ./neoapps mobile <App> (docs/MOBILE.md).
          "tables": {
            "studies": {
              "label": "Studies", "singular": "Study", "icon": "science",
              "description": "Trials the site is running or evaluating",
              "displayField": "title",               // shown wherever another table references a study
              "listColumns": ["protocol_number", "title", "phase", "status", "current_enrollment"],
              "formFields": ["sponsor_id", "protocol_number", "title", "phase", "status"],   // form order
              "defaultSort": "start_date|DESC",     // omit for newest first; never a column that is usually empty
              "filters": ["sponsor_id", "phase", "status", "start_date"],   // list filters (default: relations, options, yes/no, dates)
              "children": ["visits", "documents"],    // related lists shown on a study's page
              "hidden": false,                       // true hides the table from the menu
              "fields": {
                "status": { "widget": "select", "options": ["startup", "enrolling", "closed"],
                            "colors": { "enrolling": "success", "closed": "default" },
                            "optionLabels": { "startup": "Start-up" } },   // shown text; default "in_progress" -> "In progress"
                "budget_amount": { "label": "Budget", "widget": "currency", "currencyCode": "USD" },
                "nct_number": { "label": "NCT #", "help": "ClinicalTrials.gov identifier", "placeholder": "NCT01234567" },
                "notes": { "hidden": true },          // hidden everywhere; "hideInForm": true hides only in the form
                "current_enrollment": { "readOnly": true, "defaultValue": 0 }
              }
            }
          }
        }

        widgets: text, textarea, number, currency, percent, date, datetime, checkbox, select (needs "options"),
                 reference (foreign keys; automatic), email, url, color.
        colors (for select values): default, primary, secondary, success, warning, error, info.
        icons: table, people, description, event, assignment, science, business, chat, link, bolt, travel_explore,
               receipt, inventory, folder, dashboard, settings, security, palette, check, hospital, calendar, star,
               cart, school, home.
        Audit columns (createdBy, modifiedBy, createdAt, modifiedAt, isActive) and primary keys stay out of forms automatically.
        Select fields render as coloured chips in lists, record pages and the dropdown itself.

        Languages (multi-language apps, from the sign-in page to every screen):
          "i18n": {
            "default": "en",                          // language before anyone chooses (also: the browser's language if offered)
            "languages": ["en", "fr", "hi", "ar"],    // the picker on sign-in and in the top bar offers these; omit = all built-in
            "translations": {                         // the app's OWN words, keyed by the exact English text shown:
              "fr": { "Studies": "Études", "Study": "Étude", "In progress": "En cours", "Enrollment": "Recrutement",
                      "{full_name} submitted a timesheet": "{full_name} a soumis une feuille de temps" },
              "ar": { "Studies": "الدراسات" }
            }
          }
          Built-in screens (sign-in, lists, forms, dashboard, members, roles, sharing, jobs, AI, errors) are already translated
          into: en fr es pt de it nl pl ro cs hu el sv da nb fi tr ru uk ar he fa ur hi gu mr bn pa ta te kn ml zh-CN
          zh-TW ja ko vi th id ms fil sw. Right-to-left languages (ar, he, fa, ur) flip the whole layout. Browser page
          translation (Google/Edge) is switched off because it breaks the app; each user picks a language and it is
          saved for them. Translate every app word: table labels and singulars (derived ones too: "due_date" shows as
          "Due Date"), field labels, option labels ("in_progress" shows as "In progress"), help texts, menu groups, dashboard
          card labels, appName, tagline, role names, ai assistantName/suggestions/workflow labels and descriptions,
          validation messages and notification titles (keep {placeholders} as they are). The preview lists the words
          still missing per language: when the user asks for several languages, write the translations into the plan and
          run the preview until none are missing. What people type into records is never translated.
          Custom screens: import { t, tn, useT } from "../neoapps/i18n"; wrap English text as t("Hello {name}", { name })
          and add the English text with its translations to i18n.translations (dates/numbers: formatDate, formatNumber).

        Custom screens (when config isn't enough): put React code in workspace/<App>/custom/index.tsx next to ui.config.json.
        It is copied to the frontend's src/custom/ on every generate and must export
          export const extensions: Extensions = { routes: [{ path, element }], nav: [{ to, icon, label }],
                                                 dashboardTop: Component, recordActions: Component<{ table, record, onChanged }> };
        (types in src/neoapps/extensions.ts; use api/listRecords/createRecord/updateRecord from ../neoapps/api and useApp()
        for me/can()). Example: samples/splitshare/custom.
        Pages for visitors without sign-in: publicRoutes: [{ path: "/shop", element: <Shop/> }] (shown outside the app
        shell, no sign-in). They may only call publicApi(method, "products") / publicApi("POST", "orders", body) from
        ../neoapps/api (v1/api/public/...), limited to the "Public" role's grants; never api()/listRecords there.
        Packages available to custom screens (pinned, vetted; nothing else can be imported, also on NeoApps Cloud):
          @fullcalendar/react (calendar: import FullCalendar from "@fullcalendar/react"; views from "@fullcalendar/react/daygrid",
          "/timegrid", "/list", drag and drop from "/interaction"), date-fns (dates), jspdf (PDFs in the browser),
          @mui/x-charts (charts), react-leaflet + leaflet (maps: import { MapContainer, TileLayer, Polyline, CircleMarker,
          Popup } from "react-leaflet" and import "leaflet/dist/leaflet.css"; give MapContainer a height; use CircleMarker,
          not Marker, so no icon images are needed; tiles: url "https://tile.openstreetmap.org/{z}/{x}/{y}.png" with
          attribution "&copy; OpenStreetMap contributors"), @astryxdesign/core + @astryxdesign/theme-neutral (Meta's Astryx design
          system: import "@astryxdesign/core/astryx.css" and "@astryxdesign/theme-neutral/theme.css" once, never reset.css; wrap the
          screen in <Theme theme={neutralTheme}> from "@astryxdesign/core/theme" and "@astryxdesign/theme-neutral/built"; check props
          with `npx @astryxdesign/cli component <Name>`; don't mix Astryx and MUI controls in one screen), @phosphor-icons/react (icons), motion (animation: import { motion, AnimatePresence } from "motion/react"),
          react-aria-components (accessible primitives), Google MediaPipe on-device AI (runs in the browser, nothing uploaded; use the helpers: ../neoapps/vision:
          useCamera(), startVision("hands"|"gestures"|"face"|"faceBoxes"|"pose"|"holistic"|"objects"|"labels"|"segment", video,
          onResult) in an effect, drawPoints(), analyzeImage(kind, img), tapToSegment(img, x, y), imageSimilarity(a, b);
          ../neoapps/mediapipe/text: classifyText, textSimilarity, embedText, detectLanguage; ../neoapps/mediapipe/audio:
          listenForSounds, recordSpeech + transcribe, speak; ../neoapps/mediapipe/llm: llmSupported(), createLlm(modelUrl) (WebGPU,
          app-served Gemma model); ../neoapps/mediapipe/retrieval: createSearch(modelUrl); ../neoapps/mediapipe/decision:
          createDecisionMaker(modelUrl); ask before turning the camera or microphone on, store results never images or recordings,
          no identifying people, results are suggestions a person confirms). Design rules: .agents/skills/neoapps-ui-design/SKILL.md. Data helpers from ../neoapps/api: createRecord(table, data)
          returns { document: newId, id: newId }; updateRecord(table, id, changes) keeps fields you don't send;
          listWhere(table, column, value, max?, orderBy?) returns the matching rows (e.g. every point of one walk,
          orderBy "point_number|ASC"); getRecord(table, id) returns one row. For a bulk entry grid, save the rows with startJob("data.import", {table, rows}) from
          ../neoapps/jobs/jobsApi: every row is checked against the app's rules and saved all or nothing.
        The UI is React 19 + MUI 9 (Vite): style props go in sx (sx={{ fontWeight: 600 }}, not fontWeight={600}),
        Grid uses size={{ xs: 12, md: 6 }} (no item/xs props), TextField uses slotProps (no InputProps/InputLabelProps).

        Data rules (enforced by the generated API on every query, AI included; see Utility/DataGuard*.cs). All optional:
          "tenancy": { "column": "tenant_id", "tenantTable": "tenants", "sharedWritable": [] }
              Tables with the column are isolated per tenant: reads filtered, the column forced on insert/update from the
              signed token (never the request), foreign keys must point at the same tenant, tables without the column are
              read-only for tenant users. Members get a tenant in Admin > Members (POST /Access/members "tenant_id");
              users without one are platform users. Tenant admins can't edit shared role templates or the UI config.
          "rowScopes": [ { "name": "customer", "roles": ["Customer User"], "column": "customer_id",
                           "userValue": { "table": "contacts", "match": "login_username", "column": "customer_id" } } ]
              Row-level access inside a tenant: users in the roles only reach rows of their own value (here their customer):
              tables with the column, the home table whose primary key is the column (customers), and tables linked to
              those by foreign keys (up to 3 hops, e.g. tasks.case_id -> cases.customer_id). The column is forced on writes,
              foreign keys must stay inside the scope, users without a value see nothing, other roles are unaffected, and
              AI files of out-of-scope records are hidden. "match" is compared with the login name ("matchBy": "user_id" for
              the numeric user id); optional "tables" / "exclude" limit where it applies. Same pattern for "experts only
              see their assigned cases" (column assigned_expert_id, home table = the experts table).
          "hiddenFields": { "Client": { "claim_calculations": ["ppa_cap", "notes"], "*": ["created_by_user"] } }
              Columns a role never receives (API responses, Access/me, AI answers) and can't set (updates keep the stored
              value, inserts use the column default, so make them nullable or give them a default). Filtering or sorting
              by them is refused. "*" = every table. Lists, forms and record pages leave them out for that role.
          "editableFields": { "Intern": { "tasks": ["status"], "interns": ["phone", "university", "emergency_contact"] } }
              When the role changes an existing row of a listed table it may only change these columns: the API keeps the
              stored value of every other column, and edit forms show them read-only for that role. Creating rows is not
              affected. Use it for "can move the status / complete their part, but not rewrite the record" (interns on
              tasks, clients on their own profile, reviewers on a report's comments).
          "readFilters": [ { "roles": ["Client"], "table": "intake_bundles", "column": "status", "in": ["sent", "approved"] } ]
              The role only sees and changes rows matching the filter ("in" or "notIn"); other rows behave as missing
              (404 on /{id}). Use it for drafts, internal notes, anything a role must not reach by typing a URL.
          "menuByRole": { "Client": ["documents"] }
              The role's sidebar AND the table pages it may open (/r/<table> for other tables shows "not available";
              child tables of listed ones stay reachable). The API is still governed by permissions + the rules above.
          "openByRole": { "Client": ["documents"] }
              Extra table pages the role may open (e.g. links from custom screens) without adding them to its sidebar.
          "lifecycles": { "cases": { "column": "status", "initial": ["draft"], "frozen": ["closed"], "editableIn": { "Requester": ["draft"] },
              "transitions": [ { "from": "draft", "to": "submitted", "roles": ["*"], "actors": ["human"] },
                               { "from": "qa", "to": "delivered", "roles": ["Manager"],
                                 "requires": [ { "table": "approvals", "link": "case_id", "where": { "status": "approved" },
                                                 "message": "needs an approval" } ],
                                 "forbids": [ { "table": "qa_items", "link": "case_id", "where": { "result": "failed" },
                                                "message": "QA has failed items" } ],
                                 "distinctFrom": ["requested_by"], "adminBypass": false,
                                 "signature": { "meaning": "I approve this case for delivery.", "by": "approved_by", "at": "approved_at" } } ],
              "history": { "table": "case_status_history", "link": "case_id", "from": "old_status", "to": "new_status", "actor": "changed_by_type" },
              "timestamps": { "delivered": "delivered_at" },
              "sla": { "table": "case_deadlines", "link": "case_id", "type": "deadline_type", "due": "due_at", "met": "met_at",
                       "hours": { "expert_review": 24 } } } }
              Only listed steps are allowed (409 otherwise), by the listed roles (Administrator: any listed step) and actors
              ("human" default; add "ai" to let AI workflows do it). "requires": related rows that must exist ("linkFrom":
              column of this row to match instead of its id); "forbids": related rows that must NOT exist. "distinctFrom":
              separation of duties: columns holding the person who may not do this step (a users id or login name, or
              { "column": "requested_by_id", "table": "members", "userColumn": "user_id" } for a member FK); applies to
              administrators too. "adminBypass" (per lifecycle or per step): true (default), "platform" (only platform
              admins, never tenant-bound ones) or false (admins need a listed role). Frozen states lock the record for everyone;
              "editableIn" locks it per role: a listed role may change or delete a record only in those states (here a
              Requester edits and submits drafts, then can't touch the submitted case; other roles keep their access, and
              listed steps still apply). "signature" (true, a statement, or { "meaning", "by", "at" }): an electronic
              signature for regulated sign-offs: the person re-enters their password (wrong ones count toward lockout; admins
              too; never the AI or a job), and the signer, UTC time and statement go to the history reason and the audit log
              ("by"/"at": optional columns stamped on the record). The admin UI asks for the password automatically.
              History rows, timestamps and SLA
              deadline rows are written automatically in the same transaction; a history column named changed_by (or "by"
              in "history") gets the person's name. Two more step options:
              "check": a condition on the record and the person, e.g. approval limits with escalation:
                { "from": "Submitted", "to": "Approved", "roles": ["Manager"],
                  "check": { "column": "amount", "lte": { "me": "approval_limit" }, "message": "above your limit: escalate it" } },
                { "from": "Submitted", "to": "Escalated", "roles": ["Manager"], "check": { "column": "amount", "gt": { "me": "approval_limit" } } },
                { "from": "Escalated", "to": "Approved", "roles": ["Director"] }
                operators lt, lte, gt, gte, eq, ne, in, notIn; values: a literal, { "me": column } (actorProfile) or { "column": c }.
                Add "otherwise": "Escalated" to a step with a check to route the record there automatically instead of refusing
                (the person must also be allowed that step; the audit log notes the routing).
              "creates": records made by the step, in the same transaction, once:
                "creates": [ { "table": "invoices", "values": { "expense_request_id": "$id", "amount": "$amount", "status": "Open" },
                               "unique": "expense_request_id" } ]   // "$id" = this record, "$col" = its column, "$user", "$now";
                numbering, audit and notifications of the new record apply; the person needs no permission on that table.
          "actorProfile": { "table": "employee_profiles", "match": "email" }
              Each person's own row (match = the column holding their sign-in name or email; "matchBy": "user_id" when it holds
              the user id). Rules read its columns with { "me": "column" }: approval limits, budgets, assigned records.
          "allowedReferences": [ { "table": "expense_requests", "column": "project_id", "roles": ["Employee"],
                                   "through": { "table": "project_assignments", "column": "project_id", "me": "profile_id" },
                                   "targetWhere": { "is_active": 1 }, "message": "Pick one of your active projects." } ]
              Which records a foreign key may point at: pickers only offer them (GET /Access/choices/{table}/{column}) and the API
              refuses others on save. "through": a link table whose "me" column is the person's actorProfile key; "targetWhere":
              conditions on the referenced record. Without "roles": everyone except administrators.
          "budgets": [ { "table": "expense_requests", "sum": "amount", "per": "submitter_id",
                         "states": { "column": "status", "count": ["Submitted", "Approved"] },
                         "period": { "column": "expense_date", "unit": "month" }, "sameAs": ["currency"],
                         "max": { "table": "employee_profiles", "column": "monthly_budget" },
                         "message": "This would take you over your monthly budget." } ]
              Totals per person (the "per" column's record) and period (day, week, month, year of the record's date), checked
              when a record enters a counted state ("on": [...] to narrow) or a counted value changes. The person's row is
              locked during the check, so simultaneous submissions can't both slip under the limit. "max": the column on the
              "per" record, { "me": column }, or a number.
          Refused writes (any rule above) are written to the audit table as "<table>.denied" with the person, the rule's
          message and the attempted values. Messages use the labels from "tables", not table names.
          "notifications": [ { "table": "cases", "when": { "to": "submitted" }, "notify": ["role:Manager"],
                               "title": "{case_number} needs review", "channels": ["inApp", "email"] },
                             { "table": "cases", "when": { "to": ["approved", "rejected"] }, "notify": ["creator"],
                               "title": "Your case {case_number} was {status}" },
                             { "table": "cases", "when": { "changed": "assignee_id" }, "notify": [{ "column": "assignee_id", "table": "members", "userColumn": "user_id" }] } ]
              The bell in the top bar. "when": { "on": "create" } (default), { "to": state(s) } (column: the lifecycle's, or
              "column"), or { "changed": column }. "notify": "creator", "role:Name", a column holding a users id or login name (or a list of them, e.g. a
              "mentions" column "@ana, bob@x.com": everyone listed), or
              { column, table, userColumn } for a column pointing at a row that holds the user. "title": text with {column} and
              {id} placeholders. The person who made the change is never notified. Rows are written in the same transaction as
              the change. "email": to the address set under the bell, else the email the member signs in with; sent when the API has
              Notifications__Email__From plus Notifications__Email__AcsConnectionString or SmtpHost/SmtpUser/SmtpPassword
              (environment only), with Notifications__AppUrl for the link, or a relay that sends for the app
              (Notifications__Relay__Url + Notifications__Relay__Token; NeoApps Cloud sets these, so apps hold no email key).
              Retried up to 5 times.
          "messaging": { ... }  Messages to CUSTOMERS who are not app members (email, SMS, WhatsApp): confirmations, reminders,
              review requests, overdue notices. (Members are told through "notifications" instead.)
                "live": false,                       // test mode until true: only "testTo" gets messages, marked as tests
                "testTo": { "email": "owner@example.com", "sms": "+15065550100", "whatsapp": "+15065550100" },
                "dailyLimit": 300, "quietHours": { "from": "21:00", "to": "08:00", "timezone": "America/Toronto" },
                "email": { "from": "Acme <hello@acme.com>", "replyTo": "help@acme.com", "smtpHost": "smtp.sendgrid.net", "smtpPort": 587, "smtpUser": "apikey" },
                "sms": { "from": "+15065550100" },  // a Twilio number, or a Messaging Service SID (MG...)
                "whatsapp": { "provider": "twilio", "from": "+15065550100" },   // or { "provider": "meta", "phoneNumberId": "..." }
                "contacts": [ { "table": "customers", "email": "email", "phone": "phone", "name": "full_name",
                                "consent": { "whatsapp": "whatsapp_opt_in", "sms": "sms_marketing_opt_in", "email": "email_marketing_opt_in" } } ],
                "messages": [ { "id": "booking_confirmed", "table": "bookings", "when": { "to": "Confirmed" }, "to": "customer_id",
                                "channels": ["email", "sms"], "kind": "transactional",
                                "subject": "Booking {booking_number} confirmed",
                                "body": "Hi {customer.full_name}, see you on {start_date}. Reply here with any questions.",
                                "whatsapp": { "template": "booking_confirmed", "language": "en", "params": ["{customer.full_name}", "{start_date}"] } } ]
              "when" as in notifications ({ "to": state(s) }, { "changed": col }, { "on": "create" }), or "on": "schedule" plus a
              jobs.schedules entry { "id": "overdue_reminder", "every": "1d", "at": "09:00", "message": "invoice_overdue",
              "forEach": { "where": { "status": "Overdue" } } } (once per row per day). "to": "self" when the table is a contacts
              table, else the column pointing at one. Placeholders: {column}, {id}, {customer.full_name} (through customer_id).
              "channels": all listed channels that have an address; "firstAvailable": true sends only the first.
              Consent (enforced): an opt-out (STOP reply, unsubscribe link) always wins; WhatsApp and "kind": "marketing" need
              the contact's consent column to be true (collect it on the form people fill in). WhatsApp outside 24 hours of the
              customer's last message needs an approved template: for Twilio its Content SID (HX...), for Meta its name.
              Only the official WhatsApp Business Platform is used. Never put keys in the plan: the user adds secret settings on
              NeoApps (SMTP_PASSWORD; TWILIO_ACCOUNT_SID + TWILIO_AUTH_TOKEN; WHATSAPP_TOKEN + WHATSAPP_APP_SECRET + WHATSAPP_VERIFY_TOKEN
              for Meta). Admin > Messages shows status, what is missing, a test send, every message and the replies; webhooks
              to give Twilio/Meta are listed there. Customer emails use the app's own sender (no NeoApps relay).
          "payments": { ... }  Customers pay for orders by card (a store, bookings, invoices) and/or at pickup. No keys, no code:
              on NeoApps Cloud the owner clicks "Set up payments" on the dashboard and enters their business and bank details in
              Stripe's form (about 5 minutes); money goes to their bank account. NeoApps keeps 1% of card payments (not pickup).
                "payments": { "table": "orders", "amount": "total", "status": "order_status", "paid": "Paid",
                              "refunded": "Refunded", "payable": ["Placed"], "currency": "usd",
                              "label": "order_number", "email": "customer_email", "online": true, "pickup": true }
              amount = the order's total column (DECIMAL, e.g. 12.50); the server always charges what is in the database.
              Include the paid/refunded values in the status column's options. The order page gets a "Pay by card" button;
              storefronts (custom publicRoutes) create the order with publicApi("POST", "orders", ...) and then call
              startCheckout(id) from "../neoapps/payments" (usePayments() says whether card and/or pickup are on). Customers
              land on /pay/done afterwards. Paid and refunded orders are set by NeoApps (lifecycles allow it), with history.
              Keep the orders table out of publicApi "r" (customers shouldn't list other orders); "c" is fine.
          "layout": { ... }  The frame of the app: where the menu sits, header, footer, brand, fonts, phone menu, public pages.
              Default (no layout) = left sidebar. Use it when the user wants their own look ("menu across the top", "like our
              website", "dark sidebar", "a footer with links"). Every value is optional:
                "nav": "sidebar" | "top" | "top+sidebar" | "rail",   // top = menu bar (groups become dropdowns, extra items go
                                                     // under More); top+sidebar = groups as tabs, their pages in a sidebar; rail = icons only
                "megaMenu": true,                    // top: one "All pages" panel with every group in columns
                "brand": { "logo": "/logo.svg", "logoDark": "/logo-white.svg", "tagline": "Care network", "hideName": false },
                "header": { "style": "light|dark|primary|gradient|glass", "sticky": true, "search": true, "height": 64,
                            "actions": [ { "label": "Help", "href": "https://...", "icon": "help" } ] },
                "sidebar": { "style": "light|dark|primary", "width": 260, "collapsible": true },
                "announcement": { "text": "Flu clinics open Saturday", "link": { "label": "Book", "href": "/r/appointments" },
                                  "tone": "info|warning|success|brand", "dismissible": true },
                "footer": { "text": "© 2026 Acme", "links": [ {label, href} ], "columns": [ { "title": "Help", "links": [...] } ],
                            "social": [ { "label": "linkedin", "href": "https://..." } ] },  // x, linkedin, facebook, instagram, youtube, github, mail
                "content": { "width": "full|wide|boxed", "breadcrumbs": true },
                "style": { "mode": "light|dark", "font": "Manrope", "headingFont": "Fraunces", "radius": 12,
                           "density": "comfortable|compact", "background": "#eef3f6" },   // fonts: system, serif, rounded, mono or any Google Fonts family
                "mobile": { "nav": "drawer|bottom", "tabs": ["/", "/r/patients", "/r/appointments"] },  // bottom = up to 4 tabs + More
                "public": { "links": [ {label, href} ], "cta": { "label": "Sign in", "href": "/login" }, "footer": true }
              Links ("href"): "/", "/r/<table>", a custom route, https://, mailto: or tel:. Header and sidebar text colours are
              picked for contrast automatically; theme.primary is the brand colour.
              A design the presets can't make (copying the user's website, a hero strip, a three-column body): write
              custom/index.tsx extensions.layout = a component that receives LayoutProps:
                { nav (sections of {to, icon, label, active}, already filtered by the person's permissions), content (the page:
                  render it once, inside an element with data-neoapps="content"), appName, config (= layout), me, mobile, rtl,
                  parts: { Brand, HeaderActions, AccountMenu, Search, Footer, Announcement, SideNav, MobileNav } }
              Always place parts.HeaderActions (or AccountMenu) so people can sign out, switch language and see notifications,
              and parts.MobileNav when props.mobile. Use parts instead of re-building them; style with MUI sx; no fixed widths
              wider than a phone. extensions.footer replaces only the footer. Visitor pages in publicRoutes wrap themselves
              in <PublicLayout> from "../neoapps/layout" (website-style header from layout.public). Example:
              samples/harbor-health/custom/HarborLayout.tsx. After building, run ./neoapps layout-check <App> [--rtl]
              [--public /page]: it opens the app at desktop, tablet and phone sizes, reports missing account menu, unreachable
              menu, sideways scrolling, unreadable text and small tap targets, and saves screenshots: look at them, fix, repeat.
              In the browser, add ?layoutCheck=1 to any address for the same report on the page; ?lang=ar opens it right-to-left.
          "validations": { "customer_invoices": {
              "contact_email": { "format": "email" }, "website": { "format": "url" }, "phone": { "format": "phone" },
              "invoice_number": { "pattern": "^INV-[0-9]{4,}$", "message": "Use INV- followed by digits" },
              "quantity": { "min": 1, "max": 1000 }, "name": { "minLength": 2, "maxLength": 80 },
              "due_date": { "gte": "issued_at" },                        // gt / gte / lt / lte / ne: another column
              "total": { "equals": "subtotal + tax - discount_amount", "tolerance": 0.01 },
              "po_number": { "requiredWhen": { "status": ["issued", "paid"] } }, "notes": { "required": true } } }
              Field rules beyond NOT NULL and types, checked by the API on every create/update (400 with
              {"errors": {"column": ["message"]}}, shown next to the field) and by the form before saving ("equals" only
              by the API). "message" overrides the default text. On updates only rules touching a changed column run.
          "numbering": { "customer_invoices": { "column": "invoice_number", "pattern": "INV-{yyyy}-{seq:5}" },
                         "cases": [ { "column": "case_number", "pattern": "C{yy}{mm}-{seq:4}" } ] }
              Numbers assigned by the API on insert, then read-only (the form hides the field; clients may leave it empty).
              Tokens {yyyy} {yy} {mm} {dd} (UTC), {seq} / {seq:N} zero-padded, {tenant}. One gap-free sequence per
              table/column, tenant and period ("reset": yearly with a year in the pattern, monthly with {mm}, daily with
              {dd}, else never; or set it). New sequences continue after the highest number already stored.
          "immutable": { "audit_logs": ["*"], "findings": ["ai_text", "confidence"] }   // "*" = append-only; else read-only columns
          "audit": { "table": "audit_logs", "platformTable": "platform_audit_logs", "exclude": [] }
              One row per create/update/delete (actor_type, actor_ref, action_code, entity_type, entity_ref, details JSON of
              changes, correlation_ref, ip_address, tenant column: whichever the table has).
          "compliance": { "hipaa": true }
              Health data safeguards (see docs/HIPAA.md). Access log of every view, list/search (ids returned), create/update/delete
              (values changed), export, download, AI question, sign-in (and failed), sign-out and member/role change: built-in table
              access_audit, append-only (database triggers) and hash-chained (Verify log), kept at least 6 years; Admin > Access log
              for administrators and the read-only "Auditor" role (created automatically). Two-step sign-in with an authenticator
              app for every role except "mfaOptionalRoles": ["Patient"] ("mfa": false = off); signed out after "idleMinutes"
              (default 15) without activity. NeoApps Cloud's shared relays are off
              (demo AI, NeoApps speech, email relay): set the app's own AI key and sender. HSTS on HTTPS. Use for patient data.
          "outbox": { "table": "outbox_events", "exchange": "app.events", "maxAttempts": 5,
                      "events": [ { "table": "cases", "on": "update", "when": { "status": "submitted" }, "event": "CaseSubmitted" } ] }
              Event rows (event_type, aggregate_type, aggregate_ref, payload, status...) written in the write's transaction and
              published to RabbitMQ (topic exchange, routing key = event, MessageId for de-duplication, retries, dead letter).
          "jobs": { "everySeconds": 60, "deadlines": [ { "table": "case_deadlines", "due": "due_at", "met": "met_at", "breached": "is_breached",
                    "escalate": { "table": "case_escalations", "values": { "case_id": "{case_id}", "reason": "Missed {deadline_type}" } } } ] }
          "jobs": { "schedules": [ ... ] }  Time-based runs (also on serverless cloud apps: a Service Bus scheduled message wakes the
              app; on RabbitMQ servers a timer checks every minute). Each schedule runs at the END of each period, once even with
              several API copies, and once after downtime (missed runs are not repeated). One action per schedule:
                { "id": "biweekly_reports", "every": "14d", "from": "programs.start_date", "until": "programs.end_date",
                  "at": "08:00", "timezone": "America/Toronto", "workflow": "prepare_report",
                  "forEach": { "table": "interns", "where": { "status": "active" } },
                  "note": "Reporting period {periodStart} to {periodEnd}", "notify": ["role:Administrator"] }
                    // one AI workflow job per matching row; the proposal waits for approval and "notify" + the run-as user are told
                { "id": "timesheet_reminder", "every": "1d", "at": "17:00", "weekdays": true, "timezone": "America/Toronto",
                  "remind": { "table": "interns", "where": { "status": "active" }, "userColumn": "email",
                              "unless": { "table": "timesheets", "column": "intern_id", "date": "work_date" },
                              "title": "Please log today's timesheet", "label": "full_name", "summaryTo": ["role:Administrator"] } }
                    // bell + email to the member whose username/email is in userColumn, unless a row exists for that day
                { "id": "nightly_close", "every": "1d", "at": "02:00", "job": "billing.close-day", "input": {} }
                    // a JobHandler kind from custom-api; input.schedule has {id, runAt, periodStart, periodEnd}
              every: Nm (at least 5), Nh, Nd, Nw. from/until: a date or table.column (earliest/latest active row); without
              "from" weekly runs fall on Mondays. Daily periods are local dates: a 14d run on Dec 21 covers Dec 7-20.
              where: equality, a list (IN), {"<": "today"} (also <=, >, >=, !=), null. Runs as "runAs" (a username) or the
              first active administrator; row scopes apply. GET /v1/api/Jobs/schedules shows next/last run and the last result;
              POST /v1/api/Jobs/schedules/run runs what is due now (admins).
          "limits": [ { "table": "members", "where": { "kind": "employee" }, "max": { "from": "subscriptions", "column": "seats", "where": { "status": "active" } } },
                      { "table": "usage", "sum": "quantity", "period": "month", "max": { "from": "plans", "column": "credits",
                        "join": { "table": "subscriptions", "on": "plan_id" } } } ]     // 402 when exceeded; platform users exempt
          Files: uploads are stored under tenant-{id}/; GET /Ai/files/{id}/link returns a 5-minute signed download link.
          Verify with ./neoapps test <App> (tenant isolation on every table, append-only tables, lifecycle steps).

        AI assistant (Claude). Optional "ai" section; active when the API runs with ANTHROPIC_API_KEY set:
          "ai": {
            "enabled": true,
            "model": "claude-sonnet-5-5",
            "visionModel": "claude-sonnet-5-5",       // optional: reads scanned pages/photos. OpenAI-compatible endpoints need a
                                                      // vision model (env AI_VISION_MODEL); NVIDIA's API defaults to nvidia/nemotron-3.5-super-vl-120b-a12b
            "workflowModel": "claude-opus-5-5",       // optional: model for workflows (env AI_WORKFLOW_MODEL); default = "model"
            "assistantName": "Site Assistant",
            "instructions": "Who the users are and how to answer (domain rules, tone, what not to do).",
            "documentTables": ["documents"],          // record pages of these tables get a Files panel; uploads are indexed
            "tools": ["documents", "records", "clinicaltrials_gov"],   // what the assistant may use
            "suggestions": ["Which studies are enrolling?"],           // starter questions on the Assistant page
            "roles": ["Coordinator"],                 // optional: only these roles (and Administrator) see the assistant,
                                                      // Ask AI and workflows; others keep the Files panel for uploads
            "workflows": [
              { "id": "soa_to_source", "label": "Build visit schedule",
                "table": "documents", "when": { "document_type": "protocol" },   // button on matching records; omit "table" for a global workflow
                "targets": ["visits", "assessments", "visit_assessments"],     // tables it may create rows in (user needs create permission)
                "inherit": { "study_id": "study_id" },                          // target column <- source record column
                "tools": ["records"],                                           // extra tools while running (optional)
                "description": "Shown in the dialog.",
                "instructions": "Step-by-step: what to read and which rows to create. New rows link with '@<ref>'.",
                "requiresDocument": false }                                       // default true: the record must have an uploaded file;
                                                                                  // set false for workflows that work from records (claims, projects)
            ]
          }
        The assistant answers from uploaded files (with [S1] citations to file and page) and from the app's records,
        always limited to what the signed-in user may read. Workflows run as background jobs (RabbitMQ worker): the dialog
        shows each step live, the job pauses with a proposal the user reviews (and can untick rows), and nothing is created
        until they approve. They can close the dialog and come back under Background jobs. "records" = query/aggregate
        tables; "clinicaltrials_gov" = live ClinicalTrials.gov search; "pubmed" = live PubMed search (real articles with
        PMID/DOI/abstract; optional env NCBI_API_KEY). Reasoning models (OpenAI-compatible): env AI_REASONING_EFFORT
        (low|medium|high) and AI_WORKFLOW_MAX_TOKENS (default 40000). Model enum-like target columns as VARCHAR and
        describe valid values in "instructions".

        Background jobs. Other long-running work (imports, monthly runs, anything that waits for approval) is a C# class
        deriving from JobHandler in workspace/<App>/custom-api/ (copied into <App>.API/Custom/ on every generate,
        "nkv.MicroService" is replaced by the app name). It gets the same queue, live feed, approval/resume, cancel and
        per-user data scoping, and can attach screenshots/videos (ctx.AttachFile). custom-api/packages.json adds NuGet
        packages and browsers ({"packages": {"Microsoft.Playwright": "1.63.0"}, "browsers": ["chromium"]}). Examples:
        samples/custom-api-example/ (approval), samples/custom-api-browser/ (Playwright page check). Show the Background jobs page in
        the menu without AI with: "jobs": { "menu": true }
        """;
}
