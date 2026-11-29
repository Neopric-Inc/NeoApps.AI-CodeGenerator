using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace nkv.MicroService.Utility
{
    /// <summary>
    /// Customer messaging from ui.config.json "messaging": email, SMS and WhatsApp to people who are not app members
    /// (customers, patients, parents...). Rules queue rows in message_log in the same transaction as the change that caused
    /// them; <see cref="Messaging"/> sends them in the background with the app's own provider keys.
    ///
    ///   "messaging": {
    ///     "live": false,                                   // until true, messages go only to "testTo" (or are just logged)
    ///     "testTo": { "email": "owner@example.com", "sms": "+15065550100", "whatsapp": "+15065550100" },
    ///     "dailyLimit": 300, "quietHours": { "from": "21:00", "to": "08:00", "timezone": "America/Toronto" },
    ///     "email": { "from": "Acme <hello@acme.com>", "replyTo": "...", "smtpHost": "smtp.example.com", "smtpPort": 587, "smtpUser": "apikey" },
    ///     "sms": { "from": "+15065550100" },                // Twilio number or Messaging Service SID (MG...)
    ///     "whatsapp": { "provider": "twilio", "from": "+15065550100" } | { "provider": "meta", "phoneNumberId": "1234567890" },
    ///     "contacts": [ { "table": "customers", "email": "email", "phone": "phone", "name": "full_name",
    ///                     "consent": { "whatsapp": "whatsapp_opt_in", "sms": "sms_opt_in", "email": "marketing_opt_in" } } ],
    ///     "messages": [ { "id": "booking_confirmed", "table": "bookings", "when": { "to": "Confirmed" }, "to": "customer_id",
    ///                     "channels": ["email", "sms"], "kind": "transactional",
    ///                     "subject": "Booking {booking_number} confirmed", "body": "Hi {customer.full_name}, see you on {start_date}.",
    ///                     "whatsapp": { "template": "booking_confirmed", "language": "en", "params": ["{customer.full_name}", "{start_date}"] } } ]
    ///   }
    /// Secrets come only from the environment (the app's secret settings): SMTP_PASSWORD, TWILIO_ACCOUNT_SID, TWILIO_AUTH_TOKEN,
    /// WHATSAPP_TOKEN, WHATSAPP_APP_SECRET, WHATSAPP_VERIFY_TOKEN.
    /// Consent: an opt-out (STOP, unsubscribe link) always wins; WhatsApp and "kind": "marketing" also need the contact's
    /// consent column to be true. Blocked messages are logged with the reason, never sent.
    /// </summary>
    public static partial class DataGuard
    {
        public const string MessageLogTable = "message_log", MessageOptoutsTable = "message_optouts", MessageInboundTable = "message_inbound";
        public static readonly string[] Channels = { "email", "sms", "whatsapp" };

        public sealed class MessageRule
        {
            public string Id, Table, On, Column, Changed, To, Kind = "transactional", Subject, Body;
            public HashSet<string> States;
            public List<string> ChannelList = new();
            public bool FirstAvailable;
            public JsonObject WhatsApp;
        }
        public sealed class ContactSpec { public string Table, Email, Phone, Name; public Dictionary<string, string> Consent = new(StringComparer.OrdinalIgnoreCase); }

        static readonly List<MessageRule> _messageRules = new();
        static readonly List<ContactSpec> _contacts = new();
        public static IReadOnlyList<MessageRule> MessageRules => _messageRules;
        public static IReadOnlyList<ContactSpec> Contacts => _contacts;
        public static List<string> MessagingProblems { get; } = new();

        static void InitMessaging(DbConnection c)
        {
            _messageRules.Clear(); _contacts.Clear(); MessagingProblems.Clear();
            using (var t = Db.Command(Db.CreateTableIfMissing(MessageLogTable, @"message_log_id BIGINT AUTO_INCREMENT PRIMARY KEY,
                    rule_id VARCHAR(100) NULL, channel VARCHAR(10) NOT NULL, to_address VARCHAR(255) NULL, sent_to VARCHAR(255) NULL,
                    contact_table VARCHAR(100) NULL, contact_id VARCHAR(100) NULL, table_name VARCHAR(100) NULL, record_id VARCHAR(100) NULL,
                    subject VARCHAR(500) NULL, body TEXT NULL, template_json TEXT NULL, status VARCHAR(12) NOT NULL DEFAULT 'queued',
                    error VARCHAR(500) NULL, attempts INT NOT NULL DEFAULT 0, next_attempt_at DATETIME NULL, provider_ref VARCHAR(120) NULL,
                    tenant_id INT NULL, dedupe_key VARCHAR(255) NULL, actor VARCHAR(255) NULL,
                    createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, sent_at DATETIME NULL,
                    KEY ix_message_status (status, next_attempt_at), KEY ix_message_record (table_name, record_id),
                    KEY ix_message_contact (contact_table, contact_id), KEY ix_message_ref (provider_ref), UNIQUE KEY ux_message_dedupe (dedupe_key)"), c))
                t.ExecuteNonQuery();
            using (var t = Db.Command(Db.CreateTableIfMissing(MessageOptoutsTable, @"channel VARCHAR(10) NOT NULL, address VARCHAR(255) NOT NULL,
                    source VARCHAR(100) NULL, createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, PRIMARY KEY (channel, address)"), c))
                t.ExecuteNonQuery();
            using (var t = Db.Command(Db.CreateTableIfMissing(MessageInboundTable, @"message_inbound_id BIGINT AUTO_INCREMENT PRIMARY KEY,
                    channel VARCHAR(10) NOT NULL, from_address VARCHAR(255) NOT NULL, body TEXT NULL, contact_table VARCHAR(100) NULL,
                    contact_id VARCHAR(100) NULL, provider_ref VARCHAR(120) NULL, tenant_id INT NULL,
                    createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, KEY ix_inbound_from (channel, from_address, createdAt),
                    KEY ix_inbound_contact (contact_table, contact_id)"), c))
                t.ExecuteNonQuery();
            if (Config["messaging"] is not JsonObject m) return;
            foreach (var x in m["contacts"] as JsonArray ?? new JsonArray())
            {
                if (x is not JsonObject o || o["table"]?.ToString() is not { } table || !Columns.ContainsKey(table)) { MessagingProblems.Add($"contact table '{x?["table"]}' not found"); continue; }
                var cs = new ContactSpec { Table = KnownTable(table) ?? table, Email = o["email"]?.ToString(), Phone = o["phone"]?.ToString(), Name = o["name"]?.ToString() };
                foreach (var col in new[] { cs.Email, cs.Phone, cs.Name }.Where(z => z != null))
                    if (!HasCol(cs.Table, col)) MessagingProblems.Add($"{cs.Table}.{col} not found");
                foreach (var (ch, col) in o["consent"] as JsonObject ?? new JsonObject())
                    if (col?.ToString() is { } cc) { if (HasCol(cs.Table, cc)) cs.Consent[ch] = cc; else MessagingProblems.Add($"{cs.Table}.{cc} not found"); }
                _contacts.Add(cs);
            }
            foreach (var x in m["messages"] as JsonArray ?? new JsonArray())
            {
                if (x is not JsonObject o) continue;
                var id = o["id"]?.ToString();
                var table = o["table"]?.ToString();
                if (string.IsNullOrWhiteSpace(id) || table == null || !Columns.ContainsKey(table)) { MessagingProblems.Add($"message '{id}': unknown table '{table}'"); continue; }
                var r = new MessageRule
                {
                    Id = id, Table = KnownTable(table) ?? table, To = o["to"]?.ToString() ?? "self", Kind = o["kind"]?.ToString() ?? "transactional",
                    Subject = o["subject"]?.ToString(), Body = o["body"]?.ToString(), WhatsApp = o["whatsapp"] as JsonObject,
                    FirstAvailable = o["firstAvailable"]?.GetValueKind() == System.Text.Json.JsonValueKind.True,
                };
                foreach (var ch in o["channels"] as JsonArray ?? new JsonArray { "email" })
                    if (Channels.Contains(ch?.ToString())) r.ChannelList.Add(ch!.ToString()); else MessagingProblems.Add($"message '{id}': unknown channel '{ch}'");
                if (o["when"] is JsonObject w)
                {
                    r.On = w["on"]?.ToString();
                    r.States = w["to"] == null ? null : Set(w["to"]);
                    r.Column = w["column"]?.ToString() ?? (_lifecycles.TryGetValue(r.Table, out var lc) ? lc.Column : "status");
                    r.Changed = w["changed"]?.ToString();
                }
                if (ContactFor(r) == null) MessagingProblems.Add($"message '{id}': \"to\" must be \"self\" on a contacts table or a column pointing at one");
                if (r.ChannelList.Contains("whatsapp") && r.WhatsApp?["template"] == null && string.IsNullOrEmpty(r.Body)) MessagingProblems.Add($"message '{id}': WhatsApp needs a template");
                _messageRules.Add(r);
            }
            if (MessagingProblems.Count > 0) Console.WriteLine("Messaging: " + string.Join("; ", MessagingProblems));
        }

        /// <summary>The contacts table a rule's "to" leads to: the rule's own table ("self") or the table its column points at.</summary>
        public static ContactSpec ContactFor(MessageRule r)
        {
            if (r.To == "self") return _contacts.FirstOrDefault(c => c.Table.Equals(r.Table, StringComparison.OrdinalIgnoreCase));
            var fk = ForeignKeys.GetValueOrDefault(r.Table)?.FirstOrDefault(f => f.Column.Equals(r.To, StringComparison.OrdinalIgnoreCase));
            return fk == null ? null : _contacts.FirstOrDefault(c => c.Table.Equals(fk.Value.RefTable, StringComparison.OrdinalIgnoreCase));
        }

        public static MessageRule FindMessageRule(string id) => _messageRules.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

        /// <summary>Called after a write commits its own rows (same transaction): queues the messages its rules ask for.</summary>
        static void QueueMessages(DbCommand c, Caller caller, string table, string action, object id, Dictionary<string, object> row, Dictionary<string, object> before)
        {
            if (_messageRules.Count == 0 || row == null) return;
            foreach (var r in _messageRules)
            {
                if (!r.Table.Equals(table, StringComparison.OrdinalIgnoreCase) || r.On == "schedule") continue;
                bool Changed(string col) => before != null && row.ContainsKey(col) && !SameValue(row[col], before.GetValueOrDefault(col));
                var hit = r.States != null
                    ? Str(row.GetValueOrDefault(r.Column)) is { } st && r.States.Contains(st) && (action == "create" || Changed(r.Column))
                    : r.Changed != null ? action == "update" && Changed(r.Changed)
                    : (r.On ?? "create") == action;
                if (!hit) continue;
                Queue(c.Connection, c.Transaction, r, table, id, row, caller, null);
            }
        }

        /// <summary>Queues one rule for one record (writes, schedules, "send now"). Returns the message_log rows written.</summary>
        public static int Queue(DbConnection conn, DbTransaction tx, MessageRule r, string table, object id, Dictionary<string, object> row, Caller caller, string dedupe)
        {
            var spec = ContactFor(r);
            if (spec == null) return 0;
            var contact = r.To == "self" ? row : LoadRow(conn, tx, spec.Table, row.GetValueOrDefault(r.To));
            if (contact == null) return 0;
            var contactId = Str(contact.GetValueOrDefault(PrimaryKeys.GetValueOrDefault(spec.Table) ?? ""));
            var prefix = Regex.Replace(r.To == "self" ? "contact" : r.To, "_id$", "", RegexOptions.IgnoreCase);
            string Fill(string t) => t == null ? null : Regex.Replace(t, @"\{(\w+)(?:\.(\w+))?\}", m =>
            {
                if (m.Groups[2].Success)
                {
                    var head = m.Groups[1].Value;
                    if (head.Equals(prefix, StringComparison.OrdinalIgnoreCase) || head.Equals("contact", StringComparison.OrdinalIgnoreCase))
                        return Show(contact.GetValueOrDefault(m.Groups[2].Value));
                    var fkCol = row.Keys.FirstOrDefault(k => k.Equals(head + "_id", StringComparison.OrdinalIgnoreCase));
                    var fk = fkCol == null ? null : ForeignKeys.GetValueOrDefault(table)?.FirstOrDefault(f => f.Column.Equals(fkCol, StringComparison.OrdinalIgnoreCase));
                    if (fk != null && LoadRow(conn, tx, fk.Value.RefTable, row[fkCol]) is { } other) return Show(other.GetValueOrDefault(m.Groups[2].Value));
                    return "";
                }
                return m.Groups[1].Value.Equals("id", StringComparison.OrdinalIgnoreCase) ? id?.ToString() ?? "" : Show(row.GetValueOrDefault(m.Groups[1].Value));
            });
            var written = 0;
            foreach (var ch in r.ChannelList)
            {
                var address = Normalize(ch, Str(contact.GetValueOrDefault((ch == "email" ? spec.Email : spec.Phone) ?? "")));
                if (address == null) continue;
                var blocked = BlockReason(conn, tx, r, spec, contact, ch, address);
                string template = null;
                if (ch == "whatsapp" && r.WhatsApp != null)
                {
                    var t = (JsonObject)r.WhatsApp.DeepClone();
                    if (t["params"] is JsonArray ps) t["params"] = new JsonArray(ps.Select(p => (JsonNode)Fill(p?.ToString() ?? "")).ToArray());
                    template = t.ToJsonString();
                }
                using var ins = Db.Command($@"INSERT INTO {MessageLogTable} (rule_id, channel, to_address, contact_table, contact_id, table_name, record_id,
                        subject, body, template_json, status, error, tenant_id, dedupe_key, actor, createdAt)
                    VALUES (@r, @ch, @to, @ct, @cid, @tb, @rid, @s, @b, @tj, @st, @e, @ten, @dk, @a, {Db.UtcNow})", conn, tx);
                ins.Parameters.AddWithValue("@r", r.Id);
                ins.Parameters.AddWithValue("@ch", ch);
                ins.Parameters.AddWithValue("@to", address);
                ins.Parameters.AddWithValue("@ct", spec.Table);
                ins.Parameters.AddWithValue("@cid", (object)contactId ?? DBNull.Value);
                ins.Parameters.AddWithValue("@tb", table);
                ins.Parameters.AddWithValue("@rid", id?.ToString());
                ins.Parameters.AddWithValue("@s", (object)Cut(Fill(r.Subject), 500) ?? DBNull.Value);
                ins.Parameters.AddWithValue("@b", (object)Fill(r.Body) ?? DBNull.Value);
                ins.Parameters.AddWithValue("@tj", (object)template ?? DBNull.Value);
                ins.Parameters.AddWithValue("@st", blocked == null ? "queued" : "blocked");
                ins.Parameters.AddWithValue("@e", (object)blocked ?? DBNull.Value);
                ins.Parameters.AddWithValue("@ten", (object)caller?.Tenant ?? DBNull.Value);
                ins.Parameters.AddWithValue("@dk", dedupe == null ? DBNull.Value : Cut($"{dedupe}:{ch}", 255));
                ins.Parameters.AddWithValue("@a", ActorName(caller) ?? "system");
                try { ins.ExecuteNonQuery(); written++; }
                catch (DbException ex) when (dedupe != null && (ex.Message.Contains("Duplicate", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase))) { }
                if (blocked == null) { Messaging.Wake(TimeSpan.FromSeconds(3)); if (r.FirstAvailable) break; }
            }
            return written;
        }

        static string Show(object v) => v switch { null => "", DBNull => "", DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("MMM d, yyyy") : d.ToString("MMM d, yyyy h:mm tt"), bool b => b ? "yes" : "no", decimal n => n.ToString("#,0.##"), _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) };
        static string Cut(string s, int n) => s == null ? null : s.Length > n ? s[..n] : s;

        public static string Normalize(string channel, string address)
        {
            if (string.IsNullOrWhiteSpace(address)) return null;
            address = address.Trim();
            if (channel == "email") return Regex.IsMatch(address, @"^[^@\s]+@[^@\s]+\.[^@\s]+$") ? address.ToLowerInvariant() : null;
            var digits = Regex.Replace(address, @"[^\d+]", "");
            if (!digits.StartsWith("+")) digits = digits.Length == 10 ? "+1" + digits : digits.Length == 11 && digits.StartsWith("1") ? "+" + digits : null;
            return digits != null && Regex.IsMatch(digits, @"^\+\d{8,15}$") ? digits : null;
        }

        /// <summary>Why a message can't go to this address on this channel, or null when it may.</summary>
        public static string BlockReason(DbConnection conn, DbTransaction tx, MessageRule r, ContactSpec spec, Dictionary<string, object> contact, string channel, string address)
        {
            using (var q = Db.Command($"SELECT 1 FROM {MessageOptoutsTable} WHERE channel = @c AND address = @a", conn, tx))
            {
                q.Parameters.AddWithValue("@c", channel == "email" ? "email" : channel);
                q.Parameters.AddWithValue("@a", address);
                if (q.ExecuteScalar() != null) return "opted out";
            }
            var needsConsent = channel == "whatsapp" || r?.Kind == "marketing";
            if (!needsConsent) return null;
            if (!spec.Consent.TryGetValue(channel, out var col)) return $"no {channel} consent column configured";
            return Truthy(contact?.GetValueOrDefault(col)) ? null : $"no {channel} consent";
        }

        static bool Truthy(object v) => v switch { null => false, DBNull => false, bool b => b, sbyte or byte or short or int or long or decimal => Convert.ToDecimal(v) != 0, string s => s is "1" or "true" or "True" or "yes", _ => false };

        static Dictionary<string, object> LoadRow(DbConnection conn, DbTransaction tx, string table, object key)
        {
            if (key == null || key is DBNull || !PrimaryKeys.TryGetValue(table, out var pk)) return null;
            using var q = Db.Command($"SELECT * FROM {Db.Q(SafeIdentifier(table))} WHERE {Db.Q(pk)} = @k", conn, tx);
            q.Parameters.AddWithValue("@k", key);
            using var rd = q.ExecuteReader();
            if (!rd.Read()) return null;
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < rd.FieldCount; i++) d[rd.GetName(i)] = rd.IsDBNull(i) ? null : rd.GetValue(i);
            return d;
        }

        /// <summary>The contact record whose email or phone matches (inbound messages, opt-outs): (table, id) or nulls.</summary>
        public static (string table, string id, int? tenant) FindContact(DbConnection conn, string channel, string address)
        {
            foreach (var s in _contacts)
            {
                var col = channel == "email" ? s.Email : s.Phone;
                if (col == null || !PrimaryKeys.TryGetValue(s.Table, out var pk)) continue;
                using var q = Db.Command($"SELECT {Db.Top(500)}{Db.Q(pk)}, {Db.Q(col)}{(HasCol(s.Table, TenantColumn) ? ", " + Db.Q(TenantColumn) : "")} FROM {Db.Q(SafeIdentifier(s.Table))} WHERE {Db.Q(col)} IS NOT NULL{Db.LimitEnd(500)}", conn);
                // email: the exact address; phone: rows ending in the same 4 digits (stored numbers may have spaces or
                // dashes), then compared in full
                q.CommandText = q.CommandText.Replace("IS NOT NULL", channel == "email" ? "= @a" : "LIKE @a");
                q.Parameters.AddWithValue("@a", channel == "email" ? address : "%" + address[^4..]);
                using var r = q.ExecuteReader();
                while (r.Read())
                    if (Normalize(channel, r.IsDBNull(1) ? null : Convert.ToString(r.GetValue(1))) == address)
                        return (s.Table, Convert.ToString(r.GetValue(0)), r.FieldCount > 2 && !r.IsDBNull(2) ? Convert.ToInt32(r.GetValue(2)) : null);
            }
            return (null, null, null);
        }
    }
}
