using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace nkv.MicroService.Utility
{
    /// <summary>
    /// Two-step sign-in with an authenticator app (TOTP, RFC 6238: SHA-1, 6 digits, 30 seconds; Microsoft Authenticator,
    /// Google Authenticator, 1Password, Authy...). Required in apps with health data safeguards (DataGuard.MfaRequiredFor),
    /// for every role except "compliance.mfaOptionalRoles". Table user_mfa: the secret (AES-GCM, key derived from the app's
    /// signing secret), whether it is confirmed, the last time step used (a code works once) and 10 one-time recovery codes
    /// (SHA-256). Signing in: password / emailed code / invite first, then a short-lived ticket (HMAC, 5 minutes) for this step.
    /// </summary>
    public static class Mfa
    {
        public const int Digits = 6, StepSeconds = 30;
        static bool _ready;

        public static void Ensure(DbConnection c)
        {
            if (_ready) return;
            using (var t = Db.Command(Db.CreateTableIfMissing("user_mfa", $@"user_id INT NOT NULL PRIMARY KEY, secret_enc VARCHAR(400) NOT NULL,
                confirmed {Db.BoolType} NOT NULL DEFAULT 0, last_step BIGINT NOT NULL DEFAULT 0, recovery {Db.TextType} NULL,
                confirmed_at {Db.DateTimeType} NULL, createdAt {Db.DateTimeType} NOT NULL DEFAULT CURRENT_TIMESTAMP"), c)) Db.Execute(t);
            _ready = true;
        }

        // ------------------------------------------------------------------ secrets

        static byte[] Key(string appSecret, string purpose) => SHA256.HashData(Encoding.UTF8.GetBytes($"neoapps-mfa:{purpose}:{appSecret}"));

        static string Seal(string appSecret, byte[] plain)
        {
            var nonce = RandomNumberGenerator.GetBytes(12); var cipher = new byte[plain.Length]; var tag = new byte[16];
            using (var g = new AesGcm(Key(appSecret, "secret"), 16)) g.Encrypt(nonce, plain, cipher, tag);
            return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
        }

        static byte[] Unseal(string appSecret, string s)
        {
            try
            {
                var all = Convert.FromBase64String(s);
                var plain = new byte[all.Length - 28];
                using (var g = new AesGcm(Key(appSecret, "secret"), 16)) g.Decrypt(all.AsSpan(0, 12), all.AsSpan(28), all.AsSpan(12, 16), plain);
                return plain;
            }
            catch (Exception) { return null; }
        }

        const string B32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        public static string Base32(byte[] data)
        {
            var sb = new StringBuilder(); int buffer = 0, bits = 0;
            foreach (var b in data)
            {
                buffer = (buffer << 8) | b; bits += 8;
                while (bits >= 5) { sb.Append(B32[(buffer >> (bits - 5)) & 31]); bits -= 5; }
            }
            if (bits > 0) sb.Append(B32[(buffer << (5 - bits)) & 31]);
            return sb.ToString();
        }

        static int Code(byte[] secret, long step)
        {
            var msg = BitConverter.GetBytes(step); if (BitConverter.IsLittleEndian) Array.Reverse(msg);
            var h = HMACSHA1.HashData(secret, msg);
            var o = h[^1] & 0x0f;
            var bin = ((h[o] & 0x7f) << 24) | (h[o + 1] << 16) | (h[o + 2] << 8) | h[o + 3];
            return bin % 1_000_000;
        }

        /// <summary>The time step of a valid code (now, or one step either side for clock drift), or -1.</summary>
        static long Match(byte[] secret, string code, long notBefore)
        {
            if (code == null || code.Length != Digits || !code.All(char.IsDigit)) return -1;
            var want = int.Parse(code);
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / StepSeconds;
            for (var s = now - 1; s <= now + 1; s++)
                if (s > notBefore && Code(secret, s) == want) return s;
            return -1;
        }

        // ------------------------------------------------------------------ state

        public sealed class State { public bool Exists, Confirmed; public string SecretEnc; public long LastStep; public List<string> Recovery = new(); }

        public static State Load(DbConnection c, int userId)
        {
            Ensure(c);
            using var q = Db.Command("SELECT secret_enc, confirmed, last_step, recovery FROM user_mfa WHERE user_id = @u", c);
            q.Parameters.AddWithValue("@u", userId);
            using var r = q.ExecuteReader();
            if (!r.Read()) return new State();
            return new State
            {
                Exists = true, SecretEnc = r.GetString(0), Confirmed = Convert.ToInt32(r.GetValue(1)) == 1, LastStep = Convert.ToInt64(r.GetValue(2)),
                Recovery = r.IsDBNull(3) ? new() : JsonSerializer.Deserialize<List<string>>(r.GetString(3)) ?? new(),
            };
        }

        static void Exec(DbConnection c, string sql, params (string, object)[] ps)
        {
            using var q = Db.Command(sql, c);
            foreach (var (n, v) in ps) q.Parameters.AddWithValue(n, v);
            q.ExecuteNonQuery();
        }

        /// <summary>A new (unconfirmed) secret for the person: the key to type in and the otpauth:// address for the QR code.</summary>
        public static (string key, string uri) StartSetup(DbConnection c, string appSecret, int userId, string username, string appName)
        {
            Ensure(c);
            var secret = RandomNumberGenerator.GetBytes(20);
            Exec(c, "DELETE FROM user_mfa WHERE user_id = @u AND confirmed = 0", ("@u", userId));
            Exec(c, "INSERT INTO user_mfa (user_id, secret_enc, confirmed, last_step) VALUES (@u, @s, 0, 0)", ("@u", userId), ("@s", Seal(appSecret, secret)));
            var key = Base32(secret);
            var issuer = string.IsNullOrWhiteSpace(appName) ? "NeoApps" : appName.Trim();
            var uri = $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(username)}?secret={key}&issuer={Uri.EscapeDataString(issuer)}&digits={Digits}&period={StepSeconds}";
            return (key, uri);
        }

        /// <summary>
        /// Checks a code (6 digits from the app, or a recovery code). On success the code can't be used again; confirming a new
        /// secret returns the 10 recovery codes, shown once.
        /// </summary>
        public static (bool ok, List<string> recoveryCodes, bool usedRecovery) Check(DbConnection c, string appSecret, int userId, string code)
        {
            var st = Load(c, userId);
            if (!st.Exists) return (false, null, false);
            code = (code ?? "").Replace(" ", "").Replace("-", "").Trim();
            if (st.Confirmed && code.Length == 10)
            {
                var h = Hash(code.ToUpperInvariant());
                if (!st.Recovery.Contains(h)) return (false, null, false);
                st.Recovery.Remove(h);
                Exec(c, "UPDATE user_mfa SET recovery = @r WHERE user_id = @u", ("@u", userId), ("@r", JsonSerializer.Serialize(st.Recovery)));
                return (true, null, true);
            }
            var secret = Unseal(appSecret, st.SecretEnc);
            if (secret == null) return (false, null, false);
            var step = Match(secret, code, st.LastStep);
            if (step < 0) return (false, null, false);
            // a code works once: the step must move forward (also guards parallel requests)
            using (var q = Db.Command("UPDATE user_mfa SET last_step = @s WHERE user_id = @u AND last_step < @s", c))
            {
                q.Parameters.AddWithValue("@s", step); q.Parameters.AddWithValue("@u", userId);
                if (q.ExecuteNonQuery() == 0) return (false, null, false);
            }
            if (st.Confirmed) return (true, null, false);
            var codes = Enumerable.Range(0, 10).Select(_ => RecoveryCode()).ToList();
            Exec(c, $"UPDATE user_mfa SET confirmed = 1, confirmed_at = {Db.UtcNow}, recovery = @r WHERE user_id = @u",
                ("@u", userId), ("@r", JsonSerializer.Serialize(codes.Select(x => Hash(x.Replace("-", ""))).ToList())));
            return (true, codes, false);
        }

        static string RecoveryCode()
        {
            const string A = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var b = RandomNumberGenerator.GetBytes(10);
            var s = new string(b.Select(x => A[x % A.Length]).ToArray());
            return s[..5] + "-" + s[5..];
        }

        static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

        /// <summary>Administrators: the person sets up two-step sign-in again on their next sign-in (lost phone).</summary>
        public static void Reset(DbConnection c, int userId) { Ensure(c); Exec(c, "DELETE FROM user_mfa WHERE user_id = @u", ("@u", userId)); }

        // ------------------------------------------------------------------ the ticket between the two steps

        public sealed class Ticket { public int UserId, RoleId; public string Username, Owner; }

        public static string IssueTicket(string appSecret, Ticket t)
        {
            var payload = JsonSerializer.Serialize(new { u = t.UserId, r = t.RoleId, n = t.Username, o = t.Owner, e = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds() });
            var body = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return body + "." + Sign(appSecret, body);
        }

        public static Ticket ReadTicket(string appSecret, string ticket)
        {
            var parts = (ticket ?? "").Split('.');
            if (parts.Length != 2 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(appSecret, parts[0])), Encoding.ASCII.GetBytes(parts[1]))) return null;
            try
            {
                var b64 = parts[0].Replace('-', '+').Replace('_', '/'); b64 += new string('=', (4 - b64.Length % 4) % 4);
                using var d = JsonDocument.Parse(Convert.FromBase64String(b64));
                var r = d.RootElement;
                if (r.GetProperty("e").GetInt64() < DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return null;
                return new Ticket
                {
                    UserId = r.GetProperty("u").GetInt32(), RoleId = r.GetProperty("r").GetInt32(), Username = r.GetProperty("n").GetString(),
                    Owner = r.TryGetProperty("o", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() : null,
                };
            }
            catch (Exception) { return null; }
        }

        static string Sign(string appSecret, string body) =>
            Convert.ToBase64String(HMACSHA256.HashData(Key(appSecret, "ticket"), Encoding.ASCII.GetBytes(body))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
