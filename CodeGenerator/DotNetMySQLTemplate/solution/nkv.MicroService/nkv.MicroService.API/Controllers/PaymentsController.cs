using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using nkv.MicroService.Utility;

namespace nkv.MicroService.API.Controllers
{
    /// <summary>
    /// Card payments (ui.config.json "payments", docs/PAYMENTS.md). The app holds no payment key: NeoApps Cloud creates the
    /// checkout page on the owner's own Stripe account and tells the app when an order is paid or refunded.
    ///   GET  public/payments/status           what the store offers: online (card) and/or pickup; test mode
    ///   POST public/payments/checkout {id}    a checkout link for one unpaid order (visitors; the amount comes from the database)
    ///   POST payments/checkout {id}           the same for signed-in members
    ///   GET  payments/setup                   administrators: connection status and the NeoApps page to connect Stripe
    ///   POST public/payments/events           NeoApps' notices (signed with the app's NeoApps pass): paid / refunded
    /// Without NeoApps Cloud (Payments:Relay:Url and Notifications:Relay:Token unset) only pay-at-pickup works.
    /// </summary>
    [ApiController]
    public sealed class PaymentsController : ControllerBase
    {
        const string Route = APIEndpoint.Version + "/" + APIEndpoint.APIRoute;
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
        static (DateTime At, JsonObject Status) _cache;

        readonly string _connectionString, _relay, _token;
        public PaymentsController(IConfiguration config)
        {
            _connectionString = config.GetConnectionString("MySQLDatabase");
            _token = config["Notifications:Relay:Token"];
            _relay = config["Payments:Relay:Url"];
            // on NeoApps Cloud the payments relay sits next to the email relay
            if (string.IsNullOrEmpty(_relay) && config["Notifications:Relay:Url"] is { Length: > 0 } notify && notify.EndsWith("/relay/notify", StringComparison.Ordinal))
                _relay = notify[..^"/notify".Length] + "/payments";
            if (string.IsNullOrEmpty(_token)) _relay = null;
        }

        bool IsAdmin => int.TryParse(User.FindFirst(ClaimTypes.Role)?.Value, out var r) && r == 1;

        [AllowAnonymous, EnableRateLimiting("public"), HttpGet(Route + "/public/payments/status")]
        public async Task<ActionResult> Status(CancellationToken ct)
        {
            var p = DataGuard.Payments;
            if (p == null) return Ok(new { enabled = false, online = false, pickup = false });
            var s = await RelayStatusAsync(ct);
            var online = p.Online && s?["online"]?.GetValue<bool>() == true;
            return Ok(new { enabled = true, online, pickup = p.Pickup, testMode = online && s?["testMode"]?.GetValue<bool>() == true, currency = p.Currency });
        }

        [Authorize, HttpGet(Route + "/payments/setup")]
        public async Task<ActionResult> Setup(CancellationToken ct)
        {
            if (!IsAdmin) return StatusCode(403, new { message = "Only administrators can set up payments." });
            var p = DataGuard.Payments;
            if (p == null) return Ok(new { enabled = false, problems = DataGuard.PaymentsProblems });
            if (_relay == null) return Ok(new { enabled = true, cloud = false, online = false, pickup = p.Pickup, message = "Online payments work on NeoApps Cloud. Pay at pickup works everywhere." });
            _cache = default; // fresh after the owner connected
            var s = await RelayStatusAsync(ct);
            return Ok(new
            {
                enabled = true, cloud = true, pickup = p.Pickup, wanted = p.Online,
                connected = s?["connected"]?.GetValue<bool>() == true, online = s?["online"]?.GetValue<bool>() == true,
                testMode = s?["testMode"]?.GetValue<bool>() == true, page = s?["page"]?.ToString(), needs = s?["needs"]?.ToString(),
            });
        }

        [AllowAnonymous, EnableRateLimiting("public"), HttpPost(Route + "/public/payments/checkout")]
        public Task<ActionResult> PublicCheckout([FromBody] JsonObject body, CancellationToken ct) => CheckoutAsync(body, ct);

        [Authorize, HttpPost(Route + "/payments/checkout")]
        public Task<ActionResult> MemberCheckout([FromBody] JsonObject body, CancellationToken ct) => CheckoutAsync(body, ct);

        async Task<ActionResult> CheckoutAsync(JsonObject body, CancellationToken ct)
        {
            var p = DataGuard.Payments;
            if (p == null || !p.Online || _relay == null) return NotFound(new { message = "Online payment isn't available for this store." });
            var id = body?["id"]?.ToString();
            if (string.IsNullOrEmpty(id) || id.Length > 64) return BadRequest(new { message = "Which order?" });
            var order = LoadOrder(p, id);
            if (order == null) return NotFound(new { message = "Order not found." });
            var state = order.GetValueOrDefault(p.Status)?.ToString();
            if (!DataGuard.PaymentsPayable(state)) return Conflict(new { message = string.Equals(state, p.Paid, StringComparison.OrdinalIgnoreCase) ? "This order is already paid." : "This order can't be paid now." });
            if (!decimal.TryParse(Convert.ToString(order.GetValueOrDefault(p.Amount), CultureInfo.InvariantCulture), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
                return Conflict(new { message = "This order has no amount to pay." });
            var label = p.Label != null ? order.GetValueOrDefault(p.Label)?.ToString() : null;
            var req = new JsonObject
            {
                ["orderId"] = id,
                ["amount"] = (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero),
                ["currency"] = p.Currency,
                ["label"] = string.IsNullOrWhiteSpace(label) ? $"Order {id}" : $"Order {label}",
                ["email"] = p.Email != null ? order.GetValueOrDefault(p.Email)?.ToString() : null,
                ["successPath"] = $"/pay/done?order={Uri.EscapeDataString(id)}",
                ["cancelPath"] = $"/pay/done?order={Uri.EscapeDataString(id)}&cancelled=1",
            };
            var (status, answer) = await RelayAsync(HttpMethod.Post, "/checkout", req, ct);
            if (status == 200 && answer?["url"]?.ToString() is { } url) return Ok(new { url });
            return StatusCode(status is >= 400 and < 500 ? status : 502, new { message = answer?["message"]?.ToString() ?? "Payment isn't available right now. Please try again in a minute." });
        }

        /// <summary>NeoApps' notice that an order was paid or refunded. Signed with the app's NeoApps pass; the amount must match.</summary>
        [AllowAnonymous, HttpPost(Route + "/public/payments/events")]
        public async Task<ActionResult> Events(CancellationToken ct)
        {
            var p = DataGuard.Payments;
            if (p == null || string.IsNullOrEmpty(_token)) return NotFound();
            string raw;
            using (var reader = new System.IO.StreamReader(Request.Body, Encoding.UTF8)) raw = await reader.ReadToEndAsync(ct);
            if (raw.Length > 20000) return BadRequest();
            var given = Request.Headers["X-NeoApps-Signature"].ToString();
            var expected = Convert.ToHexString(HMACSHA256.HashData(EventsKey(_token), Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
            if (given.Length != expected.Length || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(given), Encoding.ASCII.GetBytes(expected)))
                return Unauthorized(new { message = "Bad signature." });
            var e = JsonNode.Parse(raw) as JsonObject;
            var type = e?["type"]?.ToString();
            var id = e?["orderId"]?.ToString();
            // notices older than a day are refused (a captured one can't be replayed later)
            if (!long.TryParse(e?["at"]?.ToString(), out var at) || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - at) > 86400) return BadRequest(new { message = "Stale notice." });
            if (type is not ("paid" or "refunded") || string.IsNullOrEmpty(id)) return BadRequest(new { message = "Unknown notice." });
            var to = type == "paid" ? p.Paid : p.Refunded;
            if (to == null) return Ok(new { message = "No refunded state configured; nothing changed." });

            using var _ = DataGuard.RunAs(DataGuard.PaymentsCaller(HttpContext.TraceIdentifier));
            var order = LoadOrder(p, id);
            if (order == null) return NotFound(new { message = "Order not found." });
            if (string.Equals(order.GetValueOrDefault(p.Status)?.ToString(), to, StringComparison.OrdinalIgnoreCase)) return Ok(new { message = "Already done." });
            if (type == "paid")
            {
                var cents = decimal.TryParse(Convert.ToString(order.GetValueOrDefault(p.Amount), CultureInfo.InvariantCulture), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
                    ? (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero) : -1;
                if (e?["amount"]?.GetValue<long>() != cents || !string.Equals(e?["currency"]?.ToString(), p.Currency, StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"Payments: order {id} paid {e?["amount"]} {e?["currency"]} but its total is {cents} {p.Currency}; not marked paid");
                    return Ok(new { message = "Amount differs from the order; not marked paid." });
                }
            }
            var pk = DataGuard.PrimaryKeys[p.Table];
            using var c = Db.Open(_connectionString);
            using var cmd = c.CreateCommand();
            cmd.CommandText = $"UPDATE {Db.Q(p.Table)} SET {Db.Q(p.Status)} = @s WHERE {Db.Q(pk)} = @id";
            cmd.Parameters.AddWithValue("@s", to);
            cmd.Parameters.AddWithValue("@id", id);
            DataGuard.NonQuery(cmd);
            Console.WriteLine($"Payments: order {id} {type}");
            return Ok(new { message = $"Order {type}." });
        }

        /// <summary>Key for notices: derived from the app's NeoApps pass (NeoApps derives the same one).</summary>
        public static byte[] EventsKey(string pass) => SHA256.HashData(Encoding.UTF8.GetBytes("payments-events:" + pass));

        Dictionary<string, object> LoadOrder(DataGuard.PaymentsSpec p, string id)
        {
            using var _ = DataGuard.Current?.Via == "payments" ? null : DataGuard.RunAs(DataGuard.PaymentsCaller(HttpContext.TraceIdentifier));
            var pk = DataGuard.PrimaryKeys[p.Table];
            using var c = Db.Open(_connectionString);
            using var cmd = c.CreateCommand();
            cmd.CommandText = $"SELECT * FROM {Db.Q(p.Table)} WHERE {Db.Q(pk)} = @id AND {Db.Q(DataGuard.KnownColumn(p.Table, "isActive"))} = 1";
            cmd.Parameters.AddWithValue("@id", id);
            using var r = DataGuard.Apply(cmd).ExecuteReader();
            if (!r.Read()) return null;
            var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++) row[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            return row;
        }

        async Task<JsonObject> RelayStatusAsync(CancellationToken ct)
        {
            if (_relay == null) return null;
            if (_cache.Status != null && DateTime.UtcNow - _cache.At < TimeSpan.FromSeconds(60)) return _cache.Status;
            var (status, answer) = await RelayAsync(HttpMethod.Get, "/status", null, ct);
            if (status != 200) return null;
            _cache = (DateTime.UtcNow, answer);
            return answer;
        }

        async Task<(int Status, JsonObject Body)> RelayAsync(HttpMethod method, string path, JsonObject body, CancellationToken ct)
        {
            try
            {
                using var req = new HttpRequestMessage(method, _relay + path);
                req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _token);
                if (body != null) req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                using var res = await Http.SendAsync(req, ct);
                JsonObject data = null;
                try { data = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct)) as JsonObject; } catch (JsonException) { }
                return ((int)res.StatusCode, data);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                Console.WriteLine("Payments: NeoApps relay unreachable: " + ex.Message);
                return (503, null);
            }
        }
    }
}
