using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;

namespace nkv.MicroService.API.Voice
{
    /// <summary>
    /// Azure Speech (Azure AI Foundry) for voice interviews: the voice over the text-to-speech REST API (streamed raw PCM),
    /// listening over the Speech SDK's continuous recognition (partial and final transcripts). Set SPEECH_KEY and SPEECH_REGION
    /// (or SPEECH_ENDPOINT) on the API; the key stays on the server.
    /// </summary>
    public static class AzureSpeech
    {
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

        static string TtsUrl(SpeechSettings s) => !string.IsNullOrWhiteSpace(s.AzureEndpoint)
            ? s.AzureEndpoint + "/tts/cognitiveservices/v1"
            : $"https://{s.AzureRegion}.tts.speech.microsoft.com/cognitiveservices/v1";

        internal static string VoicesUrl(SpeechSettings s) => !string.IsNullOrWhiteSpace(s.AzureEndpoint)
            ? s.AzureEndpoint + "/tts/cognitiveservices/voices/list"
            : $"https://{s.AzureRegion}.tts.speech.microsoft.com/cognitiveservices/voices/list";

        static string Format(int sampleRate) => sampleRate switch
        {
            8000 => "raw-8khz-16bit-mono-pcm", 16000 => "raw-16khz-16bit-mono-pcm", 24000 => "raw-24khz-16bit-mono-pcm",
            44100 => "raw-44100hz-16bit-mono-pcm", 48000 => "raw-48khz-16bit-mono-pcm", _ => "raw-22050hz-16bit-mono-pcm",
        };

        internal static string Ssml(string text, string voice, string language)
        {
            var body = SecurityElement.Escape(text);
            var lang = string.IsNullOrWhiteSpace(language) ? "en-US" : language;
            // multilingual voices speak the interview's language when told; other voices speak their own
            if (voice.Contains("Multilingual", StringComparison.OrdinalIgnoreCase)) body = $"<lang xml:lang='{lang}'>{body}</lang>";
            return $"<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='{lang}'><voice name='{SecurityElement.Escape(voice)}'>{body}</voice></speak>";
        }

        /// <summary>Speaks <paramref name="text"/>: 16-bit mono PCM chunks at <paramref name="sampleRate"/> as they arrive.</summary>
        public static async IAsyncEnumerable<byte[]> Synthesize(SpeechSettings s, string text, string voice, string language, int sampleRate,
            [EnumeratorCancellation] CancellationToken ct)
        {
            voice = string.IsNullOrWhiteSpace(voice) ? s.AzureVoice : voice;
            using var req = new HttpRequestMessage(HttpMethod.Post, TtsUrl(s)) { Content = new StringContent(Ssml(text, voice, language), Encoding.UTF8, "application/ssml+xml") };
            req.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Key", s.AzureKey);
            req.Headers.TryAddWithoutValidation("X-Microsoft-OutputFormat", Format(sampleRate));
            req.Headers.TryAddWithoutValidation("User-Agent", "NeoApps-voice");
            HttpResponseMessage res;
            try { res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct); }
            catch (HttpRequestException ex) { throw new SpeechException("The voice service couldn't be reached: " + ex.Message, ex); }
            using (res)
            {
                if (!res.IsSuccessStatusCode)
                {
                    var body = await res.Content.ReadAsStringAsync(ct);
                    throw new SpeechException($"The voice service failed: Azure answered {(int)res.StatusCode} {Explain((int)res.StatusCode)}{(body.Length > 0 ? " " + body[..Math.Min(200, body.Length)] : "")}".Trim());
                }
                using var stream = await res.Content.ReadAsStreamAsync(ct);
                var buf = new byte[8192];
                while (true)
                {
                    int n;
                    try { n = await stream.ReadAsync(buf, ct); }
                    catch (OperationCanceledException) { yield break; }
                    catch (System.IO.IOException) { yield break; }
                    if (n <= 0) yield break;
                    yield return buf.AsSpan(0, n).ToArray();
                }
            }
        }

        internal static string Explain(int status) => status switch
        {
            401 => "(the key or region is wrong: check SPEECH_KEY and SPEECH_REGION)",
            403 => "(this resource may not allow speech, or the free tier's limit is used up)",
            404 => "(the region or endpoint is wrong, or the voice isn't offered there)",
            400 => "(the voice name isn't valid)",
            429 => "(too many requests: the resource's limit was reached)",
            _ => "",
        };

        static SpeechConfig Config(SpeechSettings s, string language)
        {
            var cfg = !string.IsNullOrWhiteSpace(s.AzureEndpoint)
                ? SpeechConfig.FromEndpoint(new Uri(s.AzureEndpoint), s.AzureKey)
                : SpeechConfig.FromSubscription(s.AzureKey, s.AzureRegion);
            cfg.SpeechRecognitionLanguage = string.IsNullOrWhiteSpace(language) ? "en-US" : language;
            cfg.SetProfanity(ProfanityOption.Raw);
            // a short pause inside an answer ("about... two weeks ago") shouldn't end it
            cfg.SetProperty(PropertyId.Speech_SegmentationSilenceTimeoutMs, "800");
            return cfg;
        }

        /// <summary>Listens to 16 kHz 16-bit mono PCM from <paramref name="audio"/> until cancelled or 4 minutes pass (then the
        /// caller opens a new session). Partial and final transcripts arrive on the callbacks; a service error throws.</summary>
        public static async Task Recognize(SpeechSettings s, string language, ChannelReader<byte[]> audio,
            Action<string> onPartial, Action<string> onFinal, CancellationToken ct)
        {
            using var push = AudioInputStream.CreatePushStream(AudioStreamFormat.GetWaveFormatPCM((uint)NvidiaSpeech.MicSampleRate, 16, 1));
            using var input = AudioConfig.FromStreamInput(push);
            using var rec = new SpeechRecognizer(Config(s, language), input);
            var failed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            rec.Recognizing += (_, e) => { var t = e.Result.Text?.Trim(); if (!string.IsNullOrEmpty(t)) onPartial(t); };
            rec.Recognized += (_, e) =>
            {
                if (e.Result.Reason != ResultReason.RecognizedSpeech) return;
                var t = e.Result.Text?.Trim();
                if (!string.IsNullOrEmpty(t)) onFinal(t);
            };
            rec.Canceled += (_, e) =>
            {
                if (e.Reason == CancellationReason.Error) failed.TrySetResult($"{e.ErrorCode}: {e.ErrorDetails}");
                else failed.TrySetResult(null);
            };
            await rec.StartContinuousRecognitionAsync();
            var until = DateTime.UtcNow.AddMinutes(4);
            try
            {
                while (DateTime.UtcNow < until && !ct.IsCancellationRequested && !failed.Task.IsCompleted)
                {
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    wait.CancelAfter(TimeSpan.FromSeconds(1));
                    try { if (!await audio.WaitToReadAsync(wait.Token)) break; }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { continue; }
                    while (audio.TryRead(out var chunk)) push.Write(chunk);
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                push.Close();
                try { await rec.StopContinuousRecognitionAsync().WaitAsync(TimeSpan.FromSeconds(5)); } catch { }
            }
            if (failed.Task.IsCompleted && failed.Task.Result is { } error) throw new SpeechException("Speech recognition stopped: " + error);
            ct.ThrowIfCancellationRequested();
        }

        /// <summary>For the speech check: recognises a whole 16 kHz recording and returns what was heard.</summary>
        internal static async Task<string> RecognizeOnce(SpeechSettings s, string language, byte[] pcm16k, CancellationToken ct)
        {
            var ch = Channel.CreateUnbounded<byte[]>();
            for (var i = 0; i < pcm16k.Length; i += 3200) ch.Writer.TryWrite(pcm16k.AsSpan(i, Math.Min(3200, pcm16k.Length - i)).ToArray());
            ch.Writer.TryWrite(new byte[32000]); // 1 s of silence ends the sentence
            var heard = new List<string>();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            var got = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var run = Recognize(s, language, ch.Reader, _ => { }, t => { heard.Add(t); got.TrySetResult(); }, cts.Token);
            await Task.WhenAny(got.Task, run);
            if (run.IsFaulted) await run; // the service's error
            cts.Cancel();
            try { await run; } catch (OperationCanceledException) { }
            return string.Join(" ", heard);
        }
    }
}
