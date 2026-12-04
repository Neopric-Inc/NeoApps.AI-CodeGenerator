using System;
using System.Collections.Generic;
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
    /// Speech for voice interviews: streaming speech-to-text and text-to-speech on NVIDIA Riva (hosted on build.nvidia.com,
    /// or a self-hosted Riva/NIM). The key stays on the server.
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
        public SpeechSettings(IConfiguration config, Ai.AiSettings ai) { _config = config; _ai = ai; }

        static string Env(string k) => Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : null;
        string Get(string env, string key, string fallback) => Env(env) ?? (_config[key] is { Length: > 0 } v ? v : fallback);

        public string ApiKey => Env("NVIDIA_API_KEY") ?? _config["Voice:ApiKey"] ?? (_ai.IsOpenAi && _ai.IsNvidiaHosted ? _ai.ApiKey : null);
        public string Server => Get("VOICE_SPEECH_SERVER", "Voice:Server", "https://grpc.nvcf.nvidia.com");
        bool Hosted => Server.Contains("nvcf.nvidia.com", StringComparison.OrdinalIgnoreCase);
        public string AsrFunctionId => Get("VOICE_ASR_FUNCTION_ID", "Voice:AsrFunctionId", "bb0837de-8c7b-481f-9ec8-ef5663e9c1fa");
        public string TtsFunctionId => Get("VOICE_TTS_FUNCTION_ID", "Voice:TtsFunctionId", "877104f7-e885-42b9-8de8-f6e4c6303969");
        public string Language => Get("VOICE_LANGUAGE", "Voice:Language", "en-US");
        public string DefaultVoice => Get("VOICE_NAME", "Voice:Voice", "Magpie-Multilingual.EN-US.Aria");
        /// <summary>True when server-side speech can run: not switched off, and a key for the hosted service (self-hosted needs none).</summary>
        public bool Available
        {
            get
            {
                var mode = Get("VOICE_SPEECH", "Voice:Speech", "nvidia").ToLowerInvariant();
                return mode == "nvidia" && (!Hosted || !string.IsNullOrWhiteSpace(ApiKey));
            }
        }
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
        GrpcChannel _channel;
        string _channelFor;
        readonly object _lock = new();

        public NvidiaSpeech(SpeechSettings s) { _s = s; }
        public SpeechSettings Settings => _s;

        GrpcChannel Channel()
        {
            lock (_lock)
            {
                var server = _s.Server.Contains("://") ? _s.Server : "https://" + _s.Server.Replace(":443", "");
                if (_channel == null || _channelFor != server)
                {
                    _channel?.Dispose();
                    _channel = GrpcChannel.ForAddress(server, new GrpcChannelOptions { MaxReceiveMessageSize = 16 * 1024 * 1024 });
                    _channelFor = server;
                }
                return _channel;
            }
        }

        /// <summary>Speaks <paramref name="text"/>: yields 16-bit mono PCM chunks at <see cref="VoiceSampleRate"/> as they are made.</summary>
        public async IAsyncEnumerable<byte[]> Synthesize(string text, string voice, [EnumeratorCancellation] CancellationToken ct)
        {
            var client = new RivaSpeechSynthesis.RivaSpeechSynthesisClient(Channel());
            var req = new SynthesizeSpeechRequest
            {
                Text = text, LanguageCode = _s.Language, Encoding = AudioEncoding.LinearPcm,
                SampleRateHz = VoiceSampleRate, VoiceName = string.IsNullOrWhiteSpace(voice) ? _s.DefaultVoice : voice,
            };
            AsyncDuplexStreamingCall<SynthesizeSpeechRequest, SynthesizeSpeechResponse> call;
            try
            {
                call = client.SynthesizeOnline(_s.Headers(_s.TtsFunctionId), deadline: DateTime.UtcNow.AddSeconds(60), cancellationToken: ct);
                await call.RequestStream.WriteAsync(req, ct);
                await call.RequestStream.CompleteAsync();
            }
            catch (RpcException ex) when (ex.StatusCode != StatusCode.Cancelled) { throw new SpeechException("The voice service couldn't start: " + ex.Status.Detail, ex); }
            using (call)
            {
                while (true)
                {
                    bool more;
                    try { more = await call.ResponseStream.MoveNext(ct); }
                    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled) { yield break; }
                    catch (RpcException ex) { throw new SpeechException("The voice service failed: " + ex.Status.Detail, ex); }
                    if (!more) yield break;
                    var audio = call.ResponseStream.Current.Audio;
                    if (audio != null && audio.Length > 0) yield return audio.ToByteArray();
                }
            }
        }

        /// <summary>Starts streaming speech-to-text. Feed microphone audio with <see cref="Recognizer.Push"/>; partial and final
        /// transcripts arrive on the callbacks. The stream is reopened if the service closes it (long interviews).</summary>
        public Recognizer StartRecognizer(Action<string> onPartial, Action<string> onFinal, Action<string> onError, CancellationToken ct)
            => new(this, onPartial, onFinal, onError, ct);

        public sealed class Recognizer : IAsyncDisposable
        {
            readonly NvidiaSpeech _sp;
            readonly Channel<byte[]> _audio = System.Threading.Channels.Channel.CreateBounded<byte[]>(new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropOldest });
            readonly CancellationTokenSource _cts;
            readonly Task _loop;

            internal Recognizer(NvidiaSpeech sp, Action<string> onPartial, Action<string> onFinal, Action<string> onError, CancellationToken ct)
            {
                _sp = sp;
                _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                _loop = Task.Run(() => Run(onPartial, onFinal, onError, _cts.Token));
            }

            public void Push(byte[] pcm16) => _audio.Writer.TryWrite(pcm16);

            async Task Run(Action<string> onPartial, Action<string> onFinal, Action<string> onError, CancellationToken ct)
            {
                var failures = 0;
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        await OneStream(onPartial, onFinal, ct);
                        failures = 0; // closed normally (time limit): reopen
                    }
                    catch (OperationCanceledException) { return; }
                    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled && ct.IsCancellationRequested) { return; }
                    catch (Exception ex)
                    {
                        if (++failures >= 3) { onError?.Invoke("Speech recognition stopped: " + (ex is RpcException r ? r.Status.Detail : ex.Message)); return; }
                        try { await Task.Delay(500 * failures, ct); } catch (OperationCanceledException) { return; }
                    }
                }
            }

            async Task OneStream(Action<string> onPartial, Action<string> onFinal, CancellationToken ct)
            {
                var client = new RivaSpeechRecognition.RivaSpeechRecognitionClient(_sp.Channel());
                using var streamCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                using var call = client.StreamingRecognize(_sp._s.Headers(_sp._s.AsrFunctionId), cancellationToken: streamCts.Token);
                await call.RequestStream.WriteAsync(new StreamingRecognizeRequest
                {
                    StreamingConfig = new StreamingRecognitionConfig
                    {
                        InterimResults = true,
                        Config = new RecognitionConfig
                        {
                            Encoding = AudioEncoding.LinearPcm, SampleRateHertz = MicSampleRate, LanguageCode = _sp._s.Language,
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
                        while (DateTime.UtcNow < until && await _audio.Reader.WaitToReadAsync(streamCts.Token))
                            while (_audio.Reader.TryRead(out var chunk))
                                await call.RequestStream.WriteAsync(new StreamingRecognizeRequest { AudioContent = ByteString.CopyFrom(chunk) }, streamCts.Token);
                        await call.RequestStream.CompleteAsync();
                    }
                    catch (OperationCanceledException) { }
                    catch (InvalidOperationException) { }
                    catch (RpcException) { }
                }, streamCts.Token);
                try
                {
                    while (await call.ResponseStream.MoveNext(ct))
                        foreach (var r in call.ResponseStream.Current.Results)
                        {
                            var text = r.Alternatives.Count > 0 ? r.Alternatives[0].Transcript?.Trim() : null;
                            if (string.IsNullOrEmpty(text)) continue;
                            if (r.IsFinal) onFinal(text); else onPartial(text);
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
