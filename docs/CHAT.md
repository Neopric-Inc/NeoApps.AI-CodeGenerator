# Team chat and calls

Members of an app can message each other and make voice or video calls of up to 4 people, inside the app. No tables, screens or code to write.

```json
{ "chat": true }                    // in ui.config.json
{ "chat": { "calls": false } }      // chat only, no calls
```

## What people get

- **Chat** in the menu and a chat button with an unread count in the header.
- Direct chats and groups (up to 50 people), with a name for groups and **Add people**.
- Read receipts (✓ sent, ✓✓ read; "Read by N" in groups), typing, online dots, day separators, older messages on demand.
- People who are offline get a bell notification that opens the chat. With the tab in the background, a desktop notification (if allowed).
- **Voice call** and **Video call** buttons in any chat of up to 4 people. The others' app rings (in any tab, any screen) with **Answer**, **Video** and **Decline**. Someone who joins late presses **Join (n)**. Mute, camera on/off, leave. The chat shows "Voice call", "Call ended (3 min)" or "Missed call".
- Phones: the list and the chat are separate screens; calls use the full screen.

Who can talk to whom: everyone in the workspace. In multi-tenant apps (customer portals), people of a tenant see their own tenant's people and the platform staff, never another tenant's.

## How it works

- Messages are saved in built-in tables `chat_conversations`, `chat_members`, `chat_messages` (created on first use; don't use these names in schema.sql, or `chat` as a table name).
- Each open tab keeps one WebSocket to `/v1/api/Chat/socket` for new messages, typing, read receipts, online status and call set-up. Protocol: `Controllers/ChatController.cs`.
- Calls are WebRTC between the browsers: each person sends audio/video to each other person (fine for 4; bigger calls need a media server and aren't built in). The app's server only passes the small set-up messages, so calls don't load it.
- Live state is kept in the API process, so apps with chat run as one copy (like live rooms). NeoApps Cloud does this automatically.

## Strict networks (TURN)

Most calls connect directly. Behind strict office firewalls or some mobile networks, a TURN relay is needed. Set one of these as secret settings (cloud: `https://cloud.neoapps.ai/apps/<slug>/secrets`; never in files or chat):

- Cloudflare Realtime TURN: `CLOUDFLARE_TURN_KEY_ID` and `CLOUDFLARE_TURN_API_TOKEN`. The app asks Cloudflare for short-lived credentials; the token never reaches browsers.
- Any TURN server: `CHAT_TURN_URLS` (comma-separated, e.g. `turn:turn.example.com:3478?transport=udp,turns:turn.example.com:5349`), `CHAT_TURN_USERNAME`, `CHAT_TURN_CREDENTIAL`.

Without them, calls use public STUN servers only.

## API

All need sign-in. `GET /v1/api/Chat/status`, `GET /Chat/people`, `GET|POST /Chat/conversations` (`{userIds, title}`), `PUT /Chat/conversations/{id}` (`{title, addUserIds}`), `GET|POST /Chat/conversations/{id}/messages` (`?before=&limit=`; `{body}`, up to 4,000 characters, 30 a minute per person), `POST /Chat/conversations/{id}/read` (`{messageId}`), `GET /Chat/ice`.

Custom screens can use `src/neoapps/chat/chatClient.ts` (`useChat`, `createConversation`, `sendMessage`) and `src/neoapps/chat/calls.ts` (`startCall`, `useCall`).

## Limits

- Calls: up to 4 people (each sends to each, so upload grows with the call). No screen sharing, recording or phone numbers.
- Text messages only (no files or voice notes yet).
- Built-in screens' chat words are in English; add translations in ui.config.json `i18n.translations` if needed.
