using System;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using Nvidia.Riva;
using Nvidia.Riva.Asr;
using Nvidia.Riva.Tts;

namespace nkv.MicroService.API.Voice
{
    /// <summary>
    /// Admin > Interviews > Test voice service (GET /v1/api/Voice/speech-check): runs the speech calls from where the app runs
    /// and reports each step, so a hosted app's connection to NVIDIA can be checked without a terminal. Tries the ways the app
    /// can call (streaming and one-shot voice; tuned and plain connections; the NeoApps Cloud relay) and never shows the key.
    /// </summary>
    public static class SpeechCheck
    {
        const string Phrase = "Thanks for sharing that. Can you tell me when it happened?";

        static string Detail(Exception ex)
        {
            if (ex is RpcException r) return $"{r.StatusCode}: {NvidiaSpeech.Reason(r)}";
            var inner = ex; var parts = new System.Collections.Generic.List<string>();
            while (inner != null && parts.Count < 4) { parts.Add($"{inner.GetType().Name}: {inner.Message}"); inner = inner.InnerException; }
            return string.Join(" -> ", parts);
        }

        static async Task<JsonObject> Step(string name, string what, Func<Task<string>> run)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                var result = await run();
                return new JsonObject { ["step"] = name, ["what"] = what, ["ok"] = true, ["ms"] = sw.ElapsedMilliseconds, ["result"] = result };
            }
            catch (Exception ex)
            {
                return new JsonObject { ["step"] = name, ["what"] = what, ["ok"] = false, ["ms"] = sw.ElapsedMilliseconds, ["error"] = Detail(ex) };
            }
        }

        public static async Task<JsonObject> RunAsync(NvidiaSpeech sp, CancellationToken ct)
        {
            var s = sp.Settings;
            var key = s.ApiKey;
            var steps = new JsonArray();
            var report = new JsonObject
            {
                ["mode"] = s.Mode ?? "browser",
                ["provider"] = s.Provider,
                ["server"] = s.Server,
                ["keySource"] = s.KeySource,
                ["keyPresent"] = !string.IsNullOrWhiteSpace(key),
                ["keyEnding"] = key is { Length: > 8 } ? key[^4..] : null,
                ["keyLooksLikeNvidia"] = key?.StartsWith("nvapi-", StringComparison.Ordinal) == true,
                ["relay"] = s.RelayUrl is { } ru && Uri.TryCreate(ru, UriKind.Absolute, out var u) ? u.Host : null,
                ["asrFunctionId"] = s.AsrFunctionId, ["ttsFunctionId"] = s.TtsFunctionId,
                ["steps"] = steps,
            };
            var address = sp.Address();
            byte[] audio = null;

            if (s.Provider == "azure")
            {
                report["server"] = !string.IsNullOrWhiteSpace(s.AzureEndpoint) ? s.AzureEndpoint : $"Azure Speech ({s.AzureRegion})";
                report["keySource"] = "SPEECH_KEY";
                report["keyPresent"] = !string.IsNullOrWhiteSpace(s.AzureKey);
                report["keyEnding"] = s.AzureKey is { Length: > 8 } ak ? ak[^4..] : null;
                report["keyLooksLikeNvidia"] = null;
                report["voice"] = s.AzureVoice;
                steps.Add(await Step("azure-key", "Azure Speech accepts the key (lists the voices)", async () =>
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    using var req = new HttpRequestMessage(HttpMethod.Get, AzureSpeech.VoicesUrl(s));
                    req.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Key", s.AzureKey);
                    using var res = await http.SendAsync(req, ct);
                    var body = await res.Content.ReadAsStringAsync(ct);
                    if (!res.IsSuccessStatusCode) throw new Exception($"Azure answered {(int)res.StatusCode} {AzureSpeech.Explain((int)res.StatusCode)}");
                    var voices = JsonNode.Parse(body) as JsonArray;
                    var has = voices?.Any(v => v?["ShortName"]?.GetValue<string>() == s.AzureVoice) == true;
                    return $"{voices?.Count ?? 0} voices; {s.AzureVoice} {(has ? "is available" : "is NOT offered in this region: set AZURE_VOICE")}";
                }));
                steps.Add(await Step("azure-voice", "Voice (text-to-speech)", async () =>
                {
                    var buf = new System.IO.MemoryStream();
                    await foreach (var chunk in AzureSpeech.Synthesize(s, Phrase, s.AzureVoice, s.Language, 16000, ct)) buf.Write(chunk);
                    audio = buf.ToArray();
                    return $"{audio.Length / 1024} KB of audio";
                }));
                steps.Add(await Step("azure-listen", "Speech-to-text (streaming)", async () =>
                {
                    var heard = await AzureSpeech.RecognizeOnce(s, s.Language, audio ?? new byte[32000], ct);
                    return string.IsNullOrEmpty(heard) ? "connected; nothing recognised (no voice audio to send)" : $"heard \"{heard}\"";
                }));
                report["verdict"] = steps.All(x => x?["ok"]?.GetValue<bool>() == true)
                    ? "Azure Speech works from this server: interviews use its voice and listening."
                    : "Azure Speech didn't work from this server: see the failed step (key, region, voice or the resource's limits).";
                return report;
            }

            // 1. can this server reach NVIDIA's gateway over HTTP/2 at all?
            steps.Add(await Step("reach", "Open an HTTP/2 connection to the speech server", async () =>
            {
                using var http = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(8) }) { Timeout = TimeSpan.FromSeconds(12) };
                using var req = new HttpRequestMessage(HttpMethod.Get, address) { Version = new Version(2, 0), VersionPolicy = HttpVersionPolicy.RequestVersionExact };
                using var res = await http.SendAsync(req, ct);
                return $"HTTP/{res.Version} answered {(int)res.StatusCode} (any answer means the connection works)";
            }));

            // 2. direct calls with the app's key (also when the app uses the relay, to see whether the key would work)
            if (!string.IsNullOrWhiteSpace(key) || !address.Contains("nvcf.nvidia.com", StringComparison.OrdinalIgnoreCase))
            {
                steps.Add(await Step("voice-streaming", "Voice, streaming call (what interviews use first)", async () =>
                {
                    using var ch = TunedChannel(address);
                    var client = new RivaSpeechSynthesis.RivaSpeechSynthesisClient(ch);
                    using var call = client.SynthesizeOnline(s.Headers(s.TtsFunctionId), DateTime.UtcNow.AddSeconds(30), ct);
                    await call.RequestStream.WriteAsync(Request(s), ct);
                    await call.RequestStream.CompleteAsync();
                    var bytes = 0; var buf = new System.IO.MemoryStream();
                    while (await call.ResponseStream.MoveNext(ct)) { var a = call.ResponseStream.Current.Audio; bytes += a.Length; a.WriteTo(buf); }
                    audio ??= buf.ToArray();
                    return $"{bytes / 1024} KB of audio";
                }));
                steps.Add(await Step("voice-oneshot", "Voice, one-shot call on a plain connection (like NVIDIA's Python sample)", async () =>
                {
                    var a = await sp.UnaryVoice(Phrase, s.DefaultVoice, null, plain: true, ct);
                    audio ??= a;
                    return $"{a.Length / 1024} KB of audio";
                }));
                var pcm = audio ?? new byte[NvidiaSpeech.VoiceSampleRate * 2]; // 1 s of silence when no voice came back
                steps.Add(await Step("listen-tuned", "Speech-to-text, streaming, tuned connection (what interviews use first)", () => Listen(s, address, pcm, plain: false, ct)));
                steps.Add(await Step("listen-plain", "Speech-to-text, streaming, plain connection (the retry)", () => Listen(s, address, pcm, plain: true, ct)));
            }

            // 3. the NeoApps Cloud relay (apps on the demo AI)
            if (s.RelayUrl != null && !string.IsNullOrWhiteSpace(s.RelayToken))
            {
                steps.Add(await Step("relay-voice", "Voice through NeoApps Cloud's relay", async () =>
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
                    using var req = new HttpRequestMessage(HttpMethod.Post, s.RelayUrl + "/tts")
                    {
                        Content = new StringContent(new JsonObject { ["text"] = Phrase, ["language"] = s.Language, ["sampleRate"] = NvidiaSpeech.VoiceSampleRate }.ToJsonString(), Encoding.UTF8, "application/json"),
                    };
                    req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", s.RelayToken);
                    using var res = await http.SendAsync(req, ct);
                    var body = await res.Content.ReadAsByteArrayAsync(ct);
                    if (!res.IsSuccessStatusCode)
                    {
                        string msg; try { msg = JsonNode.Parse(body)?["error"]?["message"]?.GetValue<string>(); } catch { msg = null; }
                        throw new Exception($"HTTP {(int)res.StatusCode}: {msg ?? Encoding.UTF8.GetString(body, 0, Math.Min(300, body.Length))}");
                    }
                    audio ??= body;
                    return $"{body.Length / 1024} KB of audio";
                }));
                var pcm16 = To16k(audio ?? new byte[NvidiaSpeech.VoiceSampleRate * 2]);
                steps.Add(await Step("relay-listen", "Speech-to-text through NeoApps Cloud's relay", async () =>
                {
                    var url = new UriBuilder(s.RelayUrl + "/asr") { Query = "language=" + Uri.EscapeDataString(s.Language) };
                    url.Scheme = url.Scheme == "https" ? "wss" : "ws";
                    using var ws = new ClientWebSocket();
                    ws.Options.SetRequestHeader("Authorization", "Bearer " + s.RelayToken);
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(20));
                    await ws.ConnectAsync(url.Uri, cts.Token);
                    for (var i = 0; i < pcm16.Length; i += 3200) await ws.SendAsync(pcm16.AsMemory(i, Math.Min(3200, pcm16.Length - i)), WebSocketMessageType.Binary, true, cts.Token);
                    await ws.SendAsync(new byte[32000], WebSocketMessageType.Binary, true, cts.Token); // 1 s of silence to end the sentence
                    var buf = new byte[16 * 1024]; string heard = null;
                    try
                    {
                        while (ws.State == WebSocketState.Open)
                        {
                            var r = await ws.ReceiveAsync(buf, cts.Token);
                            if (r.MessageType == WebSocketMessageType.Close) break;
                            var m = JsonNode.Parse(Encoding.UTF8.GetString(buf, 0, r.Count));
                            if (m?["error"]?.GetValue<string>() is { } err) throw new Exception(err);
                            if (m?["final"]?.GetValue<bool>() == true) { heard = m["text"]?.GetValue<string>(); break; }
                        }
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                    try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); } catch { }
                    return heard != null ? $"heard \"{heard}\"" : "connected, but nothing was heard in 20 s";
                }));
            }

            report["verdict"] = Verdict(report, steps);
            return report;
        }

        static SynthesizeSpeechRequest Request(SpeechSettings s) => new()
        {
            Text = Phrase, LanguageCode = s.Language, Encoding = AudioEncoding.LinearPcm, SampleRateHz = NvidiaSpeech.VoiceSampleRate, VoiceName = s.DefaultVoice ?? "",
        };

        static GrpcChannel TunedChannel(string address) => GrpcChannel.ForAddress(address, new GrpcChannelOptions
        {
            HttpHandler = new SocketsHttpHandler
            {
                EnableMultipleHttp2Connections = true,
                KeepAlivePingDelay = TimeSpan.FromSeconds(20), KeepAlivePingTimeout = TimeSpan.FromSeconds(10),
                KeepAlivePingPolicy = HttpKeepAlivePingPolicy.WithActiveRequests, ConnectTimeout = TimeSpan.FromSeconds(10),
            },
            DisposeHttpClient = true,
        });

        static async Task<string> Listen(SpeechSettings s, string address, byte[] pcm22k, bool plain, CancellationToken ct)
        {
            using var ch = plain
                ? GrpcChannel.ForAddress(address, new GrpcChannelOptions { HttpHandler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10) }, DisposeHttpClient = true })
                : TunedChannel(address);
            var client = new RivaSpeechRecognition.RivaSpeechRecognitionClient(ch);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(20));
            using var call = client.StreamingRecognize(s.Headers(s.AsrFunctionId), cancellationToken: cts.Token);
            await call.RequestStream.WriteAsync(new StreamingRecognizeRequest
            {
                StreamingConfig = new StreamingRecognitionConfig
                {
                    InterimResults = true,
                    Config = new RecognitionConfig { Encoding = AudioEncoding.LinearPcm, SampleRateHertz = NvidiaSpeech.VoiceSampleRate, LanguageCode = s.Language, MaxAlternatives = 1, AudioChannelCount = 1, EnableAutomaticPunctuation = true },
                },
            }, cts.Token);
            for (var i = 0; i < pcm22k.Length; i += 8820)
                await call.RequestStream.WriteAsync(new StreamingRecognizeRequest { AudioContent = ByteString.CopyFrom(pcm22k, i, Math.Min(8820, pcm22k.Length - i)) }, cts.Token);
            await call.RequestStream.WriteAsync(new StreamingRecognizeRequest { AudioContent = ByteString.CopyFrom(new byte[NvidiaSpeech.VoiceSampleRate * 2]) }, cts.Token);
            await call.RequestStream.CompleteAsync();
            string heard = null;
            while (await call.ResponseStream.MoveNext(cts.Token))
                foreach (var r in call.ResponseStream.Current.Results)
                    if (r.IsFinal && r.Alternatives.Count > 0) heard = ((heard ?? "") + " " + r.Alternatives[0].Transcript).Trim();
            return heard != null ? $"heard \"{heard}\"" : "connected; nothing recognised (no voice audio to send)";
        }

        /// <summary>22.05 kHz 16-bit mono to 16 kHz (linear), for the relay's speech-to-text.</summary>
        static byte[] To16k(byte[] pcm)
        {
            var n = pcm.Length / 2; var m = (int)(n * 16000L / NvidiaSpeech.VoiceSampleRate);
            var outp = new byte[m * 2];
            for (var i = 0; i < m; i++)
            {
                var x = i * (double)NvidiaSpeech.VoiceSampleRate / 16000; var j = (int)x; var f = x - j;
                short a = BitConverter.ToInt16(pcm, Math.Min(j, n - 1) * 2), b = BitConverter.ToInt16(pcm, Math.Min(j + 1, n - 1) * 2);
                BitConverter.TryWriteBytes(outp.AsSpan(i * 2), (short)(a + (b - a) * f));
            }
            return outp;
        }

        static string Verdict(JsonObject r, JsonArray steps)
        {
            bool Ok(string name) => steps.Any(x => x?["step"]?.GetValue<string>() == name && x["ok"]?.GetValue<bool>() == true);
            bool Ran(string name) => steps.Any(x => x?["step"]?.GetValue<string>() == name);
            var mode = r["mode"]?.GetValue<string>();
            var lines = new System.Collections.Generic.List<string>();
            if (mode == "relay")
                lines.Add(r["keyPresent"]?.GetValue<bool>() == true
                    ? "This app has an NVIDIA key but uses NeoApps Cloud's relay."
                    : "This app isn't using an NVIDIA key of its own: NVIDIA_API_KEY isn't set in the running app, so speech goes through NeoApps Cloud's relay.");
            if (mode == "browser") lines.Add("Server speech is off for this app (no NVIDIA key and no relay), so interviews use the browser's speech.");
            if (Ran("reach") && !Ok("reach")) lines.Add("This server can't open an HTTP/2 connection to NVIDIA's speech server: a network or firewall problem where the app runs.");
            if (Ran("voice-streaming"))
            {
                if (Ok("voice-streaming") && Ok("listen-tuned")) lines.Add("Direct calls to NVIDIA with this app's key work.");
                else if (Ok("voice-oneshot") || Ok("listen-plain")) lines.Add("Direct calls work the other way (plain connection or one-shot voice); the app now switches to that by itself.");
                else if (Ok("reach")) lines.Add("NVIDIA's server is reachable but rejects every call with this key: check the key on build.nvidia.com (speech access, credits) and the model ids.");
                if (r["keyPresent"]?.GetValue<bool>() == true && r["keyLooksLikeNvidia"]?.GetValue<bool>() != true) lines.Add("The key doesn't start with \"nvapi-\": it may not be an NVIDIA key.");
            }
            if (Ran("relay-voice"))
                lines.Add(Ok("relay-voice") && Ok("relay-listen") ? "NeoApps Cloud's relay works." : "NeoApps Cloud's relay fails to reach NVIDIA (a NeoApps platform problem, not this app's).");
            return string.Join(" ", lines);
        }
    }
}
