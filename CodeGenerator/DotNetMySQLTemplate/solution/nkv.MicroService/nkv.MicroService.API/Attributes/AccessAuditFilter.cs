using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using nkv.MicroService.Utility;

namespace nkv.MicroService.API.Attributes
{
    /// <summary>
    /// Health data safeguards (DataGuard.Hipaa): records reads in the access log. Table endpoints: one "view" entry for a
    /// record, one "list" or "search" entry with the ids that were returned (up to 500) for lists, searches and filters;
    /// the visitor table API likewise. Also AI questions, AI file reads and changes to members, roles and settings
    /// (Access/*). Creates, changes and deletes are recorded by DataGuard itself, with the values changed.
    /// </summary>
    public sealed class AccessAuditFilter : IAsyncResultFilter
    {
        readonly JsonSerializerOptions _json;
        public AccessAuditFilter(IOptions<JsonOptions> json) => _json = json.Value.JsonSerializerOptions;

        public async Task OnResultExecutionAsync(ResultExecutingContext ctx, ResultExecutionDelegate next)
        {
            if (DataGuard.Hipaa)
                try { Record(ctx); }
                catch (Exception ex) { Console.WriteLine("Access log: " + ex.Message); }
            await next();
        }

        void Record(ResultExecutingContext ctx)
        {
            var req = ctx.HttpContext.Request;
            var status = ctx.Result is ObjectResult o ? o.StatusCode ?? 200 : ctx.Result is StatusCodeResult s ? s.StatusCode : 200;
            if (status >= 400) return;
            var parts = (req.Path.Value ?? "").Trim('/').Split('/');
            if (parts.Length < 3 || !parts[1].Equals(APIEndpoint.APIRoute, StringComparison.OrdinalIgnoreCase)) return;
            var method = req.Method.ToUpperInvariant();
            var first = parts[2].ToLowerInvariant();

            // v1/api/{table}[/...] and the visitor API v1/api/public/{table}[/...]
            var tableAt = first == "public" && parts.Length >= 4 && DataGuard.AppTables.Contains(parts[3]) ? 3 : DataGuard.AppTables.Contains(first) ? 2 : -1;
            if (tableAt > 0)
            {
                var table = parts[tableAt].ToLowerInvariant();
                var rest = parts.Skip(tableAt + 1).Select(p => p.ToLowerInvariant()).ToArray();
                var read = method == "GET" || (method == "POST" && rest.Length == 1 && rest[0] == "filter");
                if (!read || ctx.Result is not ObjectResult r || r.Value == null) return; // writes: DataGuard records them
                var node = JsonSerializer.SerializeToNode(r.Value, r.Value.GetType(), _json);
                var doc = node?["document"] ?? node?["Document"] ?? node;
                var pk = DataGuard.PrimaryKeys.TryGetValue(table, out var k) ? k : null;
                if (doc is JsonObject paged && paged["records"] is JsonArray inner) doc = inner; // lists come as { records, totalRecords, ... }
                if (doc is JsonArray rows)
                {
                    var ids = new JsonArray();
                    foreach (var row in rows.Take(500)) if (pk != null && row?[pk] is JsonNode id) ids.Add(id.DeepClone());
                    var details = new JsonObject { ["count"] = rows.Count, ["ids"] = ids };
                    var q = (string)req.Query["searchKey"];
                    if (!string.IsNullOrEmpty(q)) details["search"] = q.Length > 200 ? q[..200] : q;
                    var action = rest.Contains("search") || rest.Contains("filter") || !string.IsNullOrEmpty(q) ? "search" : "list";
                    if (rows.Count > 0 || action == "search") DataGuard.RecordAccess(action, table, null, details);
                }
                else if (doc is JsonObject one && pk != null && one[pk] is JsonNode id) // one record (counts and totals are not records)
                    DataGuard.RecordAccess("view", table, id.ToString());
                return;
            }

            switch (first)
            {
                case "ai":
                    if (method == "POST" && parts.Length >= 4 && parts[3].Equals("ask", StringComparison.OrdinalIgnoreCase))
                        DataGuard.RecordAccess("ai", null, null, new JsonObject { ["question"] = Question(ctx) });
                    else if (method == "GET" && parts.Length >= 6 && parts[3].Equals("files", StringComparison.OrdinalIgnoreCase))
                        DataGuard.RecordAccess("download", "ai_files", parts[4]);
                    else if (method == "POST" && parts.Length >= 6 && parts[3].Equals("workflows", StringComparison.OrdinalIgnoreCase))
                        DataGuard.RecordAccess("ai", null, null, new JsonObject { ["workflow"] = parts[4], ["step"] = parts[5] });
                    break;
                case "access":
                    if (method != "GET" && !(parts.Length >= 4 && parts[3].Equals("logout", StringComparison.OrdinalIgnoreCase)))
                        DataGuard.RecordAccess("admin", null, null, new JsonObject { ["change"] = $"{method} {string.Join('/', parts.Skip(3))}" });
                    break;
                case "fileupload":
                    if (method == "POST" && parts.Length >= 4 && parts[3].Equals("geturl", StringComparison.OrdinalIgnoreCase))
                        DataGuard.RecordAccess("download", null, null, new JsonObject { ["file"] = "link issued" });
                    else if (method == "POST") DataGuard.RecordAccess("upload");
                    break;
            }
        }

        static string Question(ResultExecutingContext ctx)
        {
            if (ctx.HttpContext.Items.TryGetValue("Audit.Question", out var q) && q is string s) return s.Length > 500 ? s[..500] : s;
            return null;
        }
    }
}
