# Voice interviews

Every generated app can run structured interviews by voice. An admin designs a questionnaire in the app. A member presses
**Start talking** and an AI interviewer asks each question out loud while the screen shows it with its options. The person
answers by talking, tapping or typing. Answers are saved as they're given, and on submit they can become a record in an app
table. Admins watch interviews live and review them. Nothing to configure, and no code.

## How it works

```
Browser (mic + speaker) ⇄ WebSocket ⇄ app API ── speech-to-text, streaming (NVIDIA Nemotron ASR, gRPC)
                                          ├── interview engine: order, branching, answer checks, saving
                                          ├── AI: understands the answer, writes a short, kind reply
                                          └── voice, streaming (NVIDIA Magpie TTS, gRPC)
```

- **Full duplex.** The server keeps listening while the interviewer talks. When the person starts speaking, the voice stops
  at once (barge-in) and the interviewer responds to what they said.
- **The engine runs the questionnaire, not the AI.** It decides the order, the "only ask if" branches, required questions and
  answer types, and it checks every value before saving. The AI only interprets what was said: the answer, a clarifying
  question, the person asking "why do you ask?", skip, repeat, go back, pause, stop, or a handoff. It also writes a short reply
  and picks up answers given in passing ("I'm 45 and I smoke" fills both questions). One AI call per turn.
- **Screen and voice together.** The current question shows with the right input: option buttons, yes/no, a 0-10 scale,
  a number with its unit, a date or text. Tapping an answer interrupts the voice and moves on. The answers list on the side
  can be edited at any time. Changing an earlier answer removes answers to questions that no longer apply.
- **Without a speech service**, the screen uses the browser's own speech recognition and voice. **Without an AI key**, spoken
  and typed answers are matched to the question directly, with no follow-up questions.
- **Echo and getting stuck.** Anything heard that is just the interviewer's own words (browser listening has no echo
  cancellation for the interviewer's voice) is ignored. After two answers it can't understand for the same question, the
  interviewer stops asking again aloud and the screen asks the person to tap or type instead.
- **Languages.** The interviewer's own lines (greeting, acknowledgements, "Is it A, B or C?", the answer checks) are in
  English, French, Spanish, Portuguese or German following the questionnaire's `language`; the AI's replies follow it too.
- **Handoff.** If someone is in distress, describes an emergency or asks for a person, the interview stops, the session is
  flagged **Asked for a person** and they're told the team will follow up (and to contact emergency services if it's urgent).

## Using it

1. **Admin > Interviews > New questionnaire.** Set the name and purpose, a greeting (say it's an AI and what's saved), how the
   interviewer should speak (tone and empathy), and the closing words. Then add questions: wording, answer type, options,
   required, "why we ask" (shown, and used when someone asks), and **Only ask if** (another question's answer). To create a
   record on submit, pick **Save answers as a record in** and map each question to a field.
2. **Or put it in the app plan:** questionnaires in ui.config.json `"voice": {"questionnaires": [...]}` (format below) appear
   in the app by themselves, so an AI assistant building the app over the connector delivers the interview too.
   - Plan changes update them, unless an admin has edited the questionnaire in the app since; then the app's version is kept.
   - `./neoapps preview` (and the connector's save) checks them.
   - **Import / export JSON** in the editor does the same by hand.
3. **Publish.** Members then see **Interviews** in the menu.
4. **Interviews taken** lists every session, with a **Live** marker while one is running. Open one to see the answers, what
   was actually said, how each answer was given (voice, tap, typed, edit, skip), unsure answers, and the conversation. Mark it
   reviewed, or needing follow-up with a note.

Who can do what: admins design questionnaires and see every interview (in multi-tenant apps, their own tenant's). Members
take published questionnaires and see their own interviews. The record created on submit is written as the person, so their
permissions, validations, numbering and audit apply. `"voice": false` in ui.config.json turns the feature off.

## Speech settings (API environment)

Two providers: **Azure Speech** (Azure AI Foundry) when `SPEECH_KEY` is set, otherwise **NVIDIA**.

| Variable | Default | |
|---|---|---|
| `SPEECH_KEY` + `SPEECH_REGION` | | Azure Speech: a Speech (or Foundry) resource's key and region, e.g. `eastus`. Used first when set |
| `SPEECH_ENDPOINT` | | the resource's own endpoint (`https://NAME.cognitiveservices.azure.com`) instead of the region |
| `AZURE_VOICE` | `en-US-AvaMultilingualNeural` | Azure voice; the multilingual default also speaks French, Spanish and others. An HD voice: `en-US-Ava:DragonHDLatestNeural` |
| `NVIDIA_API_KEY` | the AI key when the AI runs on NVIDIA's API | key for NVIDIA's hosted speech (build.nvidia.com) |
| `VOICE_SPEECH` | Azure when its key is set, else `nvidia` | `azure`, `nvidia`, or `off` (the browser's speech) |
| `VOICE_SPEECH_SERVER` | `https://grpc.nvcf.nvidia.com` | a self-hosted Riva/NIM: `http://host:50051` (no key needed) |
| `VOICE_ASR_FUNCTION_ID` | nemotron-asr-streaming | hosted speech-to-text model |
| `VOICE_TTS_FUNCTION_ID` | magpie-tts-multilingual | hosted voice model |
| `VOICE_LANGUAGE` | `en-US` | default language; each questionnaire can set its own (`"language": "es-ES"`) |
| `VOICE_ASR_LANGUAGES` | `en` | languages the server's speech-to-text handles; other interviews listen with the browser |
| `VOICE_RELAY_URL` / `VOICE_RELAY_TOKEN` | from the demo AI settings | NeoApps Cloud: speech through the platform, which holds the key |
| `VOICE_NAME` | `Magpie-Multilingual.EN-US.Aria` | default voice; per questionnaire in the editor (e.g. `...Aria.Calm`) |
| `AI_VOICE_MODEL` | the assistant's model | model that interprets answers; a fast one keeps replies quick |

**On NeoApps Cloud** every app uses the platform's speech (Azure Speech) automatically: real voices, no key and no setup.
It signs in to the platform's speech relay with the app's own pass (the one it already has for notification emails), so no
speech key ever reaches the app. An app's own `SPEECH_KEY` + `SPEECH_REGION` take its speech off the platform;
`VOICE_SPEECH=nvidia` uses the app's own NVIDIA key instead. Each account gets a monthly allowance of platform speech (set by the platform; 120 minutes by default),
after which interviews carry on with the browser's speech until next month or until the owner adds their own Azure key.
To keep costs down, listening sends Azure only the stretches where someone is talking (with a short lead-in and tail), so
quiet time while the interviewer talks or the person thinks isn't billed; talking over the interviewer still works. If speech fails (for example, the daily demo allowance is used
up), the interview switches to the browser's speech and carries on. The browser's speech picks its most natural voice
(Edge "Natural", Apple "Premium" or "Enhanced", Google online voices). Chrome's speech-to-text sends audio to Google.
`Voice/SpeechRelay.cs` is the relay; any app can serve it to others behind its own access checks.

Keys are secret settings: never put them in files or chat. NVIDIA's hosted endpoints are a free trial service for evaluation.
For production, use a paid NVIDIA plan or a self-hosted Riva. NVIDIA's hosted gateway ties each connection to the
first model used on it, so the voice keeps its own connection and every speech-to-text stream opens a new one. `nemotron-asr-streaming` is English only. To check a key, run
the speech test script (`scripts/test-nvidia-voice.sh`).

**Azure Speech** listens in every language it supports (the interview's `language`), so French or Spanish interviews also
listen on the server. Create a Speech resource (free tier F0: 5 hours of listening and 0.5M characters of voice a month), then set
`SPEECH_KEY` and `SPEECH_REGION` as secret settings. Use it when NVIDIA's hosted service isn't reachable from where the app runs:
NVIDIA's gateway refuses connections from some cloud hosts (Admin > Interviews > Test voice service shows it as every call
failing in a fraction of a second). Questionnaire voices written for NVIDIA fall back to `AZURE_VOICE`.

Expect about 1-1.5 seconds from the end of someone's sentence to the start of the reply: end-of-speech detection, one AI call,
and the first audio of the voice, which streams while the rest is made.

## When speech doesn't work

**Admin > Interviews > Test voice service** runs every speech call from the app's own server and reports each step (`GET /v1/api/Voice/speech-check`, admins). It shows:

- **Mode**: `direct` (the app's own NVIDIA key), `relay` (NeoApps Cloud's relay, for apps on the demo AI) or `browser`. `relay` with "Key: none" means `NVIDIA_API_KEY` isn't set in the running app.
- Whether the server can open an HTTP/2 connection to NVIDIA at all (network or firewall).
- Voice and speech-to-text, each tried two ways: streaming on the tuned connection the app uses first, and the fallbacks (a one-shot voice call and a plain connection, like NVIDIA's Python sample).
- The relay's voice and speech-to-text, when the app uses it.
- A plain-language verdict, and **Copy report** to send it to support. The key is never shown, only its last 4 characters.

The app falls back by itself: when the streaming voice fails before any audio, it uses the one-shot call on a plain connection; when speech-to-text fails, it retries on a plain connection. Once a fallback works, the app keeps using it until it restarts.

## Privacy

Audio goes to the speech service and is not stored. The app keeps the transcript and the answers. The greeting should say
that it's an AI, what's saved, and that people can skip questions or stop. The interviewer is told never to diagnose, judge or
give medical, legal or financial advice. Answers and any summary are for a person to review.

## Questionnaire JSON

```json
{
  "name": "Pre-visit intake", "purpose": "...", "intro": "...", "tone": "...", "closing": "...",
  "voice": "Magpie-Multilingual.EN-US.Aria.Calm", "language": "en-US", "targetTable": "patient_intakes", "who": "members", "published": true,
  "questions": [
    { "code": "main_symptom", "prompt": "Which of these best describes your main concern?", "kind": "choice",
      "options": ["Pain", "Fever or infection", "Something else"], "targetColumn": "main_symptom" },
    { "code": "pain_level", "prompt": "How bad is the pain right now?", "kind": "scale", "min": 0, "max": 10,
      "askIf": { "q": "main_symptom", "eq": "Pain" }, "help": "0 means no pain.", "targetColumn": "pain_level" }
  ]
}
```

- `kind`: `text`, `number` (`min`, `max`, `unit`), `yesno`, `choice` and `multi` (`options`), `scale` (`min`, `max`), `date`.
- `required` defaults to true.
- `askIf` refers to an earlier question's `code`, using `eq`, `ne`, `in` (a list), `gte`, `lte`, `gt`, `lt` or
  `answered: true`. Combine with `{"all": [...]}` or `{"any": [...]}`.
- Up to 200 questions.

A full 40-question example with branching is in `samples/voice-intake/ui.config.json` under `voice.questionnaires`.

## API

`GET /v1/api/Voice/status`. Questionnaires: `GET|POST /Voice/questionnaires`, `GET|PUT|DELETE /Voice/questionnaires/{id}`.
Sessions: `POST /Voice/sessions {questionnaireId}` (resumes an unfinished one), `GET /Voice/sessions`, `GET /Voice/sessions/{id}`
(answers, missing, transcript), `PUT /Voice/sessions/{id}/answers/{questionId} {value}` or `{skip: true}`,
`POST /Voice/sessions/{id}/submit`, `POST /Voice/sessions/{id}/review {status, note}`.

WebSockets: `/Voice/sessions/{id}/talk` (the interview) and `/Voice/sessions/{id}/watch` (admins, live). The message protocol
is described at the top of `Controllers/VoiceController.cs`. Built-in tables (created on first use, kept out of generated
screens): `voice_questionnaires`, `voice_questions`, `voice_sessions`, `voice_answers`, `voice_turns`.
