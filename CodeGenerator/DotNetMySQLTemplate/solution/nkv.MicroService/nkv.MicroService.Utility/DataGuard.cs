using Microsoft.AspNetCore.Http;
using System.Data.Common;
using MySqlConnector;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace nkv.MicroService.Utility
{
    /// <summary>Raised when a request breaks a data rule (tenant isolation, read-only data, lifecycle...). Returned as 403/409.</summary>
    public class DataGuardException : Exception
    {
        public int StatusCode { get; }
        /// <summary>Field-level messages (validations): column -> messages.</summary>
        public Dictionary<string, string[]> Errors { get; init; }
        public DataGuardException(string message, int statusCode = 403) : base(message) { StatusCode = statusCode; }
        /// <summary>The response body: {code, message, document} plus "errors" for field-level problems.</summary>
        public object Body => Errors == null ? new { code = 0, message = Message, document = Message }
                                             : new { code = 0, message = Message, document = Message, errors = Errors };
    }

    /// <summary>
    /// Single choke point every generated query passes through right before it executes (DataGuard.Apply(cmd)).
    /// Rules come from ui.config.json and the live schema, so they apply to every generated table without per-table code:
    ///  - tenancy: rows of tables that have the tenant column are filtered to the caller's tenant (taken only from the signed token),
    ///    the tenant column is forced on insert/update, foreign keys may not point at another tenant's rows, and tables without the
    ///    tenant column are read-only for tenant users. Users with no tenant are platform users and work across tenants.
    ///  - workspace: rows are always limited to the caller's workspace owner, including updates and deletes.
    /// Commands run outside an authenticated request (startup, migrations, background jobs) are not rewritten.
    /// </summary>
    public static partial class DataGuard
    {
        public const string TenantClaim = "neoapps:tenant";
        public static IHttpContextAccessor Accessor { get; private set; }
        public static bool Ready { get; private set; }
        public static string ConnectionString { get; private set; }
        public static JsonObject Config { get; private set; } = new JsonObject();

        // tenancy
        public static bool TenancyEnabled { get; private set; }
        public static string TenantColumn { get; private set; } = "tenant_id";
        public static string TenantTable { get; private set; }
        public static string TenantTablePk { get; private set; }
        static HashSet<string> _sharedWritable = new(StringComparer.OrdinalIgnoreCase);

        // schema metadata
        public static readonly HashSet<string> AppTables = new(StringComparer.OrdinalIgnoreCase);
        public static readonly HashSet<string> TenantTables = new(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, HashSet<string>> Columns = new(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, string> PrimaryKeys = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Every table's columns as stored in the database (lower-case name -> stored name), built-in tables included.</summary>
        static readonly Dictionary<string, Dictionary<string, string>> SchemaColumns = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>App tables as stored in the database (lower-case name -> stored name).</summary>
        static readonly Dictionary<string, string> AppTableNames = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The stored name of an app table, for building SQL from request input (a table name in the URL). The returned
        /// name comes from the database's schema, never from the request; null when it isn't an app table.
        /// </summary>
        public static string KnownTable(string name) =>
            name != null && AppTableNames.TryGetValue(name.Trim(), out var stored) ? stored : null;

        /// <summary>
        /// The stored name of a column of the table, for building SQL from request input (sort and filter columns). The
        /// returned name comes from the database's schema, never from the request; unknown names are refused (400).
        /// An "alias.column" input is accepted and only the column part is used.
        /// </summary>
        public static string KnownColumn(string table, string name)
        {
            var n = name ?? "";
            var dot = n.LastIndexOf('.');
            if (dot >= 0) n = n.Substring(dot + 1);
            if (table != null && SchemaColumns.TryGetValue(table, out var cols) && cols.TryGetValue(n.Trim().Trim('`', '[', ']'), out var stored)) return stored;
            throw new DataGuardException($"Unknown column for {table}.", 400);
        }

        /// <summary>Like KnownColumn, but null instead of an error when the table has no such column.</summary>
        public static string TryKnownColumn(string table, string name) =>
            table != null && SchemaColumns.TryGetValue(table, out var cols) && cols.TryGetValue(name ?? "", out var stored) ? stored : null;

        /// <summary>Auto-numbered column of every table (app and built-in), lower case.</summary>
        public static readonly Dictionary<string, string> IdentityColumns = new(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, List<(string Column, string RefTable, string RefColumn)>> ForeignKeys = new(StringComparer.OrdinalIgnoreCase);

        static readonly HashSet<string> BuiltIn = new(StringComparer.OrdinalIgnoreCase)
        {
            "roles", "users", "entities", "permissionmatrix", "messagequeue", "s3bucket", "s3bucket_folders", "dnd_ui_versions",
            "project_dnd_ui_versions", "workflow", "workflows", "workflows_projects", "workflow_builds", "workflow_runs",
            "workflow_deployments", "workflow_triggers", "workflow_trigger_conditions", "ai_files", "ai_chunks", "ai_conversations",
            "ai_messages", "ai_runs", "versioninfo", "user_tenants", "login_attempts", "user_security", "number_sequences", "guard_audit", "guard_outbox", "background_jobs", "background_job_events", "job_schedules", "share_links", "member_invites", "user_emails", "login_codes", "user_preferences",
            "voice_questionnaires", "voice_questions", "voice_sessions", "voice_answers", "voice_turns", "chat_conversations", "chat_members", "chat_messages", "access_audit", "access_audit_head", "user_mfa"
        };

        static readonly ConditionalWeakTable<DbCommand, object> _applied = new();

        /// <summary>Loads the rules (ui.config.json next to the API) and the schema metadata. Call once at startup.</summary>
        public static void Init(IHttpContextAccessor accessor, string connectionString, string contentRoot)
        {
            Accessor = accessor;
            ConnectionString = connectionString;
            try
            {
                var file = Path.Combine(contentRoot ?? AppContext.BaseDirectory, "ui.config.json");
                if (File.Exists(file)) Config = JsonNode.Parse(File.ReadAllText(file)) as JsonObject ?? new JsonObject();
            }
            catch (Exception ex) { Console.WriteLine("DataGuard: could not read ui.config.json: " + ex.Message); }

            // "roles": {"Public": {"products": "r", "orders": "c"}}: what visitors without sign-in may do (nothing if absent)
            if (Config["roles"]?["Public"] is JsonObject pub)
                foreach (var (table, letters) in pub)
                    if (table != "*" && letters is JsonValue v && v.TryGetValue<string>(out var l)) PublicGrants[table.ToLowerInvariant()] = l.ToLowerInvariant();

            // "publicApi": {"products": "r", "contact_messages": "c"}: tables the generic v1/api/public/{table} API exposes
            // (also limited by the Public role). Absent = no generic API; custom public endpoints still work.
            if (Config["publicApi"] is JsonObject pa)
                foreach (var (table, letters) in pa)
                    if (table != "*" && letters is JsonValue v && v.TryGetValue<string>(out var l)) PublicApiGrants[table.ToLowerInvariant()] = l.ToLowerInvariant();

            if (Config["tenancy"] is JsonObject t)
            {
                TenancyEnabled = t["enabled"]?.GetValue<bool>() ?? true;
                TenantColumn = t["column"]?.GetValue<string>() ?? "tenant_id";
                TenantTable = t["tenantTable"]?.GetValue<string>();
                if (t["sharedWritable"] is JsonArray sw) _sharedWritable = new(sw.Select(x => x!.GetValue<string>()), StringComparer.OrdinalIgnoreCase);
            }

            using var c = Db.Connection(connectionString);
            c.Open();
            using (var cmd = Db.Command(Db.CreateTableIfMissing("user_tenants",
                $"user_id INT NOT NULL PRIMARY KEY, tenant_id INT NULL, createdAt {Db.DateTimeType} NOT NULL DEFAULT CURRENT_TIMESTAMP"), c)) Db.Execute(cmd);
            AddUserColumns(c);
            LoadSchema(c);
            if (TenancyEnabled) UpgradeForTenancy(c);
            LoadScopes();
            LoadFieldAccess();
            InitExtensions(c);
            InitHipaa(c);
            Ready = true;
            Console.WriteLine($"DataGuard: {AppTables.Count} app tables, tenancy {(TenancyEnabled ? $"on ({TenantTables.Count} tenant tables, column {TenantColumn})" : "off")}.");
        }

        public static int UnassignedMembers { get; private set; }

        /// <summary>
        /// Upgrading an existing app to tenancy: tag AI files and their text with the tenant of the record they are attached
        /// to (deterministic, repeatable), and count members that still need a tenant (they get no data access until assigned).
        /// </summary>
        static void UpgradeForTenancy(DbConnection c)
        {
            static long Scalar(DbConnection c, string sql, params (string, object)[] ps)
            {
                using var q = Db.Command(sql, c);
                foreach (var (n, v) in ps) q.Parameters.AddWithValue(n, v);
                var v2 = q.ExecuteScalar();
                return v2 == null || v2 is DBNull ? 0 : Convert.ToInt64(v2);
            }
            static void Exec(DbConnection c, string sql, params (string, object)[] ps)
            {
                using var q = Db.Command(sql, c);
                foreach (var (n, v) in ps) q.Parameters.AddWithValue(n, v);
                q.ExecuteNonQuery();
            }
            foreach (var t in new[] { "ai_files", "ai_chunks" })
                if (Db.TableExists(c, t)) Db.AddColumnIfMissing(c, t, "tenant_id", "INT NULL");
            if (Db.TableExists(c, "ai_files"))
            {
                var tagged = 0L;
                var tables = new List<string>();
                using (var q = Db.Command("SELECT DISTINCT LOWER(table_name) FROM ai_files WHERE tenant_id IS NULL", c))
                using (var r = q.ExecuteReader()) while (r.Read()) tables.Add(r.GetString(0));
                foreach (var t in tables.Where(t => TenantTables.Contains(t) && PrimaryKeys.ContainsKey(t)))
                {
                    using var u = Db.Command(Db.IsSqlServer
                        ? $@"UPDATE f SET f.tenant_id = r.{Db.Q(TenantColumn)} FROM ai_files f JOIN {Db.Q(t)} r ON {Db.AsText("r." + Db.Q(PrimaryKeys[t]))} = f.record_id
                            WHERE f.table_name = @t AND f.tenant_id IS NULL"
                        : $@"UPDATE ai_files f JOIN {Db.Q(t)} r ON CAST(r.{Db.Q(PrimaryKeys[t])} AS CHAR) = f.record_id
                            SET f.tenant_id = r.{Db.Q(TenantColumn)} WHERE f.table_name = @t AND f.tenant_id IS NULL", c);
                    u.Parameters.AddWithValue("@t", t);
                    tagged += u.ExecuteNonQuery();
                }
                if (Db.TableExists(c, "ai_chunks"))
                    Exec(c, Db.IsSqlServer
                        ? "UPDATE k SET k.tenant_id = f.tenant_id FROM ai_chunks k JOIN ai_files f ON f.file_id = k.file_id WHERE k.tenant_id IS NULL AND f.tenant_id IS NOT NULL"
                        : "UPDATE ai_chunks k JOIN ai_files f ON f.file_id = k.file_id SET k.tenant_id = f.tenant_id WHERE k.tenant_id IS NULL AND f.tenant_id IS NOT NULL");
                if (tagged > 0) Console.WriteLine($"DataGuard: tagged {tagged} existing AI files with their record's tenant.");
            }
            UnassignedMembers = (int)Scalar(c, @"SELECT COUNT(*) FROM users u LEFT JOIN user_tenants ut ON ut.user_id = u.user_id
                WHERE ut.user_id IS NULL AND u.role_id <> @admin AND u.isActive = 1", ("@admin", AdministratorRoleId));
            if (UnassignedMembers > 0)
                Console.WriteLine($"DataGuard: WARNING {UnassignedMembers} member(s) have no tenant and can't access data until assigned (Admin > Members).");
        }

        // ------------------------------------------------------------------ who really did it
        // createdBy/modifiedBy hold the workspace owner (rows are owner-scoped by it). created_by_user/modified_by_user record
        // the person (or "<user> via AI", "system") who created / last changed the row. Added to every app table at startup,
        // stamped on every write here and never taken from the client.
        public const string CreatedByUser = "created_by_user", ModifiedByUser = "modified_by_user";

        static void AddUserColumns(DbConnection c)
        {
            var missing = new List<(string table, string col)>();
            foreach (var g in Db.Columns(c).GroupBy(x => x.Table))
            {
                var names = new HashSet<string>(g.Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
                if (!names.Contains("createdby") || BuiltIn.Contains(g.Key)) continue;
                foreach (var col in new[] { CreatedByUser, ModifiedByUser }) if (!names.Contains(col)) missing.Add((g.Key, col));
            }
            foreach (var (table, col) in missing)
                using (var a = Db.Command($"ALTER TABLE {Db.Q(SafeIdentifier(table))} ADD {(Db.IsSqlServer ? "" : "COLUMN ")}{Db.Q(col)} {(Db.IsSqlServer ? "NVARCHAR" : "VARCHAR")}(255) NULL", c)) a.ExecuteNonQuery();
            if (missing.Count > 0) Console.WriteLine($"DataGuard: added {CreatedByUser}/{ModifiedByUser} to {missing.Select(m => m.table).Distinct().Count()} table(s).");
        }

        /// <summary>The person behind a write, as stored in created_by_user / modified_by_user.</summary>
        public static string ActorName(Caller caller) =>
            caller == null ? "system" : caller.IsSystem ? "system" : caller.IsAi ? $"{caller.User} via AI" : caller.Via != null ? $"{caller.User} via {caller.Via}" : caller.User;

        static bool HasCol(string table, string col) => Columns.TryGetValue(table, out var cs) && cs.Contains(col);

        static void StampInsert(DbCommand cmd, Caller caller, string table, List<string> cols, List<string> exprs, Dictionary<string, object> values)
        {
            var actor = ActorName(caller);
            var missing = false;
            foreach (var col in new[] { CreatedByUser, ModifiedByUser })
            {
                if (!HasCol(table, col)) continue;
                var i = cols.IndexOf(col);
                if (i >= 0 && i < exprs.Count && exprs[i].Trim().StartsWith("@")) { Bind(cmd, exprs[i].Trim(), actor); values[col] = actor; }
                else missing = true;
            }
            if (missing && PrimaryKeys.TryGetValue(table, out var pk))
                After(cmd, (c, _) =>
                {
                    using var u = Db.Command($"UPDATE {Db.Q(table)} SET {Db.Q(CreatedByUser)} = @__u, {Db.Q(ModifiedByUser)} = @__u WHERE {Db.Q(pk)} = @__id", c.Connection, c.Transaction);
                    u.Parameters.AddWithValue("@__u", actor); u.Parameters.AddWithValue("@__id", Db.LastInsertedId(c));
                    u.ExecuteNonQuery();
                });
        }

        /// <summary>created_by_user can't be changed; modified_by_user is set to the caller.</summary>
        static void StampUpdate(DbCommand cmd, Caller caller, string table, int afterSet, Dictionary<string, object> values)
        {
            if (!HasCol(table, ModifiedByUser)) return;
            var head = cmd.CommandText.Substring(0, afterSet);
            var tail = Regex.Replace(cmd.CommandText.Substring(afterSet), $@"[`\[\]]?\b{CreatedByUser}\b[`\[\]]?\s*=\s*@\w+", $"{Db.Q(CreatedByUser)} = {Db.Q(CreatedByUser)}", RegexOptions.IgnoreCase);
            cmd.CommandText = head + tail;
            values.Remove(CreatedByUser); values.Remove(ModifiedByUser);
            var actor = ActorName(caller);
            var pm = Regex.Match(tail, $@"[`\[\]]?\b{ModifiedByUser}\b[`\[\]]?\s*=\s*(@\w+)", RegexOptions.IgnoreCase);
            if (pm.Success) { Bind(cmd, pm.Groups[1].Value, actor); return; }
            var id = KeyValue(cmd, table, values);
            if (id == null || !PrimaryKeys.TryGetValue(table, out var pk)) return;
            After(cmd, (c, _) =>
            {
                using var u = Db.Command($"UPDATE {Db.Q(table)} SET {Db.Q(ModifiedByUser)} = @__u WHERE {Db.Q(pk)} = @__id", c.Connection, c.Transaction);
                u.Parameters.AddWithValue("@__u", actor); u.Parameters.AddWithValue("@__id", id);
                u.ExecuteNonQuery();
            });
        }

        public static void LoadSchema(DbConnection c)
        {
            AppTables.Clear(); TenantTables.Clear(); Columns.Clear(); PrimaryKeys.Clear(); ForeignKeys.Clear();
            IdentityColumns.Clear(); SchemaColumns.Clear(); AppTableNames.Clear();
            foreach (var x in Db.Columns(c))
            {
                var table = x.Table.ToLowerInvariant(); var col = x.Name.ToLowerInvariant();
                if (x.AutoIncrement) IdentityColumns[table] = col;
                if (!SchemaColumns.TryGetValue(table, out var all)) SchemaColumns[table] = all = new(StringComparer.OrdinalIgnoreCase);
                all[col] = x.Name;
                if (BuiltIn.Contains(table)) continue;
                AppTableNames[table] = x.Table;
                if (!Columns.TryGetValue(table, out var set)) Columns[table] = set = new(StringComparer.OrdinalIgnoreCase);
                set.Add(col);
                if (x.IsPk && !PrimaryKeys.ContainsKey(table)) PrimaryKeys[table] = col;
            }
            foreach (var (table, cols) in Columns)
            {
                if (!cols.Contains("createdby")) continue; // only generated app tables
                AppTables.Add(table);
                if (TenancyEnabled && cols.Contains(TenantColumn)) TenantTables.Add(table);
            }
            if (TenancyEnabled && TenantTable != null && PrimaryKeys.TryGetValue(TenantTable, out var tpk)) TenantTablePk = tpk;
            foreach (var fk in Db.ForeignKeys(c))
            {
                var t = fk.Table.ToLowerInvariant();
                if (!ForeignKeys.TryGetValue(t, out var list)) ForeignKeys[t] = list = new();
                list.Add((fk.Column.ToLowerInvariant(), fk.RefTable.ToLowerInvariant(), fk.RefColumn.ToLowerInvariant()));
            }
        }

        // ------------------------------------------------------------------ caller

        public sealed class Caller
        {
            public string User;        // login name
            public int UserId;
            public int RoleId;
            public bool IsAi;          // request came through the AI assistant/workflows
            public bool IsSystem;      // background job
            public string Via;         // channel shown after the person, e.g. "import" -> "<user> via import"
            public bool Unassigned;    // tenancy on, but this account has no tenant mapping yet: no data access
            public string Owner;       // workspace owner (ClaimTypes.Actor)
            public int? Tenant;        // null = platform user
            public string Ip;
            public string CorrelationId;
            public bool IsPlatform => Tenant == null;
            public bool IsPublic;      // a visitor without sign-in: only what the "Public" role in ui.config.json allows
        }

        static readonly System.Threading.AsyncLocal<Caller> _ambient = new();

        /// <summary>
        /// Runs code outside a web request (background jobs) as <paramref name="caller"/>: every query inside the using block
        /// is scoped exactly like a request from that user. Without it, code outside a request runs unscoped.
        /// </summary>
        public static IDisposable RunAs(Caller caller)
        {
            var previous = _ambient.Value;
            _ambient.Value = caller;
            return new Restore(() => _ambient.Value = previous);
        }

        sealed class Restore : IDisposable
        {
            readonly Action _undo;
            public Restore(Action undo) => _undo = undo;
            public void Dispose() => _undo();
        }

        /// <summary>The authenticated caller of the current request (or of the enclosing <see cref="RunAs"/>), or null outside both.</summary>
        public static Caller Current
        {
            get
            {
                if (_ambient.Value is { } ambient) return ambient;
                var ctx = Accessor?.HttpContext;
                if (ctx?.User?.Identity?.IsAuthenticated != true) return null;
                if (ctx.Items.TryGetValue("DataGuard.Caller", out var cached)) return (Caller)cached;
                var u = ctx.User;
                var caller = new Caller
                {
                    User = u.FindFirst(ClaimTypes.Name)?.Value,
                    UserId = int.TryParse(u.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : 0,
                    RoleId = int.TryParse(u.FindFirst(ClaimTypes.Role)?.Value, out var rid) ? rid : 0,
                    IsAi = Regex.IsMatch(ctx.Request.Path.Value ?? "", @"/api/Ai(/|$)", RegexOptions.IgnoreCase), // the AI controller only, not tables named ai_*
                    Owner = u.FindFirst(ClaimTypes.Actor)?.Value,

                    Ip = ctx.Connection?.RemoteIpAddress?.ToString(),
                    CorrelationId = ctx.Request.Headers.TryGetValue("X-Correlation-Id", out var cid) && cid.Count > 0 ? cid[0] : ctx.TraceIdentifier,
                };
                if (TenancyEnabled)
                {
                    // resolved from user_tenants on every request (short cache), never from the token or the request,
                    // so remapping a user takes effect at once and tokens issued before tenancy can't keep platform access
                    var (tenant, unassigned) = ResolveTenant(caller.UserId, caller.RoleId);
                    caller.Tenant = tenant; caller.Unassigned = unassigned;
                }
                ctx.Items["DataGuard.Caller"] = caller;
                return caller;
            }
        }

        const int AdministratorRoleId = 1;
        static readonly System.Collections.Concurrent.ConcurrentDictionary<int, (int? tenant, bool unassigned, DateTime at)> _tenantCache = new();

        /// <summary>
        /// Tenant of a login user. A user_tenants row decides (tenant_id NULL = platform user). Without a row, only an
        /// Administrator (the workspace owner) is a platform user; everyone else is unassigned and gets no data access,
        /// so turning tenancy on for an existing app never turns its members into platform users.
        /// </summary>
        public static (int? tenant, bool unassigned) ResolveTenant(int userId, int roleId)
        {
            if (!TenancyEnabled || ConnectionString == null) return (null, false);
            if (_tenantCache.TryGetValue(userId, out var hit) && (DateTime.UtcNow - hit.at).TotalSeconds < 30) return (hit.tenant, hit.unassigned);
            using var c = Db.Connection(ConnectionString);
            c.Open();
            using var cmd = Db.Command("SELECT tenant_id FROM user_tenants WHERE user_id = @u", c);
            cmd.Parameters.AddWithValue("@u", userId);
            (int? tenant, bool unassigned) result;
            using (var r = cmd.ExecuteReader())
                result = r.Read() ? (r.IsDBNull(0) ? null : r.GetInt32(0), false) : (null, roleId != AdministratorRoleId);
            _tenantCache[userId] = (result.tenant, result.unassigned, DateTime.UtcNow);
            return result;
        }

        /// <summary>Informational tenant claim for tokens: tenant id, "" for platform users, "unassigned".</summary>
        public static string TenantClaimValue(int userId, int roleId)
        {
            var (t, unassigned) = ResolveTenant(userId, roleId);
            return unassigned ? "unassigned" : t?.ToString() ?? "";
        }

        public static void SetTenantOfUser(DbConnection c, int userId, int? tenantId)
        {
            _tenantCache.TryRemove(userId, out _);
            using var cmd = Db.Command(Db.Upsert("user_tenants", new[] { "user_id", "tenant_id" }, new[] { "user_id" }), c);
            cmd.Parameters.AddWithValue("@user_id", userId);
            cmd.Parameters.AddWithValue("@tenant_id", (object)tenantId ?? DBNull.Value);
            Db.Execute(cmd);
        }

        // ------------------------------------------------------------------ visitors without sign-in

        /// <summary>Public role grants (table -> letters c/r/u/d). "*" is never honoured for visitors.</summary>
        public static readonly Dictionary<string, string> PublicGrants = new(StringComparer.OrdinalIgnoreCase);
        public const int PublicRoleId = -100;
        public static readonly Dictionary<string, string> PublicApiGrants = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>The generic public API: needs both the Public role grant and a publicApi entry for the table.</summary>
        public static bool PublicApiCan(string table, char letter) =>
            PublicCan(table, letter) && table != null && PublicApiGrants.TryGetValue(table, out var l) && l.Contains(letter);
        public static bool PublicEnabled => PublicGrants.Count > 0 && !TenancyEnabled;
        public static bool PublicCan(string table, char letter) =>
            PublicEnabled && table != null && !BuiltIn.Contains(table) && PublicGrants.TryGetValue(table, out var l) && l.Contains(letter);

        static string _workspaceOwner;
        /// <summary>
        /// The caller for a visitor without sign-in. Every query runs through Apply like any other caller, limited to the
        /// Public role's grants, its hidden fields, read filters and validations. Use it in public endpoints only.
        /// </summary>
        public static Caller PublicCaller(Microsoft.AspNetCore.Http.HttpContext http = null)
        {
            if (!PublicEnabled) throw new DataGuardException("This page isn't available.", 404);
            if (_workspaceOwner == null)
            {
                using var c = Db.Connection(ConnectionString);
                c.Open();
                using var q = Db.Command("SELECT MIN(owner_name) FROM permissionmatrix WHERE owner_name IS NOT NULL", c);
                _workspaceOwner = q.ExecuteScalar()?.ToString();
            }
            return new Caller
            {
                User = "public", RoleId = PublicRoleId, IsPublic = true, Owner = _workspaceOwner,
                Ip = http?.Connection?.RemoteIpAddress?.ToString(), CorrelationId = http?.TraceIdentifier ?? Guid.NewGuid().ToString("N"),
            };
        }

        static readonly Regex TablesInSql = new(@"\b(?:FROM|JOIN|INTO|UPDATE)\s+[`\[\]]?(\w+)[`\[\]]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Visitors: one statement, and every table it touches must be granted (the written one for its verb, any other for read).</summary>
        static void CheckPublic(string sql)
        {
            var text = sql.Trim().TrimEnd(';');
            if (text.Contains(';')) throw new DataGuardException("Not available.", 403);
            var verb = Regex.IsMatch(text, @"^\s*INSERT\b", RegexOptions.IgnoreCase) ? 'c'
                : Regex.IsMatch(text, @"^\s*UPDATE\b", RegexOptions.IgnoreCase) ? 'u'
                : Regex.IsMatch(text, @"^\s*DELETE\b", RegexOptions.IgnoreCase) ? 'd'
                : Regex.IsMatch(text, @"^\s*SELECT\b", RegexOptions.IgnoreCase) ? 'r' : '?';
            if (verb == '?') throw new DataGuardException("Not available.", 403);
            var tables = TablesInSql.Matches(text).Select(x => x.Groups[1].Value.ToLowerInvariant()).ToList();
            if (tables.Count == 0) return; // e.g. SELECT 1
            for (var i = 0; i < tables.Count; i++)
                if (!PublicCan(tables[i], i == 0 && verb != 'r' ? verb : 'r')) throw new DataGuardException("Not available.", 403);
        }

        // ------------------------------------------------------------------ the choke point

        static readonly Regex SelectFrom = new(@"\bFROM\s+[`\[\]]?(\w+)[`\[\]]?(?:\s+(?:AS\s+)?[`\[\]]?(\w+)[`\[\]]?)?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex UpdateHead = new(@"^\s*UPDATE\s+[`\[\]]?(\w+)[`\[\]]?\s+SET\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex InsertHead = new(@"^\s*INSERT\s+INTO\s+[`\[\]]?(\w+)[`\[\]]?\s*\(([^)]*)\)\s*VALUES\s*\(", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex DeleteHead = new(@"^\s*DELETE\s+FROM\s+[`\[\]]?(\w+)[`\[\]]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly HashSet<string> NotAlias = new(StringComparer.OrdinalIgnoreCase) { "where", "order", "group", "limit", "join", "left", "right", "inner", "outer", "cross", "having", "for", "union", "on", "with", "offset" };

        /// <summary>Rewrites/validates the command for the current caller. Call right before Execute*. Idempotent.</summary>
        public static DbCommand Apply(DbCommand cmd)
        {
            if (!Ready || cmd == null || _applied.TryGetValue(cmd, out _)) return cmd;
            if (Db.IsSqlServer) { DropIdentityFromInsert(cmd); DropIdentityFromUpdate(cmd); }
            ApiHardening.ClampLimit(cmd); // no request can read more than Api:MaxPageSize rows at once
            var caller = Current;
            if (caller == null) return cmd;
            if (caller.IsPublic) CheckPublic(cmd.CommandText ?? "");
            if (caller.Unassigned && TouchesData(cmd.CommandText))
                throw new DataGuardException("Your account isn't assigned to a tenant yet. Ask a platform administrator to assign you.", 403);
            _applied.Add(cmd, null);

            var sql = cmd.CommandText ?? "";
            Match m;
            if ((m = InsertHead.Match(sql)).Success) GuardInsert(cmd, caller, m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value);
            else if ((m = UpdateHead.Match(sql)).Success) GuardUpdate(cmd, caller, m.Groups[1].Value.ToLowerInvariant(), m.Index + m.Length);
            else if ((m = DeleteHead.Match(sql)).Success) GuardDelete(cmd, caller, m.Groups[1].Value.ToLowerInvariant(), m.Index + m.Length);
            else if (Regex.IsMatch(sql, @"^\s*SELECT\b", RegexOptions.IgnoreCase) && (m = SelectFrom.Match(sql)).Success)
            {
                var hasAlias = m.Groups[2].Success && !NotAlias.Contains(m.Groups[2].Value);
                // without an alias the optional group may have swallowed a keyword (FROM t WHERE ...): continue right after the table name
                GuardSelect(cmd, caller, m.Groups[1].Value.ToLowerInvariant(), hasAlias ? m.Groups[2].Value : null,
                            hasAlias ? m.Index + m.Length : m.Groups[1].Index + m.Groups[1].Length + (sql.Length > m.Groups[1].Index + m.Groups[1].Length && (sql[m.Groups[1].Index + m.Groups[1].Length] == '`' || sql[m.Groups[1].Index + m.Groups[1].Length] == ']') ? 1 : 0));
            }
            return cmd;
        }

        /// <summary>
        /// Generated inserts list the auto-numbered key with 0 ("next number" on MySQL). SQL Server refuses any value for an
        /// IDENTITY column, so on SQL Server it is left out and the database numbers the row (Db.LastInsertedId reads it).
        /// </summary>
        static void DropIdentityFromInsert(DbCommand cmd)
        {
            var sql = cmd.CommandText ?? "";
            var m = InsertHead.Match(sql);
            if (!m.Success || !IdentityColumns.TryGetValue(m.Groups[1].Value, out var idCol)) return;
            var cols = m.Groups[2].Value.Split(',').Select(x => x.Trim()).ToList();
            var i = cols.FindIndex(x => x.Trim('`', '[', ']').Equals(idCol, StringComparison.OrdinalIgnoreCase));
            if (i < 0) return;
            var open = m.Index + m.Length - 1; // the "(" after VALUES
            var inner = ExtractParens(sql, open);
            var vals = SplitTopLevel(inner);
            if (vals.Count != cols.Count) return; // not a simple single-row insert: leave it
            cols.RemoveAt(i); vals.RemoveAt(i);
            cmd.CommandText = sql.Substring(0, m.Groups[2].Index) + string.Join(",", cols) + ") VALUES (" + string.Join(",", vals.Select(v => v.Trim())) + ")" +
                              sql.Substring(open + 1 + inner.Length + 1);
        }

        /// <summary>Generated updates also set the key to itself; SQL Server refuses any SET of an IDENTITY column.</summary>
        static void DropIdentityFromUpdate(DbCommand cmd)
        {
            var sql = cmd.CommandText ?? "";
            var m = UpdateHead.Match(sql);
            if (!m.Success || !IdentityColumns.TryGetValue(m.Groups[1].Value, out var idCol)) return;
            var start = m.Index + m.Length;
            var w = FindTopLevel(sql, start, @"\bWHERE\b");
            var end = w < 0 ? sql.Length : w;
            var sets = SplitTopLevel(sql.Substring(start, end - start));
            var kept = sets.Where(a => !Regex.IsMatch(a, $@"^\s*[`\[]?{Regex.Escape(idCol)}[`\]]?\s*=", RegexOptions.IgnoreCase)).ToList();
            if (kept.Count == sets.Count || kept.Count == 0) return;
            cmd.CommandText = sql.Substring(0, start) + " " + string.Join(",", kept.Select(a => a.Trim())) + (w < 0 ? "" : " ") + sql.Substring(end);
        }

        static readonly Regex AnyTable = new(@"\b(?:FROM|JOIN|UPDATE|INTO)\s+[`\[\]]?(\w+)[`\[\]]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static bool TouchesData(string sql) =>
            AnyTable.Matches(sql ?? "").Any(m => AppTables.Contains(m.Groups[1].Value) || TaggedBuiltIns.Contains(m.Groups[1].Value));

        static List<string> ScopeConditions(string table, string prefix, Caller caller, DbCommand cmd)
        {
            var conds = new List<string>();
            if (caller.Owner != null && Columns[table].Contains("createdby"))
            {
                conds.Add($"{prefix}createdBy = @__g_owner");
                Bind(cmd, "@__g_owner", caller.Owner);
            }
            if (caller.Tenant != null)
            {
                if (table.Equals(TenantTable, StringComparison.OrdinalIgnoreCase) && TenantTablePk != null) conds.Add($"{prefix}{Db.Q(TenantTablePk)} = @__g_tenant");
                else if (TenantTables.Contains(table)) conds.Add($"{prefix}{Db.Q(TenantColumn)} = @__g_tenant");
                if (conds.Count > 0) Bind(cmd, "@__g_tenant", caller.Tenant.Value);
            }
            conds.AddRange(RowScopeConditions(table, prefix, caller, cmd));
            conds.AddRange(ReadFilterConditions(table, prefix, caller, cmd));
            return conds;
        }

        /// <summary>Built-in tables that carry a tenant_id tag (AI files and their text) and are filtered like tenant tables.</summary>
        static readonly HashSet<string> TaggedBuiltIns = new(StringComparer.OrdinalIgnoreCase) { "ai_files", "ai_chunks" };

        /// <summary>True when the caller may see this active record (workspace + tenant rules).</summary>
        public static bool RecordVisible(DbConnection c, string table, string id)
        {
            table = (table ?? "").ToLowerInvariant();
            if (!AppTables.Contains(table) || !PrimaryKeys.TryGetValue(table, out var pk)) return false;
            using var q = Db.Command($"SELECT COUNT(*) FROM {Db.Q(table)} t WHERE t.{Db.Q(pk)} = @id AND t.isActive = 1", c);
            q.Parameters.AddWithValue("@id", id);
            return Convert.ToInt64(Apply(q).ExecuteScalar()) > 0;
        }

        static void GuardSelect(DbCommand cmd, Caller caller, string table, string alias, int afterFrom)
        {
            if (TaggedBuiltIns.Contains(table))
            {
                var fc = new List<string>();
                if (caller.Tenant != null) { Bind(cmd, "@__g_tenant", caller.Tenant.Value); fc.Add($"{alias ?? table}.tenant_id = @__g_tenant"); }
                fc.AddRange(RowScopeFileConditions(table, alias ?? table, caller, cmd));
                if (fc.Count > 0) cmd.CommandText = InjectWhere(cmd.CommandText, afterFrom, string.Join(" AND ", fc));
                return;
            }
            if (!AppTables.Contains(table)) return;
            var conds = ScopeConditions(table, (alias ?? $"{Db.Q(table)}") + ".", caller, cmd);
            if (conds.Count > 0) cmd.CommandText = InjectWhere(cmd.CommandText, afterFrom, string.Join(" AND ", conds));
        }

        static void GuardUpdate(DbCommand cmd, Caller caller, string table, int afterSet)
        {
            if (!AppTables.Contains(table)) return;
            CheckWritable(table, caller);
            KeepHiddenOnUpdate(cmd, table, afterSet);
            var setPart = cmd.CommandText.Substring(afterSet);
            // tenant column can't be moved to another tenant
            if (caller.Tenant != null && TenantTables.Contains(table))
                foreach (Match pm in Regex.Matches(setPart, $@"[`\[\]]?\b{Regex.Escape(TenantColumn)}\b[`\[\]]?\s*=\s*(@\w+)", RegexOptions.IgnoreCase))
                    Bind(cmd, pm.Groups[1].Value, caller.Tenant.Value);
            var values = SetAssignments(setPart, cmd);
            foreach (var h in HiddenFields(table)) values.Remove(h);
            foreach (var l in LockedFields(table)) values.Remove(l);
            StampUpdate(cmd, caller, table, afterSet, values);
            GuardScopedWrite(cmd, caller, table, values, col =>
            {
                var pm = Regex.Match(setPart, $@"[`\[\]]?\b{Regex.Escape(col)}\b[`\[\]]?\s*=\s*(@\w+)", RegexOptions.IgnoreCase);
                return pm.Success ? pm.Groups[1].Value : null;
            }, insert: false);
            CheckForeignKeys(cmd, caller, table, values);
            BeforeUpdate(cmd, caller, table, values);
            var conds = ScopeConditions(table, "", caller, cmd);
            if (conds.Count > 0) cmd.CommandText = InjectWhere(cmd.CommandText, afterSet, string.Join(" AND ", conds));
        }

        static void GuardDelete(DbCommand cmd, Caller caller, string table, int afterTable)
        {
            if (!AppTables.Contains(table)) return;
            CheckWritable(table, caller);
            BeforeDelete(cmd, caller, table);
            var conds = ScopeConditions(table, "", caller, cmd);
            if (conds.Count > 0) cmd.CommandText = InjectWhere(cmd.CommandText, afterTable, string.Join(" AND ", conds));
        }

        static void GuardInsert(DbCommand cmd, Caller caller, string table, string columnList)
        {
            if (!AppTables.Contains(table)) return;
            CheckWritable(table, caller);
            var cols = columnList.Split(',').Select(x => x.Trim().Trim('`', '[', ']').ToLowerInvariant()).ToList();
            var valuesStart = cmd.CommandText.IndexOf('(', InsertHead.Match(cmd.CommandText).Groups[2].Index + columnList.Length + 1);
            var exprs = SplitTopLevel(ExtractParens(cmd.CommandText, valuesStart));
            var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < cols.Count && i < exprs.Count; i++)
            {
                var e = exprs[i].Trim();
                if (caller.Tenant != null && cols[i] == TenantColumn.ToLowerInvariant() && TenantTables.Contains(table))
                {
                    if (e.StartsWith("@")) Bind(cmd, e, caller.Tenant.Value);
                    else throw new DataGuardException($"{table}.{TenantColumn} must be a parameter");
                }
                values[cols[i]] = SqlValue(e, cmd);
            }
            foreach (var h in HiddenFields(table)) values.Remove(h); // set to the column default below
            if (caller.Owner != null && cols.Contains("createdby"))
            {
                var i = cols.IndexOf("createdby");
                if (i < exprs.Count && exprs[i].Trim().StartsWith("@")) Bind(cmd, exprs[i].Trim(), caller.Owner);
            }
            if (caller.Tenant != null && TenantTables.Contains(table) && !cols.Contains(TenantColumn.ToLowerInvariant()))
                throw new DataGuardException($"{table} rows must include {TenantColumn}");
            AssignNumbers(cmd, caller, table, cols, exprs, values);
            StampInsert(cmd, caller, table, cols, exprs, values);
            GuardScopedWrite(cmd, caller, table, values, col =>
            {
                var i = cols.IndexOf(col.ToLowerInvariant());
                return i >= 0 && i < exprs.Count && exprs[i].Trim().StartsWith("@") ? exprs[i].Trim() : null;
            }, insert: true);
            CheckForeignKeys(cmd, caller, table, values);
            BeforeInsert(cmd, caller, table, values);
            DefaultHiddenOnInsert(cmd, table);
        }

        static void CheckWritable(string table, Caller caller)
        {
            if (caller.Tenant == null) return;
            if (TenantTables.Contains(table) || _sharedWritable.Contains(table)) return;
            throw new DataGuardException($"{Label(table)} records are shared and read-only for your account.");
        }

        /// <summary>Every foreign key of a written row must point at a row of the same tenant (composite tenant integrity).</summary>
        static void CheckForeignKeys(DbCommand cmd, Caller caller, string table, Dictionary<string, object> values)
        {
            if (!TenancyEnabled || !ForeignKeys.TryGetValue(table, out var fks)) return;
            object rowTenant = caller.Tenant;
            if (rowTenant == null && values.TryGetValue(TenantColumn, out var vt)) rowTenant = vt;
            if (rowTenant == null || rowTenant is DBNull) return;
            foreach (var (col, refTable, refCol) in fks)
            {
                if (!values.TryGetValue(col, out var v) || v == null || v is DBNull || (v is string s && (s.Length == 0 || s.StartsWith("@")))) continue;
                string check = null;
                if (refTable.Equals(TenantTable, StringComparison.OrdinalIgnoreCase))
                {
                    if (TenantTables.Contains(table) && col.Equals(TenantColumn, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Convert.ToString(v) != Convert.ToString(rowTenant)) throw new DataGuardException($"The {FieldLabel(table, col).ToLowerInvariant()} you chose belongs to another organization.");
                    continue;
                }
                if (TenantTables.Contains(refTable)) check = $"SELECT COUNT(*) FROM {Db.Q(refTable)} WHERE {Db.Q(refCol)} = @v AND {Db.Q(TenantColumn)} = @t";
                if (check == null) continue;
                using var q = Db.Command(check, cmd.Connection, cmd.Transaction);
                q.Parameters.AddWithValue("@v", v);
                q.Parameters.AddWithValue("@t", rowTenant);
                if (Convert.ToInt64(q.ExecuteScalar()) == 0)
                    throw new DataGuardException($"The {FieldLabel(table, col).ToLowerInvariant()} you chose doesn't exist in your organization.");
            }
        }

        // ------------------------------------------------------------------ SQL helpers

        public static void Bind(DbCommand cmd, string name, object value)
        {
            if (cmd.Parameters.Contains(name)) cmd.Parameters[name].Value = value ?? DBNull.Value;
            else cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        /// <summary>Column -> bound value for "a=@a, b=@b" (only parameter assignments).</summary>
        /// <summary>The value an INSERT/UPDATE expression stands for: a parameter's value, a quoted string literal without its
        /// quotes ('it''s' -> it's), NULL as null; anything else (numbers, functions) as written. Rules such as lifecycles,
        /// validations and audit compare these, so SET status = 'sent' and SET status = @s behave the same.</summary>
        static object SqlValue(string e, DbCommand cmd)
        {
            e = e.Trim();
            if (e.StartsWith("@") && cmd.Parameters.Contains(e)) return cmd.Parameters[e].Value;
            if (e.Length >= 2 && (e[0] == '\'' || e[0] == '"') && e[^1] == e[0])
            {
                var q = e[0];
                var inner = e[1..^1];
                // only a single literal: every inner quote must be doubled (or backslash-escaped)
                var sb = new System.Text.StringBuilder();
                for (var i = 0; i < inner.Length; i++)
                {
                    var ch = inner[i];
                    if (ch == '\\' && i + 1 < inner.Length) { sb.Append(inner[++i]); continue; }
                    if (ch == q) { if (i + 1 < inner.Length && inner[i + 1] == q) { sb.Append(q); i++; continue; } return e; }
                    sb.Append(ch);
                }
                return sb.ToString();
            }
            if (e.Equals("NULL", StringComparison.OrdinalIgnoreCase)) return null;
            return e;
        }

        static Dictionary<string, object> SetAssignments(string setPart, DbCommand cmd)
        {
            var end = FindTopLevel(setPart, 0, @"\bWHERE\b");
            var assignments = SplitTopLevel(end < 0 ? setPart : setPart.Substring(0, end));
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in assignments)
            {
                var m = Regex.Match(a, @"^\s*[`\[\]]?(\w+)[`\[\]]?\s*=\s*(.+?)\s*$", RegexOptions.Singleline);
                if (!m.Success) continue;
                var e = m.Groups[2].Value;
                d[m.Groups[1].Value.ToLowerInvariant()] = SqlValue(e, cmd);
            }
            return d;
        }

        /// <summary>Adds "cond AND (existing where)" after position `from`, or a new WHERE before ORDER/GROUP/LIMIT.</summary>
        public static string InjectWhere(string sql, int from, string cond)
        {
            var w = FindTopLevel(sql, from, @"\bWHERE\b");
            if (w >= 0)
            {
                var restStart = w + 5;
                var end = FindTopLevel(sql, restStart, @"\b(ORDER\s+BY|GROUP\s+BY|LIMIT|HAVING|FOR\s+UPDATE)\b");
                var rest = (end < 0 ? sql.Substring(restStart) : sql.Substring(restStart, end - restStart)).Trim().TrimEnd(';');
                var tail = end < 0 ? "" : " " + sql.Substring(end);
                return sql.Substring(0, w) + "WHERE " + cond + (rest.Length > 0 ? " AND (" + rest + ")" : "") + tail;
            }
            var e = FindTopLevel(sql, from, @"\b(ORDER\s+BY|GROUP\s+BY|LIMIT|HAVING)\b");
            var body = (e < 0 ? sql : sql.Substring(0, e)).TrimEnd().TrimEnd(';');
            return body + " WHERE " + cond + (e < 0 ? "" : " " + sql.Substring(e));
        }

        /// <summary>Index of the first match of pattern at paren depth 0 and outside quotes, starting at `from`; -1 if none.</summary>
        static int FindTopLevel(string sql, int from, string pattern)
        {
            var re = new Regex(@"\G" + pattern, RegexOptions.IgnoreCase);
            int depth = 0; char quote = '\0';
            for (var i = from; i < sql.Length; i++)
            {
                var ch = sql[i];
                if (quote != '\0') { if (ch == quote) quote = '\0'; continue; }
                if (ch == '\'' || ch == '"' || ch == '`' || ch == '[') { quote = ch == '[' ? ']' : ch; continue; }
                if (ch == '(') { depth++; continue; }
                if (ch == ')') { depth--; continue; }
                if (depth == 0 && (i == 0 || !char.IsLetterOrDigit(sql[i - 1]) && sql[i - 1] != '_') && re.IsMatch(sql, i)) return i;
            }
            return -1;
        }

        static string ExtractParens(string sql, int open)
        {
            int depth = 0; char quote = '\0';
            for (var i = open; i < sql.Length; i++)
            {
                var ch = sql[i];
                if (quote != '\0') { if (ch == quote) quote = '\0'; continue; }
                if (ch == '\'' || ch == '"' || ch == '`' || ch == '[') { quote = ch == '[' ? ']' : ch; continue; }
                if (ch == '(') depth++;
                else if (ch == ')' && --depth == 0) return sql.Substring(open + 1, i - open - 1);
            }
            return sql.Substring(open + 1);
        }

        static List<string> SplitTopLevel(string s)
        {
            var parts = new List<string>(); int depth = 0, start = 0; char quote = '\0';
            for (var i = 0; i < s.Length; i++)
            {
                var ch = s[i];
                if (quote != '\0') { if (ch == quote) quote = '\0'; continue; }
                if (ch == '\'' || ch == '"' || ch == '`' || ch == '[') { quote = ch == '[' ? ']' : ch; continue; }
                if (ch == '(') depth++;
                else if (ch == ')') depth--;
                else if (ch == ',' && depth == 0) { parts.Add(s.Substring(start, i - start)); start = i + 1; }
            }
            parts.Add(s.Substring(start));
            return parts;
        }

        /// <summary>Allows only plain identifiers (optionally alias-qualified) in dynamic SQL built from request input.</summary>
        public static string SafeIdentifier(string name)
        {
            if (name == null || !Regex.IsMatch(name, @"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)?$"))
                throw new DataGuardException($"Invalid column name '{name}'.", 400);
            return name;
        }

        // ------------------------------------------------------------------ storage

        static string Segment(string s) => Regex.Replace(Path.GetFileName((s ?? "").Replace('\\', '/').TrimEnd('/')) ?? "", @"[^A-Za-z0-9._-]", "_").Trim('.');
        /// <summary>Storage namespace of the caller: tenant-{id} for tenant users, platform for platform users.</summary>
        public static string StoragePrefix() => Current?.Tenant is int t ? $"tenant-{t}" : "platform";

        /// <summary>Object key under the caller's namespace; folder and file names are reduced to safe single path segments.</summary>
        public static string StorageKey(string root, string folder, string fileName)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(root)) parts.Add(Segment(root));
            parts.Add(StoragePrefix());
            foreach (var f in (folder ?? "").Split('/', '\\').Select(Segment).Where(x => x.Length > 0)) parts.Add(f);
            var name = Segment(fileName);
            parts.Add(name.Length == 0 ? Guid.NewGuid().ToString("N") : name);
            return string.Join("/", parts);
        }

        /// <summary>Tenant users may only request keys inside their own namespace.</summary>
        public static string CheckStorageKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Contains("..")) throw new DataGuardException("Invalid file key.", 400);
            var caller = Current;
            if (caller?.Tenant != null && !key.Split('/').Contains($"tenant-{caller.Tenant}"))
                throw new DataGuardException("That file belongs to another tenant.", 403);
            return key;
        }

        static byte[] _signingKey = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        public static void SetSigningSecret(string secret) { if (!string.IsNullOrEmpty(secret)) _signingKey = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("files:" + secret)); }

        /// <summary>Signature for a short-lived download link of a resource (e.g. "ai_file:12"), valid until expires (unix seconds).</summary>
        public static string Sign(string resource, long expires)
        {
            using var h = new System.Security.Cryptography.HMACSHA256(_signingKey);
            return Convert.ToHexString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes($"{resource}|{expires}"))).ToLowerInvariant();
        }
        public static bool VerifySignature(string resource, long expires, string sig) =>
            expires >= DateTimeOffset.UtcNow.ToUnixTimeSeconds() && sig != null &&
            System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(Sign(resource, expires)), System.Text.Encoding.ASCII.GetBytes(sig));

        // Extension points filled in by the other DataGuard parts (lifecycle, audit/outbox, immutability).
        static partial void InitExtensionsImpl(DbConnection c);
        static partial void BeforeInsertImpl(DbCommand cmd, Caller caller, string table, Dictionary<string, object> values);
        static partial void BeforeUpdateImpl(DbCommand cmd, Caller caller, string table, Dictionary<string, object> values);
        static partial void BeforeDeleteImpl(DbCommand cmd, Caller caller, string table);
        static void InitExtensions(DbConnection c) => InitExtensionsImpl(c);
        static void BeforeInsert(DbCommand cmd, Caller caller, string table, Dictionary<string, object> values) => BeforeInsertImpl(cmd, caller, table, values);
        static void BeforeUpdate(DbCommand cmd, Caller caller, string table, Dictionary<string, object> values) => BeforeUpdateImpl(cmd, caller, table, values);
        static void BeforeDelete(DbCommand cmd, Caller caller, string table) => BeforeDeleteImpl(cmd, caller, table);
    }
}
