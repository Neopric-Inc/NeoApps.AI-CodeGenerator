# Native phone apps (iPhone and Android)

`./neoapps mobile <App>` (MCP: `neoapps_mobile_app`) writes the app's **native** phone app next to its web UI
(`1_<ticks>/<App>/Mobile_Output`, React Native with Expo SDK 58) and checks it. Generate the app first (`neoapps new`).

```bash
./neoapps mobile GearDesk                                  # API: the cloud address when deployed, else the local API
./neoapps mobile GearDesk --api https://geardesk.run.neoapps.ai/v1/api/ --bundle-id com.acme.geardesk
./neoapps mobile GearDesk --fast                           # type check only (seconds)
```

## What it builds

The screens come from the same `schema.json` and `ui.config.json` as the web app, through the web kit's own config logic
(`config.ts` and `types.ts` are copied in), so labels, menus, options and field types match:

- **Sign-in** with the app's username and password, and the authenticator code when two-step sign-in is on. The session
  token is kept in the phone's secure storage (Keychain / Keystore). The phone calls the API with a bearer token.
- **Tabs** from the menu: the first 4 tables the person may read, the rest and the account under **More**.
- **Lists** with search, pull to refresh and paging. **Record pages** with linked records by name and related lists
  (a team's staff). **Add / edit forms**: text, numbers, yes/no switches, option and linked-record pickers, dates,
  required fields. **Delete** with a confirmation. Buttons follow the person's permissions (`/Access/me`).
- A sleeping serverless app is waited for (502/503 retried), like the web app.

## Custom screens

`workspace/<App>/mobile-custom/` replaces `src/custom/` on every generate (example: `samples/gear-desk/mobile-custom`,
a "Due back soon" list). `index.ts` exports `extensions.screens: [{name, title, component}]`; screens with a title are
listed under More. Import the kit as `../neoapps/api` (`listRecords`, `getRecord`, `createRecord`, `putRecord`,
`deleteRecord`, `api`), `../neoapps/ui` (`Screen`, `Card`, `Button`, `Input`, `Field`), `../neoapps/theme`
(`useTheme`) and `../neoapps/AppContext` (`useApp`: tables, permissions). Only the packages in the template's
`package.json` are available.

## The check (for the AI)

`scripts/check.mjs` runs the type check, the app config, and the **Android and iPhone bundles** that a store build makes
(Metro, Hermes). It writes `check-report.json`: `ok` and every problem as `{step, file, line, column, code, message}`;
problems in custom screens also say which file to edit (`edit: workspace/<App>/mobile-custom/...`). The command exits 1
when there are problems. Loop: run, fix the files named, run again.

## Building Android on our own machines

`./neoapps mobile <App> --android apk|aab` compiles the Android app right after a clean check (`scripts/android.mjs`:
`expo prebuild`, then Gradle). It needs Java 17 and the Android SDK (`ANDROID_HOME`); NeoApps Cloud's phone-app builder
image has both (`neoapps-cloud/infra/mobile-builder`). Gradle, Kotlin and Java errors come back in `android-report.json`
in the same `{file, line, message}` form. Release builds are signed with the app's own upload key when
`ORG_GRADLE_PROJECT_NEOAPPS_UPLOAD_STORE_FILE`, `_STORE_PASSWORD`, `_KEY_ALIAS` and `_KEY_PASSWORD` are set
(`plugins/withReleaseSigning.js`); otherwise with a debug key, fine for testing only. Keep the upload key safe: Google Play
refuses updates signed with another key.

`--from-url https://<app>.run.neoapps.ai` makes the phone app from a live app (its `schema.json` and `ui.config.json`) with
no generated project, as a build server does.

## On NeoApps Cloud

Add `"mobile": true` to ui.config.json and publish. After every publish the cloud builds the Android app from the live
app (about 10 minutes, on its own builder), signed with the app's own key so each new version installs over the last.
The owner gets `cloud.neoapps.ai/apps/<slug>/phone`: a QR code, a download link to share with the team (30 days), and a
Build button. The assistant hears about it in `publish_status` and `my_apps`. Business plan; iPhone and Google Play later.

## Building for the stores

From `Mobile_Output`, with the **customer's own** Expo, Apple Developer and Google Play accounts (Apple requires apps made
with app-generation services to be submitted by the business itself):

```bash
npx eas login                 # once, in your own terminal (the website sign-in doesn't sign in the CLI)
npx eas build -p android --profile preview   # an .apk to install on a phone for testing (no Google account needed)
npx eas build -p android      # an .aab for Google Play
npx eas build -p ios          # an .ipa for TestFlight / the App Store (EAS builds on Macs; none needed locally)
npx eas submit -p android|ios
```

Store notes: digital goods and subscriptions sold inside the app need Apple / Google in-app purchases (physical goods and
services can keep Stripe); give the reviewer a demo login; push notifications for health apps must not show patient details.

## Not yet in the phone app

Dashboard cards, filters, file uploads, the AI assistant, jobs, chat and calls, voice interviews, live rooms, payments,
sharing, custom layouts and translations are web-only for now. Push notifications, Face ID and in-app purchases are next.
