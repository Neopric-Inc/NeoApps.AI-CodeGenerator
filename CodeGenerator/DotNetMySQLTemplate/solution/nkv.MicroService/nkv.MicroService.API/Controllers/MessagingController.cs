using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using nkv.MicroService.Utility;

namespace nkv.MicroService.API.Controllers
{
    /// <summary>
    /// Customer messaging (ui.config.json "messaging"; see DataGuard.Messaging.cs and Messaging.cs).
    /// Administrators: GET Messaging/status, GET Messaging/log, GET Messaging/inbound, POST Messaging/test, POST Messaging/send.
    /// Public webhooks (point the provider at these): public/messaging/twilio (replies, STOP/START), public/messaging/twilio/status
    /// (delivery), public/messaging/whatsapp (Meta: verify + replies + statuses), public/messaging/unsubscribe (email links).
    /// Webhooks are verified with the provider's signature; nothing is accepted unsigned.
    /// </summary>
    [ApiController]
    public sealed class MessagingController : ControllerBase
    {
        const string Admin = APIEndpoint.Version + "/" + APIEndpoint.APIRoute + "/Messaging";
        const string Public = APIEndpoint.Version + "/" + APIEndpoint.APIRoute + "/public/messaging";

        bool IsAdmin => int.TryParse(User.FindFirst(ClaimTypes.Role)?.Value, out var r) && r == 1;
        ActionResult NotAdmin() => StatusCode(403, new { message = "Only administrators can see messaging." });

        [Authorize, HttpGet(Admin + "/status")]
        public ActionResult Status() => IsAdmin ? Ok(Messaging.Status()) : NotAdmin();

        /// <summary>Sent and queued messages, newest first. Filters: table + record, or contactTable + contactId, status, channel.</summary>
        [Authorize, HttpGet(Admin + "/log")]
        public ActionResult Log(string table = null, string record = null, string contactTable = null, string contactId = null, string status = null, string channel = null, int page = 1, int pageSize = 50)
        {
            if (!IsAdmin) return NotAdmin();
            pageSize = Math.Clamp(pageSize, 1, 200); page = Math.Max(1, page);
            var where = new List<string>(); var ps = new List<(string, object)>();
            void Add(string col, string v) { if (!string.IsNullOrEmpty(v)) { where.Add($"{col} = @{col}"); ps.Add(("@" + col, v)); } }
            Add("table_name", table); Add("record_id", record); Add("contact_table", contactTable); Add("contact_id", contactId); Add("status", status); Add("channel", channel);
            if (DataGuard.Current?.Tenant is int t) { where.Add("tenant_id = @tenant"); ps.Add(("@tenant", t)); }
            var w = where.Count == 0 ? "" : " WHERE " + string.Join(" AND ", where);
            return Ok(Query($@"SELECT message_log_id, rule_id, channel, to_address, sent_to, subject, body, status, error, attempts, table_name, record_id,
                contact_table, contact_id, provider_ref, actor, createdAt, sent_at FROM {DataGuard.MessageLogTable}{w} ORDER BY message_log_id DESC", ps, page, pageSize));
        }

        /// <summary>Replies from customers (SMS and WhatsApp), newest first; contactTable + contactId for one customer.</summary>
        [Authorize, HttpGet(Admin + "/inbound")]
        public ActionResult Inbound(string contactTable = null, string contactId = null, int page = 1, int pageSize = 50)
        {
            if (!IsAdmin) return NotAdmin();
            pageSize = Math.Clamp(pageSize, 1, 200); page = Math.Max(1, page);
            var where = new List<string>(); var ps = new List<(string, object)>();
            if (!string.IsNullOrEmpty(contactTable)) { where.Add("contact_table = @ct"); ps.Add(("@ct", contactTable)); }
            if (!string.IsNullOrEmpty(contactId)) { where.Add("contact_id = @ci"); ps.Add(("@ci", contactId)); }
            if (DataGuard.Current?.Tenant is int t) { where.Add("tenant_id = @tenant"); ps.Add(("@tenant", t)); }
            var w = where.Count == 0 ? "" : " WHERE " + string.Join(" AND ", where);
            return Ok(Query($"SELECT message_inbound_id, channel, from_address, body, contact_table, contact_id, createdAt FROM {DataGuard.MessageInboundTable}{w} ORDER BY message_inbound_id DESC", ps, page, pageSize));
        }

        /// <summary>Body: {channel, to, text}. Sends one test message now, in any mode.</summary>
        [Authorize, HttpPost(Admin + "/test")]
        public ActionResult Test([FromBody] JsonObject body)
        {
            if (!IsAdmin) return NotAdmin();
            var channel = body?["channel"]?.ToString();
            if (!DataGuard.Channels.Contains(channel)) return BadRequest(new { message = "channel must be email, sms or whatsapp" });
            var result = Messaging.SendTest(channel, body?["to"]?.ToString(), body?["text"]?.ToString());
            return Ok(new { message = result, ok = result.StartsWith("Sent") });
        }

        /// <summary>Body: {message, recordId}. Queues a message rule for one record now (rules apply as usual).</summary>
        [Authorize, HttpPost(Admin + "/send")]
        public ActionResult Send([FromBody] JsonObject body)
        {
            if (!IsAdmin) return NotAdmin();
            try
            {
                var n = Messaging.QueueNow(body?["message"]?.ToString() ?? "", body?["recordId"]?.ToString(), DataGuard.Current);
                return Ok(new { queued = n, message = n == 0 ? "Nothing to send: the contact has no address for this message's channels." : $"{n} message{(n == 1 ? "" : "s")} queued." });
            }
            catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        }

        JsonObject Query(string sql, List<(string, object)> ps, int page, int pageSize)
        {
            using var c = Db.Connection(DataGuard.ConnectionString);
            c.Open();
            using var count = Db.Command($"SELECT COUNT(*) FROM ({sql}) x", c);
            foreach (var (k, v) in ps) count.Parameters.AddWithValue(k, v);
            var total = Convert.ToInt32(count.ExecuteScalar());
            using var q = Db.Command(sql + (Db.IsSqlServer ? $" OFFSET {(page - 1) * pageSize} ROWS FETCH NEXT {pageSize} ROWS ONLY" : $" LIMIT {pageSize} OFFSET {(page - 1) * pageSize}"), c);
            foreach (var (k, v) in ps) q.Parameters.AddWithValue(k, v);
            var rows = new JsonArray();
            using var r = q.ExecuteReader();
            while (r.Read())
            {
                var o = new JsonObject();
                for (var i = 0; i < r.FieldCount; i++)
                    o[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i) switch { DateTime d => DateTime.SpecifyKind(d, DateTimeKind.Utc).ToString("o"), long l => l, int n => n, var v => v.ToString() };
                rows.Add(o);
            }
            return new JsonObject { ["records"] = rows, ["total"] = total, ["page"] = page };
        }

        // ------------------------------------------------------------------ webhooks

        /// <summary>The URL the provider signed: the app's public address + this path (proxies change the host the API sees).</summary>
        string SignedUrl() => (Messaging.AppUrl ?? $"{Request.Scheme}://{Request.Host}") + Request.Path + Request.QueryString;

        bool TwilioSigned(IEnumerable<KeyValuePair<string, string>> form)
        {
            var token = Messaging.TwilioAuthToken;
            var sig = Request.Headers["X-Twilio-Signature"].ToString();
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(sig)) return false;
            var data = new StringBuilder(SignedUrl());
            foreach (var kv in form.OrderBy(k => k.Key, StringComparer.Ordinal)) data.Append(kv.Key).Append(kv.Value);
            var expected = Convert.ToBase64String(HMACSHA1.HashData(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(data.ToString())));
            return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(sig));
        }

        List<KeyValuePair<string, string>> Form() => Request.HasFormContentType
            ? Request.Form.Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value.ToString())).ToList() : new();

        /// <summary>Twilio "A message comes in" webhook, for SMS and WhatsApp numbers.</summary>
        [AllowAnonymous, EnableRateLimiting("public"), HttpPost(Public + "/twilio")]
        public ActionResult TwilioIncoming()
        {
            var form = Form();
            if (!TwilioSigned(form)) return StatusCode(403);
            var f = form.ToDictionary(k => k.Key, k => k.Value);
            var from = f.GetValueOrDefault("From") ?? "";
            var channel = from.StartsWith("whatsapp:", StringComparison.OrdinalIgnoreCase) ? "whatsapp" : "sms";
            Messaging.Inbound(channel, from.Replace("whatsapp:", "", StringComparison.OrdinalIgnoreCase), f.GetValueOrDefault("Body"), f.GetValueOrDefault("MessageSid"));
            return Content("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Response></Response>", "text/xml");
        }

        /// <summary>Twilio status callback (set automatically on every message sent).</summary>
        [AllowAnonymous, EnableRateLimiting("public"), HttpPost(Public + "/twilio/status")]
        public ActionResult TwilioStatus()
        {
            var form = Form();
            if (!TwilioSigned(form)) return StatusCode(403);
            var f = form.ToDictionary(k => k.Key, k => k.Value);
            Messaging.DeliveryStatus(f.GetValueOrDefault("MessageSid"), f.GetValueOrDefault("MessageStatus"),
                f.GetValueOrDefault("ErrorCode") is { Length: > 0 } code ? $"Twilio error {code}" : null);
            return Ok();
        }

        /// <summary>Meta webhook verification: echo hub.challenge when hub.verify_token matches WHATSAPP_VERIFY_TOKEN.</summary>
        [AllowAnonymous, EnableRateLimiting("public"), HttpGet(Public + "/whatsapp")]
        public ActionResult WhatsAppVerify()
        {
            var token = Messaging.WhatsAppVerifyToken;
            var q = Request.Query;
            if (string.IsNullOrEmpty(token) || q["hub.mode"] != "subscribe" || q["hub.verify_token"] != token) return StatusCode(403);
            return Content(q["hub.challenge"].ToString(), "text/plain");
        }

        /// <summary>Meta webhook: replies and delivery statuses, signed with WHATSAPP_APP_SECRET.</summary>
        [AllowAnonymous, EnableRateLimiting("public"), HttpPost(Public + "/whatsapp")]
        public async System.Threading.Tasks.Task<ActionResult> WhatsAppEvents()
        {
            using var reader = new System.IO.StreamReader(Request.Body);
            var raw = await reader.ReadToEndAsync();
            var secret = Messaging.WhatsAppAppSecret;
            var sig = Request.Headers["X-Hub-Signature-256"].ToString();
            if (string.IsNullOrEmpty(secret) || !sig.StartsWith("sha256=")) return StatusCode(403);
            var expected = "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(sig.ToLowerInvariant()))) return StatusCode(403);
            var doc = JsonNode.Parse(raw);
            foreach (var entry in doc?["entry"] as JsonArray ?? new JsonArray())
                foreach (var change in entry?["changes"] as JsonArray ?? new JsonArray())
                {
                    var v = change?["value"];
                    foreach (var m in v?["messages"] as JsonArray ?? new JsonArray())
                        Messaging.Inbound("whatsapp", "+" + m?["from"], m?["text"]?["body"]?.ToString() ?? m?["button"]?["text"]?.ToString(), m?["id"]?.ToString());
                    foreach (var s in v?["statuses"] as JsonArray ?? new JsonArray())
                        Messaging.DeliveryStatus(s?["id"]?.ToString(), s?["status"]?.ToString(), s?["errors"]?[0]?["title"]?.ToString());
                }
            return Ok();
        }

        bool UnsubscribeValid(string c, string a, long e, string s) => DataGuard.Channels.Contains(c) && !string.IsNullOrEmpty(a) && DataGuard.VerifySignature($"unsub:{c}:{a}", e, s);

        /// <summary>The unsubscribe link in emails: a page with one button (link scanners don't unsubscribe anyone).</summary>
        [AllowAnonymous, EnableRateLimiting("public"), HttpGet(Public + "/unsubscribe")]
        public ContentResult UnsubscribePage(string c, string a, long e, string s)
        {
            var app = WebUtility.HtmlEncode(DataGuard.Config["appName"]?.ToString() ?? "this app");
            var ok = UnsubscribeValid(c, a, e, s);
            var body = ok
                ? $"<h1>Unsubscribe from {app}?</h1><p>{WebUtility.HtmlEncode(a)} will stop getting emails from {app}.</p><form method=\"post\"><button>Unsubscribe</button></form>"
                : "<h1>This link isn't valid</h1><p>It may be incomplete or too old.</p>";
            return Page(body);
        }

        /// <summary>Unsubscribe: the button on the page, or a mail app's one-click unsubscribe (RFC 8058).</summary>
        [AllowAnonymous, EnableRateLimiting("public"), HttpPost(Public + "/unsubscribe")]
        public ContentResult Unsubscribe(string c, string a, long e, string s)
        {
            if (!UnsubscribeValid(c, a, e, s)) { Response.StatusCode = 400; return Page("<h1>This link isn't valid</h1>"); }
            Messaging.OptOut(c, a, "unsubscribe link");
            return Page("<h1>You're unsubscribed</h1><p>You won't get these emails any more.</p>");
        }

        ContentResult Page(string inner)
        {
            Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; form-action 'self'";
            Response.Headers["Cache-Control"] = "no-store";
            return Content("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>Email preferences</title>"
                + "<style>body{font:16px/1.5 sans-serif;max-width:480px;margin:64px auto;padding:0 16px;color:#1d2330}button{padding:10px 18px;border:0;border-radius:8px;background:#1f6feb;color:#fff;font:600 15px sans-serif;cursor:pointer}</style>"
                + "</head><body>" + inner + "</body></html>", "text/html; charset=utf-8");
        }
    }
}
