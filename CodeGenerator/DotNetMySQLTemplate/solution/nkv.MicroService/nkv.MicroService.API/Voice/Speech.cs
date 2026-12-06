using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.Configuration;
using Nvidia.Riva;
using Nvidia.Riva.Asr;
using Nvidia.Riva.Tts;

namespace nkv.MicroService.API.Voice
{
    /// <summary>
    /// Speech for voice interviews: streaming speech-to-text and text-to-speech on Azure Speech (Azure AI Foundry) or NVIDIA
    /// Riva (hosted on build.nvidia.com, or a self-hosted Riva/NIM). Keys stay on the server.
    ///   SPEECH_KEY + SPEECH_REGION  Azure Speech (a Speech or Foundry resource's key and region, e.g. eastus); used when set
    ///   SPEECH_ENDPOINT           optional, the resource's own endpoint (https://NAME.cognitiveservices.azure.com/) instead of the region
    ///   AZURE_VOICE               Azure voice (default en-US-AvaMultilingualNeural, which also speaks other languages)
    ///   NVIDIA_API_KEY            key for NVIDIA's hosted speech (falls back to the AI key when the AI runs on NVIDIA's API)
    ///   VOICE_SPEECH              "nvidia" (default when a key is available) or "off" (the screen then uses the browser's speech)
    ///   VOICE_SPEECH_SERVER       default https://grpc.nvcf.nvidia.com; http://host:50051 for a self-hosted Riva without TLS
    ///   VOICE_ASR_FUNCTION_ID / VOICE_TTS_FUNCTION_ID   hosted model ids (defaults: nemotron-asr-streaming, magpie-tts-multilingual)
    ///   VOICE_LANGUAGE            default en-US;  VOICE_NAME  default Magpie-Multilingual.EN-US.Aria
    /// </summary>
    public sealed class SpeechSettings
    {
        readonly IConfiguration _config;
        readonly Ai.AiSettings _ai;
        readonly string _fixedKey, _fixedServer, _fixedAzureKey, _fixedAzureRegion, _fixedAzureEndpoint;
        public SpeechSettings(IConfiguration config, Ai.AiSettings ai) { _config = config; _ai = ai; }
        /// <summary>Settings with a given key and no app configuration (the NeoApps Cloud speech relay uses this).</summary>
        public SpeechSettings(string apiKey, string server = null) { _fixedKey = apiKey ?? ""; _fixedServer = server; }
        SpeechSettings(string azureKey, string azureRegion, string azureEndpoint)
        { _fixedKey = ""; _fixedAzureKey = Clean(azureKey); _fixedAzureRegion = azureRegion?.Trim().ToLowerInvariant(); _fixedAzureEndpoint = azureEndpoint?.Trim().TrimEnd('/'); }
        /// <summary>Azure Speech with a given key and region (or endpoint) and no app configuration (the NeoApps Cloud speech relay uses this).</summary>
        public static SpeechSettings ForAzure(string key, string region, string endpoint = null) => new(key, region, endpoint);

        static string Env(string k) => Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : null;
        string Get(string env, string key, string fallback) =>
            _fixedKey != null ? fallback : Env(env) ?? (_config[key] is { Length: > 0 } v ? v : fallback);

        // ---- Azure Speech
        public string AzureKey => _fixedAzureKey ?? (_fixedKey != null ? null : Clean(Env("SPEECH_KEY") ?? _config["Voice:AzureKey"]));
        public string AzureRegion => _fixedAzureRegion ?? (_fixedKey != null ? null : (Env("SPEECH_REGION") ?? _config["Voice:AzureRegion"])?.Trim().ToLowerInvariant());
        public string AzureEndpoint => _fixedAzureKey != null ? _fixedAzureEndpoint : _fixedKey != null ? null : (Env("SPEECH_ENDPOINT") ?? _config["Voice:AzureEndpoint"])?.Trim().TrimEnd('/');
        bool AzureConfigured => !string.IsNullOrWhiteSpace(AzureKey) && (!string.IsNullOrWhiteSpace(AzureRegion) || !string.IsNullOrWhiteSpace(AzureEndpoint));
        /// <summary>"azure" or "nvidia": Azure when its key is set (unless VOICE_SPEECH=nvidia), otherwise NVIDIA.</summary>
        public string Provider
        {
            get
            {
                if (_fixedAzureKey != null) return "azure";
                var mode = _fixedKey != null ? "nvidia" : Get("VOICE_SPEECH", "Voice:Speech", "").ToLowerInvariant();
                if (mode == "azure") return "azure";
                if (mode == "nvidia") return "nvidia";
                return AzureConfigured ? "azure" : "nvidia";
            }
        }
        public string AzureVoice => Get("AZURE_VOICE", "Voice:AzureVoice", "en-US-AvaMultilingualNeural");

        public string ApiKey => Clean(_fixedKey is { Length: > 0 } ? _fixedKey : _fixedKey != null ? null : Env("NVIDIA_API_KEY") ?? _config["Voice:ApiKey"] ?? (_ai.IsOpenAi && _ai.IsNvidiaHosted ? _ai.ApiKey : null));
        /// <summary>Where the key comes from (for the speech check; never the key itself).</summary>
        public string KeySource => _fixedKey != null ? "relay" : Env("NVIDIA_API_KEY") != null ? "NVIDIA_API_KEY" : _config["Voice:ApiKey"] is { Length: > 0 } ? "Voice:ApiKey"
            : _ai.IsOpenAi && _ai.IsNvidiaHosted && !string.IsNullOrWhiteSpace(_ai.ApiKey) ? "the AI key (NVIDIA)" : null;
        /// <summary>A key as pasted: surrounding spaces, quotes and a leading "Bearer " are dropped.</summary>
        internal static string Clean(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            key = key.Trim().Trim('"', '\'', ' ');
            if (key.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) key = key[7..].Trim();
            return key.Length == 0 ? null : key;
        }

        /// <summary>
        /// NeoApps Cloud speech relay: an app on the platform's demo AI has no NVIDIA key of its own, so speech goes through
        /// the platform (which holds the key) with the app's demo token. Set VOICE_RELAY_URL / VOICE_RELAY_TOKEN, or it is
        /// derived from the demo AI settings (OPENAI_BASE_URL ending in /cloud/ai-demo/v1).
        /// </summary>
        public string RelayUrl
        {
            get
            {
                if (_fixedKey != null) return null;
                if (nkv.MicroService.Utility.DataGuard.HipaaBlocksRelay) return null; // health data safeguards: no shared speech relay
                if (Env("VOICE_RELAY_URL") is { } u) return u.TrimEnd('/');
                if (DemoAi) return _ai.BaseUrl[..^"/ai-demo/v1".Length] + "/speech-demo";
                // every NeoApps Cloud app has the platform's notification relay: the speech relay sits next to it
                var n = _config?["Notifications:Relay:Url"];
                return n != null && n.EndsWith("/cloud/relay/notify", StringComparison.OrdinalIgnoreCase) ? n[..^"/relay/notify".Length] + "/speech-demo" : null;
            }
        }
        bool DemoAi => _ai?.IsOpenAi == true && _ai.BaseUrl?.EndsWith("/cloud/ai-demo/v1", StringComparison.OrdinalIgnoreCase) == true;
        /// <summary>The app's pass for the relay: VOICE_RELAY_TOKEN, the demo AI token, or the app's notification relay pass
        /// (never the owner's own AI key).</summary>
        public string RelayToken => _fixedKey != null ? null : Env("VOICE_RELAY_TOKEN") ?? (DemoAi ? _ai.ApiKey : null)
            ?? (_config?["Notifications:Relay:Token"] is { Length: > 0 } t ? t : null);
        /// <summary>"direct" (NVIDIA or a self-hosted Riva), "relay" (NeoApps Cloud), or null (the browser does the speech).</summary>
        public string Mode
        {
            get
            {
                var mode = _fixedKey != null ? "" : (Env("VOICE_SPEECH") ?? _config?["Voice:Speech"] ?? "").Trim().ToLowerInvariant();
                if (mode is "off" or "browser" or "none") return null;
                if (Provider == "azure") return AzureConfigured ? "direct" : null;           // the app's own Azure Speech
                if (!Hosted) return "direct";                                               // a self-hosted Riva
                var relay = RelayUrl != null && !string.IsNullOrWhiteSpace(RelayToken);
                // on NeoApps Cloud the platform provides speech (NVIDIA's hosted service refuses connections from some cloud
                // hosts); VOICE_SPEECH=nvidia uses the app's own NVIDIA key instead
                if (relay && mode != "nvidia") return "relay";
                if (!string.IsNullOrWhiteSpace(ApiKey)) return "direct";
                return relay ? "relay" : null;
            }
        }
        public string Server => _fixedServer ?? Get("VOICE_SPEECH_SERVER", "Voice:Server", "https://grpc.nvcf.nvidia.com");
        bool Hosted => Server.Contains("nvcf.nvidia.com", StringComparison.OrdinalIgnoreCase);
        public string AsrFunctionId => Get("VOICE_ASR_FUNCTION_ID", "Voice:AsrFunctionId", "bb0837de-8c7b-481f-9ec8-ef5663e9c1fa");
        public string TtsFunctionId => Get("VOICE_TTS_FUNCTION_ID", "Voice:TtsFunctionId", "877104f7-e885-42b9-8de8-f6e4c6303969");
        public string Language => Get("VOICE_LANGUAGE", "Voice:Language", "en-US");
        public string DefaultVoice => Provider == "azure" ? AzureVoice : Get("VOICE_NAME", "Voice:Voice", "Magpie-Multilingual.EN-US.Aria");
        /// <summary>Languages the server's streaming speech-to-text understands (VOICE_ASR_LANGUAGES, default English);
        /// interviews in other languages listen with the browser.</summary>
        public bool CanRecognize(string language) => Provider == "azure" || Mode == "relay" ||
            (Get("VOICE_ASR_LANGUAGES", "Voice:AsrLanguages", "en")).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(l => (language ?? Language).StartsWith(l, StringComparison.OrdinalIgnoreCase));
        /// <summary>A voice for the language: the questionnaire's voice, or the default when it speaks that language.</summary>
        public string VoiceFor(string voice, string language)
        {
            if (Provider == "azure")
                // Azure voice names look like en-US-AvaMultilingualNeural; a voice written for NVIDIA falls back to the default,
                // and the multilingual default also speaks the interview's language
                return !string.IsNullOrWhiteSpace(voice) && voice.Contains("Neural", StringComparison.Ordinal) ? voice : AzureVoice;
            if (!string.IsNullOrWhiteSpace(voice)) return voice;
            if (string.IsNullOrWhiteSpace(language) || language.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return DefaultVoice;
            return null; // the voice service picks its own voice for the language
        }
        /// <summary>True when server-side speech can run: not switched off, and a key for the hosted service (self-hosted needs none).</summary>
        public bool Available => Mode != null;
        public Metadata Headers(string functionId)
        {
            var m = new Metadata();
            if (Hosted) m.Add("function-id", functionId);
            if (!string.IsNullOrWhiteSpace(ApiKey)) m.Add("authorization", "Bearer " + ApiKey);
            return m;
        }
    }

    public sealed class SpeechException : Exception { public SpeechException(string m, Exception inner = null) : base(m, inner) { } }

    /// <summary>One gRPC channel per process; calls are cheap.</summary>
    public sealed class NvidiaSpeech
    {
        public const int MicSampleRate = 16000;   // what the browser sends: 16-bit mono PCM
        public const int VoiceSampleRate = 22050; // what we ask the voice for
        readonly SpeechSettings _s;
        // NVIDIA's hosted gateway pins a session to the TCP connection it arrives on, so calls to different models (or
        // different people's streams) must not share one connection: the voice gets its own long-lived connection, and every
        // speech-to-text stream opens a fresh one that closes with it.
        public NvidiaSpeech(SpeechSettings s) { _s = s; }
        public SpeechSettings Settings => _s;

        GrpcChannel _ttsChannel;
        string _ttsFor;
        bool _ttsPlain;
        readonly object _lock = new();

        static NvidiaSpeech()
        {
            // the .NET client's RTT pings for window sizing can make gateways reset long streams; fixed windows are plenty here
            AppContext.SetSwitch("System.Net.SocketsHttpHandler.Http2FlowControl.DisableDynamicWindowSizing", true);
        }

        internal string Address() => _s.Server.Contains("://") ? _s.Server : "https://" + _s.Server.Replace(":443", "");

        /// <summary>Set once a plain connection worked after the tuned one failed: every call then uses plain connections.</summary>
        internal static volatile bool PreferPlain;
        /// <summary>Set once the one-shot voice call worked after the streaming one failed.</summary>
        internal static volatile bool PreferUnaryVoice;

        /// <summary>A connection with the .NET library's defaults (no keep-alive pings, one HTTP/2 connection).</summary>
        static GrpcChannel PlainChannel(string address) => GrpcChannel.ForAddress(address, new GrpcChannelOptions
        {
            MaxReceiveMessageSize = 16 * 1024 * 1024,
            HttpHandler = new System.Net.Http.SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10) },
            DisposeHttpClient = true,
        });

        static GrpcChannel NewChannel(string address, bool plain = false) => plain || PreferPlain ? PlainChannel(address) : GrpcChannel.ForAddress(address, new GrpcChannelOptions
        {
            MaxReceiveMessageSize = 16 * 1024 * 1024,
            HttpHandler = new System.Net.Http.SocketsHttpHandler
            {
                EnableMultipleHttp2Connections = true,
                // keep the connection alive while the person is quiet (the gateway drops idle HTTP/2 connections)
                KeepAlivePingDelay = TimeSpan.FromSeconds(20),
                KeepAlivePingTimeout = TimeSpan.FromSeconds(10),
                KeepAlivePingPolicy = System.Net.Http.HttpKeepAlivePingPolicy.WithActiveRequests,
                PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
                ConnectTimeout = TimeSpan.FromSeconds(10),
            },
            DisposeHttpClient = true,
        });

        GrpcChannel TtsChannel()
        {
            lock (_lock)
            {
                var address = Address();
                if (_ttsChannel == null || _ttsFor != address || _ttsPlain != PreferPlain)
                { _ttsChannel?.Dispose(); _ttsChannel = NewChannel(address); _ttsFor = address; _ttsPlain = PreferPlain; }
                return _ttsChannel;
            }
        }

        /// <summary>A short, readable reason from a gRPC failure (the inner HTTP/2 cause included), for logs and the screen.</summary>
        internal static string Reason(RpcException ex)
        {
            var inner = ex.Status.DebugException;
            while (inner?.InnerException != null) inner = inner.InnerException;
            var detail = string.IsNullOrWhiteSpace(ex.Status.Detail) ? ex.StatusCode.ToString() : ex.Status.Detail;
            return inner != null && !detail.Contains(inner.Message, StringComparison.Ordinal) ? $"{detail} ({inner.Message})" : detail;
        }

        /// <summary>Speaks <paramref name="text"/>: yields 16-bit mono PCM chunks at <see cref="VoiceSampleRate"/> as they are made.</summary>
        public async IAsyncEnumerable<byte[]> Synthesize(string text, string voice, [EnumeratorCancellation] CancellationToken ct, string language = null)
        {
            if (_s.Mode == "relay")
            {
                await foreach (var chunk in RelaySynthesize(text, voice, language, ct)) yield return chunk;
                yield break;
            }
            if (_s.Provider == "azure")
            {
                await foreach (var chunk in AzureSpeech.Synthesize(_s, text, _s.VoiceFor(voice, language), language ?? _s.Language, VoiceSampleRate, ct)) yield return chunk;
                yield break;
            }
            SpeechException first = null;
            if (!PreferUnaryVoice)
            {
                var gotAudio = false;
                var e = StreamVoice(text, voice, language, ct).GetAsyncEnumerator(ct);
                try
                {
                    while (true)
                    {
                        bool more;
                        try { more = await e.MoveNextAsync(); }
                        catch (SpeechException ex) when (!gotAudio && !ct.IsCancellationRequested) { first = ex; break; }
                        if (!more) yield break;
                        gotAudio = true;
                        yield return e.Current;
                    }
                }
                finally { await e.DisposeAsync(); }
            }
            // the streaming call failed before any audio (or failed before): one-shot call on a plain connection
            byte[] audio;
            try { audio = await UnaryVoice(text, voice, language, plain: true, ct); }
            catch (RpcException ex) when (ex.StatusCode != StatusCode.Cancelled)
            {
                throw new SpeechException((first?.Message ?? "The voice service failed.") + " Retried another way: " + Reason(ex), ex);
            }
            if (first != null) { PreferUnaryVoice = true; PreferPlain = true; }
            for (var i = 0; i < audio.Length; i += 16384) yield return audio.AsSpan(i, Math.Min(16384, audio.Length - i)).ToArray();
        }

        SynthesizeSpeechRequest VoiceRequest(string text, string voice, string language) => new()
        {
            Text = text, LanguageCode = language ?? _s.Language, Encoding = AudioEncoding.LinearPcm,
            SampleRateHz = VoiceSampleRate, VoiceName = voice ?? "",
        };

        /// <summary>The whole reply in one call (what NVIDIA's own Python sample uses).</summary>
        internal async Task<byte[]> UnaryVoice(string text, string voice, string language, bool plain, CancellationToken ct)
        {
            using var channel = plain ? PlainChannel(Address()) : null;
            var client = new RivaSpeechSynthesis.RivaSpeechSynthesisClient(channel ?? TtsChannel());
            var res = await client.SynthesizeAsync(VoiceRequest(text, voice, language), _s.Headers(_s.TtsFunctionId), DateTime.UtcNow.AddSeconds(60), ct);
            return res.Audio.ToByteArray();
        }

        async IAsyncEnumerable<byte[]> StreamVoice(string text, string voice, string language, [EnumeratorCancellation] CancellationToken ct)
        {
            var client = new RivaSpeechSynthesis.RivaSpeechSynthesisClient(TtsChannel());
            var req = VoiceRequest(text, voice, language);
            AsyncDuplexStreamingCall<SynthesizeSpeechRequest, SynthesizeSpeechResponse> call;
            try
            {
                call = client.SynthesizeOnline(_s.Headers(_s.TtsFunctionId), deadline: DateTime.UtcNow.AddSeconds(60), cancellationToken: ct);
                await call.RequestStream.WriteAsync(req, ct);
                await call.RequestStream.CompleteAsync();
            }
            catch (RpcException ex) when (ex.StatusCode != StatusCode.Cancelled) { throw new SpeechException("The voice service couldn't start: " + Reason(ex), ex); }
            using (call)
            {
                while (true)
                {
                    bool more;
                    try { more = await call.ResponseStream.MoveNext(ct); }
                    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled) { yield break; }
                    catch (RpcException ex) { throw new SpeechException("The voice service failed: " + Reason(ex), ex); }
                    if (!more) yield break;
                    var audio = call.ResponseStream.Current.Audio;
                    if (audio != null && audio.Length > 0) yield return audio.ToByteArray();
                }
            }
        }

        static readonly HttpClient RelayHttp = new() { Timeout = TimeSpan.FromSeconds(90) };

        async IAsyncEnumerable<byte[]> RelaySynthesize(string text, string voice, string language, [EnumeratorCancellation] CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, _s.RelayUrl + "/tts")
            {
                Content = new StringContent(new JsonObject { ["text"] = text, ["voice"] = voice,
                    ["language"] = language ?? _s.Language, ["sampleRate"] = VoiceSampleRate }.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _s.RelayToken);
            HttpResponseMessage res;
            try { res = await RelayHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct); }
            catch (HttpRequestException ex) { throw new SpeechException("The voice service couldn't be reached.", ex); }
            using (res)
            {
                if (!res.IsSuccessStatusCode)
                {
                    var body = await res.Content.ReadAsStringAsync(ct);
                    string msg; try { msg = JsonNode.Parse(body)?["error"]?["message"]?.GetValue<string>() ?? body; } catch { msg = body; }
                    throw new SpeechException(string.IsNullOrWhiteSpace(msg) ? $"The voice service answered {(int)res.StatusCode}." : msg);
                }
                using var stream = await res.Content.ReadAsStreamAsync(ct);
                var buf = new byte[8192];
                while (true)
                {
                    int n;
                    try { n = await stream.ReadAsync(buf, ct); }
                    catch (OperationCanceledException) { yield break; }
                    catch (IOException) { yield break; }
                    if (n <= 0) yield break;
                    yield return buf.AsSpan(0, n).ToArray();
                }
            }
        }

        /// <summary>Starts streaming speech-to-text. Feed microphone audio with <see cref="Recognizer.Push"/>; partial and final
        /// transcripts arrive on the callbacks. The stream is reopened if the service closes it (long interviews).</summary>
        public Recognizer StartRecognizer(Action<string> onPartial, Action<string> onFinal, Action<string> onError, CancellationToken ct, string language = null)
            => new(this, onPartial, onFinal, onError, ct, language);

        public sealed class Recognizer : IAsyncDisposable
        {
            readonly NvidiaSpeech _sp;
            readonly Channel<byte[]> _audio = System.Threading.Channels.Channel.CreateBounded<byte[]>(new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropOldest });
            readonly CancellationTokenSource _cts;
            readonly Task _loop;
            readonly string _language;

            internal Recognizer(NvidiaSpeech sp, Action<string> onPartial, Action<string> onFinal, Action<string> onError, CancellationToken ct, string language)
            {
                _sp = sp; _language = string.IsNullOrWhiteSpace(language) ? sp._s.Language : language;
                _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                _loop = Task.Run(() => Run(onPartial, onFinal, onError, _cts.Token));
            }

            public void Push(byte[] pcm16) => _audio.Writer.TryWrite(pcm16);
            long _sentBytes;
            /// <summary>Seconds of audio sent to the speech service (what it bills).</summary>
            public double SentSeconds => Interlocked.Read(ref _sentBytes) / (2.0 * MicSampleRate);
            void Sent(int bytes) => Interlocked.Add(ref _sentBytes, bytes);
            static readonly byte[] Silence = new byte[MicSampleRate / 10 * 2]; // 100 ms

            async Task Run(Action<string> onPartial, Action<string> onFinal, Action<string> onError, CancellationToken ct)
            {
                var failures = 0;
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        await OneStream(onPartial, onFinal, ct, plain: failures > 0);
                        failures = 0; // closed normally (time limit): reopen
                    }
                    catch (OperationCanceledException) { return; }
                    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled && ct.IsCancellationRequested) { return; }
                    catch (Exception ex)
                    {
                        if (++failures >= 3)
                        {
                            var why = ex is RpcException r ? Reason(r) : ex.Message;
                            onError?.Invoke(why.StartsWith("Speech recognition stopped", StringComparison.Ordinal) ? why : "Speech recognition stopped: " + why);
                            return;
                        }
                        try { await Task.Delay(500 * failures, ct); } catch (OperationCanceledException) { return; }
                    }
                }
            }

            async Task OneStream(Action<string> onPartial, Action<string> onFinal, CancellationToken ct, bool plain = false)
            {
                if (_sp._s.Mode == "relay") { await RelayStream(onPartial, onFinal, ct); return; }
                if (_sp._s.Provider == "azure") { await AzureSpeech.Recognize(_sp._s, _language, _audio.Reader, onPartial, onFinal, ct, Sent); return; }
                using var channel = NewChannel(_sp.Address(), plain);
                var client = new RivaSpeechRecognition.RivaSpeechRecognitionClient(channel);
                using var streamCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                using var call = client.StreamingRecognize(_sp._s.Headers(_sp._s.AsrFunctionId), cancellationToken: streamCts.Token);
                await call.RequestStream.WriteAsync(new StreamingRecognizeRequest
                {
                    StreamingConfig = new StreamingRecognitionConfig
                    {
                        InterimResults = true,
                        Config = new RecognitionConfig
                        {
                            Encoding = AudioEncoding.LinearPcm, SampleRateHertz = MicSampleRate, LanguageCode = _language,
                            MaxAlternatives = 1, AudioChannelCount = 1, EnableAutomaticPunctuation = true,
                        },
                    },
                }, ct);
                var writer = Task.Run(async () =>
                {
                    // send audio as it arrives; after 4 minutes close this stream cleanly (the loop opens a new one)
                    var until = DateTime.UtcNow.AddMinutes(4);
                    try
                    {
                        while (DateTime.UtcNow < until)
                        {
                            // no microphone audio for a second (muted, paused): send silence, or the recogniser ends the stream as idle
                            using var wait = CancellationTokenSource.CreateLinkedTokenSource(streamCts.Token);
                            wait.CancelAfter(TimeSpan.FromSeconds(1));
                            bool more;
                            try { more = await _audio.Reader.WaitToReadAsync(wait.Token); }
                            catch (OperationCanceledException) when (!streamCts.IsCancellationRequested)
                            {
                                await call.RequestStream.WriteAsync(new StreamingRecognizeRequest { AudioContent = ByteString.CopyFrom(Silence) }, streamCts.Token);
                                continue;
                            }
                            if (!more) break;
                            while (_audio.Reader.TryRead(out var chunk))
                            {
                                await call.RequestStream.WriteAsync(new StreamingRecognizeRequest { AudioContent = ByteString.CopyFrom(chunk) }, streamCts.Token);
                                Sent(chunk.Length);
                            }
                        }
                        await call.RequestStream.CompleteAsync();
                    }
                    catch (OperationCanceledException) { }
                    catch (InvalidOperationException) { }
                    catch (RpcException) { }
                }, streamCts.Token);
                try
                {
                    while (await call.ResponseStream.MoveNext(ct))
                    {
                        if (plain && !PreferPlain) PreferPlain = true; // the plain connection works here: use it from now on
                        foreach (var r in call.ResponseStream.Current.Results)
                        {
                            var text = r.Alternatives.Count > 0 ? r.Alternatives[0].Transcript?.Trim() : null;
                            if (string.IsNullOrEmpty(text)) continue;
                            if (r.IsFinal) onFinal(text); else onPartial(text);
                        }
                    }
                }
                finally { streamCts.Cancel(); try { await writer; } catch { } }
            }

            /// <summary>Speech-to-text through the NeoApps Cloud relay: microphone audio out, {"text","final"} back, one WebSocket.</summary>
            async Task RelayStream(Action<string> onPartial, Action<string> onFinal, CancellationToken ct)
            {
                var url = new UriBuilder(_sp._s.RelayUrl + "/asr") { Query = "language=" + Uri.EscapeDataString(_language) };
                url.Scheme = url.Scheme == "https" ? "wss" : "ws";
                using var ws = new ClientWebSocket();
                ws.Options.SetRequestHeader("Authorization", "Bearer " + _sp._s.RelayToken);
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
                await ws.ConnectAsync(url.Uri, ct);
                using var streamCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var writer = Task.Run(async () =>
                {
                    var until = DateTime.UtcNow.AddMinutes(4);
                    try
                    {
                        while (DateTime.UtcNow < until && await _audio.Reader.WaitToReadAsync(streamCts.Token))
                            while (_audio.Reader.TryRead(out var chunk))
                                await ws.SendAsync(chunk, WebSocketMessageType.Binary, true, streamCts.Token);
                        await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
                    }
                    catch (Exception) { }
                }, streamCts.Token);
                try
                {
                    var buf = new byte[16 * 1024];
                    while (ws.State is WebSocketState.Open or WebSocketState.CloseSent && !ct.IsCancellationRequested)
                    {
                        var count = 0; WebSocketReceiveResult r;
                        do
                        {
                            r = await ws.ReceiveAsync(new ArraySegment<byte>(buf, count, buf.Length - count), ct);
                            if (r.MessageType == WebSocketMessageType.Close) return;
                            count += r.Count;
                        } while (!r.EndOfMessage && count < buf.Length);
                        var m = JsonNode.Parse(Encoding.UTF8.GetString(buf, 0, count));
                        if (m?["error"]?.GetValue<string>() is { } err) throw new SpeechException(err);
                        var text = m?["text"]?.GetValue<string>()?.Trim();
                        if (string.IsNullOrEmpty(text)) continue;
                        if (m["final"]?.GetValue<bool>() == true) onFinal(text); else onPartial(text);
                    }
                }
                finally { streamCts.Cancel(); try { await writer; } catch { } }
            }

            public async ValueTask DisposeAsync()
            {
                _audio.Writer.TryComplete();
                _cts.Cancel();
                try { await _loop; } catch { }
                _cts.Dispose();
            }
        }
    }
}
