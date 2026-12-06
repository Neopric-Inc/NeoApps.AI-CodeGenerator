using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace nkv.MicroService.Utility
{
    /// <summary>
    /// Health data safeguards, on when ui.config.json has "compliance": { "hipaa": true }:
    ///   - an access log of who viewed, listed, searched, created, changed, deleted, exported or downloaded which record, AI
    ///     questions, sign-ins (and failed ones) and permission changes, with time, IP and role (table access_audit);
    ///   - append-only: database triggers refuse UPDATE and DELETE on it, and every entry carries the SHA-256 of the entry
    ///     before it, so an edit, deletion or insertion done around the app shows up in VerifyAccessLog();
    ///   - entries are never removed by the app (kept at least 6 years, HIPAA's documentation retention period);
    ///   - the platform's shared relays (demo AI, NeoApps speech, email/SMS relay) are refused, so patient data only goes
    ///     to services the app's owner has their own agreement with (HipaaBlocksRelay).
    /// Entries are written by a background writer within about half a second, in order, under a lock on access_audit_head.
    /// </summary>
    public static partial class DataGuard
    {
        public static bool Hipaa { get; private set; }
        public static bool AccessLogAppendOnly { get; private set; }
        /// <summary>Read-only role that can read the access log (and nothing else unless granted).</summary>
        public const string AuditorRole = "Auditor";
        /// <summary>Health apps sign people out after this many minutes without activity ("compliance.idleMinutes", 15).</summary>
        public static int IdleMinutes { get; private set; } = 15;
        static bool _mfaOn;
        static readonly HashSet<string> _mfaOptional = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Two-step sign-in is required for this role: health apps, every role except "compliance.mfaOptionalRoles"
        /// (and none with "compliance.mfa": false).</summary>
        public static bool MfaRequiredFor(int roleId) => Hipaa && _mfaOn && !(RoleName(roleId) is string n && _mfaOptional.Contains(n));

        public sealed class AccessEntry
        {
            public long OccurredMs;
            public string Actor, Role, Ip, Action, Table, RecordRef, Details;
            public int UserId;
        }

        static readonly Channel<AccessEntry> _accessQueue = Channel.CreateBounded<AccessEntry>(new BoundedChannelOptions(100_000)
        { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });
        static Task _accessWriter;
        static readonly Dictionary<int, string> _auditRoleNames = new();

        static void InitHipaa(DbConnection c)
        {
            Hipaa = Config["compliance"]?["hipaa"] is JsonValue h && h.TryGetValue<bool>(out var on) && on;
            if (!Hipaa) return;
            var comp = Config["compliance"] as JsonObject;
            IdleMinutes = comp?["idleMinutes"] is JsonValue im && im.TryGetValue<int>(out var m) ? Math.Clamp(m, 5, 60) : 15;
            _mfaOn = !(comp?["mfa"] is JsonValue mv && mv.TryGetValue<bool>(out var mb) && !mb);
            _mfaOptional.Clear();
            if (comp?["mfaOptionalRoles"] is JsonArray opt) foreach (var r in opt) if (r?.ToString() is { Length: > 0 } rn) _mfaOptional.Add(rn);
            Mfa.Ensure(c);
            using (var a = Db.Command(Db.CreateTableIfMissing("access_audit", $@"audit_id {Db.BigAutoId}, occurred_ms BIGINT NOT NULL,
                occurred_at {Db.DateTimeType} NOT NULL, actor VARCHAR(255) NULL, actor_user_id INT NULL, role_name VARCHAR(100) NULL,
                ip_address VARCHAR(64) NULL, action VARCHAR(40) NOT NULL, table_name VARCHAR(128) NULL, record_ref VARCHAR(255) NULL,
                details {Db.TextType} NULL, prev_hash CHAR(64) NOT NULL, entry_hash CHAR(64) NOT NULL,
                KEY ix_access_audit_when (occurred_at), KEY ix_access_audit_actor (actor), KEY ix_access_audit_record (table_name, record_ref)"), c)) Db.Execute(a);
            using (var b = Db.Command(Db.CreateTableIfMissing("access_audit_head",
                "head_id INT NOT NULL PRIMARY KEY, last_hash CHAR(64) NOT NULL, entries BIGINT NOT NULL"), c)) Db.Execute(b);
            using (var q = Db.Command("SELECT COUNT(*) FROM access_audit_head", c))
                if (Convert.ToInt64(q.ExecuteScalar()) == 0)
                    using (var i = Db.Command($"INSERT INTO access_audit_head (head_id, last_hash, entries) VALUES (1, '{new string('0', 64)}', 0)", c)) Db.Execute(i);
            AccessLogAppendOnly = EnsureAppendOnly(c);
            using (var q = Db.Command("SELECT COUNT(*) FROM roles WHERE role_name = @r", c))
            {
                q.Parameters.AddWithValue("@r", AuditorRole);
                if (Convert.ToInt64(q.ExecuteScalar()) == 0)
                    using (var i = Db.Command("INSERT INTO roles (role_name, createdBy, modifiedBy, isActive) VALUES (@r, 'system', 'system', 1)", c))
                    { i.Parameters.AddWithValue("@r", AuditorRole); Db.Execute(i); }
            }
            _accessWriter ??= Task.Run(AccessWriterLoop);
            Console.WriteLine($"DataGuard: health data safeguards on (access log{(AccessLogAppendOnly ? ", append-only" : ", WARNING: the database refused the append-only triggers")}).");
        }

        /// <summary>Triggers that refuse UPDATE and DELETE on access_audit (also for people with database access).</summary>
        static bool EnsureAppendOnly(DbConnection c)
        {
            try
            {
                if (Db.IsSqlServer)
                {
                    using var q = Db.Command("SELECT COUNT(*) FROM sys.triggers WHERE name = 'access_audit_append_only'", c);
                    if (Convert.ToInt64(q.ExecuteScalar()) == 0)
                        using (var t = Db.Command("CREATE TRIGGER access_audit_append_only ON access_audit INSTEAD OF UPDATE, DELETE AS BEGIN THROW 51000, 'The access log is append-only.', 1; END", c)) Db.Execute(t);
                    return true;
                }
                foreach (var (name, when) in new[] { ("access_audit_no_update", "UPDATE"), ("access_audit_no_delete", "DELETE") })
                {
                    using var q = Db.Command("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA = DATABASE() AND TRIGGER_NAME = @n", c);
                    q.Parameters.AddWithValue("@n", name);
                    if (Convert.ToInt64(q.ExecuteScalar()) == 0)
                        using (var t = Db.Command($"CREATE TRIGGER {name} BEFORE {when} ON access_audit FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'The access log is append-only.'", c)) Db.Execute(t);
                }
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine("DataGuard: could not create the access log's append-only triggers: " + ex.Message);
                return false;
            }
        }

        static string RoleName(int roleId)
        {
            lock (_auditRoleNames)
                if (_auditRoleNames.TryGetValue(roleId, out var n)) return n;
            string name = null;
            try
            {
                using var c = Db.Connection(ConnectionString);
                c.Open();
                using var q = Db.Command("SELECT role_name FROM roles WHERE role_id = @r", c);
                q.Parameters.AddWithValue("@r", roleId);
                name = q.ExecuteScalar()?.ToString();
            }
            catch (Exception) { }
            lock (_auditRoleNames) _auditRoleNames[roleId] = name;
            return name;
        }

        /// <summary>
        /// Records one access. action: view, list, search, create, update, delete, export, download, upload, ai, sign_in,
        /// sign_in_failed, sign_out, admin. No-op unless health data safeguards are on.
        /// </summary>
        public static void RecordAccess(string action, string table = null, string recordRef = null, JsonObject details = null,
            Caller caller = null, string actor = null, string ip = null)
        {
            if (!Hipaa) return;
            caller ??= Current;
            var text = details?.ToJsonString(ReadableJson);
            if (text != null && text.Length > 8000) text = text[..7990] + "…\"}";
            var who = actor ?? (caller == null ? null : caller.IsSystem ? "system" : caller.IsAi ? $"{caller.User} via AI" : caller.IsPublic ? "visitor" : caller.User);
            var e = new AccessEntry
            {
                OccurredMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Actor = AuditCut(who, 255), UserId = caller?.UserId ?? 0, Role = caller != null && caller.RoleId > 0 ? AuditCut(RoleName(caller.RoleId), 100) : null,
                Ip = AuditCut(ip ?? caller?.Ip ?? Accessor?.HttpContext?.Connection?.RemoteIpAddress?.ToString(), 64),
                Action = AuditCut(action, 40), Table = AuditCut(table?.ToLowerInvariant(), 128), RecordRef = AuditCut(recordRef, 255), Details = text,
            };
            if (!_accessQueue.Writer.TryWrite(e)) _accessQueue.Writer.WriteAsync(e).AsTask().Wait(TimeSpan.FromSeconds(5));
        }


        static string AuditCut(string s, int n) => s == null ? null : s.Length <= n ? s : s[..n];

        /// <summary>The platform's shared relays carry data to services the app's owner has no agreement with: refused.</summary>
        public static bool HipaaBlocksRelay => Hipaa;

        static string HashOf(string prev, AccessEntry e) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\u001f",
            prev, e.OccurredMs.ToString(CultureInfo.InvariantCulture), e.Actor ?? "", e.UserId.ToString(CultureInfo.InvariantCulture), e.Role ?? "",
            e.Ip ?? "", e.Action ?? "", e.Table ?? "", e.RecordRef ?? "", e.Details ?? "")))).ToLowerInvariant();

        static async Task AccessWriterLoop()
        {
            var batch = new List<AccessEntry>();
            while (await _accessQueue.Reader.WaitToReadAsync())
            {
                await Task.Delay(300); // gather a batch
                while (batch.Count < 500 && _accessQueue.Reader.TryRead(out var e)) batch.Add(e);
                for (var attempt = 1; batch.Count > 0; attempt++)
                {
                    try { WriteAccessBatch(batch); batch.Clear(); }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"DataGuard: access log write failed (attempt {attempt}, {batch.Count} entries kept): {ex.Message}");
                        await Task.Delay(Math.Min(30_000, 500 * attempt));
                    }
                }
            }
        }

        /// <summary>Writes queued entries at once (tests and shutdown).</summary>
        public static void FlushAccessLog(TimeSpan wait)
        {
            var until = DateTime.UtcNow + wait;
            while (_accessQueue.Reader.Count > 0 && DateTime.UtcNow < until) Thread.Sleep(50);
            Thread.Sleep(400);
        }

        static void WriteAccessBatch(List<AccessEntry> batch)
        {
            using var c = Db.Connection(ConnectionString);
            c.Open();
            using var tx = c.BeginTransaction();
            string prev; long count;
            using (var h = Db.Command(Db.IsSqlServer ? "SELECT last_hash, entries FROM access_audit_head WITH (UPDLOCK, HOLDLOCK) WHERE head_id = 1"
                                                     : "SELECT last_hash, entries FROM access_audit_head WHERE head_id = 1 FOR UPDATE", c))
            {
                h.Transaction = tx;
                using var r = h.ExecuteReader();
                r.Read();
                prev = r.GetString(0); count = r.GetInt64(1);
            }
            foreach (var e in batch)
            {
                var hash = HashOf(prev, e);
                using var ins = Db.Command(@"INSERT INTO access_audit (occurred_ms, occurred_at, actor, actor_user_id, role_name, ip_address, action, table_name,
                    record_ref, details, prev_hash, entry_hash) VALUES (@ms, @at, @a, @u, @r, @ip, @ac, @t, @rec, @d, @p, @h)", c);
                ins.Transaction = tx;
                ins.Parameters.AddWithValue("@ms", e.OccurredMs);
                ins.Parameters.AddWithValue("@at", DateTimeOffset.FromUnixTimeMilliseconds(e.OccurredMs).UtcDateTime);
                ins.Parameters.AddWithValue("@a", (object)e.Actor ?? DBNull.Value);
                ins.Parameters.AddWithValue("@u", e.UserId == 0 ? DBNull.Value : e.UserId);
                ins.Parameters.AddWithValue("@r", (object)e.Role ?? DBNull.Value);
                ins.Parameters.AddWithValue("@ip", (object)e.Ip ?? DBNull.Value);
                ins.Parameters.AddWithValue("@ac", e.Action);
                ins.Parameters.AddWithValue("@t", (object)e.Table ?? DBNull.Value);
                ins.Parameters.AddWithValue("@rec", (object)e.RecordRef ?? DBNull.Value);
                ins.Parameters.AddWithValue("@d", (object)e.Details ?? DBNull.Value);
                ins.Parameters.AddWithValue("@p", prev);
                ins.Parameters.AddWithValue("@h", hash);
                ins.ExecuteNonQuery();
                prev = hash; count++;
            }
            using (var u = Db.Command("UPDATE access_audit_head SET last_hash = @h, entries = @n WHERE head_id = 1", c))
            {
                u.Transaction = tx;
                u.Parameters.AddWithValue("@h", prev);
                u.Parameters.AddWithValue("@n", count);
                u.ExecuteNonQuery();
            }
            tx.Commit();
        }

        /// <summary>
        /// Re-computes the whole chain. ok = every entry's hash matches its content and the entry before it, and the last hash
        /// and count match access_audit_head; otherwise firstBad = the first entry that doesn't.
        /// </summary>
        public static (bool ok, long entries, long? firstBad, string problem) VerifyAccessLog()
        {
            using var c = Db.Connection(ConnectionString);
            c.Open();
            string headHash; long headCount;
            using (var h = Db.Command("SELECT last_hash, entries FROM access_audit_head WHERE head_id = 1", c))
            using (var r = h.ExecuteReader())
            {
                if (!r.Read()) return (false, 0, null, "The access log has no head record.");
                headHash = r.GetString(0); headCount = r.GetInt64(1);
            }
            var prev = new string('0', 64);
            long n = 0;
            using (var q = Db.Command(@"SELECT audit_id, occurred_ms, actor, actor_user_id, role_name, ip_address, action, table_name, record_ref, details,
                prev_hash, entry_hash FROM access_audit ORDER BY audit_id", c))
            using (var r = q.ExecuteReader())
                while (r.Read())
                {
                    string S(int i) => r.IsDBNull(i) ? null : r.GetValue(i).ToString();
                    var e = new AccessEntry
                    {
                        OccurredMs = r.GetInt64(1), Actor = S(2), UserId = r.IsDBNull(3) ? 0 : Convert.ToInt32(r.GetValue(3)), Role = S(4),
                        Ip = S(5), Action = S(6), Table = S(7), RecordRef = S(8), Details = S(9),
                    };
                    var id = Convert.ToInt64(r.GetValue(0));
                    if (S(10) != prev) return (false, n, id, $"Entry {id} doesn't follow the entry before it: an entry was removed or inserted.");
                    var hash = HashOf(prev, e);
                    if (S(11) != hash) return (false, n, id, $"Entry {id} was changed after it was written.");
                    prev = hash; n++;
                }
            if (n != headCount || prev != headHash)
                return (false, n, null, n < headCount ? "Entries at the end of the log were removed." : "The log's last entry doesn't match its head record.");
            return (true, n, null, null);
        }
    }
}
