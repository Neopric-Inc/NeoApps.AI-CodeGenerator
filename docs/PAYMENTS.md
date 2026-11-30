# Payments

Apps that sell (a bakery, bookings, invoices) let customers pay **by card online** and/or **at pickup**. The app owner
never handles a payment key, and the app holds none.

## For the owner

1. Publish the app with `payments` in its UI config.
2. Click **Set up payments** on the dashboard. The page opens Stripe's own form, where the owner enters their business,
   an ID check and the bank account where the money should go (about 5 minutes). Those details go to Stripe, not NeoApps.
3. Done: orders get a **Pay by card** button, storefronts can send customers to the payment page, and paid orders are
   marked paid automatically. Payouts, refunds and disputes are in the owner's own Stripe Dashboard.

NeoApps keeps 1% of each card payment (on top of Stripe's card fee). Pay at pickup has no fee.

## ui.config.json

```json
"payments": {
  "table": "orders", "amount": "total", "status": "order_status",
  "paid": "Paid", "refunded": "Refunded", "payable": ["Placed"],
  "currency": "usd", "label": "order_number", "email": "customer_email",
  "online": true, "pickup": true
}
```

- `amount`: the order's total column (DECIMAL in the currency's main unit). The server always charges what is in the
  database, never an amount from the browser.
- `paid` / `refunded`: values of the status column set when a payment completes or is refunded in full. Only NeoApps'
  payment notice can set them (lifecycles allow it; staff can't mark an order paid by hand unless a transition says so).
- `payable`: statuses an order can be paid in (default: any but paid / refunded).
- `online` / `pickup`: what customers may do. Until the owner has connected, online payment is off and pickup still works.

## Storefronts (custom screens)

```tsx
import { publicApi } from "../neoapps/api";
import { startCheckout, usePayments } from "../neoapps/payments";

const pay = usePayments();                                     // { online, pickup, testMode }
const { id } = await publicApi("POST", "orders", { customer_name, total, order_status: "Placed" });
if (pay?.online) await startCheckout(id);                      // to the card payment page; back to /pay/done
```

Compute the total on the server side when it matters (e.g. a custom endpoint, or a validation that checks it against the
order lines); the payment always uses the stored total.

## How it works

- NeoApps Cloud is a Stripe Connect platform. Each owner's account is their own (full Stripe Dashboard; they are the
  seller). Checkout pages are created on the owner's account with NeoApps' 1% as the application fee.
- The app talks to NeoApps with its existing NeoApps pass (the one used for email): `GET relay/payments/status`,
  `POST relay/payments/checkout`. NeoApps receives Stripe's events and sends the app a signed notice
  (`POST /v1/api/public/payments/events`, HMAC of the body with a key derived from the pass, refused after a day).
  The app checks the amount and currency against the order before marking it paid.
- App API: `GET public/payments/status`, `POST public/payments/checkout {id}`, `POST payments/checkout {id}` (members),
  `GET payments/setup` (administrators).
- Without NeoApps Cloud (self-hosted), only pay at pickup works.
