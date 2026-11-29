using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

namespace nkv.MicroService.Utility
{
    /// <summary>
    /// Sends the customer messages queued in message_log (see DataGuard.Messaging.cs) with the app's own provider keys, read
    /// only from the environment (the app's secret settings on NeoApps Cloud):
    ///   email     messaging.email {from, smtpHost, smtpPort, smtpUser} + SMTP_PASSWORD
    ///   SMS       messaging.sms {from} + TWILIO_ACCOUNT_SID, TWILIO_AUTH_TOKEN
    ///   WhatsApp  messaging.whatsapp {provider "twilio", from} + the Twilio keys, or {provider "meta", phoneNumberId} + WHATSAPP_TOKEN
    /// Test mode until messaging.live is true (only "testTo" receives anything), a daily limit, quiet hours, opt-outs checked
    /// again just before sending, up to 5 attempts with backoff. Public webhooks (MessagingController) record replies,
    /// STOP/START and delivery status; email carries a one-click unsubscribe link.
    /// </summary>
    public static class Messaging
    {
        static Timer _timer;
        static WakeTimer _wake;
        static int _busy;
        static volatile bool _retry;
        static IConfiguration _cfg;
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
        public static int Sent, Failed;

        static JsonObject M => DataGuard.Config["messaging"] as JsonObject;
        public static bool Configured => M != null;
        public static bool Live => M?["live"]?.GetValueKind() == JsonValueKind.True;
        static string Secret(string name) => _cfg?[name] is { Length: > 0 } v ? v : Environment.GetEnvironmentVariable(name);
        public static string AppUrl => (M?["publicUrl"]?.ToString() ?? _cfg?["Messaging:PublicUrl"] ?? _cfg?["Notifications:AppUrl"])?.TrimEnd('/');
        static string TwilioBase => (_cfg?["Messaging:TwilioBaseUrl"] ?? "https://api.twilio.com").TrimEnd('/');
        static string MetaBase => (_cfg?["Messaging:WhatsAppBaseUrl"] ?? "https://graph.facebook.com/v21.0").TrimEnd('/');
        public static string TwilioAuthToken => Secret("TWILIO_AUTH_TOKEN");
        public static string WhatsAppAppSecret => Secret("WHATSAPP_APP_SECRET");
        public static string WhatsAppVerifyToken => Secret("WHATSAPP_VERIFY_TOKEN");
        static string WhatsAppProvider => M?["whatsapp"]?["provider"]?.ToString() ?? "twilio";

        public static void Start(IConfiguration cfg)
        {
            _cfg = cfg;
            if (!Configured || _timer != null || _wake != null) return;
            if (Db.PauseFriendly)
            {
                _wake = new WakeTimer(() => { SendPending(); if (_retry) Wake(TimeSpan.FromSeconds(60)); });
                _wake.Wake(TimeSpan.FromSeconds(10));
            }
            else _timer = new Timer(_ => SendPending(), null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(15));
            var on = Channels().Where(c => ChannelProblem(c) == null).ToList();
            Console.WriteLine($"Messaging: {(Live ? "live" : "test mode")}; ready: {(on.Count > 0 ? string.Join(", ", on) : "no channel set up yet")}.");
        }

        public static void Wake(TimeSpan? after = null)
        {
            if (_wake != null) _wake.Wake(after);
            else _timer?.Change(after ?? TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(15)); // send soon, then keep polling
        }

        static IEnumerable<string> Channels() => DataGuard.Channels.Where(c => M?[c] != null || DataGuard.MessageRules.Any(r => r.ChannelList.Contains(c)));

        /// <summary>What is missing for a channel to send, or null when it is ready.</summary>
        public static string ChannelProblem(string channel)
        {
            switch (channel)
            {
                case "email":
                    var e = M?["email"] as JsonObject;
                    if (e?["from"] == null || e["smtpHost"] == null) return "add messaging.email {from, smtpHost, smtpPort, smtpUser} to the app plan";
                    if (e["smtpUser"] != null && string.IsNullOrEmpty(Secret("SMTP_PASSWORD"))) return "add the secret setting SMTP_PASSWORD";
                    return null;
                case "sms":
                    if (M?["sms"]?["from"] == null) return "add messaging.sms {from} (a Twilio number or Messaging Service SID) to the app plan";
                    return string.IsNullOrEmpty(Secret("TWILIO_ACCOUNT_SID")) || string.IsNullOrEmpty(TwilioAuthToken) ? "add the secret settings TWILIO_ACCOUNT_SID and TWILIO_AUTH_TOKEN" : null;
                case "whatsapp":
                    if (WhatsAppProvider == "meta")
                        return M?["whatsapp"]?["phoneNumberId"] == null ? "add messaging.whatsapp {provider: meta, phoneNumberId} to the app plan"
                            : string.IsNullOrEmpty(Secret("WHATSAPP_TOKEN")) ? "add the secret setting WHATSAPP_TOKEN" : null;
                    if (M?["whatsapp"]?["from"] == null) return "add messaging.whatsapp {provider: twilio, from} to the app plan";
                    return string.IsNullOrEmpty(Secret("TWILIO_ACCOUNT_SID")) || string.IsNullOrEmpty(TwilioAuthToken) ? "add the secret settings TWILIO_ACCOUNT_SID and TWILIO_AUTH_TOKEN" : null;
            }
            return "unknown channel";
        }

        // ------------------------------------------------------------------ the send loop

        sealed class Row { public long Id; public string Rule, Channel, To, Subject, Body, Template, ContactTable, ContactId; public int Attempts; }

        public static int SendPending()
        {
            _retry = false;
            if (!Configured || !DataGuard.Ready || Interlocked.Exchange(ref _busy, 1) == 1) return 0;
            var sent = 0;
            try
            {
                using var c = Db.Connection(DataGuard.ConnectionString);
                c.Open();
                var rows = new List<Row>();
                using (var q = Db.Command($@"SELECT {Db.Top(50)}message_log_id, rule_id, channel, to_address, subject, body, template_json, attempts, contact_table, contact_id
                    FROM {DataGuard.MessageLogTable} WHERE status = 'queued' AND (next_attempt_at IS NULL OR next_attempt_at <= {Db.UtcNow})
                    ORDER BY message_log_id{Db.LimitEnd(50)}", c))
                using (var r = q.ExecuteReader())
                    while (r.Read())
                        rows.Add(new Row
                        {
                            Id = r.GetInt64(0), Rule = S(r, 1), Channel = S(r, 2), To = S(r, 3), Subject = S(r, 4), Body = S(r, 5), Template = S(r, 6),
                            Attempts = Convert.ToInt32(r.GetValue(7)), ContactTable = S(r, 8), ContactId = S(r, 9),
                        });
                if (rows.Count == 50) _retry = true;
                var limit = M?["dailyLimit"]?.GetValue<int>() ?? 300;
                var today = SentToday(c);
                foreach (var row in rows)
                {
                    if (OptedOut(c, row.Channel, row.To)) { Set(c, row.Id, "blocked", "opted out"); continue; }
                    if (QuietUntil() is { } until) { Defer(c, row.Id, until, "quiet hours"); continue; }
                    if (today >= limit) { Defer(c, row.Id, DateTime.UtcNow.Date.AddDays(1).AddMinutes(5), $"daily limit of {limit} reached"); _retry = true; continue; }
                    var to = row.To; var subject = row.Subject; var body = row.Body;
                    if (!Live)
                    {
                        to = DataGuard.Normalize(row.Channel, M?["testTo"]?[row.Channel]?.ToString());
                        if (to == null) { Set(c, row.Id, "test", "test mode: not sent (add messaging.testTo." + row.Channel + " to receive test copies)"); continue; }
                        subject = $"[Test, for {row.To}] {subject}";
                        if (body != null) body = $"[Test, for {row.To}] {body}";
                    }
                    var problem = ChannelProblem(row.Channel);
                    if (problem != null) { Set(c, row.Id, "failed", row.Channel + " isn't set up: " + problem); Failed++; continue; }
                    try
                    {
                        var reference = row.Channel switch
                        {
                            "email" => SendEmail(to, subject ?? "(no subject)", body ?? "", Unsubscribe("email", row.To)),
                            "sms" => SendTwilio(to, body ?? "", null, false),
                            _ => SendWhatsApp(c, to, body, row.Template),
                        };
                        using var u = Db.Command($@"UPDATE {DataGuard.MessageLogTable} SET status = 'sent', error = NULL, provider_ref = @p, sent_to = @to,
                            sent_at = {Db.UtcNow}, attempts = attempts + 1 WHERE message_log_id = @id", c);
                        u.Parameters.AddWithValue("@p", (object)reference ?? DBNull.Value);
                        u.Parameters.AddWithValue("@to", to);
                        u.Parameters.AddWithValue("@id", row.Id);
                        u.ExecuteNonQuery();
                        sent++; Sent++; today++;
                    }
                    catch (MessagingRefused ex) { Set(c, row.Id, "failed", ex.Message); Failed++; }
                    catch (Exception ex)
                    {
                        Failed++; _retry = true;
                        var attempts = row.Attempts + 1;
                        using var u = Db.Command($@"UPDATE {DataGuard.MessageLogTable} SET attempts = @n, error = @e, status = @s, next_attempt_at = @next WHERE message_log_id = @id", c);
                        u.Parameters.AddWithValue("@n", attempts);
                        u.Parameters.AddWithValue("@e", Cut(ex.Message, 500));
                        u.Parameters.AddWithValue("@s", attempts >= 5 ? "failed" : "queued");
                        u.Parameters.AddWithValue("@next", DateTime.UtcNow.AddMinutes(Math.Pow(2, attempts)));
                        u.Parameters.AddWithValue("@id", row.Id);
                        u.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex) { Console.WriteLine("Messaging: send run failed, will retry: " + ex.Message); _retry = true; }
            finally { Interlocked.Exchange(ref _busy, 0); }
            return sent;
        }

        sealed class MessagingRefused : Exception { public MessagingRefused(string m) : base(m) { } }

        static string S(DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i));
        static string Cut(string s, int n) => s == null ? null : s.Length > n ? s[..n] : s;

        static int SentToday(DbConnection c)
        {
            using var q = Db.Command($"SELECT COUNT(*) FROM {DataGuard.MessageLogTable} WHERE status IN ('sent', 'delivered') AND sent_at >= @d", c);
            q.Parameters.AddWithValue("@d", DateTime.UtcNow.Date);
            return Convert.ToInt32(q.ExecuteScalar());
        }

        static void Set(DbConnection c, long id, string status, string error)
        {
            using var u = Db.Command($"UPDATE {DataGuard.MessageLogTable} SET status = @s, error = @e WHERE message_log_id = @id", c);
            u.Parameters.AddWithValue("@s", status);
            u.Parameters.AddWithValue("@e", (object)Cut(error, 500) ?? DBNull.Value);
            u.Parameters.AddWithValue("@id", id);
            u.ExecuteNonQuery();
        }

        static void Defer(DbConnection c, long id, DateTime untilUtc, string why)
        {
            using var u = Db.Command($"UPDATE {DataGuard.MessageLogTable} SET next_attempt_at = @t, error = @e WHERE message_log_id = @id", c);
            u.Parameters.AddWithValue("@t", untilUtc);
            u.Parameters.AddWithValue("@e", "waiting: " + why);
            u.Parameters.AddWithValue("@id", id);
            u.ExecuteNonQuery();
        }

        static bool OptedOut(DbConnection c, string channel, string address)
        {
            using var q = Db.Command($"SELECT 1 FROM {DataGuard.MessageOptoutsTable} WHERE channel = @c AND address = @a", c);
            q.Parameters.AddWithValue("@c", channel);
            q.Parameters.AddWithValue("@a", address ?? "");
            return q.ExecuteScalar() != null;
        }

        /// <summary>When the quiet hours end (UTC), if now is inside them.</summary>
        static DateTime? QuietUntil()
        {
            if (M?["quietHours"] is not JsonObject qh || !TimeSpan.TryParse(qh["from"]?.ToString(), out var from) || !TimeSpan.TryParse(qh["to"]?.ToString(), out var to)) return null;
            TimeZoneInfo zone;
            try { zone = TimeZoneInfo.FindSystemTimeZoneById(qh["timezone"]?.ToString() ?? "UTC"); } catch { zone = TimeZoneInfo.Utc; }
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone);
            var t = local.TimeOfDay;
            var inside = from <= to ? t >= from && t < to : t >= from || t < to;
            if (!inside) return null;
            var end = local.Date + to;
            if (end <= local) end = end.AddDays(1);
            return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(end, DateTimeKind.Unspecified), zone);
        }

        // ------------------------------------------------------------------ providers

        static string SendEmail(string to, string subject, string text, string unsubscribe)
        {
            var e = (JsonObject)M["email"];
            var port = e["smtpPort"]?.GetValue<int>() ?? 587;
            using var smtp = new SmtpClient(e["smtpHost"]!.ToString(), port) { EnableSsl = e["ssl"]?.GetValueKind() != JsonValueKind.False };
            if (e["smtpUser"]?.ToString() is { Length: > 0 } user) smtp.Credentials = new NetworkCredential(user, Secret("SMTP_PASSWORD"));
            var enc = WebUtility.HtmlEncode(text).Replace("\r\n", "\n").Replace("\n", "<br>");
            var html = $"<div style=\"font:15px/1.5 sans-serif;color:#1d2330\">{enc}</div>"
                + (unsubscribe == null ? "" : $"<p style=\"font:12px sans-serif;color:#667085;margin-top:24px\">Don't want these emails? <a href=\"{WebUtility.HtmlEncode(unsubscribe)}\">Unsubscribe</a>.</p>");
            using var m = new MailMessage { From = new MailAddress(e["from"]!.ToString()), Subject = subject, Body = html, IsBodyHtml = true };
            m.To.Add(to);
            if (e["replyTo"]?.ToString() is { Length: > 0 } rt) m.ReplyToList.Add(rt);
            if (unsubscribe != null)
            {
                m.Headers.Add("List-Unsubscribe", $"<{unsubscribe}>");
                m.Headers.Add("List-Unsubscribe-Post", "List-Unsubscribe=One-Click");
            }
            m.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(text + (unsubscribe == null ? "" : $"\n\nUnsubscribe: {unsubscribe}"), Encoding.UTF8, "text/plain"));
            m.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, "text/html"));
            smtp.Send(m);
            return null;
        }

        /// <summary>One-click unsubscribe link (valid two years), or null when the app's public address isn't known.</summary>
        public static string Unsubscribe(string channel, string address)
        {
            if (AppUrl == null || address == null) return null;
            var exp = DateTimeOffset.UtcNow.AddYears(2).ToUnixTimeSeconds();
            var sig = DataGuard.Sign($"unsub:{channel}:{address}", exp);
            return $"{AppUrl}/v1/api/public/messaging/unsubscribe?c={channel}&a={Uri.EscapeDataString(address)}&e={exp}&s={sig}";
        }

        static string SendTwilio(string to, string body, (string sid, JsonObject vars)? content, bool whatsapp)
        {
            var sid = Secret("TWILIO_ACCOUNT_SID");
            var from = (whatsapp ? M["whatsapp"]?["from"] : M["sms"]?["from"])!.ToString();
            var form = new List<KeyValuePair<string, string>> { new("To", whatsapp ? "whatsapp:" + to : to) };
            if (!whatsapp && from.StartsWith("MG")) form.Add(new("MessagingServiceSid", from));
            else form.Add(new("From", whatsapp ? "whatsapp:" + DataGuard.Normalize("whatsapp", from) : from));
            if (content != null) { form.Add(new("ContentSid", content.Value.sid)); form.Add(new("ContentVariables", content.Value.vars.ToJsonString())); }
            else form.Add(new("Body", body.Length > 1600 ? body[..1600] : body));
            if (AppUrl != null) form.Add(new("StatusCallback", AppUrl + "/v1/api/public/messaging/twilio/status"));
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{TwilioBase}/2010-04-01/Accounts/{Uri.EscapeDataString(sid)}/Messages.json") { Content = new FormUrlEncodedContent(form) };
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{sid}:{TwilioAuthToken}")));
            using var res = Http.Send(req);
            var text = res.Content.ReadAsStringAsync().Result;
            if (!res.IsSuccessStatusCode)
            {
                var msg = $"Twilio {(int)res.StatusCode}: " + (JsonNode.Parse(text)?["message"]?.ToString() ?? text);
                // 4xx other than rate limits won't get better by retrying (bad number, unverified sender, opted out at Twilio)
                if ((int)res.StatusCode is >= 400 and < 500 and not 429) throw new MessagingRefused(msg);
                throw new InvalidOperationException(msg);
            }
            return JsonNode.Parse(text)?["sid"]?.ToString();
        }

        static bool InWhatsAppWindow(DbConnection c, string address)
        {
            using var q = Db.Command($"SELECT 1 FROM {DataGuard.MessageInboundTable} WHERE channel = 'whatsapp' AND from_address = @a AND createdAt >= @since", c);
            q.Parameters.AddWithValue("@a", address);
            q.Parameters.AddWithValue("@since", DateTime.UtcNow.AddHours(-24));
            return q.ExecuteScalar() != null;
        }

        static string SendWhatsApp(DbConnection c, string to, string body, string templateJson)
        {
            var template = string.IsNullOrEmpty(templateJson) ? null : JsonNode.Parse(templateJson) as JsonObject;
            // free text only inside the 24-hour window after the customer last wrote; otherwise an approved template
            var freeText = !string.IsNullOrEmpty(body) && InWhatsAppWindow(c, to);
            if (!freeText && template?["template"] == null)
                throw new MessagingRefused("WhatsApp: the customer hasn't written in the last 24 hours, so this needs an approved template (whatsapp.template)");
            var ps = (template?["params"] as JsonArray)?.Select(p => p?.ToString() ?? "").ToList() ?? new List<string>();
            if (WhatsAppProvider == "meta")
            {
                var payload = freeText
                    ? new JsonObject { ["messaging_product"] = "whatsapp", ["to"] = to.TrimStart('+'), ["type"] = "text", ["text"] = new JsonObject { ["body"] = body } }
                    : new JsonObject
                    {
                        ["messaging_product"] = "whatsapp", ["to"] = to.TrimStart('+'), ["type"] = "template",
                        ["template"] = new JsonObject
                        {
                            ["name"] = template!["template"]!.ToString(),
                            ["language"] = new JsonObject { ["code"] = template["language"]?.ToString() ?? "en" },
                            ["components"] = ps.Count == 0 ? new JsonArray() : new JsonArray(new JsonObject
                            {
                                ["type"] = "body",
                                ["parameters"] = new JsonArray(ps.Select(p => (JsonNode)new JsonObject { ["type"] = "text", ["text"] = p }).ToArray()),
                            }),
                        },
                    };
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{MetaBase}/{Uri.EscapeDataString(M["whatsapp"]!["phoneNumberId"]!.ToString())}/messages")
                { Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json") };
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Secret("WHATSAPP_TOKEN"));
                using var res = Http.Send(req);
                var text = res.Content.ReadAsStringAsync().Result;
                if (!res.IsSuccessStatusCode)
                {
                    var msg = $"WhatsApp {(int)res.StatusCode}: " + (JsonNode.Parse(text)?["error"]?["message"]?.ToString() ?? text);
                    if ((int)res.StatusCode is >= 400 and < 500 and not 429) throw new MessagingRefused(msg);
                    throw new InvalidOperationException(msg);
                }
                return JsonNode.Parse(text)?["messages"]?[0]?["id"]?.ToString();
            }
            if (freeText) return SendTwilio(to, body, null, true);
            var vars = new JsonObject();
            for (var i = 0; i < ps.Count; i++) vars[(i + 1).ToString()] = ps[i];
            var contentSid = template!["template"]!.ToString();
            if (!contentSid.StartsWith("HX")) throw new MessagingRefused("WhatsApp through Twilio: whatsapp.template must be the template's Content SID (HX...)");
            return SendTwilio(to, null, (contentSid, vars), true);
        }

        // ------------------------------------------------------------------ webhooks and admin

        static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase) { "STOP", "STOPALL", "UNSUBSCRIBE", "CANCEL", "END", "QUIT", "OPTOUT", "OPT OUT", "ARRET" };
        static readonly HashSet<string> StartWords = new(StringComparer.OrdinalIgnoreCase) { "START", "UNSTOP", "YES", "OPTIN", "OPT IN" };

        /// <summary>A reply from a customer (SMS or WhatsApp): stored on their contact; STOP and START change the opt-out.</summary>
        public static string Inbound(string channel, string from, string body, string reference)
        {
            from = DataGuard.Normalize(channel, from);
            if (from == null) return "ignored";
            using var c = Db.Connection(DataGuard.ConnectionString);
            c.Open();
            var (table, id, tenant) = DataGuard.FindContact(c, channel, from);
            using (var ins = Db.Command($@"INSERT INTO {DataGuard.MessageInboundTable} (channel, from_address, body, contact_table, contact_id, provider_ref, tenant_id, createdAt)
                VALUES (@c, @f, @b, @t, @i, @p, @ten, {Db.UtcNow})", c))
            {
                ins.Parameters.AddWithValue("@c", channel);
                ins.Parameters.AddWithValue("@f", from);
                ins.Parameters.AddWithValue("@b", (object)Cut(body, 4000) ?? DBNull.Value);
                ins.Parameters.AddWithValue("@t", (object)table ?? DBNull.Value);
                ins.Parameters.AddWithValue("@i", (object)id ?? DBNull.Value);
                ins.Parameters.AddWithValue("@p", (object)reference ?? DBNull.Value);
                ins.Parameters.AddWithValue("@ten", (object)tenant ?? DBNull.Value);
                ins.ExecuteNonQuery();
            }
            var word = (body ?? "").Trim().TrimEnd('.', '!');
            if (StopWords.Contains(word)) { OptOut(c, channel, from, $"replied {word.ToUpperInvariant()}"); return "opted out"; }
            if (StartWords.Contains(word))
            {
                using var d = Db.Command($"DELETE FROM {DataGuard.MessageOptoutsTable} WHERE channel = @c AND address = @a", c);
                d.Parameters.AddWithValue("@c", channel); d.Parameters.AddWithValue("@a", from);
                d.ExecuteNonQuery();
                return "opted in";
            }
            Wake(TimeSpan.FromSeconds(2)); // a WhatsApp reply opens the 24-hour window for queued free-text messages
            return "stored";
        }

        public static void OptOut(DbConnection c, string channel, string address, string source)
        {
            using var q = Db.Command($"SELECT 1 FROM {DataGuard.MessageOptoutsTable} WHERE channel = @c AND address = @a", c);
            q.Parameters.AddWithValue("@c", channel); q.Parameters.AddWithValue("@a", address);
            if (q.ExecuteScalar() != null) return;
            using var ins = Db.Command($"INSERT INTO {DataGuard.MessageOptoutsTable} (channel, address, source, createdAt) VALUES (@c, @a, @s, {Db.UtcNow})", c);
            ins.Parameters.AddWithValue("@c", channel); ins.Parameters.AddWithValue("@a", address); ins.Parameters.AddWithValue("@s", Cut(source, 100));
            ins.ExecuteNonQuery();
        }

        public static void OptOut(string channel, string address, string source)
        {
            using var c = Db.Connection(DataGuard.ConnectionString);
            c.Open();
            OptOut(c, channel, address, source);
        }

        /// <summary>Delivery status from the provider: delivered / read / failed / undelivered.</summary>
        public static void DeliveryStatus(string reference, string status, string error)
        {
            if (string.IsNullOrEmpty(reference)) return;
            var s = status?.ToLowerInvariant() switch { "delivered" or "read" => "delivered", "failed" or "undelivered" => "failed", _ => null };
            if (s == null) return;
            using var c = Db.Connection(DataGuard.ConnectionString);
            c.Open();
            using var u = Db.Command($"UPDATE {DataGuard.MessageLogTable} SET status = @s, error = @e WHERE provider_ref = @p AND status IN ('sent', 'delivered')", c);
            u.Parameters.AddWithValue("@s", s);
            u.Parameters.AddWithValue("@e", (object)Cut(error, 500) ?? DBNull.Value);
            u.Parameters.AddWithValue("@p", reference);
            u.ExecuteNonQuery();
        }

        /// <summary>Queues one rule for one record now (the "Send" button, scheduled runs). Returns how many messages were queued.</summary>
        public static int QueueNow(string ruleId, object recordId, DataGuard.Caller caller, string dedupe = null)
        {
            var r = DataGuard.FindMessageRule(ruleId) ?? throw new ArgumentException($"No message '{ruleId}' in the app plan.");
            using var c = Db.Connection(DataGuard.ConnectionString);
            c.Open();
            var pk = DataGuard.PrimaryKeys[r.Table];
            using var q = Db.Command($"SELECT * FROM {Db.Q(DataGuard.SafeIdentifier(r.Table))} WHERE {Db.Q(pk)} = @k", c);
            q.Parameters.AddWithValue("@k", recordId);
            DataGuard.Apply(q); // the caller's scope: tenancy, row scopes
            Dictionary<string, object> row = null;
            using (var rd = q.ExecuteReader())
                if (rd.Read())
                {
                    row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    for (var i = 0; i < rd.FieldCount; i++) row[rd.GetName(i)] = rd.IsDBNull(i) ? null : rd.GetValue(i);
                }
            if (row == null) throw new ArgumentException("That record wasn't found.");
            return DataGuard.Queue(c, null, r, r.Table, recordId, row, caller, dedupe);
        }

        /// <summary>An administrator's test: sends one message straight away to the given address (any mode). Returns what happened.</summary>
        public static string SendTest(string channel, string to, string text)
        {
            to = DataGuard.Normalize(channel, to);
            if (to == null) return "That address isn't valid for " + channel + ".";
            if (ChannelProblem(channel) is { } p) return channel + " isn't set up: " + p;
            text = string.IsNullOrWhiteSpace(text) ? "Test message from " + (DataGuard.Config["appName"]?.ToString() ?? "your app") + "." : text;
            using var c = Db.Connection(DataGuard.ConnectionString);
            c.Open();
            string reference = null, error = null;
            try
            {
                reference = channel switch
                {
                    "email" => SendEmail(to, "Test message", text, null),
                    "sms" => SendTwilio(to, text, null, false),
                    _ => SendWhatsApp(c, to, text, null),
                };
            }
            catch (Exception ex) { error = ex.Message; }
            using var ins = Db.Command($@"INSERT INTO {DataGuard.MessageLogTable} (rule_id, channel, to_address, sent_to, body, status, error, provider_ref, actor, createdAt, sent_at)
                VALUES ('test', @c, @to, @to, @b, @s, @e, @p, 'administrator test', {Db.UtcNow}, {Db.UtcNow})", c);
            ins.Parameters.AddWithValue("@c", channel); ins.Parameters.AddWithValue("@to", to); ins.Parameters.AddWithValue("@b", text);
            ins.Parameters.AddWithValue("@s", error == null ? "sent" : "failed"); ins.Parameters.AddWithValue("@e", (object)Cut(error, 500) ?? DBNull.Value);
            ins.Parameters.AddWithValue("@p", (object)reference ?? DBNull.Value);
            ins.ExecuteNonQuery();
            return error == null ? $"Sent to {to}." : "Not sent: " + error;
        }

        /// <summary>For administrators: mode, which channels are ready (and what is missing), today's count and the limit.</summary>
        public static JsonObject Status()
        {
            var o = new JsonObject { ["configured"] = Configured, ["live"] = Live, ["appUrl"] = AppUrl };
            if (!Configured) return o;
            var ch = new JsonObject();
            foreach (var c in DataGuard.Channels) ch[c] = new JsonObject { ["ready"] = ChannelProblem(c) == null, ["missing"] = ChannelProblem(c), ["testTo"] = M?["testTo"]?[c]?.ToString() };
            o["channels"] = ch;
            o["dailyLimit"] = M?["dailyLimit"]?.GetValue<int>() ?? 300;
            o["rules"] = new JsonArray(DataGuard.MessageRules.Select(r => (JsonNode)new JsonObject { ["id"] = r.Id, ["table"] = r.Table, ["channels"] = new JsonArray(r.ChannelList.Select(x => (JsonNode)x).ToArray()), ["kind"] = r.Kind }).ToArray());
            o["problems"] = new JsonArray(DataGuard.MessagingProblems.Select(p => (JsonNode)p).ToArray());
            o["webhooks"] = AppUrl == null ? null : new JsonObject
            {
                ["twilioIncoming"] = AppUrl + "/v1/api/public/messaging/twilio",
                ["twilioStatus"] = AppUrl + "/v1/api/public/messaging/twilio/status",
                ["whatsappMeta"] = AppUrl + "/v1/api/public/messaging/whatsapp",
            };
            try
            {
                using var c = Db.Connection(DataGuard.ConnectionString);
                c.Open();
                o["sentToday"] = SentToday(c);
                using var q = Db.Command($"SELECT status, COUNT(*) FROM {DataGuard.MessageLogTable} WHERE createdAt >= @d GROUP BY status", c);
                q.Parameters.AddWithValue("@d", DateTime.UtcNow.AddDays(-7));
                var last7 = new JsonObject();
                using var r = q.ExecuteReader();
                while (r.Read()) last7[r.GetString(0)] = Convert.ToInt32(r.GetValue(1));
                o["last7Days"] = last7;
            }
            catch (Exception ex) { o["error"] = ex.Message; }
            return o;
        }
    }
}
