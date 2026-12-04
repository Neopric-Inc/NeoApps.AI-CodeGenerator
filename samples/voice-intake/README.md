# Voice intake

Patients answer a 40-question pre-visit intake by talking with an AI interviewer, tapping options or typing. Staff then
review the intake record it creates. Shows voice interviews (`docs/VOICE.md`) with branching: the pain, fever, breathing and
mood questions are asked only when they apply, so most people answer about 25-30 questions.

```bash
./neoapps new VoiceIntake --schema samples/voice-intake/voice-intake.sql --ui samples/voice-intake/ui.config.json
```

The 40-question interview is in `ui.config.json` under `voice.questionnaires`, so it appears in the app by itself. Admins can edit it
in **Admin > Interviews**. People with an account see **Interviews** in the menu. For the server voice, run the API with
`NVIDIA_API_KEY` set (test the key first with `scripts/test-nvidia-voice.sh`); without it, the browser's own speech is used.

The questionnaire saves answers into `patient_intakes` (name, date of birth, phone, reason, main concern, start date, pain
level, conditions, medicines, allergies, smoking, alcohol, pregnancy, contact preference). Everything else stays in the
interview for staff to read. The interviewer never gives medical advice, and it hands off to the team if someone is in
distress or asks for a person.
