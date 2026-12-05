using System;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace nkv.MicroService.API.Voice
{
    /// <summary>
    /// Serves speech to other apps that have no speech key of their own (NeoApps Cloud's demo AI uses it; the caller checks
    /// who may use it and how much). The other app's Voice/Speech.cs "relay" mode is the client:
    ///   POST {relay}/tts   {"text","voice","language","sampleRate"}  ->  16-bit mono PCM, streamed as it is made
    ///   GET  {relay}/asr?language=en-US  (WebSocket)  binary 16 kHz 16-bit mono PCM in  ->  {"text","final"} out; {"error"} then close
    /// </summary>
    public static class SpeechRelay
    {
        const int MaxText = 1500;

        /// <summary>Speaks the posted text; returns the seconds of voice sent (for usage accounting).</summary>
        public static async Task<double> Tts(HttpContext http, NvidiaSpeech speech)
        {
            long bytes = 0;
            JsonObject body;
            try { body = await JsonSerializer.DeserializeAsync<JsonObject>(http.Request.Body, cancellationToken: http.RequestAborted); }
            catch (JsonException) { body = null; }
            var text = body?["text"]?.GetValue<string>()?.Trim();
            if (string.IsNullOrEmpty(text) || text.Length > MaxText) { await Fail(http, 400, $"Send text of 1 to {MaxText} characters."); return 0; }
            var voice = body["voice"]?.GetValue<string>();
            var language = body["language"]?.GetValue<string>();
            var started = false;
            try
            {
                await foreach (var chunk in speech.Synthesize(text, voice, http.RequestAborted, language))
                {
                    if (!started)
                    {
                        http.Response.StatusCode = 200;
                        http.Response.ContentType = "application/octet-stream";
                        http.Response.Headers["X-Sample-Rate"] = NvidiaSpeech.VoiceSampleRate.ToString();
                        started = true;
                    }
                    await http.Response.Body.WriteAsync(chunk, http.RequestAborted);
                    await http.Response.Body.FlushAsync(http.RequestAborted);
                    bytes += chunk.Length;
                }
                if (!started) { http.Response.StatusCode = 200; http.Response.ContentType = "application/octet-stream"; }
            }
            catch (OperationCanceledException) { }
            catch (SpeechException ex) when (!started) { await Fail(http, 502, ex.Message); }
            return bytes / (2.0 * NvidiaSpeech.VoiceSampleRate);
        }

        /// <summary>Listens over a WebSocket; returns the seconds of audio sent to the speech service (for usage accounting).</summary>
        public static async Task<double> Asr(HttpContext http, NvidiaSpeech speech, string language)
        {
            if (!http.WebSockets.IsWebSocketRequest) { await Fail(http, 400, "Connect with a WebSocket."); return 0; }
            using var ws = await http.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(15) });
            var sendLock = new SemaphoreSlim(1, 1);
            async Task Send(object o)
            {
                if (ws.State != WebSocketState.Open) return;
                await sendLock.WaitAsync();
                try { await ws.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(o)), WebSocketMessageType.Text, true, CancellationToken.None); }
                catch (Exception) { }
                finally { sendLock.Release(); }
            }
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
            await using var rec = speech.StartRecognizer(
                p => _ = Send(new { text = p, final = false }),
                f => _ = Send(new { text = f, final = true }),
                e => { _ = Send(new { error = e }); cts.Cancel(); },
                cts.Token, language);
            var buf = new byte[64 * 1024];
            try
            {
                while (ws.State == WebSocketState.Open && !cts.IsCancellationRequested)
                {
                    int count = 0; WebSocketReceiveResult r;
                    do
                    {
                        r = await ws.ReceiveAsync(new ArraySegment<byte>(buf, count, buf.Length - count), cts.Token);
                        if (r.MessageType == WebSocketMessageType.Close) return rec.SentSeconds;
                        count += r.Count;
                    } while (!r.EndOfMessage && count < buf.Length);
                    if (r.MessageType == WebSocketMessageType.Binary && count > 0) rec.Push(buf.AsSpan(0, count).ToArray());
                }
            }
            catch (Exception) { }
            finally
            {
                try { if (ws.State == WebSocketState.Open) await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); } catch { }
            }
            return rec.SentSeconds;
        }

        static async Task Fail(HttpContext http, int status, string message)
        {
            http.Response.StatusCode = status;
            http.Response.ContentType = "application/json";
            await http.Response.WriteAsync(JsonSerializer.Serialize(new { error = new { message } }));
        }
    }
}
