using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using nkv.MicroService.Utility;
using nkv.MicroService.Manager.Interface;
using nkv.MicroService.Model;

namespace nkv.MicroService.API.Controllers
{
    [ApiController]
    public class TokenController : ControllerBase
    {
        private readonly AppSettings _appSettings;
        IUsersManager _usersManager;
        IPermissionmatrixManager permissionmatrixManager;
        public TokenController(IOptions<AppSettings> appSettings, IUsersManager usersManager, IPermissionmatrixManager permissionmatrixManager)
        {
            _appSettings = appSettings.Value;
            _usersManager = usersManager;
            this.permissionmatrixManager = permissionmatrixManager;
        }
        /// <summary>
        /// Signs a person in: a JWT with the usual claims (name, role, id, workspace owner, tenant, token version), set as the
        /// HttpOnly session cookie. Used by password sign-in, email codes and email invites.
        /// </summary>
        public static (string jwt, DateTime validFrom, DateTime validTo) IssueSession(ControllerBase c, string secret, int userId, string username, int roleId, string owner, bool logSignIn = true)
        {
            var tokenHandler = new JwtSecurityTokenHandler();
            var token = tokenHandler.CreateToken(new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(new Claim[]
                {
                    new Claim(ClaimTypes.Name, username),
                    new Claim(ClaimTypes.Role, roleId.ToString()),
                    new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                    new Claim(ClaimTypes.Actor, owner ?? username),
                    // informational only: DataGuard resolves the tenant from user_tenants on every request ("" = platform, "unassigned")
                    new Claim(DataGuard.TenantClaim, DataGuard.TenantClaimValue(userId, roleId)),
                    // token version: password/role/active changes and sign-out bump it, ending existing sessions
                    new Claim(AuthGuard.VersionClaim, AuthGuard.TokenVersion(userId).ToString())
                }),
                // health apps: short sessions, extended while the person is active (POST /Token/refresh), so 15 idle minutes sign them out
                Expires = DateTime.UtcNow.AddMinutes(DataGuard.Hipaa ? DataGuard.IdleMinutes : AuthGuard.TokenMinutes),
                SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.ASCII.GetBytes(secret)), SecurityAlgorithms.HmacSha256Signature)
            });
            var jwt = tokenHandler.WriteToken(token);
            SessionCookie.Set(c.Response, jwt, token.ValidTo);
            // health data access log: every way in (password, emailed code, invite link) comes through here
            if (logSignIn) DataGuard.RecordAccess("sign_in", caller: new DataGuard.Caller { User = username, UserId = userId, RoleId = roleId, Ip = c.HttpContext.Connection?.RemoteIpAddress?.ToString() });
            return (jwt, token.ValidFrom, token.ValidTo);
        }

        /// <summary>
        /// Every way of signing in ends here. Two-step sign-in on (Mfa): no session yet; the caller answers with this object
        /// ({mfa: "verify" | "setup", ticket}) and the person finishes at POST /Token/mfa. Otherwise: signed in, returns null.
        /// </summary>
        public static object SignInOrChallenge(ControllerBase c, string secret, int userId, string username, int roleId, string owner)
        {
            if (MfaChallenge(secret, userId, username, roleId, owner) is { } challenge) return challenge;
            IssueSession(c, secret, userId, username, roleId, owner);
            return null;
        }

        /// <summary>The two-step challenge for this person, or null when they don't need one.</summary>
        public static object MfaChallenge(string secret, int userId, string username, int roleId, string owner)
        {
            if (string.IsNullOrEmpty(secret)) return null;
            using var conn = Db.Connection(DataGuard.ConnectionString);
            conn.Open();
            var st = Mfa.Load(conn, userId);
            if (!(st.Exists && st.Confirmed) && !DataGuard.MfaRequiredFor(roleId)) return null;
            return new { mfa = st.Confirmed ? "verify" : "setup", ticket = Mfa.IssueTicket(secret, new Mfa.Ticket { UserId = userId, RoleId = roleId, Username = username, Owner = owner }) };
        }

        public class MfaInput { public string ticket { get; set; } public string code { get; set; } }

        /// <summary>First two-step sign-in: a new authenticator key (and its otpauth:// address for the QR code).</summary>
        [HttpPost]
        [Route(APIEndpoint.DefaultRoute + "/mfa/setup")]
        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
        public ActionResult MfaSetup(MfaInput input)
        {
            var t = Mfa.ReadTicket(_appSettings.Secret, input?.ticket);
            if (t == null) return StatusCode(401, new APIResponse(ResponseCode.ERROR, "This sign-in has expired. Sign in again."));
            using var c = Db.Connection(DataGuard.ConnectionString);
            c.Open();
            if (Mfa.Load(c, t.UserId).Confirmed) return BadRequest(new APIResponse(ResponseCode.ERROR, "Two-step sign-in is already set up. Enter the code from your app."));
            var appName = DataGuard.Config["appName"]?.ToString();
            var (key, uri) = Mfa.StartSetup(c, _appSettings.Secret, t.UserId, t.Username, appName);
            return Ok(new APIResponse(ResponseCode.SUCCESS, "OK", new { key, uri }));
        }

        /// <summary>The second step: a 6-digit code from the authenticator app (or a recovery code). Signs the person in.</summary>
        [HttpPost]
        [Route(APIEndpoint.DefaultRoute + "/mfa")]
        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
        public ActionResult MfaVerify(MfaInput input)
        {
            var t = Mfa.ReadTicket(_appSettings.Secret, input?.ticket);
            if (t == null) return StatusCode(401, new APIResponse(ResponseCode.ERROR, "This sign-in has expired. Sign in again."));
            var locked = AuthGuard.LockedMinutes(t.Username);
            if (locked > 0) return StatusCode(429, new APIResponse(ResponseCode.ERROR, $"Too many failed sign-ins. Try again in {locked} minute(s)."));
            using var c = Db.Connection(DataGuard.ConnectionString);
            c.Open();
            var (ok, recovery, usedRecovery) = Mfa.Check(c, _appSettings.Secret, t.UserId, input?.code);
            if (!ok)
            {
                AuthGuard.RecordFailure(t.Username);
                DataGuard.RecordAccess("sign_in_failed", actor: t.Username, ip: HttpContext.Connection?.RemoteIpAddress?.ToString(),
                    details: new System.Text.Json.Nodes.JsonObject { ["step"] = "two-step code" });
                return BadRequest(new APIResponse(ResponseCode.ERROR, "That code didn't work. Enter the current 6-digit code from your authenticator app."));
            }
            if (!AuthGuard.TokenIsCurrent(t.UserId, AuthGuard.TokenVersion(t.UserId)))
                return StatusCode(403, new APIResponse(ResponseCode.ERROR, "Your access to this app has been turned off."));
            AuthGuard.RecordSuccess(t.Username);
            var (jwt, from, to) = IssueSession(this, _appSettings.Secret, t.UserId, t.Username, t.RoleId, t.Owner);
            if (usedRecovery) DataGuard.RecordAccess("admin", null, null, new System.Text.Json.Nodes.JsonObject { ["change"] = "signed in with a recovery code" },
                new DataGuard.Caller { User = t.Username, UserId = t.UserId, RoleId = t.RoleId, Ip = HttpContext.Connection?.RemoteIpAddress?.ToString() });
            return Ok(new APIResponse(ResponseCode.SUCCESS, "Signed in", new
            {
                accessToken = SessionCookie.IsBrowserClient(Request) ? null : jwt, validFrom = from, validTo = to,
                recoveryCodes = recovery, // only when two-step sign-in was just set up: shown once
            }));
        }

        /// <summary>Health apps: keeps an active person signed in (the UI calls it while they work); idle sessions just expire.</summary>
        [HttpPost]
        [Route(APIEndpoint.DefaultRoute + "/refresh")]
        [Microsoft.AspNetCore.Authorization.Authorize]
        public ActionResult Refresh()
        {
            var me = DataGuard.Current;
            if (me == null || me.UserId == 0) return StatusCode(401, new APIResponse(ResponseCode.UNAUTHORIZED, "Unauthorized"));
            var (_, _, to) = IssueSession(this, _appSettings.Secret, me.UserId, me.User, me.RoleId, me.Owner, logSignIn: false);
            return Ok(new APIResponse(ResponseCode.SUCCESS, "OK", new { validTo = to }));
        }

        [HttpPost]
        [Route(APIEndpoint.DefaultRoute)]
        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
        public ActionResult Post(AuthenticateModel model)
        {
            try
            {
                // lockout after repeated failures (same answer for unknown usernames, so accounts can't be discovered)
                var locked = AuthGuard.LockedMinutes(model?.Username);
                if (locked > 0)
                    return StatusCode(429, new APIResponse(ResponseCode.ERROR, $"Too many failed sign-ins. Try again in {locked} minute(s)."));

                UsersModel usersModel = _usersManager.AuthenticateUser(model?.Username, model?.Password);
                if (usersModel == null)
                {
                    AuthGuard.RecordFailure(model?.Username);
                    DataGuard.RecordAccess("sign_in_failed", actor: model?.Username?.Length > 100 ? model.Username[..100] : model?.Username, ip: HttpContext.Connection?.RemoteIpAddress?.ToString());
                }
                else AuthGuard.RecordSuccess(model.Username);

                if (usersModel != null)
                {
                    usersModel.password_hash = null; // never echo credentials back to the client
                    string owner_name = permissionmatrixManager.GetPermissionmatrixOwnerIDByUserID(usersModel.user_id);
                    // two-step sign-in: the password was right, the authenticator code comes next
                    if (MfaChallenge(_appSettings.Secret, usersModel.user_id, usersModel.username, usersModel.role_id, owner_name) is { } challenge)
                        return Ok(new APIResponse(ResponseCode.SUCCESS, "Two-step sign-in", challenge));
                    var (jwt, validFrom, validTo) = IssueSession(this, _appSettings.Secret, usersModel.user_id, usersModel.username, usersModel.role_id, owner_name);
                    return Ok(new APIResponse(ResponseCode.SUCCESS, "Bearer Token Generated", new TokenResponse
                    {
                        // the web UI signs in with the HttpOnly cookie only; API clients get the bearer token as before
                        AccessToken = SessionCookie.IsBrowserClient(Request) ? null : jwt,
                        ValidFrom = validFrom,
                        ValidTo = validTo,
                        user = usersModel
                    }));
                }

                return StatusCode(401, new APIResponse(ResponseCode.ERROR, "Invalid request"));

            }
            catch (Exception ex)
            {
                return ApiHardening.Error(this, ex);
            }
        }
    }


    public class TokenResponse
    {
        public string AccessToken { get; set; }
        public DateTime ValidFrom { get; set; }
        public DateTime ValidTo { get; set; }
        public UsersModel user { get; set; }
    }
}