# Single sign-on (SSO)

Every generated app can let people sign in with their work account: Microsoft Entra ID, Google Workspace, Okta, Auth0,
Keycloak or any OpenID Connect provider. It is built in and needs no code: an administrator sets it up in **Admin > Sign-in**.

## Setup (admin)

1. Admin > Sign-in, pick the provider, copy the **sign-in address** (`<app>/v1/api/public/sso/callback`).
2. In the provider, create a web application, add that address as its redirect URI, create a client secret.
3. Paste the **issuer** (Entra: `https://login.microsoftonline.com/<tenant id>/v2.0`; Google: `https://accounts.google.com`;
   Okta: `https://<org>.okta.com`), **client ID** and **client secret**, then **Save and turn on**. The app reads the
   provider's `/.well-known/openid-configuration` before saving. The secret is stored encrypted (AES-GCM, key derived from
   `AppSettings:Secret`) and never returned.

Optional: **allowed email domains**, a **role for people signing in for the first time** (none = they must already be a
member or invited; never Admin), and **single sign-on only** (hides the password form; administrators keep their password
as the break-glass way in; the password and emailed-code sign-ins refuse everyone else with 403).

## How a sign-in works

Authorization code flow with PKCE. `GET /v1/api/public/sso/start?callback=&ui=&returnTo=` keeps state, nonce and the code
verifier in a 10-minute encrypted `neoapps_sso` cookie (SameSite=Lax) and redirects to the provider. The provider returns to
`/public/sso/callback`; the app exchanges the code, validates the ID token (signature from the provider's keys, issuer,
audience, lifetime, nonce) and finds the member: by the provider's subject (`sso_identities`), else by their verified sign-in
email (`user_emails`, then linked), else creates one with the default role. Deactivated members are refused. The usual
session cookie is set and the browser returns to the page it came from. Errors come back as `?sso_error=` on the sign-in page.

`callback` and `ui` must be this API's own host, `Notifications:AppUrl`, `Cors:AllowedOrigins`, or localhost in
Development, so codes and sessions never go to another site. An `email_verified: false` claim means no email is used.

## APIs and tables

`GET /public/sso` (button label, SSO only) · `GET|PUT /Access/sso` (platform admins) ·
`DELETE /Access/members/{id}/sso` (forget a member's provider link). Tables `sso_settings` (one row) and
`sso_identities` (built-in names). Sign-ins and settings changes are written to the API log (category `SingleSignOn`).

Test: `python3 scripts/sso-test.py --api http://127.0.0.1:<port> --password <admin password>` runs a stand-in provider and
checks 17 cases (created, linked, domain, unverified email, tampered state, wrong nonce, foreign callback, SSO only,
deactivated member). Coming next: SAML 2.0 and SCIM 2.0 (see the plan).
