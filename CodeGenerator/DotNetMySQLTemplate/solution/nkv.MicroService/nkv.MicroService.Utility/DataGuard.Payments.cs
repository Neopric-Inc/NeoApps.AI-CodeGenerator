using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace nkv.MicroService.Utility
{
    /// <summary>
    /// Card payments from ui.config.json "payments" (docs/PAYMENTS.md):
    ///   "payments": {
    ///     "table": "orders", "amount": "total", "status": "order_status",
    ///     "paid": "Paid", "refunded": "Refunded",            // states set when a payment completes / is refunded in full
    ///     "payable": ["Placed"],                              // states an order can be paid in (default: any but paid/refunded)
    ///     "currency": "usd", "label": "order_number", "email": "customer_email",
    ///     "online": true, "pickup": true                      // pay by card online, and/or pay at pickup
    ///   }
    /// The app never holds a payment key: checkout pages are created by NeoApps Cloud on the owner's own Stripe account
    /// (Stripe Connect), and NeoApps tells the app when an order is paid. The amount always comes from the database.
    /// Only the payments caller may move an order to the paid / refunded states without a lifecycle transition.
    /// </summary>
    public static partial class DataGuard
    {
        public sealed class PaymentsSpec
        {
            public string Table, Amount, Status, Paid, Refunded, Currency, Label, Email;
            public HashSet<string> Payable = new(StringComparer.OrdinalIgnoreCase);
            public bool Online = true, Pickup;
        }

        static PaymentsSpec _payments;
        static bool _paymentsRead;
        public static List<string> PaymentsProblems { get; } = new();

        /// <summary>The app's payments setup, or null when ui.config.json has none (or it doesn't match the schema).</summary>
        public static PaymentsSpec Payments
        {
            get
            {
                if (_paymentsRead) return _payments;
                lock (PaymentsProblems)
                {
                    if (_paymentsRead) return _payments;
                    _payments = ReadPayments();
                    _paymentsRead = true;
                    foreach (var p in PaymentsProblems) Console.WriteLine("Payments: " + p);
                }
                return _payments;
            }
        }

        static PaymentsSpec ReadPayments()
        {
            if (Config["payments"] is not JsonObject p) return null;
            string S(string k) => p[k] is JsonValue v && v.TryGetValue<string>(out var s) && s.Trim().Length > 0 ? s.Trim() : null;
            var table = KnownTableOrNull(S("table"));
            if (table == null) { PaymentsProblems.Add($"table '{S("table")}' not found"); return null; }
            string Col(string key, bool required)
            {
                var name = S(key);
                if (name == null) { if (required) PaymentsProblems.Add($"'{key}' is required"); return null; }
                try { return KnownColumn(table, name); }
                catch (DataGuardException) { PaymentsProblems.Add($"column '{name}' ({key}) not found in {table}"); return null; }
            }
            var spec = new PaymentsSpec
            {
                Table = table, Amount = Col("amount", true), Status = Col("status", true), Label = Col("label", false), Email = Col("email", false),
                Paid = S("paid") ?? "Paid", Refunded = S("refunded"),
                Currency = (S("currency") ?? "usd").ToLowerInvariant(),
                Online = p["online"]?.GetValue<bool>() ?? true, Pickup = p["pickup"]?.GetValue<bool>() ?? false,
            };
            if (spec.Amount == null || spec.Status == null) return null;
            if (!System.Text.RegularExpressions.Regex.IsMatch(spec.Currency, "^[a-z]{3}$")) { PaymentsProblems.Add($"currency '{spec.Currency}' is not a 3-letter code"); spec.Currency = "usd"; }
            foreach (var x in p["payable"] as JsonArray ?? new JsonArray()) if (x?.ToString() is { Length: > 0 } s) spec.Payable.Add(s);
            return spec;
        }

        static string KnownTableOrNull(string name) => string.IsNullOrEmpty(name) ? null : KnownTable(name);

        /// <summary>True when an order in this state can be paid online.</summary>
        public static bool PaymentsPayable(string state)
        {
            var p = Payments;
            if (p == null) return false;
            if (string.Equals(state, p.Paid, StringComparison.OrdinalIgnoreCase) || (p.Refunded != null && string.Equals(state, p.Refunded, StringComparison.OrdinalIgnoreCase))) return false;
            return p.Payable.Count == 0 || (state != null && p.Payable.Contains(state));
        }

        /// <summary>The caller NeoApps' payment notices run as: a background caller that may set only the paid / refunded states.</summary>
        public static Caller PaymentsCaller(string correlationId = null)
        {
            if (_workspaceOwner == null)
            {
                using var c = Db.Connection(ConnectionString);
                c.Open();
                using var q = Db.Command("SELECT MIN(owner_name) FROM permissionmatrix WHERE owner_name IS NOT NULL", c);
                _workspaceOwner = q.ExecuteScalar()?.ToString();
            }
            return new Caller { User = "payments", RoleId = 1, IsSystem = true, Via = "payments", Owner = _workspaceOwner, CorrelationId = correlationId ?? Guid.NewGuid().ToString("N") };
        }

        /// <summary>A payment notice may move the payments table to its paid / refunded state from any state (lifecycles allow it).</summary>
        static bool PaymentsMayMove(Caller caller, string table, string to)
        {
            var p = Payments;
            return p != null && caller is { IsSystem: true, Via: "payments" } && string.Equals(table, p.Table, StringComparison.OrdinalIgnoreCase)
                && (string.Equals(to, p.Paid, StringComparison.OrdinalIgnoreCase) || (p.Refunded != null && string.Equals(to, p.Refunded, StringComparison.OrdinalIgnoreCase)));
        }
    }
}
