using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NeoApps.Mcp.Services;

/// <summary>
/// Turns a schema script (+ optional ui.config.json) into a one-page visual of the planned app, before anything is
/// generated: entity diagram, screens, roles, AI features and problems to fix. Given the previous version it also
/// shows what changed, so requirements can be iterated with the user. Parses the SQL itself; no database needed.
/// </summary>
public static class AppPreview
{
    public sealed record Column(string Name, string Type, bool NotNull, string? Default, bool Pk, bool AutoIncrement);
    public sealed record ForeignKey(string Column, string RefTable, string RefColumn);
    public sealed record Table(string Name, List<Column> Columns, List<ForeignKey> ForeignKeys);

    public sealed record Result(string Html, List<string> Warnings, List<string> Changes, int Tables, int Relations);

    private static readonly string[] Audit = ["createdBy", "modifiedBy", "createdAt", "modifiedAt", "isActive"];
    internal static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "roles", "users", "entities", "permissionmatrix", "messagequeue", "s3bucket", "s3bucket_folders", "dnd_ui_versions",
        "project_dnd_ui_versions", "workflow", "workflows", "workflows_projects", "workflow_builds", "workflow_runs",
        "workflow_deployments", "workflow_triggers", "workflow_trigger_conditions",
        "ai_files", "ai_chunks", "ai_conversations", "ai_messages", "ai_runs", "versioninfo", "user_tenants", "login_attempts", "user_security", "number_sequences", "background_jobs", "background_job_events", "job_schedules", "user_notifications", "user_notification_settings", "message_log", "message_optouts", "message_inbound", "share_links", "member_invites", "user_emails", "login_codes", "user_preferences", "voice_questionnaires", "voice_questions", "voice_sessions", "voice_answers", "voice_turns", "chat_conversations", "chat_members", "chat_messages", "access_audit", "access_audit_head", "user_mfa",
    };
    // Tables become <Table>Controller in the generated API. These names would overwrite (or clash with) a native
    // controller of the template (Controllers/*.cs), e.g. a `jobs` table replaces Background Jobs.
    internal static readonly HashSet<string> NativeControllers = new(StringComparer.OrdinalIgnoreCase)
    {
        "access", "ai", "aggregate", "chat", "fileupload", "guard", "jobs", "live", "messaging", "notifications", "payments",
        "public", "shares", "token", "voice", "audit",
    };
    // Column names become C# property names in the generated API, unescaped.
    internal static readonly HashSet<string> CSharpWords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue",
        "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally",
        "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock", "long",
        "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected", "public",
        "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string", "struct", "switch",
        "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void",
        "volatile", "while",
    };
    internal static readonly HashSet<string> SqlWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "order", "group", "key", "condition", "desc", "asc", "select", "from", "where", "table", "index", "range", "rank", "limit", "option",
    };

    // ------------------------------------------------------------------ SQL parsing

    /// <summary>Removes /* */, -- and # comments, but never inside quotes: DEFAULT '#1f6feb' is a value, not a comment.</summary>
    static string StripComments(string sql)
    {
        var sb = new System.Text.StringBuilder(sql.Length);
        for (int i = 0; i < sql.Length; i++)
        {
            var c = sql[i];
            if (c is '\'' or '"' or '`')
            {
                sb.Append(c);
                for (i++; i < sql.Length; i++)
                {
                    sb.Append(sql[i]);
                    if (sql[i] == '\\' && c != '`' && i + 1 < sql.Length) { sb.Append(sql[++i]); continue; }
                    if (sql[i] == c) break;
                }
                continue;
            }
            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                var end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? sql.Length : end + 1;
                sb.Append(' ');
                continue;
            }
            if (c == '#' || (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-'))
            {
                var eol = sql.IndexOf('\n', i);
                i = eol < 0 ? sql.Length : eol - 1;
                sb.Append(' ');
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    public static List<Table> Parse(string sql)
    {
        sql = StripComments(sql);
        var tables = new List<Table>();
        foreach (Match m in Regex.Matches(sql, @"CREATE\s+TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?`?(\w+)`?\s*\(", RegexOptions.IgnoreCase))
        {
            // Body = everything up to the matching closing parenthesis.
            int depth = 1, i = m.Index + m.Length, start = i;
            for (; i < sql.Length && depth > 0; i++) depth += sql[i] == '(' ? 1 : sql[i] == ')' ? -1 : 0;
            var body = sql.Substring(start, Math.Max(0, i - start - 1));
            var cols = new List<Column>();
            var fks = new List<ForeignKey>();
            var pks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in SplitTopLevel(body))
            {
                var part = raw.Trim();
                if (part.Length == 0) continue;
                Match x;
                if ((x = Regex.Match(part, @"^(?:CONSTRAINT\s+`?\w+`?\s+)?FOREIGN\s+KEY\s*\(\s*`?(\w+)`?\s*\)\s*REFERENCES\s+`?(\w+)`?\s*\(\s*`?(\w+)`?", RegexOptions.IgnoreCase)).Success)
                    fks.Add(new ForeignKey(x.Groups[1].Value, x.Groups[2].Value.ToLowerInvariant(), x.Groups[3].Value));
                else if ((x = Regex.Match(part, @"^(?:CONSTRAINT\s+`?\w+`?\s+)?PRIMARY\s+KEY\s*\(([^)]*)\)", RegexOptions.IgnoreCase)).Success)
                    foreach (var c in x.Groups[1].Value.Split(',')) pks.Add(c.Trim(' ', '`'));
                else if (Regex.IsMatch(part, @"^(UNIQUE|KEY|INDEX|CONSTRAINT|CHECK|FULLTEXT)\b", RegexOptions.IgnoreCase)) { }
                else if ((x = Regex.Match(part, @"^`?(\w+)`?\s+(\w+(?:\s*\([^)]*\))?(?:\s+unsigned)?)(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)).Success)
                {
                    var rest = x.Groups[3].Value;
                    var def = Regex.Match(rest, @"DEFAULT\s+('(?:[^']|'')*'|\S+)", RegexOptions.IgnoreCase);
                    var inlineFk = Regex.Match(rest, @"REFERENCES\s+`?(\w+)`?\s*\(\s*`?(\w+)`?", RegexOptions.IgnoreCase);
                    if (inlineFk.Success) fks.Add(new ForeignKey(x.Groups[1].Value, inlineFk.Groups[1].Value.ToLowerInvariant(), inlineFk.Groups[2].Value));
                    cols.Add(new Column(x.Groups[1].Value, Regex.Replace(x.Groups[2].Value, @"\s+", "").ToUpperInvariant(),
                        Regex.IsMatch(rest, @"NOT\s+NULL", RegexOptions.IgnoreCase) || Regex.IsMatch(rest, @"PRIMARY\s+KEY", RegexOptions.IgnoreCase),
                        def.Success ? def.Groups[1].Value.Trim('\'') : null,
                        Regex.IsMatch(rest, @"PRIMARY\s+KEY", RegexOptions.IgnoreCase),
                        Regex.IsMatch(rest, "AUTO_INCREMENT", RegexOptions.IgnoreCase)));
                }
            }
            cols = cols.Select(c => pks.Contains(c.Name) ? c with { Pk = true, NotNull = true } : c).ToList();
            tables.Add(new Table(m.Groups[1].Value.ToLowerInvariant(), cols, fks));
        }
        return tables;
    }

    private static IEnumerable<string> SplitTopLevel(string body)
    {
        int depth = 0; var quote = '\0'; var sb = new StringBuilder();
        foreach (var ch in body)
        {
            if (quote != '\0') { if (ch == quote) quote = '\0'; }
            else if (ch is '\'' or '"') quote = ch;
            else if (ch == '(') depth++;
            else if (ch == ')') depth--;
            else if (ch == ',' && depth == 0) { yield return sb.ToString(); sb.Clear(); continue; }
            sb.Append(ch);
        }
        yield return sb.ToString();
    }

    // ------------------------------------------------------------------ checks and diff

    public static List<string> Check(List<Table> tables, JsonObject? ui)
    {
        var w = new List<string>();
        var names = tables.Select(t => t.Name).ToHashSet();
        if (tables.Count == 0) w.Add("No CREATE TABLE statements found.");
        else if (tables.Count < 3 || tables.Count > 15) w.Add($"{tables.Count} tables; the generator works best with 3-15.");
        foreach (var t in tables)
        {
            if (Reserved.Contains(t.Name)) w.Add($"Table '{t.Name}' clashes with a built-in table. Rename it (e.g. members, automation_runs).");
            else if (NativeControllers.Contains(t.Name)) w.Add($"Table '{t.Name}' clashes with the app's built-in {t.Name} feature. Rename it (e.g. job_postings, fee_payments, app_notifications).");
            if (t.Name != t.Name.ToLowerInvariant() || t.Name.Contains('-')) w.Add($"Table '{t.Name}' should be lowercase snake_case.");
            var pk = t.Columns.Where(c => c.Pk).ToList();
            if (pk.Count != 1) w.Add($"{t.Name}: needs exactly one primary key column (<singular>_id INT AUTO_INCREMENT PRIMARY KEY).");
            else if (!pk[0].AutoIncrement) w.Add($"{t.Name}.{pk[0].Name}: primary key should be AUTO_INCREMENT.");
            var missing = Audit.Where(a => !t.Columns.Any(c => c.Name == a)).ToList();
            if (missing.Count > 0) w.Add($"{t.Name}: missing audit columns {string.Join(", ", missing)}.");
            CheckTypes(t, w);
            foreach (var c in t.Columns.Where(c => SqlWords.Contains(c.Name))) w.Add($"{t.Name}.{c.Name}: '{c.Name}' is an SQL keyword; rename it.");
            foreach (var c in t.Columns.Where(c => CSharpWords.Contains(c.Name))) w.Add($"{t.Name}.{c.Name}: '{c.Name}' is a C# keyword and breaks the generated API; rename it (e.g. {c.Name}_name).");
            foreach (var fk in t.ForeignKeys)
            {
                if (!names.Contains(fk.RefTable)) w.Add($"{t.Name}.{fk.Column} references unknown table '{fk.RefTable}'.");
                if (!t.Columns.Any(c => c.Name == fk.Column)) w.Add($"{t.Name}: foreign key on unknown column '{fk.Column}'.");
            }
            var idx = tables.IndexOf(t);
            foreach (var fk in t.ForeignKeys.Where(f => f.RefTable != t.Name))
                if (tables.FindIndex(x => x.Name == fk.RefTable) > idx) w.Add($"{t.Name} references {fk.RefTable}, which is created later in the script; move {fk.RefTable} up.");
        }
        if (ui == null) return w;
        CheckShape(ui, w);
        CheckLayout(ui, names, w);
        foreach (var (role, tablesNode) in ui["editableFields"] as JsonObject ?? [])
            foreach (var (table, cols) in tablesNode as JsonObject ?? [])
            {
                if (!names.Contains(table)) { w.Add($"editableFields.{role}: unknown table '{table}'."); continue; }
                foreach (var c in cols as JsonArray ?? [])
                    if (!HasCol(table, c!.GetValue<string>())) w.Add($"editableFields.{role}.{table}: unknown column '{c}'.");
            }

        bool HasCol(string table, string col) => tables.FirstOrDefault(t => t.Name == table)?.Columns.Any(c => c.Name == col) == true;
        foreach (var g in ui["menu"] as JsonArray ?? [])
            foreach (var item in g?["items"] as JsonArray ?? [])
                if (item!.GetValue<string>() is var it && !it.StartsWith('/') && !names.Contains(it)) w.Add($"ui menu '{g!["group"]}' lists unknown table '{item}'.");
        foreach (var (table, cfg) in ui["tables"] as JsonObject ?? [])
        {
            if (!names.Contains(table)) { w.Add($"ui.tables has config for unknown table '{table}'."); continue; }
            foreach (var key in new[] { "listColumns", "formFields", "filters" })
                foreach (var c in cfg?[key] as JsonArray ?? [])
                    if (!HasCol(table, c!.GetValue<string>())) w.Add($"ui.tables.{table}.{key}: unknown column '{c}'.");
            if (cfg?["displayField"]?.GetValue<string>() is { } df && !HasCol(table, df)) w.Add($"ui.tables.{table}.displayField: unknown column '{df}'.");
            foreach (var (field, _) in cfg?["fields"] as JsonObject ?? [])
                if (!HasCol(table, field)) w.Add($"ui.tables.{table}.fields: unknown column '{field}'.");
            foreach (var c in cfg?["children"] as JsonArray ?? [])
                if (!names.Contains(c!.GetValue<string>())) w.Add($"ui.tables.{table}.children: unknown table '{c}'.");
        }
        foreach (var (role, grants) in ui["roles"] as JsonObject ?? [])
            foreach (var (table, _) in grants as JsonObject ?? [])
                if (table != "*" && !names.Contains(table)) w.Add($"ui.roles.{role}: unknown table '{table}'.");
        if (ui["ai"] is JsonObject ai)
        {
            foreach (var d in ai["documentTables"] as JsonArray ?? [])
                if (!names.Contains(d!.GetValue<string>())) w.Add($"ai.documentTables: unknown table '{d}'.");
            foreach (var wf in ai["workflows"] as JsonArray ?? [])
            {
                var id = wf?["id"]?.ToString();
                if (wf?["table"]?.GetValue<string>() is { } src && !names.Contains(src)) w.Add($"ai workflow '{id}': unknown source table '{src}'.");
                foreach (var t in wf?["targets"] as JsonArray ?? [])
                    if (!names.Contains(t!.GetValue<string>())) w.Add($"ai workflow '{id}': unknown target table '{t}'.");
                if (string.IsNullOrWhiteSpace(wf?["instructions"]?.ToString())) w.Add($"ai workflow '{id}': add step-by-step instructions.");
            }
        }
        CheckRules(tables, ui, w);
        AppWords.Check(tables, ui, w);
        return w;
    }

    private static readonly HashSet<string> UiKeys = new(StringComparer.Ordinal)
    {
        "appName", "tagline", "theme", "menu", "hiddenPages", "actorProfile", "budgets", "allowedReferences", "scopePicker", "dashboard", "roles", "sharing", "tables", "ai", "jobs", "live", "i18n",
        "publicApi", "tenancy", "rowScopes", "hiddenFields", "editableFields", "readFilters", "menuByRole", "openByRole", "lifecycles",
        "notifications", "messaging", "payments", "layout", "validations", "numbering", "immutable", "audit", "outbox", "limits", "voice", "chat", "compliance", "$schema",
    };

    /// <summary>
    /// Column types and names the generator can't handle (they pass MySQL, then break code generation or the
    /// generated API): non-INT keys, BIGINT/UNSIGNED references, ENUM/SET, wrong audit column types, camelCase names.
    /// </summary>
    private static void CheckTypes(Table t, List<string> w)
    {
        static string Base(string type) => Regex.Match(type, @"^[A-Z]+").Value;
        static string Show(string type) => type.Replace("UNSIGNED", " UNSIGNED");
        var pk = t.Columns.FirstOrDefault(c => c.Pk);
        if (pk != null)
        {
            if (Base(pk.Type) != "INT" || pk.Type.Contains("UNSIGNED"))
                w.Add($"{t.Name}.{pk.Name}: primary key must be INT AUTO_INCREMENT (found {Show(pk.Type)}).");
            if (!Regex.IsMatch(pk.Name, "^[a-z0-9]+(_[a-z0-9]+)*_id$"))
                w.Add($"{t.Name}.{pk.Name}: name the primary key <singular>_id in snake_case (e.g. {Singular(t.Name)}_id).");
        }
        var types = new Dictionary<string, string> { ["createdBy"] = "VARCHAR", ["modifiedBy"] = "VARCHAR", ["createdAt"] = "DATETIME", ["modifiedAt"] = "DATETIME", ["isActive"] = "TINYINT" };
        foreach (var (col, want) in types)
            if (t.Columns.FirstOrDefault(c => c.Name == col) is { } c && (Base(c.Type) != want || !c.NotNull))
                w.Add($"{t.Name}.{col}: write it exactly as in the rules ({(want == "VARCHAR" ? "VARCHAR(255) NOT NULL" : want == "DATETIME" ? "DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP" : "TINYINT(1) NOT NULL DEFAULT '1'")}); found {Show(c.Type)}{(c.NotNull ? "" : " NULL")}.");
        foreach (var c in t.Columns)
        {
            var b = Base(c.Type);
            if (b is "ENUM" or "SET") w.Add($"{t.Name}.{c.Name}: use VARCHAR(50) instead of {b} and list the options in the UI config.");
            else if (!c.Pk && !types.ContainsKey(c.Name) && (b == "BIGINT" || c.Type.Contains("UNSIGNED")) && (t.ForeignKeys.Any(f => f.Column == c.Name) || Regex.IsMatch(c.Name, "(_id|Id)$"))) w.Add($"{t.Name}.{c.Name}: use INT (signed) instead of {Show(c.Type)}; references must match the INT primary keys.");
            if (!types.ContainsKey(c.Name) && Regex.IsMatch(c.Name, "[A-Z]")) w.Add($"{t.Name}.{c.Name}: use lowercase snake_case column names (e.g. {Regex.Replace(c.Name, "(?<=[a-z0-9])([A-Z])", "_$1").ToLowerInvariant()}).");
        }
    }

    /// <summary>
    /// ui.config "layout": the frame of the app (menu position, header, footer, brand, style, mobile, public pages).
    /// Unknown values would silently fall back to the defaults, so they are reported with the allowed ones.
    /// </summary>
    private static IEnumerable<string> AskIfRefs(JsonNode? cond)
    {
        if (cond is not JsonObject o) yield break;
        if (o["q"] is JsonValue v && v.TryGetValue<string>(out var code)) yield return code;
        foreach (var key in new[] { "all", "any" })
            if (o[key] is JsonArray arr) foreach (var x in arr) foreach (var r in AskIfRefs(x)) yield return r;
    }

    private static void CheckLayout(JsonObject ui, ICollection<string> tables, List<string> w)
    {
        if (ui["layout"] is not { } node) return;
        if (node is not JsonObject l) { w.Add("layout: must be an object like {\"nav\": \"top\", \"header\": {\"style\": \"dark\"}}."); return; }
        static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        static double? Num(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
        var known = new Dictionary<string, string[]>
        {
            [""] = ["nav", "megaMenu", "brand", "header", "sidebar", "announcement", "footer", "content", "style", "mobile", "public"],
            ["brand"] = ["logo", "logoDark", "tagline", "hideName"],
            ["header"] = ["style", "sticky", "search", "height", "actions"],
            ["sidebar"] = ["style", "width", "collapsible"],
            ["announcement"] = ["text", "link", "tone", "dismissible"],
            ["footer"] = ["text", "links", "columns", "social"],
            ["content"] = ["width", "breadcrumbs"],
            ["style"] = ["mode", "font", "headingFont", "radius", "density", "background"],
            ["mobile"] = ["nav", "tabs"],
            ["public"] = ["links", "cta", "footer"],
        };
        foreach (var (section, keys) in known)
        {
            var obj = section == "" ? l : l[section] as JsonObject;
            if (section != "" && l[section] is { } x && x is not JsonObject) { w.Add($"layout.{section}: must be an object."); continue; }
            foreach (var (k, _) in obj ?? []) if (!keys.Contains(k)) w.Add($"layout{(section == "" ? "" : "." + section)}: unknown setting '{k}' (known: {string.Join(", ", keys)}).");
        }
        void OneOf(string path, JsonNode? n, params string[] allowed)
        {
            if (n == null) return;
            var v = Str(n);
            if (v == null || !allowed.Contains(v)) w.Add($"layout.{path}: '{n.ToJsonString().Trim('"')}' is not one of {string.Join(", ", allowed)}.");
        }
        void Range(string path, JsonNode? n, double min, double max)
        {
            if (n == null) return;
            if (Num(n) is not { } d || d < min || d > max) w.Add($"layout.{path}: use a number from {min} to {max}.");
        }
        bool PageOk(string href)
        {
            if (Regex.IsMatch(href, "^(https?:|mailto:|tel:|#)")) return true;
            if (!href.StartsWith('/')) return false;
            var m = Regex.Match(href, "^/r/([a-z0-9_]+)");
            return !m.Success || tables.Contains(m.Groups[1].Value);
        }
        void Link(string path, JsonNode? n, bool needLabel = true)
        {
            if (n is not JsonObject o) { w.Add($"layout.{path}: must be {{\"label\": \"...\", \"href\": \"/r/<table> or https://...\"}}."); return; }
            var href = Str(o["href"]);
            if (needLabel && string.IsNullOrWhiteSpace(Str(o["label"]))) w.Add($"layout.{path}: needs a \"label\".");
            if (href == null) w.Add($"layout.{path}: needs an \"href\".");
            else if (!PageOk(href)) w.Add($"layout.{path}: '{href}' is not a page (use /, /r/<table>, a custom route, https://, mailto: or tel:).");
        }
        void Links(string path, JsonNode? n, bool needLabel = true)
        {
            if (n == null) return;
            if (n is not JsonArray a) { w.Add($"layout.{path}: must be a list of links."); return; }
            for (var i = 0; i < a.Count; i++) Link($"{path}[{i}]", a[i], needLabel);
        }
        OneOf("nav", l["nav"], "sidebar", "top", "top+sidebar", "rail");
        OneOf("header.style", l["header"]?["style"], "light", "dark", "primary", "gradient", "glass");
        Range("header.height", l["header"]?["height"], 48, 96);
        Links("header.actions", l["header"]?["actions"]);
        OneOf("sidebar.style", l["sidebar"]?["style"], "light", "dark", "primary");
        Range("sidebar.width", l["sidebar"]?["width"], 200, 360);
        if (l["announcement"] is JsonObject an)
        {
            if (string.IsNullOrWhiteSpace(Str(an["text"]))) w.Add("layout.announcement: needs \"text\".");
            else if (Str(an["text"])!.Length > 140) w.Add("layout.announcement.text: keep it under 140 characters (it wraps to several lines on phones).");
            if (an["link"] is JsonValue lv && Str(lv) is { } h) { if (!PageOk(h)) w.Add($"layout.announcement.link: '{h}' is not a page."); }
            else if (an["link"] != null) Link("announcement.link", an["link"], needLabel: false);
            OneOf("announcement.tone", an["tone"], "info", "warning", "success", "brand");
        }
        if (l["footer"] is JsonObject f)
        {
            Links("footer.links", f["links"]);
            var cols = f["columns"] as JsonArray ?? [];
            if (cols.Count > 5) w.Add("layout.footer.columns: use at most 5 columns.");
            for (var i = 0; i < cols.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(Str(cols[i]?["title"]))) w.Add($"layout.footer.columns[{i}]: needs a \"title\".");
                Links($"footer.columns[{i}].links", cols[i]?["links"]);
            }
            Links("footer.social", f["social"]);
        }
        OneOf("content.width", l["content"]?["width"], "full", "wide", "boxed");
        if (l["style"] is JsonObject st)
        {
            OneOf("style.mode", st["mode"], "light", "dark");
            OneOf("style.density", st["density"], "comfortable", "compact");
            Range("style.radius", st["radius"], 0, 24);
            foreach (var k in new[] { "font", "headingFont" })
                if (Str(st[k]) is { } font && !Regex.IsMatch(font, "^[A-Za-z0-9 ]{2,40}$")) w.Add($"layout.style.{k}: '{font}' is not a font name (use system, serif, rounded, mono or a Google Fonts family such as Manrope).");
            if (Str(st["background"]) is { } bg && !Regex.IsMatch(bg, "^(#[0-9a-fA-F]{3,8}|(linear|radial)-gradient\\(.+\\)|rgba?\\(.+\\))$")) w.Add($"layout.style.background: '{bg}' is not a colour or gradient.");
        }
        if (l["mobile"] is JsonObject mo)
        {
            OneOf("mobile.nav", mo["nav"], "drawer", "bottom");
            var tabs = mo["tabs"] as JsonArray ?? [];
            if (tabs.Count > 4) w.Add("layout.mobile.tabs: a phone fits 4 tabs plus More; list at most 4.");
            foreach (var t in tabs) if (Str(t) is { } p && !PageOk(p)) w.Add($"layout.mobile.tabs: '{p}' is not a page (use \"/\", \"/r/<table>\" or a custom route).");
        }
        if (l["public"] is JsonObject pu)
        {
            Links("public.links", pu["links"]);
            if (pu["cta"] != null) Link("public.cta", pu["cta"]);
        }
        foreach (var k in new[] { "logo", "logoDark" })
            if (Str(l["brand"]?[k]) is { } logo && !Regex.IsMatch(logo, "^(https://|/)")) w.Add($"layout.brand.{k}: use an https:// address or a path under public/ (e.g. /logo.svg).");
    }

    /// <summary>Top-level ui.config keys that the app doesn't know, and keys with the wrong shape, would be ignored silently.</summary>
    private static void CheckShape(JsonObject ui, List<string> w)
    {
        foreach (var (key, _) in ui)
            if (!UiKeys.Contains(key)) w.Add($"ui config: '{key}' is not a setting NeoApps knows and would be ignored (see the UI config guide for roles, rowScopes, readFilters, lifecycles, notifications...).");
        if (ui["roles"] is { } r && r is not JsonObject) w.Add("ui config: 'roles' must be an object like {\"Team Lead\": {\"*\": \"r\", \"tasks\": \"cru\"}}.");
        if (ui["menu"] is { } m && m is not JsonArray) w.Add("ui config: 'menu' must be a list of groups like [{\"group\": \"Work\", \"items\": [\"tasks\"]}]; use menuByRole for per-role menus.");
        if (ui["numbering"] is JsonObject num)
            foreach (var (table, rule) in num)
                if (rule is JsonValue) w.Add($"ui config: numbering.{table} must be {{\"column\": \"<column>\", \"pattern\": \"PRE-{{seq:4}}\"}}.");
    }

    /// <summary>
    /// Data-rule sections of ui.config.json (tenancy, rowScopes, hiddenFields, readFilters, lifecycles, validations,
    /// numbering, immutable, audit, outbox, jobs, limits): a typo in a table, column, role or state would otherwise
    /// only show at runtime, or silently do nothing.
    /// </summary>
    private static void CheckRules(List<Table> tables, JsonObject ui, List<string> w)
    {
        var names = tables.Select(t => t.Name).ToHashSet();
        // created_by_user / modified_by_user are added to every app table by the generator
        bool HasCol(string table, string col) => names.Contains(table) && (col is "created_by_user" or "modified_by_user"
            || tables.FirstOrDefault(t => t.Name == table)?.Columns.Any(c => c.Name == col) == true);
        static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        static IEnumerable<string> Strs(JsonNode? n) => (n as JsonArray ?? []).Select(Str).Where(x => x != null)!;
        // one rule or a list of rules
        static IEnumerable<JsonObject> Objs(JsonNode? n) => n is JsonObject o ? [o] : (n as JsonArray ?? []).OfType<JsonObject>();

        bool Table(string where, string? table)
        {
            if (table == null) return false;
            if (names.Contains(table)) return true;
            w.Add($"{where}: unknown table '{table}'."); return false;
        }
        void Col(string where, string table, string? col)
        {
            if (col != null && names.Contains(table) && !HasCol(table, col)) w.Add($"{where}: unknown column '{table}.{col}'.");
        }
        void Where(string where, string table, JsonNode? cond)
        {
            foreach (var (col, _) in cond as JsonObject ?? []) Col(where, table, col);
        }

        var roleNames = (ui["roles"] as JsonObject)?.Select(r => r.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        void Roles(string where, JsonNode? list)
        {
            if (roleNames == null || roleNames.Count == 0) return; // roles not designed here: nothing to compare with
            foreach (var r in Strs(list))
                if (r != "*" && !r.Equals("Administrator", StringComparison.OrdinalIgnoreCase) && !roleNames.Contains(r))
                    w.Add($"{where}: unknown role '{r}' (roles: {string.Join(", ", roleNames)}).");
        }
        HashSet<string>? Options(string table, string col)
        {
            var opts = ui["tables"]?[table]?["fields"]?[col]?["options"] as JsonArray;
            if (opts == null || opts.Count == 0) return null;
            return opts.Select(o => Str(o) ?? Str(o?["value"])).Where(x => x != null).ToHashSet()!;
        }

        if (ui["tenancy"] is JsonObject ten)
        {
            var col = Str(ten["column"]) ?? "tenant_id";
            if (Str(ten["tenantTable"]) is { } tt) Table("tenancy.tenantTable", tt);
            foreach (var t in Strs(ten["sharedWritable"])) Table("tenancy.sharedWritable", t);
            if (!tables.Any(t => t.Columns.Any(c => c.Name == col))) w.Add($"tenancy: no table has the column '{col}', so nothing is isolated.");
            // a table without the tenant column that points at a tenant-owned table is shared (read-only for tenants)
            foreach (var t in tables.Where(t => !t.Columns.Any(c => c.Name == col) && t.Name != Str(ten["tenantTable"])))
                foreach (var fk in t.ForeignKeys.Where(f => f.RefTable != Str(ten["tenantTable"]) && HasCol(f.RefTable, col)))
                    w.Add($"tenancy: {t.Name} references tenant-owned {fk.RefTable} but has no '{col}' column; tenants can't write to it. Add the column if it is tenant data.");
        }
        foreach (var (i, sc) in Objs(ui["rowScopes"]).Select((x, i) => (i, x)))
        {
            var where = $"rowScopes[{Str(sc["name"]) ?? i.ToString()}]";
            Roles(where, sc["roles"]);
            var col = Str(sc["column"]);
            if (col == null) w.Add($"{where}: 'column' is required.");
            else if (!tables.Any(t => t.Columns.Any(c => c.Name == col))) w.Add($"{where}: no table has the column '{col}'.");
            if (sc["userValue"] is JsonObject uv && Table(where + ".userValue", Str(uv["table"])))
            {
                if (Str(uv["matchBy"]) != "user_id") Col(where + ".userValue.match", Str(uv["table"])!, Str(uv["match"]));
                Col(where + ".userValue.column", Str(uv["table"])!, Str(uv["column"]));
            }
            foreach (var t in Strs(sc["tables"]).Concat(Strs(sc["exclude"]))) Table(where, t);
            // every listed table must have the column or reach a table that has it through foreign keys (up to 3 links)
            if (col != null)
                foreach (var t in Strs(sc["tables"]).Where(names.Contains))
                    if (!ReachesColumn(t, col))
                        w.Add($"{where}: {t} has no '{col}' column and no link (foreign key, up to 3 steps) to a table that has it, so the scope can't limit {t}. " +
                              $"Add a foreign key from {t} to the table that holds '{col}' (e.g. {t}.<parent>_id → <parent>), or remove {t} from the scope.");
        }
        bool ReachesColumn(string start, string col)
        {
            var seen = new HashSet<string> { start };
            var frontier = new List<string> { start };
            for (var depth = 0; depth <= 3 && frontier.Count > 0; depth++)
            {
                if (frontier.Any(t => HasCol(t, col) || tables.Any(x => x.Name == t && x.Columns.Any(c => c.Pk && c.Name == col)))) return true;
                frontier = frontier.SelectMany(t => tables.FirstOrDefault(x => x.Name == t)?.ForeignKeys.Select(f => f.RefTable) ?? []).Where(seen.Add).ToList();
            }
            return false;
        }
        foreach (var (role, perTable) in ui["hiddenFields"] as JsonObject ?? [])
        {
            Roles("hiddenFields", new JsonArray(role));
            foreach (var (table, cols) in perTable as JsonObject ?? [])
                if (table != "*" && Table($"hiddenFields.{role}", table))
                    foreach (var c in Strs(cols)) Col($"hiddenFields.{role}", table, c);
        }
        foreach (var rf in Objs(ui["readFilters"]))
        {
            Roles("readFilters", rf["roles"]);
            if (Table("readFilters", Str(rf["table"]))) Col("readFilters", Str(rf["table"])!, Str(rf["column"]));
        }
        foreach (var key in new[] { "menuByRole", "openByRole" })
            foreach (var (role, list) in ui[key] as JsonObject ?? [])
            {
                Roles(key, new JsonArray(role));
                foreach (var t in Strs(list)) if (t != "jobs") Table($"{key}.{role}", t);
            }

        // the signed-in person's profile row, read by rules with {"me": column}
        var profile = ui["actorProfile"] is JsonObject ap ? Str(ap["table"]) : null;
        if (ui["actorProfile"] is JsonObject apo && Table("actorProfile", profile))
            if (Str(apo["matchBy"]) != "user_id") Col("actorProfile.match", profile!, Str(apo["match"]) ?? "email");
        // a rule value: literal, {"me": col} (actorProfile) or {"column": col} (the record)
        void Ref(string where, string table, JsonNode? spec)
        {
            if (spec is not JsonObject o) return;
            if (Str(o["me"]) is { } me)
            {
                if (profile == null) w.Add($"{where}: uses {{\"me\": \"{me}\"}} but there is no actorProfile (the table holding each person's row, e.g. {{\"table\": \"employee_profiles\", \"match\": \"email\"}}).");
                else Col(where, profile, me);
            }
            if (Str(o["column"]) is { } rc) Col(where, table, rc);
        }
        foreach (var (lt, lr) in ui["live"]?["tables"] as JsonObject ?? [])
        {
            Table("live.tables", lt);
            if (Str(lr) is not { } room || ui["live"]?["rooms"]?[room] == null) w.Add($"live.tables.{lt}: '{Str(lr)}' is not one of live.rooms.");
        }
        // voice interviews written in the plan (they appear in the app as questionnaires; see docs/VOICE.md)
        var kinds = new[] { "text", "number", "yesno", "choice", "multi", "scale", "date" };
        foreach (var (qi, qn) in Objs(ui["voice"]?["questionnaires"]).Select((x, i) => (i, x)))
        {
            var where = $"voice.questionnaires[{qi}] ({Str(qn["name"]) ?? "no name"})";
            if (Str(qn["name"]) == null) w.Add($"{where}: give it a name.");
            var target = Str(qn["targetTable"]);
            var hasTarget = target != null && Table(where + ".targetTable", target);
            var codes = new List<string>();
            var questions = Objs(qn["questions"]).ToList();
            if (questions.Count == 0) w.Add($"{where}: add questions.");
            foreach (var (n, q) in questions.Select((x, i) => (i + 1, x)))
            {
                var qw = $"{where} question {n}";
                var kind = Str(q["kind"]) ?? "text";
                if (Str(q["prompt"]) == null) w.Add($"{qw}: no wording (prompt).");
                if (!kinds.Contains(kind)) w.Add($"{qw}: kind must be one of {string.Join(", ", kinds)}.");
                if ((kind is "choice" or "multi") && (q["options"] as JsonArray)?.Count < 2) w.Add($"{qw}: needs at least two options.");
                foreach (var refCode in AskIfRefs(q["askIf"]))
                    if (!codes.Contains(refCode, StringComparer.OrdinalIgnoreCase)) w.Add($"{qw}: askIf refers to \"{refCode}\", which isn't the code of an earlier question.");
                if (Str(q["code"]) is { } code) codes.Add(code);
                if (Str(q["targetColumn"]) is { } tc)
                {
                    if (!hasTarget) w.Add($"{qw}: targetColumn needs the questionnaire's targetTable.");
                    else Col(qw + ".targetColumn", target!, tc);
                }
            }
        }
        foreach (var (i, b) in Objs(ui["budgets"]).Select((x, i) => (i, x)))
        {
            var where = $"budgets[{i}]";
            if (!Table(where, Str(b["table"]))) continue;
            var t = Str(b["table"])!;
            if (Str(b["sum"]) == null || Str(b["per"]) == null) w.Add($"{where}: 'sum' and 'per' are required.");
            Col(where + ".sum", t, Str(b["sum"])); Col(where + ".per", t, Str(b["per"]));
            Col(where + ".states.column", t, Str(b["states"]?["column"]));
            Col(where + ".period.column", t, Str(b["period"]?["column"]));
            foreach (var c in Strs(b["sameAs"])) Col(where + ".sameAs", t, c);
            if (b["max"] is JsonObject mx && Str(mx["table"]) is { } mt) { if (Table(where + ".max", mt)) Col(where + ".max.column", mt, Str(mx["column"])); }
            else if (b["max"] == null) w.Add($"{where}: 'max' is required (a number, {{\"me\": column}} or {{\"table\", \"column\"}}).");
            else Ref(where + ".max", t, b["max"]);
        }
        foreach (var (i, r) in Objs(ui["allowedReferences"]).Select((x, i) => (i, x)))
        {
            var where = $"allowedReferences[{i}]";
            if (!Table(where, Str(r["table"]))) continue;
            var t = Str(r["table"])!; var col = Str(r["column"]);
            var fk = tables.First(x => x.Name == t).ForeignKeys.FirstOrDefault(f => f.Column == col);
            if (fk == null) { w.Add($"{where}: {t}.{col} is not a foreign key, so there are no records to limit."); continue; }
            Roles(where, r["roles"]);
            if (r["through"] is JsonObject th && Table(where + ".through", Str(th["table"])))
            {
                Col(where + ".through.column", Str(th["table"])!, Str(th["column"]) ?? fk.RefColumn);
                if (Str(th["me"]) is { } m) { Col(where + ".through.me", Str(th["table"])!, m); if (profile == null) w.Add($"{where}: through.me needs an actorProfile."); }
                Where(where + ".through.where", Str(th["table"])!, th["where"]);
            }
            Where(where + ".targetWhere", fk.RefTable, r["targetWhere"]);
        }

        foreach (var (table, node) in ui["lifecycles"] as JsonObject ?? [])
        {
            var where = $"lifecycles.{table}";
            if (!Table("lifecycles", table) || node is not JsonObject lc) continue;
            var col = Str(lc["column"]);
            if (col == null) { w.Add($"{where}: 'column' is required."); continue; }
            Col(where, table, col);
            var options = Options(table, col);
            void State(string what, string? state)
            {
                if (state != null && state != "*" && options != null && !options.Contains(state))
                    w.Add($"{where}: {what} state '{state}' is not one of the options of {table}.{col} ({string.Join(", ", options)}).");
            }
            if (options == null && HasCol(table, col)) w.Add($"{where}: give {table}.{col} select options (ui.tables.{table}.fields.{col}.options) so the states are checked and shown as a dropdown.");
            foreach (var st in Strs(lc["initial"])) State("initial", st);
            foreach (var st in Strs(lc["frozen"])) State("frozen", st);
            foreach (var (role, states) in lc["editableIn"] as JsonObject ?? [])
            {
                Roles($"{where}.editableIn", new JsonArray(role));
                foreach (var st in Strs(states)) State("editableIn", st);
            }
            var steps = (lc["transitions"] as JsonArray ?? []).OfType<JsonObject>().ToList();
            if (steps.Count == 0) w.Add($"{where}: no transitions, so the {col} can never change.");
            var reachable = Strs(lc["initial"]).ToHashSet();
            foreach (var tr in steps)
            {
                // "from" / "to": one state or a list; "from" defaults to any state
                static List<string> Set(JsonNode? n) => n is JsonArray ? Strs(n).ToList() : Str(n) is { } one ? [one] : [];
                var (from, to) = (Set(tr["from"]), Set(tr["to"]));
                if (from.Count == 0) from = ["*"];
                var step = $"{where} step {string.Join("/", from)} → {string.Join("/", to)}";
                if (to.Count == 0) { w.Add($"{where}: every transition needs a 'to' state."); continue; }
                foreach (var st in from.Concat(to)) State("transition", st);
                Roles(step, tr["roles"]);
                foreach (var a in Strs(tr["actors"])) if (a is not ("human" or "ai" or "system")) w.Add($"{step}: unknown actor '{a}' (human, ai, system).");
                if (tr["signature"] is JsonObject sig)
                {
                    Col($"{step} signature.by", table, Str(sig["by"]));
                    Col($"{step} signature.at", table, Str(sig["at"]));
                }
                if (tr["signature"] != null && Strs(tr["actors"]).Contains("ai")) w.Add($"{step}: a signed step can only be done by a person; remove \"ai\" from actors.");
                foreach (var kind in new[] { "requires", "forbids" })
                    foreach (var rq in Objs(tr[kind]))
                        if (Table($"{step} {kind}", Str(rq["table"])))
                        {
                            Col($"{step} {kind}.link", Str(rq["table"])!, Str(rq["link"]));
                            Col($"{step} {kind}.linkFrom", table, Str(rq["linkFrom"]));
                            Where($"{step} {kind}.where", Str(rq["table"])!, rq["where"]);
                        }
                foreach (var ch in Objs(tr["check"]))
                {
                    Col($"{step} check", table, Str(ch["column"]));
                    foreach (var (op, spec) in ch)
                    {
                        if (op is "column" or "message") continue;
                        if (op is not ("lt" or "lte" or "gt" or "gte" or "eq" or "ne" or "in" or "notIn")) { w.Add($"{step} check: unknown operator '{op}' (lt, lte, gt, gte, eq, ne, in, notIn)."); continue; }
                        Ref($"{step} check.{op}", table, spec);
                    }
                }
                if (Str(tr["otherwise"]) is { } otherwise)
                {
                    State($"{step} otherwise", otherwise);
                    if (tr["check"] == null) w.Add($"{step}: \"otherwise\" only applies when a \"check\" fails; add a check or remove it.");
                    var from0 = Set(tr["from"]);
                    if (!Objs(lc["transitions"]).Any(o => Set(o["to"]).Contains(otherwise) && (Set(o["from"]).Count == 0 || Set(o["from"]).Contains("*") || from0.Any(f => Set(o["from"]).Contains(f)))))
                        w.Add($"{step}: add a step from {string.Join("/", from0)} to {otherwise} for the same roles, so \"otherwise\" can move the record there.");
                }
                foreach (var cr in Objs(tr["creates"]))
                    if (Table($"{step} creates", Str(cr["table"])))
                    {
                        var target = Str(cr["table"])!;
                        foreach (var (k, v) in cr["values"] as JsonObject ?? [])
                        {
                            Col($"{step} creates.values", target, k);
                            if (Str(v) is { } sv && sv.StartsWith("$") && sv is not ("$id" or "$user" or "$now")) Col($"{step} creates.values.{k}", table, sv[1..]);
                        }
                        Col($"{step} creates.unique", target, Str(cr["unique"]));
                    }
                foreach (var d in tr["distinctFrom"] as JsonArray ?? [])
                    if (d is JsonObject dob) { Col($"{step} distinctFrom", table, Str(dob["column"])); if (Table($"{step} distinctFrom", Str(dob["table"]))) Col($"{step} distinctFrom", Str(dob["table"])!, Str(dob["userColumn"])); }
                    else Col($"{step} distinctFrom", table, Str(d));
                reachable.UnionWith(to);
            }
            // payments (docs/PAYMENTS.md): NeoApps sets the paid / refunded states when a card payment completes or is refunded
            if (ui["payments"] is JsonObject pz && Str(pz["table"]) == table && Str(pz["status"]) == Str(lc["column"]))
            {
                reachable.Add(Str(pz["paid"]) ?? "Paid");
                if (Str(pz["refunded"]) is { } rf) reachable.Add(rf);
            }
            if (options != null)
                foreach (var orphan in options.Where(o => !reachable.Contains(o)))
                    w.Add($"{where}: state '{orphan}' can't be reached (not initial and no transition leads to it).");
            if (lc["history"] is JsonObject h && Table(where + ".history", Str(h["table"])))
            {
                foreach (var k in new[] { "link", "from", "to", "actor" }) Col($"{where}.history.{k}", Str(h["table"])!, Str(h[k]));
                // the first history row (record created) has no previous state
                var fromCol = tables.FirstOrDefault(t => t.Name == Str(h["table"]))?.Columns.FirstOrDefault(c => c.Name == Str(h["from"]));
                if (fromCol is { NotNull: true, Default: null })
                    w.Add($"{where}.history: {Str(h["table"])}.{fromCol.Name} must allow NULL: the entry written when a record is created has no previous state.");
            }
            foreach (var (st, tsCol) in lc["timestamps"] as JsonObject ?? []) { State("timestamps", st); Col(where + ".timestamps", table, Str(tsCol)); }
            if (lc["sla"] is JsonObject sla && Table(where + ".sla", Str(sla["table"])))
            {
                foreach (var k in new[] { "link", "type", "due", "met" }) Col($"{where}.sla.{k}", Str(sla["table"])!, Str(sla[k]));
                foreach (var (st, _) in sla["hours"] as JsonObject ?? []) State("sla.hours", st);
            }
        }

        foreach (var (table, rules) in ui["validations"] as JsonObject ?? [])
        {
            if (!Table("validations", table)) continue;
            foreach (var (col, rule) in rules as JsonObject ?? [])
            {
                Col($"validations.{table}", table, col);
                foreach (var cmp in new[] { "gt", "gte", "lt", "lte", "ne" }) Col($"validations.{table}.{col}.{cmp}", table, Str(rule?[cmp]));
                Where($"validations.{table}.{col}.requiredWhen", table, rule?["requiredWhen"]);
                if (Str(rule?["pattern"]) is { } pattern)
                    try { _ = new Regex(pattern); } catch (ArgumentException) { w.Add($"validations.{table}.{col}: the pattern is not a valid regular expression."); }
                if (Str(rule?["format"]) is { } f && f is not ("email" or "url" or "phone")) w.Add($"validations.{table}.{col}: unknown format '{f}' (email, url, phone).");
                if (Str(rule?["equals"]) is { } expr)
                    foreach (Match m in Regex.Matches(expr, "[A-Za-z_][A-Za-z0-9_]*")) Col($"validations.{table}.{col}.equals", table, m.Value);
            }
        }
        foreach (var (table, node) in ui["numbering"] as JsonObject ?? [])
        {
            if (!Table("numbering", table)) continue;
            foreach (var n in Objs(node))
            {
                Col($"numbering.{table}", table, Str(n["column"]));
                // the number is assigned by the API, so forms and API callers leave it out
                var numCol = tables.FirstOrDefault(t => t.Name == table)?.Columns.FirstOrDefault(c => c.Name == Str(n["column"]));
                if (numCol is { NotNull: true, Default: null })
                    w.Add($"numbering.{table}: make {table}.{numCol.Name} DEFAULT NULL (keep it UNIQUE) so records can be created without typing a number.");
                if (Str(n["pattern"]) is not { } pat || !pat.Contains("{seq")) w.Add($"numbering.{table}: the pattern needs a {{seq}} or {{seq:N}} token.");
            }
        }
        foreach (var (table, cols) in ui["immutable"] as JsonObject ?? [])
            if (Table("immutable", table))
                foreach (var c in Strs(cols)) if (c != "*") Col("immutable", table, c);
        if (ui["audit"] is JsonObject audit)
        {
            Table("audit.table", Str(audit["table"]));
            if (Str(audit["platformTable"]) is { } pt) Table("audit.platformTable", pt);
            foreach (var t in Strs(audit["exclude"])) Table("audit.exclude", t);
        }
        if (ui["outbox"] is JsonObject outbox)
        {
            Table("outbox.table", Str(outbox["table"]));
            foreach (var ev in Objs(outbox["events"]))
            {
                var name = Str(ev["event"]) ?? "?";
                if (Table($"outbox event {name}", Str(ev["table"]))) Where($"outbox event {name}.when", Str(ev["table"])!, ev["when"]);
                if (Str(ev["on"]) is { } on && on is not ("insert" or "update" or "delete" or "create")) w.Add($"outbox event {name}: 'on' must be insert, update or delete.");
            }
        }
        foreach (var dl in Objs(ui["jobs"]?["deadlines"]))
        {
            if (!Table("jobs.deadlines", Str(dl["table"]))) continue;
            foreach (var k in new[] { "due", "met", "breached" }) Col($"jobs.deadlines.{k}", Str(dl["table"])!, Str(dl[k]));
            if (dl["escalate"] is JsonObject esc && Table("jobs.deadlines.escalate", Str(esc["table"])))
                foreach (var (c, _) in esc["values"] as JsonObject ?? []) Col("jobs.deadlines.escalate.values", Str(esc["table"])!, c);
        }
        var workflowIds = (ui["ai"]?["workflows"] as JsonArray ?? []).Select(x => Str(x?["id"])).Where(x => x != null).ToHashSet();
        var scheduleIds = new HashSet<string>();
        foreach (var sc in (ui["jobs"]?["schedules"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var id = Str(sc["id"]);
            var where = $"jobs.schedules.{id ?? "?"}";
            if (string.IsNullOrWhiteSpace(id)) w.Add("jobs.schedules: every schedule needs an \"id\".");
            else if (!scheduleIds.Add(id)) w.Add($"{where}: duplicate id.");
            var every = Str(sc["every"]) ?? "";
            var m = System.Text.RegularExpressions.Regex.Match(every, @"^\s*(\d+)\s*(m|h|d|w)\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success || int.Parse(m.Groups[1].Value) < 1) w.Add($"{where}: \"every\" must look like 30m, 6h, 1d, 14d or 1w.");
            else if (m.Groups[2].Value.ToLowerInvariant() == "m" && int.Parse(m.Groups[1].Value) < 5) w.Add($"{where}: runs at most every 5 minutes.");
            if (Str(sc["at"]) is { } at && !System.Text.RegularExpressions.Regex.IsMatch(at, @"^([01]\d|2[0-3]):[0-5]\d$")) w.Add($"{where}: \"at\" must be HH:mm, e.g. 08:00.");
            if (Str(sc["timezone"]) is { } tz)
                try { TimeZoneInfo.FindSystemTimeZoneById(tz); } catch (Exception) { w.Add($"{where}: unknown timezone '{tz}' (use an IANA name such as America/Toronto)."); }
            foreach (var k in new[] { "from", "until" })
                if (Str(sc[k]) is { } d && !DateTime.TryParse(d, out _))
                {
                    var parts = d.Split('.');
                    if (parts.Length != 2) w.Add($"{where}.{k}: use a date (2026-12-07) or table.column (programs.start_date).");
                    else if (Table($"{where}.{k}", parts[0])) Col($"{where}.{k}", parts[0], parts[1]);
                }
            var actions = new[] { sc["workflow"], sc["job"], sc["remind"], sc["message"] }.Count(x => x != null);
            if (actions != 1) w.Add($"{where}: needs exactly one of \"workflow\" (an AI workflow), \"job\" (a custom job kind), \"remind\" or \"message\".");
            if (Str(sc["message"]) is { } msgId)
            {
                var rule = (ui["messaging"]?["messages"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(x => Str(x["id"]) == msgId);
                if (rule == null) w.Add($"{where}: no message '{msgId}' in messaging.messages.");
                else if (Str(rule["table"]) is { } mt && sc["forEach"] is JsonObject fe) SchedWhere($"{where}.forEach.where", mt, fe["where"]);
            }
            void SchedWhere(string at2, string? table, JsonNode? wh)
            {
                foreach (var (c, _) in wh as JsonObject ?? []) Col(at2, table!, c);
            }
            if (Str(sc["workflow"]) is { } wf)
            {
                if (!workflowIds.Contains(wf)) w.Add($"{where}: no AI workflow '{wf}' in ai.workflows.");
                if (Table($"{where}.forEach", Str(sc["forEach"]?["table"]))) SchedWhere($"{where}.forEach.where", Str(sc["forEach"]?["table"]), sc["forEach"]?["where"]);
                else if (sc["forEach"] == null) w.Add($"{where}: a workflow schedule needs \"forEach\": {{\"table\": ..., \"where\": {{...}}}} (one run per row).");
            }
            if (sc["remind"] is JsonObject rm && Table($"{where}.remind", Str(rm["table"])))
            {
                var t = Str(rm["table"])!;
                SchedWhere($"{where}.remind.where", t, rm["where"]);
                if (Str(rm["userColumn"]) is { } uc) Col($"{where}.remind.userColumn", t, uc);
                else if (rm["summaryTo"] == null) w.Add($"{where}.remind: set \"userColumn\" (who gets the reminder) or \"summaryTo\".");
                if (rm["unless"] is JsonObject un && Table($"{where}.remind.unless", Str(un["table"])))
                {
                    if (Str(un["column"]) is { } uc2) Col($"{where}.remind.unless.column", Str(un["table"])!, uc2);
                    if (Str(un["date"]) is { } dc) Col($"{where}.remind.unless.date", Str(un["table"])!, dc);
                    SchedWhere($"{where}.remind.unless.where", Str(un["table"]), un["where"]);
                }
            }
        }
        foreach (var n in Objs(ui["notifications"]))
        {
            if (!Table("notifications", Str(n["table"]))) continue;
            var table = Str(n["table"])!;
            var where = $"notifications.{table}";
            if (n["when"] is JsonObject wn) { Col($"{where}.when.column", table, Str(wn["column"])); Col($"{where}.when.changed", table, Str(wn["changed"])); }
            var who = n["notify"] is JsonArray na ? na.ToList() : [n["notify"]];
            if (who.All(x => x == null)) w.Add($"{where}: say who to notify (\"creator\", \"role:Name\" or a column holding the user).");
            foreach (var x in who)
            {
                if (Str(x) is { } s1)
                {
                    if (s1.StartsWith("role:", StringComparison.OrdinalIgnoreCase)) Roles($"{where}.notify", new JsonArray(s1[5..]));
                    else if (!s1.Equals("creator", StringComparison.OrdinalIgnoreCase)) Col($"{where}.notify", table, s1);
                }
                else if (x is JsonObject xo) { Col($"{where}.notify", table, Str(xo["column"])); Table($"{where}.notify.table", Str(xo["table"])); }
            }
            foreach (var ch in Strs(n["channels"])) if (ch is not ("inApp" or "email")) w.Add($"{where}: unknown channel '{ch}' (inApp, email).");
        }
        if (ui["payments"] is JsonObject pay)
        {
            if (Table("payments", Str(pay["table"])))
            {
                var t = Str(pay["table"])!;
                foreach (var k in new[] { "amount", "status" })
                    if (Str(pay[k]) == null) w.Add($"payments: \"{k}\" is required (the {(k == "amount" ? "order total" : "status")} column of {t}).");
                foreach (var k in new[] { "amount", "status", "label", "email" }) Col($"payments.{k}", t, Str(pay[k]));
                var opts = (ui["tables"]?[t]?["fields"]?[Str(pay["status"]) ?? ""]?["options"] as JsonArray)?.Select(x => x?.ToString()).ToList();
                foreach (var k in new[] { "paid", "refunded" })
                    if ((Str(pay[k]) ?? (k == "paid" ? "Paid" : null)) is { } v && opts != null && !opts.Contains(v)) w.Add($"payments.{k}: \"{v}\" isn't one of the {Str(pay["status"])} options.");
                if (Str(pay["currency"]) is { } cur && !System.Text.RegularExpressions.Regex.IsMatch(cur, "^[A-Za-z]{3}$")) w.Add("payments.currency: use a 3-letter code such as usd or cad.");
                if (pay["online"]?.GetValue<bool>() == false && pay["pickup"]?.GetValue<bool>() != true) w.Add("payments: turn on \"online\" and/or \"pickup\".");
            }
        }
        if (ui["messaging"] is JsonObject msg)
        {
            var contactTables = new HashSet<string>();
            var consentCols = new Dictionary<string, HashSet<string>>();
            foreach (var ct in Objs(msg["contacts"]))
            {
                if (!Table("messaging.contacts", Str(ct["table"]))) continue;
                var t = Str(ct["table"])!; contactTables.Add(t);
                foreach (var k in new[] { "email", "phone", "name" }) Col($"messaging.contacts.{t}.{k}", t, Str(ct[k]));
                if (Str(ct["email"]) == null && Str(ct["phone"]) == null) w.Add($"messaging.contacts.{t}: set \"email\" and/or \"phone\" (the columns holding the address).");
                consentCols[t] = new();
                foreach (var (ch, col) in ct["consent"] as JsonObject ?? []) { Col($"messaging.contacts.{t}.consent.{ch}", t, Str(col)); consentCols[t].Add(ch); }
            }
            if (contactTables.Count == 0) w.Add("messaging: add \"contacts\": [{\"table\", \"email\", \"phone\"}] (the table holding your customers' addresses).");
            var ids = new HashSet<string>();
            var usedChannels = new HashSet<string>();
            foreach (var m in Objs(msg["messages"]))
            {
                var id = Str(m["id"]) ?? "?";
                var where = $"messaging.messages.{id}";
                if (!ids.Add(id)) w.Add($"{where}: duplicate id.");
                if (!Table(where, Str(m["table"]))) continue;
                var t = Str(m["table"])!;
                var to = Str(m["to"]) ?? "self";
                string? contact = null;
                if (to == "self") { if (contactTables.Contains(t)) contact = t; else w.Add($"{where}: \"to\": \"self\" needs {t} in messaging.contacts, or set \"to\" to a column pointing at a contacts table."); }
                else
                {
                    Col($"{where}.to", t, to);
                    var fk = tables.FirstOrDefault(x => x.Name == t)?.ForeignKeys.FirstOrDefault(f => f.Column == to);
                    if (fk != null && !contactTables.Contains(fk.RefTable)) w.Add($"{where}: {to} points at {fk.RefTable}, which isn't in messaging.contacts.");
                    contact = fk?.RefTable;
                }
                if (m["when"] is JsonObject wn) { Col($"{where}.when.column", t, Str(wn["column"])); Col($"{where}.when.changed", t, Str(wn["changed"])); }
                var chs = Strs(m["channels"]).ToList(); if (chs.Count == 0) chs.Add("email");
                foreach (var ch in chs)
                {
                    usedChannels.Add(ch);
                    if (ch is not ("email" or "sms" or "whatsapp")) { w.Add($"{where}: unknown channel '{ch}' (email, sms, whatsapp)."); continue; }
                    if ((ch == "whatsapp" || Str(m["kind"]) == "marketing") && contact != null && !(consentCols.GetValueOrDefault(contact)?.Contains(ch) ?? false))
                        w.Add($"{where}: {(ch == "whatsapp" ? "WhatsApp" : "marketing " + ch)} only goes to people who opted in: add a consent column for {ch} to messaging.contacts.{contact}.consent.");
                }
                if (chs.Contains("email") && Str(m["subject"]) == null) w.Add($"{where}: email needs a \"subject\".");
                if (chs.Any(c => c is "email" or "sms") && Str(m["body"]) == null) w.Add($"{where}: needs a \"body\".");
                if (chs.Contains("whatsapp") && m["whatsapp"]?["template"] == null) w.Add($"{where}: WhatsApp needs \"whatsapp\": {{\"template\": ...}} (an approved template; free text only works within 24 hours of the customer's last message).");
                if (Str(m["kind"]) is { } kind && kind is not ("transactional" or "marketing")) w.Add($"{where}: kind is \"transactional\" (default) or \"marketing\".");
            }
            if (usedChannels.Contains("email") && Str(msg["email"]?["from"]) == null) w.Add("messaging.email: set \"from\" and \"smtpHost\" (and \"smtpUser\"; the password goes in the secret setting SMTP_PASSWORD).");
            if (usedChannels.Contains("sms") && Str(msg["sms"]?["from"]) == null) w.Add("messaging.sms: set \"from\" (your Twilio number or Messaging Service SID).");
            if (usedChannels.Contains("whatsapp") && msg["whatsapp"] == null) w.Add("messaging.whatsapp: set {\"provider\": \"twilio\", \"from\"} or {\"provider\": \"meta\", \"phoneNumberId\"}.");
        }
        foreach (var lim in Objs(ui["limits"]))
        {
            if (!Table("limits", Str(lim["table"]))) continue;
            var table = Str(lim["table"])!;
            Where($"limits.{table}.where", table, lim["where"]);
            Col($"limits.{table}.sum", table, Str(lim["sum"]));
            if (lim["max"] is JsonObject max && Table($"limits.{table}.max.from", Str(max["from"])))
            {
                Col($"limits.{table}.max.column", Str(max["from"])!, Str(max["column"]));
                Where($"limits.{table}.max.where", Str(max["from"])!, max["where"]);
                if (max["join"] is JsonObject j && Table($"limits.{table}.max.join", Str(j["table"]))) Col($"limits.{table}.max.join.on", Str(j["table"])!, Str(j["on"]));
            }
        }
    }

    /// <summary>The data rules as short sentences for preview.html: one card per topic.</summary>
    private static List<(string Title, List<string> Lines)> RuleLines(JsonObject ui)
    {
        static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        static List<string> Set(JsonNode? n) => n is JsonArray a ? a.Select(Str).Where(x => x != null).ToList()! : Str(n) is { } one ? [one] : [];
        static IEnumerable<JsonObject> Objs(JsonNode? n) => n is JsonObject o ? [o] : (n as JsonArray ?? []).OfType<JsonObject>();
        static string Who(JsonNode? roles) => Set(roles) is { Count: > 0 } r && !r.Contains("*") ? string.Join(", ", r) : "anyone allowed to edit";
        var cards = new List<(string, List<string>)>();

        var access = new List<string>();
        if (ui["tenancy"] is JsonObject ten) access.Add($"Each {Singular(Label(ui, Str(ten["tenantTable"]) ?? "tenants")).ToLowerInvariant()} only sees its own data.");
        foreach (var sc in Objs(ui["rowScopes"])) access.Add($"{Who(sc["roles"])}: only records of their own {Str(sc["column"])?.Replace("_id", "").Replace('_', ' ')}.");
        foreach (var (role, per) in ui["hiddenFields"] as JsonObject ?? [])
            access.Add($"{role} never sees: {string.Join("; ", (per as JsonObject ?? []).Select(kv => $"{(kv.Key == "*" ? "everywhere" : Label(ui, kv.Key))}: {string.Join(", ", Set(kv.Value))}"))}.");
        foreach (var rf in Objs(ui["readFilters"]))
            access.Add($"{Who(rf["roles"])} only see {Label(ui, Str(rf["table"]) ?? "")} where {Str(rf["column"])} is {(rf["in"] != null ? "" : "not ")}{string.Join(" / ", Set(rf["in"] ?? rf["notIn"]))}.");
        if (access.Count > 0) cards.Add(("Who sees what", access));

        foreach (var (table, node) in ui["lifecycles"] as JsonObject ?? [])
        {
            if (node is not JsonObject lc) continue;
            var lines = new List<string>();
            if (Set(lc["initial"]) is { Count: > 0 } init) lines.Add($"Starts as: {string.Join(" / ", init)}.");
            foreach (var tr in (lc["transitions"] as JsonArray ?? []).OfType<JsonObject>())
            {
                var from = Set(tr["from"]); var extra = new List<string>();
                foreach (var rq in Objs(tr["requires"])) extra.Add(Str(rq["message"]) ?? $"needs {Label(ui, Str(rq["table"]) ?? "")}");
                foreach (var fb in Objs(tr["forbids"])) extra.Add(Str(fb["message"]) ?? $"no {Label(ui, Str(fb["table"]) ?? "")}");
                if (tr["distinctFrom"] is JsonArray { Count: > 0 }) extra.Add("by a different person");
                if (Set(tr["actors"]).Contains("ai")) extra.Add("AI may do it");
                if (tr["signature"] is JsonValue or JsonObject && tr["signature"]?.ToJsonString() != "false") extra.Add("signed with password");
                string RefText(JsonNode? v) => v is JsonObject ro ? (Str(ro["me"]) is { } me ? $"their {me.Replace('_', ' ')}" : Str(ro["column"])?.Replace('_', ' ') ?? "?") : v?.ToString() ?? "?";
                foreach (var ch in Objs(tr["check"]))
                    extra.Add(Str(ch["message"]) ?? string.Join(", ", ch.Where(kv => kv.Key is not ("column" or "message"))
                        .Select(kv => $"{Str(ch["column"])?.Replace('_', ' ')} {kv.Key switch { "lt" => "<", "lte" => "≤", "gt" => ">", "gte" => "≥", "eq" => "=", "ne" => "≠", "in" => "in", _ => "not in" }} {RefText(kv.Value)}")));
                if (Str(tr["otherwise"]) is { } ow) extra.Add($"otherwise goes to {ow}");
                foreach (var cr in Objs(tr["creates"])) extra.Add($"creates one {Label(ui, Str(cr["table"]) ?? "").ToLowerInvariant()}");
                lines.Add($"{(from.Count == 0 ? "any" : string.Join(" / ", from))} → {string.Join(" / ", Set(tr["to"]))}: {Who(tr["roles"])}{(extra.Count > 0 ? $" ({string.Join("; ", extra)})" : "")}.");
            }
            if (Set(lc["frozen"]) is { Count: > 0 } frozen) lines.Add($"Locked once {string.Join(" / ", frozen)}.");
            foreach (var (role, states) in lc["editableIn"] as JsonObject ?? [])
                lines.Add($"{role} can only change it while {string.Join(" / ", Set(states))}.");
            cards.Add(($"{Label(ui, table)}: {Str(lc["column"])} steps", lines));
        }

        var data = new List<string>();
        foreach (var (table, rules) in ui["validations"] as JsonObject ?? [])
            data.Add($"{Label(ui, table)}: checks on {string.Join(", ", (rules as JsonObject ?? []).Select(kv => kv.Key))}.");
        foreach (var (table, node) in ui["numbering"] as JsonObject ?? [])
            foreach (var n in Objs(node)) data.Add($"{Label(ui, table)}: {Str(n["column"])} is numbered automatically ({Str(n["pattern"])}).");
        foreach (var (table, cols) in ui["immutable"] as JsonObject ?? [])
            data.Add(Set(cols).Contains("*") ? $"{Label(ui, table)}: can be added to, never changed or deleted." : $"{Label(ui, table)}: {string.Join(", ", Set(cols))} can't be changed after creation.");
        if (ui["audit"] is JsonObject au) data.Add($"Every change, and every refused attempt, is recorded in {Label(ui, Str(au["table"]) ?? "the audit log")}.");
        foreach (var b in Objs(ui["budgets"]))
            data.Add($"{Label(ui, Str(b["table"]) ?? "")}: total {Str(b["sum"])} per {Str(b["per"])?.Replace("_id", "")} per {Str(b["period"]?["unit"]) ?? "period"} may not exceed " +
                     (b["max"] is JsonObject mx ? (Str(mx["me"]) is { } me ? $"their {me}" : $"{Label(ui, Str(mx["table"]) ?? "")} {Str(mx["column"])}") : b["max"]?.ToString()) +
                     (b["states"]?["count"] is JsonArray st ? $" (counting {string.Join(" / ", Set(st))})" : "") + "; checked on save, one at a time per person.");
        foreach (var r in Objs(ui["allowedReferences"]))
            data.Add($"{Label(ui, Str(r["table"]) ?? "")}: {Str(r["column"])?.Replace("_id", "")} can only be " +
                     (r["through"] is JsonObject th ? $"one linked to the person in {Label(ui, Str(th["table"]) ?? "")}" : "a matching record") +
                     (r["targetWhere"] is JsonObject tw ? $" where {string.Join(", ", tw.Select(kv => $"{kv.Key} = {kv.Value}"))}" : "") + " (in pickers and on save).");
        foreach (var n in Objs(ui["notifications"]))
        {
            var wn = n["when"] as JsonObject;
            var when = wn?["to"] != null ? $"moves to {string.Join(" / ", Set(wn["to"]))}" : Str(wn?["changed"]) is { } chg ? $"{chg} changes" : "is created";
            var who = string.Join(", ", (n["notify"] is JsonArray na ? na.ToList() : [n["notify"]]).Select(x => Str(x) is { } s1 ? (s1.StartsWith("role:") ? s1[5..] : s1 == "creator" ? "whoever created it" : s1) : Str(x?["column"]) ?? "?"));
            data.Add($"{Label(ui, Str(n["table"]) ?? "")}: notify {who} when it {when}{(Set(n["channels"]).Contains("email") ? " (bell + email)" : " (bell)")}.");
        }
        foreach (var lim in Objs(ui["limits"])) data.Add($"{Label(ui, Str(lim["table"]) ?? "")}: limited by the {Str(lim["max"]?["column"]) ?? "plan"} of the {Singular(Label(ui, Str(lim["max"]?["from"]) ?? "plan")).ToLowerInvariant()}.");
        foreach (var dl in Objs(ui["jobs"]?["deadlines"])) data.Add($"{Label(ui, Str(dl["table"]) ?? "")}: overdue items are flagged automatically.");
        foreach (var sc in (ui["jobs"]?["schedules"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var what = Str(sc["workflow"]) is { } wf ? $"runs the AI workflow '{wf}' for each {Singular(Label(ui, Str(sc["forEach"]?["table"]) ?? "")).ToLowerInvariant()} (waits for approval)"
                : sc["remind"] is JsonObject rm ? $"reminds {Label(ui, Str(rm["table"]) ?? "")}" + (rm["unless"] is JsonObject un ? $" without a {Singular(Label(ui, Str(un["table"]) ?? "")).ToLowerInvariant()} that day" : "")
                : Str(sc["message"]) is { } msgId ? $"sends the customer message '{msgId}' for each matching record (once a day at most)"
                : $"runs the job '{Str(sc["job"])}'";
            var every = Str(sc["every"]) ?? "?";
            data.Add($"Every {every}{(Str(sc["at"]) is { } at ? " at " + at : "")}{(sc["weekdays"]?.GetValueKind() == System.Text.Json.JsonValueKind.True ? " on weekdays" : "")}: {what}.");
        }
        if (ui["messaging"] is JsonObject mg)
        {
            var lines = new List<string>();
            foreach (var m in Objs(mg["messages"]))
            {
                var wn = m["when"] as JsonObject;
                var when = wn?["to"] != null ? $"moves to {string.Join(" / ", Set(wn["to"]))}" : Str(wn?["changed"]) is { } chg ? $"{chg} changes" : Str(wn?["on"]) == "schedule" ? "is picked by a schedule" : "is created";
                var chs = string.Join(" + ", (m["channels"] as JsonArray ?? new JsonArray("email")).Select(x => Str(x) switch { "sms" => "SMS", "whatsapp" => "WhatsApp", var o => o }));
                lines.Add($"{Label(ui, Str(m["table"]) ?? "")}: {chs} to the customer when it {when}{(Str(m["kind"]) == "marketing" ? " (marketing: opted-in people only)" : "")}.");
            }
            var secrets = new List<string>();
            var used = Objs(mg["messages"]).SelectMany(m => (m["channels"] as JsonArray ?? new JsonArray("email")).Select(x => Str(x))).ToHashSet();
            if (used.Contains("email") && mg["email"]?["smtpUser"] != null) secrets.Add("SMTP_PASSWORD");
            if (used.Contains("sms") || (used.Contains("whatsapp") && (Str(mg["whatsapp"]?["provider"]) ?? "twilio") == "twilio")) secrets.AddRange(["TWILIO_ACCOUNT_SID", "TWILIO_AUTH_TOKEN"]);
            if (used.Contains("whatsapp") && Str(mg["whatsapp"]?["provider"]) == "meta") secrets.AddRange(["WHATSAPP_TOKEN", "WHATSAPP_APP_SECRET", "WHATSAPP_VERIFY_TOKEN"]);
            lines.Add(mg["live"]?.GetValueKind() == System.Text.Json.JsonValueKind.True
                ? $"Live: real customers get messages (up to {mg["dailyLimit"]?.ToString() ?? "300"} a day)."
                : "Test mode: messages go only to messaging.testTo until \"live\": true.");
            if (secrets.Count > 0) lines.Add("Secret settings to add on NeoApps (never in chat): " + string.Join(", ", secrets.Distinct()) + ".");
            lines.Add("Opt-outs (STOP replies, unsubscribe links) are honoured automatically; every message is logged under Admin > Messages.");
            cards.Add(("Customer messages", lines));
        }
        if (data.Count > 0) cards.Add(("Data checks", data));
        return cards;
    }

    private enum Mark { None, Added, Changed }

    private sealed class Diff
    {
        public readonly List<string> Lines = [];
        public readonly Dictionary<string, Mark> Tables = [];
        public readonly Dictionary<string, Mark> Columns = [];   // "table.column"
    }

    private static Diff Compare(List<Table> now, List<Table>? before, JsonObject? ui, JsonObject? uiBefore)
    {
        var d = new Diff();
        if (before == null) return d;
        foreach (var t in now)
        {
            var old = before.FirstOrDefault(x => x.Name == t.Name);
            if (old == null) { d.Tables[t.Name] = Mark.Added; d.Lines.Add($"Added table {t.Name}"); continue; }
            foreach (var c in t.Columns)
            {
                var oc = old.Columns.FirstOrDefault(x => x.Name == c.Name);
                if (oc == null) { d.Columns[$"{t.Name}.{c.Name}"] = Mark.Added; d.Lines.Add($"Added {t.Name}.{c.Name} ({c.Type})"); }
                else if (oc.Type != c.Type || oc.NotNull != c.NotNull || oc.Default != c.Default)
                {
                    d.Columns[$"{t.Name}.{c.Name}"] = Mark.Changed;
                    d.Lines.Add($"Changed {t.Name}.{c.Name}: {Describe(oc)} → {Describe(c)}");
                }
            }
            foreach (var oc in old.Columns.Where(oc => !t.Columns.Any(c => c.Name == oc.Name))) d.Lines.Add($"Removed {t.Name}.{oc.Name}: the data in this field will be deleted");
            foreach (var fk in t.ForeignKeys.Where(f => !old.ForeignKeys.Contains(f))) d.Lines.Add($"New relation: {t.Name}.{fk.Column} → {fk.RefTable}");
            foreach (var fk in old.ForeignKeys.Where(f => !t.ForeignKeys.Contains(f))) d.Lines.Add($"Removed relation: {t.Name}.{fk.Column} → {fk.RefTable}");
            if (d.Lines.Any(l => l.Contains($" {t.Name}.")) && !d.Tables.ContainsKey(t.Name)) d.Tables[t.Name] = Mark.Changed;
        }
        foreach (var old in before.Where(o => !now.Any(t => t.Name == o.Name))) d.Lines.Add($"Removed table {old.Name}: all its records will be deleted");

        if (uiBefore != null && ui != null)
        {
            var roles = Roles(ui, now); var oldRoles = Roles(uiBefore, before);
            foreach (var r in roles.Keys.Except(oldRoles.Keys)) d.Lines.Add($"Added role {r}");
            foreach (var r in oldRoles.Keys.Except(roles.Keys)) d.Lines.Add($"Removed role {r}");
            foreach (var r in roles.Keys.Intersect(oldRoles.Keys))
                foreach (var t in now.Select(x => x.Name))
                    if (oldRoles[r].GetValueOrDefault(t, "") != roles[r].GetValueOrDefault(t, "") && before.Any(b => b.Name == t))
                        d.Lines.Add($"Role {r} on {t}: {Perm(oldRoles[r].GetValueOrDefault(t, ""))} → {Perm(roles[r].GetValueOrDefault(t, ""))}");
            var wf = Workflows(ui); var oldWf = Workflows(uiBefore);
            foreach (var x in wf.Keys.Except(oldWf.Keys)) d.Lines.Add($"Added AI workflow '{wf[x]}'");
            foreach (var x in oldWf.Keys.Except(wf.Keys)) d.Lines.Add($"Removed AI workflow '{oldWf[x]}'");
            if ((ui["ai"] == null) != (uiBefore["ai"] == null)) d.Lines.Add(ui["ai"] != null ? "Added the AI assistant" : "Removed the AI assistant");
            if (ui["menu"]?.ToJsonString() != uiBefore["menu"]?.ToJsonString()) d.Lines.Add("Menu changed");
        }
        return d;
    }

    private static string Describe(Column c) => c.Type + (c.NotNull ? " required" : "") + (c.Default != null ? $" default {c.Default}" : "");
    private static string Perm(string letters) => letters.Length == 0 ? "no access" : string.Join("/", letters.Select(ch => ch switch { 'c' => "create", 'r' => "view", 'u' => "edit", 'd' => "delete", _ => "?" }));

    private static Dictionary<string, string> Workflows(JsonObject ui) =>
        (ui["ai"]?["workflows"] as JsonArray ?? []).Where(w => w?["id"] != null)
            .ToDictionary(w => w!["id"]!.ToString(), w => w!["label"]?.ToString() ?? w["id"]!.ToString());

    /// <summary>role -> table -> letters (c/r/u/d), Administrator first, defaults when the config has no roles.</summary>
    private static Dictionary<string, Dictionary<string, string>> Roles(JsonObject? ui, List<Table> tables)
    {
        var result = new Dictionary<string, Dictionary<string, string>> { ["Administrator"] = tables.ToDictionary(t => t.Name, _ => "crud") };
        var cfg = ui?["roles"] as JsonObject ?? new JsonObject { ["Member"] = new JsonObject { ["*"] = "cru" }, ["Viewer"] = new JsonObject { ["*"] = "r" } };
        foreach (var (role, grants) in cfg)
        {
            var star = grants?["*"]?.GetValue<string>() ?? "";
            result[role] = tables.ToDictionary(t => t.Name, t => new string((grants?[t.Name]?.GetValue<string>() ?? star).ToLowerInvariant().Where("crud".Contains).Distinct().OrderBy("crud".IndexOf).ToArray()));
        }
        return result;
    }

    // ------------------------------------------------------------------ rendering

    public static Result Build(string sql, string? uiJson, string? previousSql = null, string? previousUiJson = null, string? title = null)
    {
        var tables = Parse(sql);
        var ui = ParseUi(uiJson);
        var before = previousSql == null ? null : Parse(previousSql);
        var diff = Compare(tables, before, ui, ParseUi(previousUiJson));
        var warnings = Check(tables, ui);
        var appName = title ?? ui?["appName"]?.ToString() ?? "App preview";
        var relations = tables.Sum(t => t.ForeignKeys.Count);

        var h = new StringBuilder();
        h.Append($$"""
            <!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>{{E(appName)}} · plan</title>
            <style>
            :root{--p:{{E(ui?["theme"]?["primary"]?.ToString() ?? "#3b5bdb")}};--ink:#1d2330;--mut:#667085;--line:#e4e7ec;--bg:#f7f8fa;--add:#12b76a;--chg:#f79009}
            *{box-sizing:border-box}body{margin:0;font:14px/1.5 Inter,"Segoe UI",system-ui,sans-serif;color:var(--ink);background:var(--bg)}
            header{background:#fff;border-bottom:1px solid var(--line);padding:22px 32px}h1{margin:0;font-size:22px}.tag{color:var(--mut)}
            .stats{display:flex;gap:10px;flex-wrap:wrap;margin-top:12px}.stat{background:var(--bg);border:1px solid var(--line);border-radius:8px;padding:4px 10px;font-size:13px}
            nav{display:flex;gap:4px;padding:0 32px;background:#fff;border-bottom:1px solid var(--line);position:sticky;top:0;z-index:2;overflow-x:auto}
            nav a{padding:10px 12px;color:var(--mut);text-decoration:none;font-weight:600;font-size:13px;border-bottom:2px solid transparent;white-space:nowrap}nav a:hover{color:var(--p);border-color:var(--p)}
            main{padding:24px 32px;max-width:1500px}section{margin-bottom:36px}h2{font-size:17px;margin:0 0 12px}
            .card{background:#fff;border:1px solid var(--line);border-radius:10px;padding:16px}
            .grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(300px,1fr));gap:14px}
            .chip{display:inline-block;border:1px solid var(--line);border-radius:999px;padding:0 8px;margin:2px 3px 2px 0;font-size:12px;background:#fff}
            .chip.p{border-color:var(--p);color:var(--p)}.mut{color:var(--mut)}.small{font-size:12px}
            .warn{border-left:4px solid var(--chg);background:#fffaeb}.ok{border-left:4px solid var(--add);background:#ecfdf3}
            .chg{border-left:4px solid var(--p);background:#f0f4ff}ul.tight{margin:6px 0;padding-left:18px}
            table.m{border-collapse:collapse;width:100%;background:#fff;font-size:13px}table.m th,table.m td{border:1px solid var(--line);padding:6px 8px;text-align:left}
            table.m th{background:var(--bg)}table.m td.c{text-align:center;font-family:ui-monospace,monospace}td.none{color:#c0c4cc}
            .er{overflow:auto;background:#fff;border:1px solid var(--line);border-radius:10px}
            .group{font-size:11px;text-transform:uppercase;letter-spacing:.6px;color:var(--mut);margin:18px 0 8px;font-weight:700}
            .f{display:flex;justify-content:space-between;gap:8px;border-top:1px dashed var(--line);padding:3px 0;font-size:13px}.f:first-child{border:0}
            .new{color:var(--add);font-weight:600}.changed{color:var(--chg);font-weight:600}
            </style></head><body>
            <header><h1>{{E(appName)}}</h1><div class="tag">{{E(ui?["tagline"]?.ToString() ?? "Planned app, before generation")}}</div>
            <div class="stats"><span class="stat">{{tables.Count}} entities</span><span class="stat">{{relations}} relationships</span>
            <span class="stat">{{Roles(ui, tables).Count}} roles</span><span class="stat">{{(ui?["ai"] != null ? "AI assistant on" : "No AI")}}</span>
            <span class="stat" style="{{(warnings.Count > 0 ? "border-color:var(--chg)" : "")}}">{{warnings.Count}} issue{{(warnings.Count == 1 ? "" : "s")}}</span></div></header>
            <nav>{{(before != null ? "<a href=\"#changes\">What changed</a>" : "")}}<a href="#data">Data model</a><a href="#screens">Screens</a><a href="#roles">Who can do what</a>{{(ui != null && RuleLines(ui).Count > 0 ? "<a href=\"#rules\">Rules</a>" : "")}}{{(ui?["ai"] != null ? "<a href=\"#ai\">AI</a>" : "")}}<a href="#issues">Issues</a></nav><main>
            """);

        if (before != null)
        {
            h.Append("<section id=\"changes\"><h2>What changed since the last version</h2><div class=\"card chg\">");
            h.Append(diff.Lines.Count == 0 ? "No changes." : "<ul class=\"tight\">" + string.Concat(diff.Lines.Select(l => $"<li>{E(l)}</li>")) + "</ul>");
            h.Append("</div></section>");
        }

        h.Append("<section id=\"data\"><h2>Data model</h2><p class=\"mut small\">Each box is something the app keeps track of; lines show how they connect (the arrow points from the \"many\" side to the \"one\" side).");
        if (before != null) h.Append(" <span class=\"new\">Green</span> = new, <span class=\"changed\">orange</span> = changed.");
        h.Append("</p><div class=\"er\">").Append(Diagram(tables, diff)).Append("</div>");
        h.Append("<div class=\"grid\" style=\"margin-top:14px\">");
        foreach (var t in tables)
        {
            var parents = t.ForeignKeys.Select(f => f.RefTable).Distinct().ToList();
            var children = tables.Where(x => x.ForeignKeys.Any(f => f.RefTable == t.Name) && x.Name != t.Name).Select(x => x.Name).ToList();
            var sentences = parents.Select(p => $"Each {Singular(t.Name)} belongs to {A(Singular(p))}.").Concat(children.Select(c => $"{Cap(A(Singular(t.Name)))} has many {Humanize(c).ToLowerInvariant()}."));
            h.Append($"<div class=\"card small\"><b>{E(Label(ui, t.Name))}</b> <span class=\"mut\">{E(t.Name)}</span>{(diff.Tables.TryGetValue(t.Name, out var tm) ? $" <span class=\"{(tm == Mark.Added ? "new" : "changed")}\">{(tm == Mark.Added ? "new" : "changed")}</span>" : "")}");
            h.Append("<ul class=\"tight\">" + string.Concat(sentences.Select(s => $"<li>{E(s)}</li>")) + (parents.Count + children.Count == 0 ? "<li class=\"mut\">Not linked to anything else.</li>" : "") + "</ul></div>");
        }
        h.Append("</div></section>");

        // Screens
        h.Append("<section id=\"screens\"><h2>Screens</h2><p class=\"mut small\">The sidebar menu and what each list and form will show. Every screen has search, paging, a detail page with related records, and create/edit/delete as permissions allow.</p>");
        var menu = (ui?["menu"] as JsonArray ?? []).Select(g => (Group: g!["group"]?.ToString() ?? "", Items: (g["items"] as JsonArray ?? []).Select(i => i!.GetValue<string>()).ToList())).ToList();
        var listed = menu.SelectMany(g => g.Items).ToHashSet();
        var rest = tables.Select(t => t.Name).Where(n => !listed.Contains(n) && ui?["tables"]?[n]?["hidden"]?.GetValue<bool>() != true).ToList();
        if (rest.Count > 0) menu.Add((menu.Count == 0 ? "Menu" : "More", rest));
        foreach (var (group, items) in menu)
        {
            h.Append($"<div class=\"group\">{E(group)}</div><div class=\"grid\">");
            foreach (var name in items)
            {
                var t = tables.FirstOrDefault(x => x.Name == name);
                if (t == null) continue;
                var cfg = ui?["tables"]?[name];
                var visible = t.Columns.Where(c => !Audit.Contains(c.Name) && !c.Pk && cfg?["fields"]?[c.Name]?["hidden"]?.GetValue<bool>() != true).ToList();
                var listCols = (cfg?["listColumns"] as JsonArray)?.Select(x => x!.GetValue<string>()).ToList() ?? visible.Take(5).Select(c => c.Name).ToList();
                var formOrder = (cfg?["formFields"] as JsonArray)?.Select(x => x!.GetValue<string>()).ToList() ?? visible.Select(c => c.Name).ToList();
                h.Append($"<div class=\"card\"><b>{E(Label(ui, name))}</b>{(diff.Tables.GetValueOrDefault(name) == Mark.Added ? " <span class=\"new small\">new</span>" : "")}");
                if (cfg?["description"]?.ToString() is { } desc) h.Append($"<div class=\"mut small\">{E(desc)}</div>");
                h.Append($"<div class=\"small mut\" style=\"margin:8px 0 4px\">List shows</div>{string.Concat(listCols.Select(c => $"<span class=\"chip\">{E(FieldLabel(cfg, c))}</span>"))}");
                h.Append("<div class=\"small mut\" style=\"margin:10px 0 2px\">Form</div>");
                foreach (var f in formOrder.Select(n => visible.FirstOrDefault(c => c.Name == n)).OfType<Column>().Concat(visible.Where(c => !formOrder.Contains(c.Name))))
                {
                    var fc = cfg?["fields"]?[f.Name];
                    var fk = t.ForeignKeys.FirstOrDefault(x => x.Column == f.Name);
                    var widget = fk != null ? $"pick {A(Singular(fk.RefTable))}" : fc?["widget"]?.ToString() ?? Widget(f);
                    var mark = diff.Columns.TryGetValue($"{name}.{f.Name}", out var cm) ? (cm == Mark.Added ? " new" : " changed") : "";
                    var opts = fc?["options"] as JsonArray;
                    h.Append($"<div class=\"f\"><span class=\"{mark.Trim()}\">{E(FieldLabel(cfg, f.Name))}{(f.NotNull && f.Default == null ? " *" : "")}</span><span class=\"mut\">{E(widget)}</span></div>");
                    if (opts != null) h.Append($"<div>{string.Concat(opts.Select(o => $"<span class=\"chip p\">{E(o!.ToString())}</span>"))}</div>");
                }
                h.Append("</div>");
            }
            h.Append("</div>");
        }
        h.Append("</section>");

        // Roles
        var roles = Roles(ui, tables);
        h.Append("<section id=\"roles\"><h2>Who can do what</h2><p class=\"mut small\">C = create, R = view, U = edit, D = delete. Administrators can also add members and change these permissions in the app.</p><div style=\"overflow:auto\"><table class=\"m\"><tr><th>Data</th>");
        foreach (var r in roles.Keys) h.Append($"<th>{E(r)}</th>");
        h.Append("</tr>");
        foreach (var t in tables)
        {
            h.Append($"<tr><td>{E(Label(ui, t.Name))}</td>");
            foreach (var r in roles.Values) { var l = r.GetValueOrDefault(t.Name, ""); h.Append($"<td class=\"c{(l == "" ? " none" : "")}\">{(l == "" ? "—" : E(l.ToUpperInvariant()))}</td>"); }
            h.Append("</tr>");
        }
        h.Append("</table></div></section>");

        // AI
        if (ui?["ai"] is JsonObject ai)
        {
            h.Append($"<section id=\"ai\"><h2>AI assistant: {E(ai["assistantName"]?.ToString() ?? "Assistant")}</h2><div class=\"grid\"><div class=\"card small\">");
            var tools = (ai["tools"] as JsonArray)?.Select(x => x!.ToString()).ToList() ?? ["documents", "records"];
            h.Append("<b>Can use</b><ul class=\"tight\">");
            if (tools.Contains("documents")) h.Append($"<li>Uploaded documents{((ai["documentTables"] as JsonArray)?.Count > 0 ? " on " + E(string.Join(", ", (ai["documentTables"] as JsonArray)!.Select(x => Label(ui, x!.ToString())))) : "")}, answers cite file and page</li>");
            if (tools.Contains("records")) h.Append("<li>The app's data (\"ask your data\"), limited to what each user may view</li>");
            if (tools.Contains("clinicaltrials_gov")) h.Append("<li>Live ClinicalTrials.gov search</li>");
            h.Append("</ul>");
            if (ai["suggestions"] is JsonArray sug && sug.Count > 0) h.Append("<b>Example questions</b><ul class=\"tight\">" + string.Concat(sug.Select(s => $"<li>{E(s!.ToString())}</li>")) + "</ul>");
            h.Append("</div>");
            foreach (var wf in ai["workflows"] as JsonArray ?? [])
            {
                var targets = (wf?["targets"] as JsonArray ?? []).Select(x => Label(ui, x!.ToString()));
                var where = wf?["table"] != null ? $"Button on {A(Singular(wf["table"]!.ToString()))}" + (wf["when"] is JsonObject when ? " when " + string.Join(", ", when.Select(kv => $"{kv.Key} = {kv.Value}")) : "") : "Button on the " + Label(ui, (wf?["targets"] as JsonArray)?.FirstOrDefault()?.ToString() ?? "") + " list";
                h.Append($"<div class=\"card small\"><b>⚡ {E(wf?["label"]?.ToString() ?? wf?["id"]?.ToString() ?? "")}</b><div class=\"mut\">{E(where)}</div><p>{E(wf?["description"]?.ToString() ?? "")}</p>");
                h.Append($"<div class=\"mut\">Creates</div>{string.Concat(targets.Select(x => $"<span class=\"chip p\">{E(x)}</span>"))}<div class=\"mut\" style=\"margin-top:6px\">The user reviews the proposed rows before anything is saved.</div></div>");
            }
            h.Append("</div></section>");
        }

        // Data rules: plain-language summary of what the API will enforce
        if (ui != null && RuleLines(ui) is { Count: > 0 } ruleCards)
        {
            h.Append("<section id=\"rules\"><h2>Rules the app enforces</h2><p class=\"mut small\">Checked by the app on every change, whoever makes it (people, imports or AI).</p><div class=\"grid\">");
            foreach (var (cardTitle, lines) in ruleCards)
                h.Append($"<div class=\"card small\"><b>{E(cardTitle)}</b><ul class=\"tight\">{string.Concat(lines.Select(x => $"<li>{E(x)}</li>"))}</ul></div>");
            h.Append("</div></section>");
        }

        h.Append("<section id=\"issues\"><h2>Issues to fix before generating</h2>");
        h.Append(warnings.Count == 0 ? "<div class=\"card ok\">None found. Ready to generate.</div>" : "<div class=\"card warn\"><ul class=\"tight\">" + string.Concat(warnings.Select(x => $"<li>{E(x)}</li>")) + "</ul></div>");
        h.Append($"</section><p class=\"mut small\">Generated by NeoApps preview · {DateTime.Now:yyyy-MM-dd HH:mm}</p></main></body></html>");
        return new Result(h.ToString(), warnings, diff.Lines, tables.Count, relations);
    }

    /// <summary>Entity diagram as inline SVG: parents to the left, children to the right, FK lines between rows.</summary>
    private static string Diagram(List<Table> tables, Diff diff)
    {
        if (tables.Count == 0) return "<p class=\"mut\" style=\"padding:16px\">No tables yet.</p>";
        var names = tables.Select(t => t.Name).ToHashSet();
        var level = new Dictionary<string, int>();
        int Level(string n, int guard)
        {
            if (level.TryGetValue(n, out var l)) return l;
            if (guard > tables.Count) return 0;
            var t = tables.First(x => x.Name == n);
            var parents = t.ForeignKeys.Where(f => f.RefTable != n && names.Contains(f.RefTable)).Select(f => f.RefTable).ToList();
            return level[n] = parents.Count == 0 ? 0 : parents.Max(p => Level(p, guard + 1)) + 1;
        }
        foreach (var t in tables) Level(t.Name, 0);

        const int W = 230, Row = 19, Head = 30, GapX = 110, GapY = 26, Pad = 24, MaxRows = 14;
        var pos = new Dictionary<string, (int x, int y, List<Column> rows)>();
        var colHeights = new Dictionary<int, int>();
        foreach (var t in tables.OrderBy(t => level[t.Name]))
        {
            var rows = t.Columns.Where(c => !Audit.Contains(c.Name)).OrderByDescending(c => c.Pk).ThenByDescending(c => t.ForeignKeys.Any(f => f.Column == c.Name)).Take(MaxRows).ToList();
            var lv = level[t.Name];
            var y = colHeights.GetValueOrDefault(lv, Pad);
            pos[t.Name] = (Pad + lv * (W + GapX), y, rows);
            colHeights[lv] = y + Head + rows.Count * Row + 10 + GapY;
        }
        var width = Pad * 2 + (level.Values.Max() + 1) * (W + GapX) - GapX;
        var height = colHeights.Values.Max() + Pad;
        var s = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\" font-family=\"Inter,Segoe UI,system-ui,sans-serif\">");
        s.Append("<defs><marker id=\"arr\" viewBox=\"0 0 10 10\" refX=\"9\" refY=\"5\" markerWidth=\"7\" markerHeight=\"7\" orient=\"auto\"><path d=\"M0,0 L10,5 L0,10 z\" fill=\"#98a2b3\"/></marker></defs>");
        foreach (var t in tables)
            foreach (var fk in t.ForeignKeys.Where(f => pos.ContainsKey(f.RefTable) && f.RefTable != t.Name))
            {
                var (cx, cy, crows) = pos[t.Name];
                var (px, py, _) = pos[fk.RefTable];
                var ri = crows.FindIndex(c => c.Name == fk.Column);
                var y1 = cy + Head + Math.Max(0, ri) * Row + Row / 2 + 4;
                var y2 = py + Head / 2;
                double x1 = cx, x2 = px + W;
                if (x2 >= x1) { x1 = cx + W; x2 = px + W + 2; }   // same column (cycle): loop on the right
                var mid = (x1 + x2) / 2;
                s.Append($"<path d=\"M{x1},{y1} C{(x2 > x1 ? x1 + 60 : mid)},{y1} {(x2 > x1 ? x2 + 60 : mid)},{y2} {x2},{y2}\" fill=\"none\" stroke=\"#98a2b3\" stroke-width=\"1.4\" marker-end=\"url(#arr)\"/>");
            }
        foreach (var t in tables)
        {
            var (x, y, rows) = pos[t.Name];
            var h = Head + rows.Count * Row + 10;
            var mark = diff.Tables.GetValueOrDefault(t.Name);
            var stroke = mark == Mark.Added ? "#12b76a" : mark == Mark.Changed ? "#f79009" : "#d0d5dd";
            s.Append($"<g><rect x=\"{x}\" y=\"{y}\" width=\"{W}\" height=\"{h}\" rx=\"8\" fill=\"#fff\" stroke=\"{stroke}\" stroke-width=\"{(mark == Mark.None ? 1 : 2)}\"/>");
            s.Append($"<path d=\"M{x},{y + 8} a8,8 0 0 1 8,-8 h{W - 16} a8,8 0 0 1 8,8 v{Head - 8} h-{W} z\" fill=\"var(--p)\"/>");
            s.Append($"<text x=\"{x + 10}\" y=\"{y + 20}\" fill=\"#fff\" font-weight=\"700\" font-size=\"13\">{E(t.Name)}</text>");
            for (var i = 0; i < rows.Count; i++)
            {
                var c = rows[i];
                var ry = y + Head + i * Row + 16;
                var isFk = t.ForeignKeys.Any(f => f.Column == c.Name);
                var cm = diff.Columns.GetValueOrDefault($"{t.Name}.{c.Name}");
                var color = cm == Mark.Added ? "#12b76a" : cm == Mark.Changed ? "#f79009" : "#1d2330";
                s.Append($"<text x=\"{x + 10}\" y=\"{ry}\" font-size=\"12\" fill=\"{color}\"{(c.Pk ? " font-weight=\"700\"" : "")}>{(c.Pk ? "🔑 " : isFk ? "↗ " : "")}{E(c.Name)}{(c.NotNull && !c.Pk && c.Default == null ? " *" : "")}</text>");
                s.Append($"<text x=\"{x + W - 10}\" y=\"{ry}\" font-size=\"11\" fill=\"#98a2b3\" text-anchor=\"end\">{E(c.Type.ToLowerInvariant())}</text>");
            }
            var hidden = t.Columns.Count(c => !Audit.Contains(c.Name)) - rows.Count;
            if (hidden > 0) s.Append($"<text x=\"{x + 10}\" y=\"{y + h - 2}\" font-size=\"11\" fill=\"#98a2b3\">+{hidden} more</text>");
            s.Append("</g>");
        }
        return s.Append("</svg>").ToString();
    }

    private static JsonObject? ParseUi(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) as JsonObject;

    private static string Widget(Column c) => c.Type switch
    {
        var t when t.StartsWith("TINYINT(1)") => "checkbox",
        var t when t.StartsWith("DECIMAL") => "number",
        var t when t.StartsWith("INT") || t.StartsWith("BIGINT") || t.StartsWith("SMALLINT") => "number",
        var t when t.StartsWith("DATETIME") || t.StartsWith("TIMESTAMP") => "date & time",
        var t when t.StartsWith("DATE") => "date",
        var t when t.StartsWith("TEXT") || t.StartsWith("LONGTEXT") || t.StartsWith("MEDIUMTEXT") => "long text",
        _ => "text",
    };

    private static string Label(JsonObject? ui, string table) => ui?["tables"]?[table]?["label"]?.ToString() ?? Humanize(table);
    private static string FieldLabel(JsonNode? cfg, string col) => cfg?["fields"]?[col]?["label"]?.ToString() ?? Humanize(Regex.Replace(col, "_id$", ""));
    private static string Humanize(string s) => string.Join(" ", s.Split('_', StringSplitOptions.RemoveEmptyEntries).Select((w, i) => i == 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w));
    private static string Singular(string table)
    {
        var w = Humanize(table).ToLowerInvariant();
        return w.EndsWith("ies") ? w[..^3] + "y" : w.EndsWith("sses") || w.EndsWith("xes") || w.EndsWith("ches") ? w[..^2] : w.EndsWith('s') && !w.EndsWith("ss") ? w[..^1] : w;
    }
    private static string A(string word) => ("aeiou".Contains(char.ToLowerInvariant(word.FirstOrDefault())) ? "an " : "a ") + word;
    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
}
