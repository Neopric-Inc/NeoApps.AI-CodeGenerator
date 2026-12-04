#!/usr/bin/env bash
# Checks that an NVIDIA key works for voice interviews: text-to-speech (Magpie) and streaming speech-to-text (Nemotron ASR),
# and how fast each is. Asks for the key without showing it (or uses NVIDIA_API_KEY). Saves nvidia-voice-sample.wav here.
set -euo pipefail
if [ -z "${NVIDIA_API_KEY:-}" ]; then read -rsp "NVIDIA API key (hidden): " NVIDIA_API_KEY; echo; fi
TTS_ID="${VOICE_TTS_FUNCTION_ID:-877104f7-e885-42b9-8de8-f6e4c6303969}"
ASR_ID="${VOICE_ASR_FUNCTION_ID:-bb0837de-8c7b-481f-9ec8-ef5663e9c1fa}"
SERVER="grpc.nvcf.nvidia.com:443"
OUT="$PWD"; W="$(mktemp -d)"; trap 'rm -rf "$W"' EXIT; cd "$W"
now() { python3 -c 'import time;print(time.time())'; }
echo "== Setting up the NVIDIA speech client (temporary folder)"
python3 -m venv venv && . venv/bin/activate
pip install -q -U nvidia-riva-client >/dev/null
git clone -q --depth 1 https://github.com/nvidia-riva/python-clients.git
auth=(--server "$SERVER" --use-ssl --metadata authorization "Bearer $NVIDIA_API_KEY")
echo; echo "== 1. Voices (first 15)"
python python-clients/scripts/tts/talk.py "${auth[@]}" --metadata function-id "$TTS_ID" --list-voices 2>&1 | head -15
echo; echo "== 2. Text-to-speech"
s=$(now)
python python-clients/scripts/tts/talk.py "${auth[@]}" --metadata function-id "$TTS_ID" --language-code en-US \
  --text "Thanks for sharing that. I know it can be hard to talk about. Can you tell me when the pain started?" \
  --output reply.wav >/dev/null 2>tts.err || { echo "FAILED:"; tail -5 tts.err; exit 1; }
e=$(now); echo "OK in $(python3 -c "print(round($e-$s,2))") s"; cp reply.wav "$OUT/nvidia-voice-sample.wav"; echo "Saved $OUT/nvidia-voice-sample.wav"
echo; echo "== 3. Streaming speech-to-text"
s=$(now)
python python-clients/scripts/asr/transcribe_file.py "${auth[@]}" --metadata function-id "$ASR_ID" \
  --language-code en-US --input-file reply.wav 2>asr.err | tail -3 || { echo "FAILED:"; tail -5 asr.err; exit 1; }
e=$(now); echo "Took $(python3 -c "print(round($e-$s,2))") s"
echo; echo "Done. The output contains no key."
