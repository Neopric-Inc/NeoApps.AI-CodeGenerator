using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using nkv.MicroService.Utility;

namespace nkv.MicroService.API.Controllers
{
    /// <summary>
    /// Single sign-on with OpenID Connect (Microsoft Entra, Google Workspace, Okta, Auth0, Keycloak...). An administrator sets it
    /// up in Admin > Sign-in: issuer, client ID and secret (stored encrypted, never shown again), button label, and optionally
    /// allowed email domains, a default role for people signing in for the first time, and "SSO only" (passwords off for
    /// everyone but administrators, who keep them as the break-glass way in).
    /// Flow: authorization code with PKCE; state, nonce and code verifier live in a short-lived encrypted cookie; the ID token's
    /// signature, issuer, audience, lifetime and nonce are checked. People are matched by the provider's own ID, then by their
    /// verified sign-in email (and linked), then created with the default role when allowed. Roles, tenant and row rules come
    /// from Members as for everyone else, and a deactivated member stays out whatever the provider says.
    /// Tables: sso_settings (one row), sso_identities (provider ID to member).
    /// </summary>
    public partial class AccessController
    {
        private const string PublicSsoRoute = APIEndpoint.Version + "/" + APIEndpoint.APIRoute + "/public/sso";
        private const string SsoCookie = "neoapps_sso";
        private static readonly HttpClient SsoHttp = new() { Timeout = TimeSpan.FromSeconds(15) };
        private static readonly ConcurrentDictionary<string, ConfigurationManager<OpenIdConnectConfiguration>> SsoDiscovery = new();
        private static readonly Regex DomainPattern = new(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$", RegexOptions.Compiled);

        private static bool _ssoReady;
        private static void EnsureSsoTables(DbConnection c)
        {
            if (_ssoReady) return;
            using (var a = Db.Command(Db.CreateTableIfMissing("sso_settings", $@"setting_id INT NOT NULL PRIMARY KEY, protocol VARCHAR(10) NOT NULL,
                enabled {Db.BoolType} NOT NULL DEFAULT 0, issuer VARCHAR(500) NULL, client_id VARCHAR(255) NULL, client_secret_enc VARCHAR(2000) NULL,
                button_label VARCHAR(80) NULL, allowed_domains VARCHAR(1000) NULL, default_role_id INT NULL, sso_only {Db.BoolType} NOT NULL DEFAULT 0,
                owner_name VARCHAR(255) NULL, modifiedBy VARCHAR(255) NULL, modifiedAt DATETIME NULL"), c)) Db.Execute(a);
            using (var b = Db.Command(Db.CreateTableIfMissing("sso_identities", $@"identity_id {Db.BigAutoId}, key_hash CHAR(64) NOT NULL UNIQUE,
                user_id INT NOT NULL, issuer VARCHAR(500) NOT NULL, subject VARCHAR(255) NOT NULL, email VARCHAR(254) NULL,
                last_sign_in DATETIME NULL, createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP"), c)) Db.Execute(b);
            _ssoReady = true;
        }

        private sealed class SsoSettings
        {
            public bool Enabled, SsoOnly;
            public string Issuer, ClientId, SecretEnc, Label, Domains, Owner;
            public int? DefaultRoleId;
            public string[] DomainList => (Domains ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(d => d.Trim().TrimStart('@').ToLowerInvariant()).Where(d => d.Length > 0).ToArray();
            public string ButtonLabel => string.IsNullOrWhiteSpace(Label) ? "Sign in with SSO" : Label;
        }

        private static SsoSettings LoadSso(DbConnection c)
        {
            EnsureSsoTables(c);
            using var q = Db.Command(@"SELECT enabled, issuer, client_id, client_secret_enc, button_label, allowed_domains, default_role_id, sso_only, owner_name
                FROM sso_settings WHERE setting_id = 1", c);
            using var r = q.ExecuteReader();
            if (!r.Read()) return new SsoSettings();
            string S(int i) => r.IsDBNull(i) ? null : r.GetValue(i).ToString();
            return new SsoSettings
            {
                Enabled = Flag(r, 0), Issuer = S(1), ClientId = S(2), SecretEnc = S(3), Label = S(4), Domains = S(5),
                DefaultRoleId = r.IsDBNull(6) ? null : Convert.ToInt32(r.GetValue(6)), SsoOnly = Flag(r, 7), Owner = S(8),
            };
        }

        // "SSO only" is read on every password sign-in: cached for 30 seconds per API instance
        private static (bool on, DateTime until) _ssoOnlyCache;

        /// <summary>True when passwords and emailed codes are switched off for this person (SSO only, and not an administrator).</summary>
        public static bool PasswordsOffFor(HttpContext http, int roleId)
        {
            if (roleId == AdminRoleId) return false;
            var cached = _ssoOnlyCache;
            if (DateTime.UtcNow < cached.until) return cached.on;
            var on = false;
            try
            {
                var cs = http.RequestServices.GetService<IConfiguration>()?.GetConnectionString("MySQLDatabase");
                using var c = Db.Connection(cs);
                c.Open();
                var s = LoadSso(c);
                on = s.Enabled && s.SsoOnly;
            }
            catch (Exception) { on = cached.on; } // database briefly unreachable: keep the last answer
            _ssoOnlyCache = (on, DateTime.UtcNow.AddSeconds(30));
            return on;
        }

        // ------------------------------------------------------------------ secret at rest

        private byte[] SsoKey(string purpose) => SHA256.HashData(Encoding.UTF8.GetBytes($"neoapps-sso:{purpose}:{_secretText}"));

        private string Seal(string purpose, string plain)
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var data = Encoding.UTF8.GetBytes(plain);
            var cipher = new byte[data.Length];
            var tag = new byte[16];
            using (var g = new AesGcm(SsoKey(purpose), 16)) g.Encrypt(nonce, data, cipher, tag);
            return Base64UrlEncoder.Encode(nonce.Concat(tag).Concat(cipher).ToArray());
        }

        private string Unseal(string purpose, string sealedText)
        {
            try
            {
                var all = Base64UrlEncoder.DecodeBytes(sealedText);
                if (all.Length < 28) return null;
                var plain = new byte[all.Length - 28];
                using (var g = new AesGcm(SsoKey(purpose), 16)) g.Decrypt(all.AsSpan(0, 12), all.AsSpan(28), all.AsSpan(12, 16), plain);
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception) { return null; } // tampered, or sealed with another app secret
        }

        // ------------------------------------------------------------------ provider discovery

        private static ConfigurationManager<OpenIdConnectConfiguration> Discovery(string issuer) =>
            SsoDiscovery.GetOrAdd(issuer.TrimEnd('/'), i => new ConfigurationManager<OpenIdConnectConfiguration>(
                i + "/.well-known/openid-configuration", new OpenIdConnectConfigurationRetriever(), new HttpDocumentRetriever(SsoHttp) { RequireHttps = !IsLocalHost(i) }));

        private static bool IsLocalHost(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.IsLoopback || u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));

        // ------------------------------------------------------------------ where people may be sent

        /// <summary>
        /// An origin the sign-in may start from or return to: this API's own host, the app's address (Notifications:AppUrl),
        /// Cors:AllowedOrigins, or localhost in Development. Anything else is refused, so codes and sessions never leave the app.
        /// </summary>
        private bool TrustedOrigin(Uri u)
        {
            if (u == null || (u.Scheme != "https" && !(u.Scheme == "http" && (u.IsLoopback || ApiHardening.IsDevelopment)))) return false;
            var origin = u.GetLeftPart(UriPartial.Authority).TrimEnd('/');
            if (string.Equals(u.Authority, Request.Host.Value, StringComparison.OrdinalIgnoreCase)) return true;
            var cfg = HttpContext.RequestServices.GetService<IConfiguration>();
            var app = cfg?["Notifications:AppUrl"]?.TrimEnd('/');
            if (app != null && Uri.TryCreate(app, UriKind.Absolute, out var a) && string.Equals(a.GetLeftPart(UriPartial.Authority), origin, StringComparison.OrdinalIgnoreCase)) return true;
            if (cfg != null && ApiHardening.AllowedOrigins(cfg).Any(o => string.Equals(o.TrimEnd('/'), origin, StringComparison.OrdinalIgnoreCase))) return true;
            return ApiHardening.IsDevelopment && u.IsLoopback;
        }

        private static string SafeReturnPath(string p) =>
            !string.IsNullOrEmpty(p) && p.StartsWith('/') && !p.StartsWith("//") && !p.StartsWith("/\\") && p.Length <= 500 ? p : "/";

        private sealed class SsoState
        {
            public string state { get; set; }
            public string nonce { get; set; }
            public string verifier { get; set; }
            public string callback { get; set; }
            public string ui { get; set; }
            public string back { get; set; }
            public long exp { get; set; }
        }

        // ------------------------------------------------------------------ public: sign-in page and the flow

        /// <summary>What the sign-in page shows: the SSO button and whether the password form is hidden.</summary>
        [AllowAnonymous, HttpGet, Route(PublicSsoRoute)]
        public ActionResult SsoAvailable()
        {
            using var c = Open();
            var s = LoadSso(c);
            var on = s.Enabled && !string.IsNullOrEmpty(s.Issuer) && !string.IsNullOrEmpty(s.ClientId);
            return Ok(new { enabled = on, label = on ? s.ButtonLabel : null, ssoOnly = on && s.SsoOnly });
        }

        /// <summary>Starts a sign-in: sends the browser to the provider. callback = this endpoint's callback as the UI reaches it.</summary>
        [AllowAnonymous, EnableRateLimiting("login"), HttpGet, Route(PublicSsoRoute + "/start")]
        public async Task<ActionResult> SsoStart(string callback, string ui, string returnTo, CancellationToken ct)
        {
            if (!Uri.TryCreate(callback, UriKind.Absolute, out var cb) || !TrustedOrigin(cb) || !cb.AbsolutePath.EndsWith("/public/sso/callback", StringComparison.OrdinalIgnoreCase)
                || !Uri.TryCreate(ui, UriKind.Absolute, out var uiUri) || !TrustedOrigin(uiUri))
                return BadRequest(new { message = "This sign-in link isn't valid for this app." });
            var uiOrigin = uiUri.GetLeftPart(UriPartial.Authority);
            if (_secretText == null) return SsoBack(uiOrigin, "/", "Single sign-on isn't available for this app.");
            SsoSettings s;
            using (var c = Open()) s = LoadSso(c);
            if (!s.Enabled || string.IsNullOrEmpty(s.Issuer) || string.IsNullOrEmpty(s.ClientId))
                return SsoBack(uiOrigin, "/", "Single sign-on isn't switched on for this app.");
            OpenIdConnectConfiguration oidc;
            try { oidc = await Discovery(s.Issuer).GetConfigurationAsync(ct); }
            catch (Exception ex)
            {
                Log().LogWarning(ex, "SSO: provider {Issuer} could not be reached", s.Issuer);
                return SsoBack(uiOrigin, "/", "The sign-in provider can't be reached right now. Try again in a minute.");
            }
            var st = new SsoState
            {
                state = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32)),
                nonce = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32)),
                verifier = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32)),
                callback = cb.GetLeftPart(UriPartial.Path), ui = uiOrigin, back = SafeReturnPath(returnTo),
                exp = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds(),
            };
            Response.Cookies.Append(SsoCookie, Seal("state", JsonSerializer.Serialize(st)), new CookieOptions
            {
                HttpOnly = true, Secure = Request.IsHttps || cb.Scheme == "https", SameSite = SameSiteMode.Lax, Path = "/",
                Expires = DateTimeOffset.UtcNow.AddMinutes(10), IsEssential = true,
            });
            var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(st.verifier)));
            var q = new Dictionary<string, string>
            {
                ["response_type"] = "code", ["client_id"] = s.ClientId, ["redirect_uri"] = st.callback, ["scope"] = "openid email profile",
                ["state"] = st.state, ["nonce"] = st.nonce, ["code_challenge"] = challenge, ["code_challenge_method"] = "S256", ["prompt"] = "select_account",
            };
            var sep = oidc.AuthorizationEndpoint.Contains('?') ? "&" : "?";
            return Redirect(oidc.AuthorizationEndpoint + sep + string.Join("&", q.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value)}")));
        }

        /// <summary>The provider sends people back here: check everything, find (or create) the member, start the session.</summary>
        [AllowAnonymous, EnableRateLimiting("login"), HttpGet, Route(PublicSsoRoute + "/callback")]
        public async Task<ActionResult> SsoCallback(string code, string state, string error, string error_description, CancellationToken ct)
        {
            var raw = Request.Cookies[SsoCookie];
            Response.Cookies.Delete(SsoCookie, new CookieOptions { Path = "/" });
            SsoState st = null;
            if (raw != null && _secretText != null && Unseal("state", raw) is string json)
                try { st = JsonSerializer.Deserialize<SsoState>(json); } catch (JsonException) { st = null; }
            if (st == null || st.exp < DateTimeOffset.UtcNow.ToUnixTimeSeconds() || string.IsNullOrEmpty(state)
                || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(st.state ?? ""), Encoding.ASCII.GetBytes(state)))
            {
                // no trustworthy place to send them back to: the app's own page
                return Content("This sign-in has expired or was opened in another browser. Go back to the app and try again.", "text/plain");
            }
            if (!string.IsNullOrEmpty(error))
                return SsoBack(st.ui, st.back, error == "access_denied" ? "Sign-in was cancelled." : "The sign-in provider refused the sign-in.");
            if (string.IsNullOrEmpty(code)) return SsoBack(st.ui, st.back, "The sign-in provider didn't send a sign-in code.");

            using var c = Open();
            var s = LoadSso(c);
            if (!s.Enabled || string.IsNullOrEmpty(s.Issuer)) return SsoBack(st.ui, st.back, "Single sign-on isn't switched on for this app.");
            string sub, email, issuer;
            try
            {
                var oidc = await Discovery(s.Issuer).GetConfigurationAsync(ct);
                var form = new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = st.callback, ["client_id"] = s.ClientId,
                    ["code_verifier"] = st.verifier,
                };
                var secret = string.IsNullOrEmpty(s.SecretEnc) ? null : Unseal("client", s.SecretEnc);
                if (secret != null) form["client_secret"] = secret;
                using var res = await SsoHttp.PostAsync(oidc.TokenEndpoint, new FormUrlEncodedContent(form), ct);
                var body = await res.Content.ReadAsStringAsync(ct);
                if (!res.IsSuccessStatusCode)
                {
                    Log().LogWarning("SSO: token endpoint answered {Status}: {Body}", (int)res.StatusCode, body.Length > 500 ? body[..500] : body);
                    return SsoBack(st.ui, st.back, "The sign-in provider didn't accept this app's settings. Ask an administrator to check Admin > Sign-in.");
                }
                var idToken = JsonDocument.Parse(body).RootElement.TryGetProperty("id_token", out var t) ? t.GetString() : null;
                if (string.IsNullOrEmpty(idToken)) return SsoBack(st.ui, st.back, "The sign-in provider didn't send who you are.");
                var check = await new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
                {
                    ValidIssuer = oidc.Issuer, ValidAudience = s.ClientId, IssuerSigningKeys = oidc.SigningKeys,
                    ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
                    RequireSignedTokens = true, ClockSkew = TimeSpan.FromMinutes(2),
                });
                if (!check.IsValid)
                {
                    Log().LogWarning(check.Exception, "SSO: ID token refused");
                    return SsoBack(st.ui, st.back, "The sign-in couldn't be verified. Try again.");
                }
                var claims = check.Claims;
                string C(string k) => claims.TryGetValue(k, out var v) ? v?.ToString() : null;
                if (C("nonce") != st.nonce) return SsoBack(st.ui, st.back, "The sign-in couldn't be verified. Try again.");
                sub = C("sub");
                issuer = oidc.Issuer;
                email = NormalEmail(C("email") ?? C("preferred_username") ?? C("upn"));
                var verified = C("email_verified");
                if (verified != null && !verified.Equals("true", StringComparison.OrdinalIgnoreCase)) email = null; // provider says not verified
                if (string.IsNullOrEmpty(sub)) return SsoBack(st.ui, st.back, "The sign-in provider didn't send who you are.");
                if (email != null && !EmailPattern.IsMatch(email)) email = null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log().LogWarning(ex, "SSO: sign-in with {Issuer} failed", s.Issuer);
                return SsoBack(st.ui, st.back, "The sign-in provider can't be reached right now. Try again in a minute.");
            }

            var domains = s.DomainList;
            if (domains.Length > 0 && (email == null || !domains.Contains(email[(email.LastIndexOf('@') + 1)..])))
                return SsoBack(st.ui, st.back, "This account isn't allowed to sign in to this app.");

            EnsureEmailTables(c);
            var key = Hash($"{issuer}\n{sub}");
            int? userId = Scalar<object>(c, "SELECT user_id FROM sso_identities WHERE key_hash = @k", ("@k", key)) is { } linked ? Convert.ToInt32(linked) : null;
            if (userId == null && email != null && MemberByEmail(c, email) is { } byEmail) userId = byEmail.id;
            var created = false;
            if (userId == null)
            {
                if (s.DefaultRoleId is not int role || role == AdminRoleId || email == null)
                    return SsoBack(st.ui, st.back, "You aren't a member of this app yet. Ask an administrator to invite you.");
                if (Scalar<long>(c, "SELECT COUNT(*) FROM users WHERE username = @u", ("@u", email)) > 0)
                    return SsoBack(st.ui, st.back, "An account with this email already exists. Ask an administrator to set it as that member's sign-in email.");
                _actingOwner = s.Owner; _actingUser = "single sign-on";
                using (var cmd = Db.Command(@"INSERT INTO users (username, password_hash, role_id, createdBy, modifiedBy, isActive)
                    VALUES (@u, @p, @r, @by, @by, 1)", c))
                {
                    cmd.Parameters.AddWithValue("@u", email);
                    cmd.Parameters.AddWithValue("@p", PasswordHasher.Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)))); // no usable password
                    cmd.Parameters.AddWithValue("@r", role);
                    cmd.Parameters.AddWithValue("@by", _actingUser);
                    Db.Execute(cmd);
                    userId = (int)Db.LastInsertedId(cmd);
                }
                SetEmail(c, userId.Value, email, verified: true);
                WriteUserPermissions(c, userId.Value, role);
                ClearPermissionCache();
                created = true;
            }

            string username = null; int roleId = 0; var active = false;
            using (var q = Db.Command("SELECT username, role_id, isActive FROM users WHERE user_id = @u", c))
            {
                q.Parameters.AddWithValue("@u", userId.Value);
                using var r = q.ExecuteReader();
                if (r.Read()) { username = r.GetString(0); roleId = r.GetInt32(1); active = Flag(r, 2); }
            }
            if (!active) return SsoBack(st.ui, st.back, "Your access to this app has been turned off. Ask an administrator.");

            if (Scalar<long>(c, "SELECT COUNT(*) FROM sso_identities WHERE key_hash = @k", ("@k", key)) == 0)
                Exec(c, $@"INSERT INTO sso_identities (key_hash, user_id, issuer, subject, email, last_sign_in) VALUES (@k, @u, @i, @s, @e, {Db.UtcNow})",
                    ("@k", key), ("@u", userId.Value), ("@i", issuer.Length > 500 ? issuer[..500] : issuer), ("@s", sub.Length > 255 ? sub[..255] : sub), ("@e", (object)email ?? DBNull.Value));
            else
                Exec(c, $"UPDATE sso_identities SET last_sign_in = {Db.UtcNow}, email = @e WHERE key_hash = @k", ("@k", key), ("@e", (object)email ?? DBNull.Value));
            if (email != null && !created && Scalar<long>(c, "SELECT COUNT(*) FROM user_emails WHERE user_id = @u", ("@u", userId.Value)) == 0)
                SetEmail(c, userId.Value, email, verified: true);

            AuthGuard.RecordSuccess(username);
            TokenController.IssueSession(this, _secretText, userId.Value, username, roleId, OwnerOf(c, userId.Value) ?? s.Owner);
            Log().LogInformation("SSO: {User} signed in{Created}", username, created ? " (new member)" : "");
            return Redirect(st.ui + st.back);
        }

        private ActionResult SsoBack(string uiOrigin, string back, string message) =>
            Redirect($"{uiOrigin}{(back == "/" ? "/" : back)}{(back.Contains('?') ? "&" : "?")}sso_error={Uri.EscapeDataString(message)}");

        private ILogger Log() => HttpContext.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("SingleSignOn")
            ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        // ------------------------------------------------------------------ admin: Admin > Sign-in

        public class SsoInput
        {
            public bool enabled { get; set; }
            public string issuer { get; set; }
            public string client_id { get; set; }
            public string client_secret { get; set; }   // empty = keep the stored one
            public string button_label { get; set; }
            public string allowed_domains { get; set; }
            public int? default_role_id { get; set; }
            public bool sso_only { get; set; }
        }

        [HttpGet, Route(Route + "/sso")]
        public ActionResult GetSso()
        {
            if (!IsPlatformAdmin) return Forbid();
            using var c = Open();
            var s = LoadSso(c);
            var people = Scalar<long>(c, "SELECT COUNT(*) FROM sso_identities");
            return Ok(new
            {
                protocol = "oidc", enabled = s.Enabled, issuer = s.Issuer, client_id = s.ClientId, has_secret = !string.IsNullOrEmpty(s.SecretEnc),
                button_label = s.Label, allowed_domains = s.Domains, default_role_id = s.DefaultRoleId, sso_only = s.SsoOnly, linked_members = people,
            });
        }

        [HttpPut, Route(Route + "/sso")]
        public async Task<ActionResult> SaveSso(SsoInput input, CancellationToken ct)
        {
            if (!IsPlatformAdmin) return Forbid();
            if (input == null) return BadRequest(new { message = "Nothing to save." });
            if (_secretText == null) return BadRequest(new { message = "This app has no signing secret (AppSettings:Secret), so single sign-on can't be used." });
            var issuer = (input.issuer ?? "").Trim().TrimEnd('/');
            var clientId = (input.client_id ?? "").Trim();
            var label = (input.button_label ?? "").Trim();
            var domains = string.Join(", ", (input.allowed_domains ?? "").Split(new[] { ',', ' ', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(d => d.Trim().TrimStart('@').ToLowerInvariant()).Where(d => d.Length > 0).Distinct());
            if (domains.Split(", ", StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(d => !DomainPattern.IsMatch(d)) is string bad)
                return BadRequest(new { message = $"\"{bad}\" isn't an email domain (e.g. acme.com)." });
            if (label.Length > 80) return BadRequest(new { message = "Keep the button label under 80 characters." });
            if (input.default_role_id == AdminRoleId) return BadRequest(new { message = "New people can't become administrators automatically. Pick another role." });

            using var c = Open();
            var old = LoadSso(c);
            if (input.default_role_id is int rid && Scalar<long>(c, "SELECT COUNT(*) FROM roles WHERE role_id = @r AND isActive = 1", ("@r", rid)) == 0)
                return BadRequest(new { message = "That role doesn't exist." });
            var secretEnc = string.IsNullOrWhiteSpace(input.client_secret) ? old.SecretEnc : Seal("client", input.client_secret.Trim());
            if (input.enabled)
            {
                if (!Uri.TryCreate(issuer, UriKind.Absolute, out var iu) || (iu.Scheme != "https" && !IsLocalHost(issuer)))
                    return BadRequest(new { message = "The issuer must be the provider's https address, e.g. https://login.microsoftonline.com/<tenant id>/v2.0" });
                if (clientId.Length == 0 || clientId.Length > 255) return BadRequest(new { message = "Enter the client ID (application ID) from your provider." });
                if (string.IsNullOrEmpty(secretEnc)) return BadRequest(new { message = "Enter the client secret from your provider." });
                try
                {
                    SsoDiscovery.TryRemove(issuer, out _);
                    var oidc = await Discovery(issuer).GetConfigurationAsync(ct);
                    if (string.IsNullOrEmpty(oidc.AuthorizationEndpoint) || string.IsNullOrEmpty(oidc.TokenEndpoint))
                        return BadRequest(new { message = "That provider doesn't describe a sign-in and token address. Check the issuer." });
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    return BadRequest(new { message = $"Couldn't read {issuer}/.well-known/openid-configuration. Check the issuer address." });
                }
            }
            if (Scalar<long>(c, "SELECT COUNT(*) FROM sso_settings WHERE setting_id = 1") == 0)
                Exec(c, "INSERT INTO sso_settings (setting_id, protocol, enabled, sso_only) VALUES (1, 'oidc', 0, 0)");
            Exec(c, $@"UPDATE sso_settings SET protocol = 'oidc', enabled = @en, issuer = @is, client_id = @ci, client_secret_enc = @cs, button_label = @bl,
                allowed_domains = @ad, default_role_id = @dr, sso_only = @so, owner_name = @ow, modifiedBy = @by, modifiedAt = {Db.UtcNow} WHERE setting_id = 1",
                ("@en", input.enabled ? 1 : 0), ("@is", issuer.Length == 0 ? DBNull.Value : issuer), ("@ci", clientId.Length == 0 ? DBNull.Value : clientId),
                ("@cs", (object)secretEnc ?? DBNull.Value), ("@bl", label.Length == 0 ? DBNull.Value : label), ("@ad", domains.Length == 0 ? DBNull.Value : domains),
                ("@dr", (object)input.default_role_id ?? DBNull.Value), ("@so", input.enabled && input.sso_only ? 1 : 0), ("@ow", Tenant), ("@by", Username ?? ""));
            _ssoOnlyCache = default;
            Log().LogInformation("SSO: settings changed by {User} (enabled {Enabled}, SSO only {Only})", Username, input.enabled, input.enabled && input.sso_only);
            return GetSso();
        }

        /// <summary>Forget a member's link to their provider account (they are matched again by email on their next sign-in).</summary>
        [HttpDelete, Route(Route + "/members/{userId:int}/sso")]
        public ActionResult UnlinkSso(int userId)
        {
            if (!IsAdmin) return Forbid();
            using var c = Open();
            EnsureSsoTables(c);
            if (!MembersOfTenant(c).Contains(userId)) return NotFound();
            Exec(c, "DELETE FROM sso_identities WHERE user_id = @u", ("@u", userId));
            return Ok(new { message = "Unlinked." });
        }
    }
}
