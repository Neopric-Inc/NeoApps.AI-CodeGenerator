using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using nkv.MicroService.Utility;

namespace nkv.MicroService.API.Controllers
{
    /// <summary>
    /// The access log of an app with health data safeguards on ("compliance": {"hipaa": true}): search it, check it hasn't
    /// been altered, export it, and see the safeguards' status. Readable by administrators and the read-only Auditor role
    /// (the platform's own, not a tenant's: in multi-tenant apps only platform-level members). Every read of the log is
    /// itself logged. Members record exports and prints they make in the browser with POST /Audit/event.
    /// </summary>
    [Authorize]
    [ApiController]
    public class AuditController : ControllerBase
    {
        private const string Route = APIEndpoint.Version + "/" + APIEndpoint.APIRoute + "/Audit";
        private const int AdminRoleId = 1;
        private static readonly HashSet<string> ClientActions = new(StringComparer.OrdinalIgnoreCase) { "export", "print" };
        private readonly string _cs;
        public AuditController(IConfiguration configuration) => _cs = configuration.GetConnectionString("MySQLDatabase");

        private DbConnection Open() { var c = Db.Connection(_cs); c.Open(); return c; }

        /// <summary>Administrators and Auditors at platform level.</summary>
        private bool CanRead(DbConnection c, out ActionResult refuse)
        {
            refuse = null;
            if (!DataGuard.Hipaa) { refuse = NotFound(new { message = "Health data safeguards are off for this app." }); return false; }
            var me = DataGuard.Current;
            if (me == null || !me.IsPlatform) { refuse = StatusCode(403, new { message = "Only administrators and auditors can read the access log." }); return false; }
            if (me.RoleId == AdminRoleId) return true;
            using var q = Db.Command("SELECT role_name FROM roles WHERE role_id = @r", c);
            q.Parameters.AddWithValue("@r", me.RoleId);
            if (string.Equals(q.ExecuteScalar()?.ToString(), DataGuard.AuditorRole, StringComparison.OrdinalIgnoreCase)) return true;
            refuse = StatusCode(403, new { message = "Only administrators and auditors can read the access log." });
            return false;
        }

        private (string where, List<(string, object)> ps) Filters(string actor, string table, string record, string action, DateTime? from, DateTime? to)
        {
            var w = new List<string>(); var ps = new List<(string, object)>();
            if (!string.IsNullOrWhiteSpace(actor)) { w.Add("actor LIKE @actor"); ps.Add(("@actor", "%" + actor.Trim() + "%")); }
            if (!string.IsNullOrWhiteSpace(table)) { w.Add("table_name = @table"); ps.Add(("@table", table.Trim().ToLowerInvariant())); }
            if (!string.IsNullOrWhiteSpace(record))
            {
                // a record is found where it was opened or changed (record_ref), and in the ids a list or search returned
                w.Add("(record_ref = @record OR details LIKE @recordList OR details LIKE @recordList2)");
                ps.Add(("@record", record.Trim())); ps.Add(("@recordList", $"%\"ids\":[%{record.Trim()},%")); ps.Add(("@recordList2", $"%\"ids\":[%{record.Trim()}]%"));
            }
            if (!string.IsNullOrWhiteSpace(action)) { w.Add("action = @action"); ps.Add(("@action", action.Trim().ToLowerInvariant())); }
            if (from != null) { w.Add("occurred_at >= @from"); ps.Add(("@from", from.Value)); }
            if (to != null) { w.Add("occurred_at < @to"); ps.Add(("@to", to.Value.Date == to.Value ? to.Value.AddDays(1) : to.Value)); }
            return (w.Count == 0 ? "" : "WHERE " + string.Join(" AND ", w), ps);
        }

        [HttpGet, Route(Route)]
        public ActionResult Search(string actor = null, string table = null, string record = null, string action = null,
            DateTime? from = null, DateTime? to = null, int page = 1, int size = 50)
        {
            using var c = Open();
            if (!CanRead(c, out var refuse)) return refuse;
            page = Math.Max(1, page); size = Math.Clamp(size, 1, 200);
            var (where, ps) = Filters(actor, table, record, action, from, to);
            long total;
            using (var q = Db.Command($"SELECT COUNT(*) FROM access_audit {where}", c))
            {
                foreach (var (n, v) in ps) q.Parameters.AddWithValue(n, v);
                total = Convert.ToInt64(q.ExecuteScalar());
            }
            var rows = new JsonArray();
            var paging = Db.IsSqlServer ? $"OFFSET {(page - 1) * size} ROWS FETCH NEXT {size} ROWS ONLY" : $"LIMIT {size} OFFSET {(page - 1) * size}";
            using (var q = Db.Command($@"SELECT audit_id, occurred_at, actor, role_name, ip_address, action, table_name, record_ref, details
                FROM access_audit {where} ORDER BY audit_id DESC {paging}", c))
            {
                foreach (var (n, v) in ps) q.Parameters.AddWithValue(n, v);
                using var r = q.ExecuteReader();
                while (r.Read())
                {
                    string S(int i) => r.IsDBNull(i) ? null : r.GetValue(i).ToString();
                    rows.Add(new JsonObject
                    {
                        ["id"] = Convert.ToInt64(r.GetValue(0)), ["at"] = DateTime.SpecifyKind(Convert.ToDateTime(r.GetValue(1)), DateTimeKind.Utc).ToString("o"),
                        ["actor"] = S(2), ["role"] = S(3), ["ip"] = S(4), ["action"] = S(5), ["table"] = S(6), ["record"] = S(7),
                        ["details"] = S(8) is string d ? JsonNode.Parse(d) : null,
                    });
                }
            }
            DataGuard.RecordAccess("view", "access_audit", null, new JsonObject { ["filters"] = FiltersText(actor, table, record, action, from, to), ["page"] = page });
            return Ok(new { total, page, size, rows });
        }

        private static string FiltersText(string actor, string table, string record, string action, DateTime? from, DateTime? to) =>
            string.Join(", ", new[] { actor == null ? null : $"person {actor}", table == null ? null : $"table {table}", record == null ? null : $"record {record}",
                action == null ? null : $"action {action}", from == null ? null : $"from {from:yyyy-MM-dd}", to == null ? null : $"to {to:yyyy-MM-dd}" }.Where(x => x != null));

        [HttpGet, Route(Route + "/export")]
        public ActionResult Export(string actor = null, string table = null, string record = null, string action = null, DateTime? from = null, DateTime? to = null)
        {
            using var c = Open();
            if (!CanRead(c, out var refuse)) return refuse;
            var (where, ps) = Filters(actor, table, record, action, from, to);
            var csv = new StringBuilder("id,time_utc,person,role,ip,action,table,record,details,entry_hash\r\n");
            string Cell(string s) => s == null ? "" : "\"" + (s.Length > 0 && "=+-@".Contains(s[0]) ? "'" + s : s).Replace("\"", "\"\"") + "\"";
            var n = 0;
            using (var q = Db.Command($@"SELECT {Db.Top(100000)}audit_id, occurred_at, actor, role_name, ip_address, action, table_name, record_ref, details, entry_hash
                FROM access_audit {where} ORDER BY audit_id{Db.LimitEnd(100000)}", c))
            {
                foreach (var (k, v) in ps) q.Parameters.AddWithValue(k, v);
                using var r = q.ExecuteReader();
                while (r.Read())
                {
                    string S(int i) => r.IsDBNull(i) ? null : r.GetValue(i).ToString();
                    csv.Append(r.GetValue(0)).Append(',').Append(DateTime.SpecifyKind(Convert.ToDateTime(r.GetValue(1)), DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm:ss"))
                       .Append(',').Append(Cell(S(2))).Append(',').Append(Cell(S(3))).Append(',').Append(Cell(S(4))).Append(',').Append(Cell(S(5)))
                       .Append(',').Append(Cell(S(6))).Append(',').Append(Cell(S(7))).Append(',').Append(Cell(S(8))).Append(',').Append(S(9)).Append("\r\n");
                    n++;
                }
            }
            DataGuard.RecordAccess("export", "access_audit", null, new JsonObject { ["filters"] = FiltersText(actor, table, record, action, from, to), ["count"] = n });
            return File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", $"access-log-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv");
        }

        /// <summary>Re-computes the chain of every entry: any change, removal or insertion made around the app shows up.</summary>
        [HttpGet, Route(Route + "/verify")]
        public ActionResult Verify()
        {
            using (var c = Open()) if (!CanRead(c, out var refuse)) return refuse;
            DataGuard.FlushAccessLog(TimeSpan.FromSeconds(5));
            var (ok, entries, firstBad, problem) = DataGuard.VerifyAccessLog();
            DataGuard.RecordAccess("verify", "access_audit", null, new JsonObject { ["ok"] = ok, ["entries"] = entries });
            return Ok(new { ok, entries, firstBad, problem });
        }

        /// <summary>What the safeguards look like right now, for the Audit screen.</summary>
        [HttpGet, Route(Route + "/status")]
        public ActionResult Status([FromServices] Ai.AiSettings ai)
        {
            using var c = Open();
            if (!CanRead(c, out var refuse)) return refuse;
            var https = Request.IsHttps || string.Equals(Request.Headers["X-Forwarded-Proto"], "https", StringComparison.OrdinalIgnoreCase);
            string atRest = null, inTransit = null;
            try
            {
                if (Db.IsSqlServer)
                {
                    using var q = Db.Command("SELECT encryption_state FROM sys.dm_database_encryption_keys WHERE database_id = DB_ID()", c);
                    atRest = Convert.ToInt32(q.ExecuteScalar() ?? 0) == 3 ? "on" : "off";
                    using var t = Db.Command("SELECT encrypt_option FROM sys.dm_exec_connections WHERE session_id = @@SPID", c);
                    inTransit = string.Equals(t.ExecuteScalar()?.ToString(), "TRUE", StringComparison.OrdinalIgnoreCase) ? "on" : "off";
                }
                else
                {
                    using var t = Db.Command("SHOW SESSION STATUS LIKE 'Ssl_version'", c);
                    using var r = t.ExecuteReader();
                    inTransit = r.Read() && !r.IsDBNull(1) && r.GetString(1).Length > 0 ? "on (" + r.GetString(1) + ")" : "off";
                }
            }
            catch (Exception) { }
            long entries;
            using (var q = Db.Command("SELECT entries FROM access_audit_head WHERE head_id = 1", c)) entries = Convert.ToInt64(q.ExecuteScalar() ?? 0);
            return Ok(new
            {
                hipaa = true, entries, appendOnly = DataGuard.AccessLogAppendOnly, https,
                database = new { engine = Db.IsSqlServer ? "Azure SQL / SQL Server" : "MySQL", encryptedAtRest = atRest, encryptedInTransit = inTransit },
                sharedServicesOff = true, aiReady = ai.HasKey,
            });
        }

        public class ClientEvent { public string action { get; set; } public string table { get; set; } public int? count { get; set; } public string search { get; set; } }

        /// <summary>A member exported or printed records in the browser (any signed-in member; recorded as them).</summary>
        [HttpPost, Route(Route + "/event")]
        public ActionResult Event(ClientEvent e)
        {
            if (!DataGuard.Hipaa) return Ok(new { recorded = false });
            if (e == null || !ClientActions.Contains(e.action ?? "")) return BadRequest(new { message = "Only export and print are recorded here." });
            var table = e.table?.ToLowerInvariant();
            if (table != null && !DataGuard.AppTables.Contains(table)) return BadRequest(new { message = "Unknown table." });
            var details = new JsonObject();
            if (e.count != null) details["count"] = e.count;
            if (!string.IsNullOrEmpty(e.search)) details["search"] = e.search.Length > 200 ? e.search[..200] : e.search;
            DataGuard.RecordAccess(e.action.ToLowerInvariant(), table, null, details.Count > 0 ? details : null);
            return Ok(new { recorded = true });
        }
    }
}
