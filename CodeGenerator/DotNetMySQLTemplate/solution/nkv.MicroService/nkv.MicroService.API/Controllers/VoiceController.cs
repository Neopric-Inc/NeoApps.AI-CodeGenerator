using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using nkv.MicroService.API.Ai;
using nkv.MicroService.API.Voice;
using nkv.MicroService.Utility;

namespace nkv.MicroService.API.Controllers
{
    /// <summary>
    /// Voice interviews (see Voice/Interview.cs). Admins design questionnaires; members take them by talking with the AI
    /// interviewer, tapping options or typing. Answers are saved as they are given; submitting can create a record in an app
    /// table (as the person, through DataGuard). Admins watch interviews live and review them.
    ///
    /// Talking happens on a WebSocket: GET /Voice/sessions/{id}/talk
    ///   you → server   binary: microphone, 16-bit mono PCM at 16 kHz (only when the server does speech: "speech":"server")
    ///                  {"t":"start"}                                begin (the interviewer greets and asks the first question)
    ///                  {"t":"said","text":"..."}                   what the person said (browser speech) or typed
    ///                  {"t":"tap","questionId":5,"value":...}      an answer picked on screen (also edits of earlier answers)
    ///                  {"t":"skip","questionId":5}  {"t":"goto","questionId":5}  {"t":"barge"}  (stop talking: the person started)
    ///   server → you   {"t":"ready", speech, sampleRate, questionnaire, session, answers}
    ///                  {"t":"question", question, progress}   {"t":"agent", text, questionId, speak}   {"t":"heard", text, final}
    ///                  {"t":"state", answers, progress, currentQuestionId}   {"t":"thinking", on}   {"t":"stop-audio"}
    ///                  {"t":"audio-start"} binary 16-bit mono PCM at sampleRate {"t":"audio-end"}
    ///                  {"t":"done", missing}  {"t":"handoff", note}  {"t":"error", message}
    /// Speech runs on the server with NVIDIA (Voice/Speech.cs) when configured; otherwise the screen uses the browser's own
    /// speech and sends text. Without an AI key, spoken or typed answers are matched to the question directly.
    /// </summary>
    [ApiController]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class VoiceController : ControllerBase
    {
        const string Route = APIEndpoint.Version + "/" + APIEndpoint.APIRoute + "/Voice";
        readonly AiSettings _ai;
        readonly ClaudeClient _claude;
        readonly NvidiaSpeech _speech;
        readonly ILogger<VoiceController> _log;
        readonly string[] _allowedOrigins;

        public VoiceController(AiSettings ai, ClaudeClient claude, NvidiaSpeech speech, ILogger<VoiceController> log, IConfiguration config)
        {
            _ai = ai; _claude = claude; _speech = speech; _log = log;
            _allowedOrigins = (config["Cors:AllowedOrigins"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        DataGuard.Caller Me => DataGuard.Current;
        bool IsAdmin => Me?.RoleId == 1;
        void Seed(System.Data.Common.DbConnection c)
        {
            try { Interview.EnsureSeeded(c, Me?.Owner, "app plan", m => _log.LogWarning("{Message}", m)); }
            catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException) { _log.LogWarning(ex, "voice: questionnaires from the app plan"); }
        }

        static ActionResult Problem(string message, int status = 400) => new ObjectResult(new { message }) { StatusCode = status };
        bool Enabled => DataGuard.Config["voice"]?.GetValueKind() != JsonValueKind.False;

        // ------------------------------------------------------------------ status and questionnaires

        [Authorize, HttpGet, Route(Route + "/status")]
        public ActionResult Status()
        {
            var cfg = _ai.Config(Me?.Owner);
            if (Enabled) using (var c = Interview.Open()) Seed(c);
            return Ok(new
            {
                enabled = Enabled, isAdmin = IsAdmin, ai = _ai.Enabled(cfg),
                speech = _speech.Settings.Available ? "server" : "browser",
                voice = _speech.Settings.DefaultVoice, language = _speech.Settings.Language,
                kinds = Question.Kinds,
                tables = DataGuard.AppTables.OrderBy(t => t).Select(t => new { name = t, columns = DataGuard.Columns.TryGetValue(t, out var cs) ? cs.OrderBy(x => x).ToArray() : Array.Empty<string>() }),
            });
        }

        /// <summary>Admin > Interviews > Test voice service: runs the speech calls from where the app runs and reports each step.</summary>
        [Authorize, HttpGet, Route(Route + "/speech-check")]
        public async Task<ActionResult> SpeechCheck()
        {
            if (!IsAdmin) return Problem("Only admins can test the voice service.", 403);
            var report = await Voice.SpeechCheck.RunAsync(_speech, HttpContext.RequestAborted);
            _log.LogInformation("Voice speech check: {Report}", report.ToJsonString());
            return Ok(report);
        }

        [Authorize, HttpGet, Route(Route + "/questionnaires")]
        public ActionResult Questionnaires()
        {
            if (!Enabled) return Problem("Voice interviews are turned off.", 404);
            using var c = Interview.Open();
            Seed(c);
            var list = Interview.List(c, Me.Owner).Where(q => IsAdmin || (q.Published && q.Who == "members"));
            return Ok(list.Select(q => q.ToJson(false)));
        }

        [Authorize, HttpGet, Route(Route + "/questionnaires/{id:int}")]
        public ActionResult Questionnaire(int id)
        {
            using var c = Interview.Open();
            var qn = Interview.Load(c, Me.Owner, id);
            if (qn == null || !IsAdmin && !(qn.Published && qn.Who == "members")) return Problem("Not found.", 404);
            return Ok(qn.ToJson());
        }

        [Authorize, HttpPost, Route(Route + "/questionnaires")]
        public ActionResult Create([FromBody] JsonObject body) => Save(null, body);

        [Authorize, HttpPut, Route(Route + "/questionnaires/{id:int}")]
        public ActionResult Update(int id, [FromBody] JsonObject body) => Save(id, body);

        ActionResult Save(int? id, JsonObject body)
        {
            if (!IsAdmin) return Problem("Only admins can change questionnaires.", 403);
            if (body == null) return Problem("Nothing to save.");
            var problems = Interview.Validate(body, out var qn);
            if (problems.Count > 0) return BadRequest(new { message = problems[0], problems });
            using var c = Interview.Open();
            var saved = Interview.Save(c, Me.Owner, Me.User, id, qn);
            if (saved == 0) return Problem("Not found.", 404);
            return Ok(Interview.Load(c, Me.Owner, saved).ToJson());
        }

        [Authorize, HttpDelete, Route(Route + "/questionnaires/{id:int}")]
        public ActionResult Delete(int id)
        {
            if (!IsAdmin) return Problem("Only admins can delete questionnaires.", 403);
            using var c = Interview.Open();
            if (Interview.Sessions(c, Me.Owner, null, id, 1, null, true).Count > 0)
                return Problem("People have taken this questionnaire, so it can't be deleted. Unpublish it instead.", 409);
            foreach (var sql in new[] { "DELETE FROM voice_questions WHERE questionnaire_id=@id AND owner_name=@o", "DELETE FROM voice_questionnaires WHERE questionnaire_id=@id AND owner_name=@o" })
            {
                using var cmd = Db.Command(sql, c);
                cmd.Parameters.AddWithValue("@id", id); cmd.Parameters.AddWithValue("@o", Me.Owner);
                cmd.ExecuteNonQuery();
            }
            return Ok(new { message = "Deleted." });
        }

        // ------------------------------------------------------------------ sessions

        /// <summary>Starts an interview, or returns the person's unfinished one for the same questionnaire.</summary>
        [Authorize, HttpPost, Route(Route + "/sessions")]
        public ActionResult Start([FromBody] JsonObject body)
        {
            if (!Enabled) return Problem("Voice interviews are turned off.", 404);
            var qid = body?["questionnaireId"] is JsonValue v && v.TryGetValue<int>(out var x) ? x : 0;
            using var c = Interview.Open();
            var qn = Interview.Load(c, Me.Owner, qid);
            if (qn == null || !(IsAdmin || qn.Published && qn.Who == "members")) return Problem("This questionnaire isn't available.", 404);
            if (qn.Questions.Count == 0) return Problem("This questionnaire has no questions yet.");
            var open = Interview.Sessions(c, Me.Owner, Me.UserId, qid, 20, null, false).FirstOrDefault(s => s.Status is "in_progress");
            var id = open?.Id ?? Interview.StartSession(c, Me.Owner, qn, Me.UserId, Me.User, Me.Tenant);
            return Ok(new { id, resumed = open != null });
        }

        bool CanSee(Interview.Session s) =>
            s != null && (s.UserId == Me.UserId || IsAdmin && (Me.Tenant == null || s.Tenant == Me.Tenant));

        [Authorize, HttpGet, Route(Route + "/sessions")]
        public ActionResult Sessions(int? questionnaireId = null)
        {
            using var c = Interview.Open();
            var list = IsAdmin ? Interview.Sessions(c, Me.Owner, null, questionnaireId, 300, Me.Tenant, Me.Tenant == null)
                               : Interview.Sessions(c, Me.Owner, Me.UserId, questionnaireId, 100, null, true);
            var names = Interview.List(c, Me.Owner).ToDictionary(q => q.Id, q => q.Name);
            return Ok(list.Select(s => { var o = s.ToJson(); o["questionnaire"] = names.GetValueOrDefault(s.QuestionnaireId); o["live"] = Live.ContainsKey(s.Id); return o; }));
        }

        [Authorize, HttpGet, Route(Route + "/sessions/{id:int}")]
        public ActionResult Session(int id)
        {
            using var c = Interview.Open();
            var s = Interview.LoadSession(c, Me.Owner, id);
            if (!CanSee(s)) return Problem("Not found.", 404);
            var qn = Interview.Load(c, Me.Owner, s.QuestionnaireId);
            var answers = Interview.Answers(c, id);
            var o = s.ToJson();
            o["questionnaire"] = qn?.ToJson();
            o["answers"] = AnswersJson(qn, answers);
            o["missing"] = qn == null ? new JsonArray() : new JsonArray(Interview.MissingRequired(qn, answers).Select(q => (JsonNode)q.Id).ToArray());
            o["turns"] = Interview.Turns(c, id);
            o["live"] = Live.ContainsKey(id);
            return Ok(o);
        }

        /// <summary>Saves or changes one answer outside a call (the review screen).</summary>
        [Authorize, HttpPut, Route(Route + "/sessions/{id:int}/answers/{questionId:int}")]
        public ActionResult SetAnswer(int id, int questionId, [FromBody] JsonObject body)
        {
            using var c = Interview.Open();
            var s = Interview.LoadSession(c, Me.Owner, id);
            if (s == null || s.UserId != Me.UserId) return Problem("Not found.", 404);
            if (s.Status is "submitted" or "reviewed") return Problem("This interview was already submitted.", 409);
            var qn = Interview.Load(c, Me.Owner, s.QuestionnaireId);
            var q = qn?.Questions.FirstOrDefault(x => x.Id == questionId);
            if (q == null) return Problem("Not found.", 404);
            JsonNode value = null;
            if (body?["skip"] is not JsonValue sk || !sk.TryGetValue<bool>(out var skip) || !skip)
                if (!Interview.TryNormalize(q, body?["value"], out value, out var problem)) return Problem(problem);
            Interview.Record(c, s, qn, new Answer(q.Id, value, null, 1, value == null ? "skip" : "edit"));
            var answers = Interview.Answers(c, id);
            Broadcast(id, StateJson(qn, s, answers));
            return Ok(new { answers = AnswersJson(qn, answers), progress = new { s.Answered, s.Total }, currentQuestionId = s.CurrentQuestionId });
        }

        [Authorize, HttpPost, Route(Route + "/sessions/{id:int}/submit")]
        public ActionResult Submit(int id)
        {
            using var c = Interview.Open();
            var s = Interview.LoadSession(c, Me.Owner, id);
            if (s == null || s.UserId != Me.UserId) return Problem("Not found.", 404);
            if (s.Status is "submitted" or "reviewed") return Ok(new { message = "Already submitted.", recordId = s.RecordId });
            var qn = Interview.Load(c, Me.Owner, s.QuestionnaireId);
            var answers = Interview.Answers(c, id);
            var missing = Interview.MissingRequired(qn, answers);
            if (missing.Count > 0)
                return BadRequest(new { message = $"{missing.Count} required question{(missing.Count == 1 ? " is" : "s are")} still open.", missing = missing.Select(q => q.Id) });
            string recordId;
            try { recordId = Interview.CreateRecord(c, s, qn, answers); }
            catch (DataGuardException gx) { return StatusCode(gx.StatusCode, gx.Body); }
            catch (System.Data.Common.DbException ex)
            {
                _log.LogWarning(ex, "voice submit {Id}", id);
                return Problem(Db.Classify(ex) switch
                {
                    Db.Error.ForeignKey => "One of the answers points to something that doesn't exist, so the record couldn't be created. Check the answers, or ask an admin to check the questionnaire's fields.",
                    Db.Error.Required => "The record needs a field that no question fills in. Ask an admin to map a question to it.",
                    Db.Error.TooLong => "One of the answers is too long for its field.",
                    Db.Error.Duplicate => "A record with these details already exists.",
                    _ => "The answers couldn't be saved as a record. Ask an admin to check the questionnaire's table and fields.",
                });
            }
            Interview.SetStatus(c, s, "submitted", recordId: recordId);
            Broadcast(id, new JsonObject { ["t"] = "submitted", ["recordId"] = recordId });
            return Ok(new { message = "Thank you, your answers were sent.", recordId, table = qn.TargetTable });
        }

        /// <summary>Admin: mark reviewed, or flag for follow-up.</summary>
        [Authorize, HttpPost, Route(Route + "/sessions/{id:int}/review")]
        public ActionResult Review(int id, [FromBody] JsonObject body)
        {
            if (!IsAdmin) return Problem("Only admins can review interviews.", 403);
            using var c = Interview.Open();
            var s = Interview.LoadSession(c, Me.Owner, id);
            if (!CanSee(s)) return Problem("Not found.", 404);
            var status = body?["status"]?.GetValue<string>() is "reviewed" ? "reviewed" : "needs_follow_up";
            var note = body?["note"]?.GetValue<string>();
            Interview.SetStatus(c, s, status, flag: string.IsNullOrWhiteSpace(note) ? null : (note.Length > 2000 ? note[..2000] : note));
            return Ok(s.ToJson());
        }

        static JsonObject AnswersJson(Questionnaire qn, Dictionary<int, Answer> answers)
        {
            var o = new JsonObject();
            foreach (var (qid, a) in answers)
            {
                var q = qn?.Questions.FirstOrDefault(x => x.Id == qid);
                if (q == null) continue;
                o[qid.ToString()] = new JsonObject { ["value"] = a.Value?.DeepClone(), ["display"] = Interview.Display(q, a.Value), ["said"] = a.Said, ["confidence"] = a.Confidence, ["source"] = a.Source };
            }
            return o;
        }

        static JsonObject StateJson(Questionnaire qn, Interview.Session s, Dictionary<int, Answer> answers) => new()
        {
            ["t"] = "state", ["answers"] = AnswersJson(qn, answers),
            ["progress"] = new JsonObject { ["answered"] = s.Answered, ["total"] = s.Total }, ["currentQuestionId"] = s.CurrentQuestionId,
            ["missing"] = new JsonArray(Interview.MissingRequired(qn, answers).Select(q => (JsonNode)q.Id).ToArray()),
        };

        // ------------------------------------------------------------------ live: watchers

        static readonly ConcurrentDictionary<int, byte> Live = new();
        static readonly ConcurrentDictionary<int, ConcurrentDictionary<Guid, Sock>> Watchers = new();

        sealed class Sock
        {
            public WebSocket Ws; public readonly SemaphoreSlim Lock = new(1, 1);
            public async Task Send(string text) => await SendRaw(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text);
            public async Task SendRaw(byte[] data, WebSocketMessageType type)
            {
                if (Ws.State != WebSocketState.Open) return;
                await Lock.WaitAsync();
                try { using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10)); await Ws.SendAsync(data, type, true, cts.Token); }
                catch (Exception) { }
                finally { Lock.Release(); }
            }
        }

        static void Broadcast(int sessionId, JsonObject msg)
        {
            if (!Watchers.TryGetValue(sessionId, out var w) || w.IsEmpty) return;
            var text = msg.ToJsonString();
            foreach (var s in w.Values) _ = s.Send(text);
        }

        bool OriginAllowed()
        {
            var origin = Request.Headers.Origin.ToString();
            if (string.IsNullOrEmpty(origin)) return true;
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var o)) return false;
            if (string.Equals(o.Authority, Request.Host.Value, StringComparison.OrdinalIgnoreCase)) return true;
            return _allowedOrigins.Any(a => a == "*" || string.Equals(a.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Admins: follow an interview as it happens (the same events as the person's screen, no audio).</summary>
        [Authorize, HttpGet, Route(Route + "/sessions/{id:int}/watch")]
        public async Task Watch(int id)
        {
            if (!HttpContext.WebSockets.IsWebSocketRequest) { Response.StatusCode = 400; return; }
            if (!OriginAllowed() || !IsAdmin) { Response.StatusCode = 403; return; }
            using (var c = Interview.Open())
                if (!CanSee(Interview.LoadSession(c, Me.Owner, id))) { Response.StatusCode = 404; return; }
            using var ws = await HttpContext.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(15) });
            var key = Guid.NewGuid();
            var sock = new Sock { Ws = ws };
            Watchers.GetOrAdd(id, _ => new())[key] = sock;
            try
            {
                var buf = new byte[1024];
                while (ws.State == WebSocketState.Open)
                {
                    var r = await ws.ReceiveAsync(buf, HttpContext.RequestAborted);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                }
            }
            catch (Exception) { }
            finally { if (Watchers.TryGetValue(id, out var w)) w.TryRemove(key, out _); }
        }

        // ------------------------------------------------------------------ talk

        [Authorize, HttpGet, Route(Route + "/sessions/{id:int}/talk")]
        public async Task Talk(int id, string speech = null)
        {
            if (!HttpContext.WebSockets.IsWebSocketRequest) { Response.StatusCode = 400; await Response.WriteAsync("Connect with a WebSocket."); return; }
            if (!OriginAllowed()) { Response.StatusCode = 403; return; }
            var me = Me;
            Questionnaire qn; Interview.Session s;
            using (var c = Interview.Open())
            {
                s = Interview.LoadSession(c, me.Owner, id);
                if (s == null || s.UserId != me.UserId) { Response.StatusCode = 404; return; }
                if (s.Status is "submitted" or "reviewed") { Response.StatusCode = 409; return; }
                qn = Interview.Load(c, me.Owner, s.QuestionnaireId);
                if (qn == null) { Response.StatusCode = 404; return; }
            }
            if (!Live.TryAdd(id, 0)) { Response.StatusCode = 409; await Response.WriteAsync("This interview is already open in another window."); return; }
            try
            {
                using var ws = await HttpContext.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(10) });
                var serverSpeech = speech != "browser" && _speech.Settings.Available;
                var language = qn.Language ?? _speech.Settings.Language;
                var call = new Call(this, ws, me, qn, s, serverSpeech, _ai.Config(me.Owner), language);
                await call.Run(HttpContext.RequestAborted);
            }
            finally { Live.TryRemove(id, out _); }
        }

        /// <summary>One live interview: listens, interprets, records and speaks.</summary>
        sealed class Call
        {
            readonly VoiceController _ctl;
            readonly Sock _sock;
            readonly DataGuard.Caller _me;
            readonly Questionnaire _qn;
            readonly Interview.Session _s;
            readonly bool _serverSpeech;
            readonly JsonObject _cfg;
            readonly bool _ai;
            readonly string _language;
            readonly Phrases _p;
            readonly bool _serverListen;
            readonly Channel<string> _utterances = Channel.CreateUnbounded<string>();
            readonly Channel<(string Text, int? Qid)> _sayQueue = Channel.CreateUnbounded<(string, int?)>();
            readonly List<(string, string)> _recent = new();
            readonly HashSet<int> _revisited = new();
            readonly Dictionary<int, int> _misses = new();   // times in a row a question's answer wasn't understood
            CancellationTokenSource _speakCts;
            volatile bool _speaking, _ttsFailed;
            // the voice can arrive faster than it plays (always, for a one-shot reply): it is still "speaking" until the
            // browser has played what was sent, so talking over it stops it
            long _playUntilTicks;
            bool Speaking => _speaking || DateTime.UtcNow.Ticks < Interlocked.Read(ref _playUntilTicks);
            Dictionary<int, Answer> _answers = new();
            int? _focus;      // an earlier question the person asked to change
            bool _paused, _ended, _started;
            int _turns;

            public Call(VoiceController ctl, WebSocket ws, DataGuard.Caller me, Questionnaire qn, Interview.Session s, bool serverSpeech, JsonObject cfg, string language)
            {
                _ctl = ctl; _sock = new Sock { Ws = ws }; _me = me; _qn = qn; _s = s; _serverSpeech = serverSpeech; _cfg = cfg;
                _language = language; _p = Phrases.For(language); _serverListen = serverSpeech && ctl._speech.Settings.CanRecognize(language);
                _ai = ctl._ai.Enabled(cfg);
            }

            Question Current => _focus is { } f ? _qn.Questions.FirstOrDefault(q => q.Id == f) : _qn.Questions.FirstOrDefault(q => q.Id == _s.CurrentQuestionId);

            async Task Send(JsonObject msg)
            {
                await _sock.Send(msg.ToJsonString());
                if (msg["t"]?.GetValue<string>() is not ("audio-start" or "audio-end")) Broadcast(_s.Id, msg);
            }

            public async Task Run(CancellationToken aborted)
            {
                using var runAs = DataGuard.RunAs(_me);
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(aborted);
                var ct = cts.Token;
                using (var c = Interview.Open()) _answers = Interview.Answers(c, _s.Id);
                await Send(new JsonObject
                {
                    ["t"] = "ready", ["speech"] = _serverSpeech ? "server" : "browser", ["sampleRate"] = NvidiaSpeech.VoiceSampleRate,
                    ["micSampleRate"] = NvidiaSpeech.MicSampleRate, ["ai"] = _ai, ["language"] = _language,
                    ["listen"] = _serverListen ? "server" : "browser", ["questionnaire"] = _qn.ToJson(), ["session"] = _s.ToJson(),
                    ["answers"] = AnswersJson(_qn, _answers),
                });
                NvidiaSpeech.Recognizer rec = null;
                if (_serverListen)
                    rec = _ctl._speech.StartRecognizer(
                        partial =>
                        {
                            if (IsEcho(partial, 2)) return; // the interviewer's own voice
                            if (Speaking && partial.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2) Barge();
                            _ = Send(new JsonObject { ["t"] = "heard", ["text"] = partial, ["final"] = false });
                        },
                        final =>
                        {
                            if (IsEcho(final)) return;
                            _ = Send(new JsonObject { ["t"] = "heard", ["text"] = final, ["final"] = true });
                            _utterances.Writer.TryWrite(final);
                        },
                        err => { _ = Send(new JsonObject { ["t"] = "error", ["message"] = err + " Switching to this browser's listening; you can also type or tap.", ["listen"] = "browser" }); },
                        ct, _language);
                var speaker = Task.Run(() => SpeakLoop(ct), ct);
                var thinker = Task.Run(() => ThinkLoop(ct), ct);
                try { await ReceiveLoop(rec, ct); }
                finally
                {
                    cts.Cancel();
                    _utterances.Writer.TryComplete(); _sayQueue.Writer.TryComplete();
                    if (rec != null) await rec.DisposeAsync();
                    try { await Task.WhenAll(speaker, thinker); } catch { }
                    Broadcast(_s.Id, new JsonObject { ["t"] = "left" });
                }
            }

            async Task ReceiveLoop(NvidiaSpeech.Recognizer rec, CancellationToken ct)
            {
                var buffer = new byte[64 * 1024];
                var ws = _sock.Ws;
                while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    int count = 0; WebSocketReceiveResult r;
                    try
                    {
                        do
                        {
                            r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer, count, buffer.Length - count), ct);
                            if (r.MessageType == WebSocketMessageType.Close) { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); return; }
                            count += r.Count;
                        } while (!r.EndOfMessage && count < buffer.Length);
                    }
                    catch (Exception) { return; }
                    if (r.MessageType == WebSocketMessageType.Binary)
                    {
                        if (rec != null && !_paused) rec.Push(buffer.AsSpan(0, count).ToArray());
                        continue;
                    }
                    JsonObject m;
                    try { m = JsonNode.Parse(Encoding.UTF8.GetString(buffer, 0, count)) as JsonObject; } catch (JsonException) { continue; }
                    if (m == null) continue;
                    try { await Handle(m); }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _ctl._log.LogWarning(ex, "voice message");
                        await Send(new JsonObject { ["t"] = "error", ["message"] = "Something went wrong with that step. Please try again." });
                    }
                }
            }

            async Task Handle(JsonObject m)
            {
                switch (m["t"]?.GetValue<string>())
                {
                    case "start":
                        if (_started) { await AskCurrent(repeat: true); return; }
                        _started = true;
                        var intro = string.IsNullOrWhiteSpace(_qn.Intro) ? string.Format(_p.Intro, _qn.Name) : _qn.Intro;
                        if (_answers.Count > 0) intro = _p.WelcomeBack;
                        Say(intro, null);
                        await AskCurrent();
                        break;
                    case "said":
                        var text = m["text"]?.GetValue<string>()?.Trim();
                        if (!string.IsNullOrEmpty(text)) { Barge(); _utterances.Writer.TryWrite(text.Length > 1000 ? text[..1000] : text); }
                        break;
                    case "tap":
                        await Tap(m["questionId"]?.GetValue<int>() ?? 0, m["value"]);
                        break;
                    case "skip":
                        await Skip(m["questionId"]?.GetValue<int>() ?? 0);
                        break;
                    case "goto":
                        var gid = m["questionId"]?.GetValue<int>() ?? 0;
                        if (_qn.Questions.Any(q => q.Id == gid)) { Barge(); _focus = gid; await AskCurrent(); }
                        break;
                    case "barge":
                        Barge();
                        break;
                }
            }

            // ---- speaking

            void Say(string text, int? qid)
            {
                if (string.IsNullOrWhiteSpace(text)) return;
                _recent.Add(("agent", text));
                using (var c = Interview.Open()) Interview.Turn(c, _s, "agent", text, qid);
                _sayQueue.Writer.TryWrite((text, qid));
            }

            void Barge()
            {
                while (_sayQueue.Reader.TryRead(out _)) { }
                if (Speaking || _speakCts != null)
                {
                    Interlocked.Exchange(ref _playUntilTicks, 0);
                    _speakCts?.Cancel();
                    _ = Send(new JsonObject { ["t"] = "stop-audio" });
                }
            }

            async Task SpeakLoop(CancellationToken ct)
            {
                try
                {
                    await foreach (var (text, qid) in _sayQueue.Reader.ReadAllAsync(ct))
                    {
                        var serverVoice = _serverSpeech && !_ttsFailed;
                        await Send(new JsonObject { ["t"] = "agent", ["text"] = text, ["questionId"] = qid, ["speak"] = !serverVoice });
                        if (!serverVoice) continue;
                        using var speak = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        _speakCts = speak; _speaking = true;
                        try
                        {
                            await Send(new JsonObject { ["t"] = "audio-start" });
                            // the browser plays replies one after another: this one starts when the previous one has finished
                            var queued = new DateTime(Interlocked.Read(ref _playUntilTicks), DateTimeKind.Utc);
                            var playStart = queued > DateTime.UtcNow ? queued : DateTime.UtcNow; long bytes = 0;
                            await foreach (var chunk in _ctl._speech.Synthesize(text, _ctl._speech.Settings.VoiceFor(_qn.VoiceName, _language), speak.Token, _language))
                            {
                                await _sock.SendRaw(chunk, WebSocketMessageType.Binary);
                                bytes += chunk.Length;
                                Interlocked.Exchange(ref _playUntilTicks, playStart.AddSeconds(bytes / (2.0 * NvidiaSpeech.VoiceSampleRate)).Ticks);
                            }
                        }
                        catch (OperationCanceledException) { }
                        catch (SpeechException ex)
                        {
                            // the voice service failed (e.g. a daily limit): the browser speaks from now on, starting with this line
                            _ttsFailed = true;
                            _ctl._log.LogWarning("voice: text-to-speech failed, switching to the browser's voice: {Message}", ex.Message);
                            await Send(new JsonObject { ["t"] = "error", ["message"] = ex.Message + " Switching to this browser's voice.", ["speech"] = "browser" });
                            await Send(new JsonObject { ["t"] = "agent", ["text"] = text, ["questionId"] = qid, ["speak"] = true, ["repeat"] = true });
                        }
                        finally
                        {
                            _speaking = false; _speakCts = null;
                            await Send(new JsonObject { ["t"] = "audio-end" });
                        }
                    }
                }
                catch (OperationCanceledException) { }
            }

            // ---- asking

            async Task AskCurrent(bool repeat = false)
            {
                var q = Current;
                await SendState();
                if (q == null) { await Finish(); return; }
                await Send(new JsonObject { ["t"] = "question", ["question"] = q.ToJson(), ["progress"] = new JsonObject { ["answered"] = _s.Answered, ["total"] = _s.Total } });
                Say(Interviewer.Spoken(q, _p), q.Id);
            }

            async Task SendState() => await Send(StateJson(_qn, _s, _answers));

            async Task Finish()
            {
                var missing = Interview.MissingRequired(_qn, _answers);
                // go back once over required questions that were skipped
                var again = missing.FirstOrDefault(q => _revisited.Add(q.Id));
                if (again != null)
                {
                    _focus = again.Id;
                    Say(_p.FinishSkipped, null);
                    await Send(new JsonObject { ["t"] = "question", ["question"] = again.ToJson(), ["progress"] = new JsonObject { ["answered"] = _s.Answered, ["total"] = _s.Total } });
                    Say(Interviewer.Spoken(again, _p), again.Id);
                    return;
                }
                await Send(new JsonObject { ["t"] = "done", ["missing"] = new JsonArray(missing.Select(q => (JsonNode)q.Id).ToArray()) });
                Say((string.IsNullOrWhiteSpace(_qn.Closing) ? _p.Closing : _qn.Closing) + (missing.Count > 0 ? _p.ClosingMissing : _p.ClosingCheck), null);
            }

            // ---- answering

            async Task<bool> Save(Question q, JsonNode value, string said, double confidence, string source)
            {
                using var c = Interview.Open();
                Interview.Record(c, _s, _qn, new Answer(q.Id, value, said, confidence, source));
                _misses.Remove(q.Id);
                _answers = Interview.Answers(c, _s.Id);
                if (_focus == q.Id) { _focus = null; Interview.Advance(c, _s, _qn, _answers); }
                await SendState();
                return true;
            }

            async Task Tap(int questionId, JsonNode raw)
            {
                var q = _qn.Questions.FirstOrDefault(x => x.Id == questionId);
                if (q == null) return;
                if (!Interview.TryNormalize(q, raw, out var value, out var problem, _p)) { await Send(new JsonObject { ["t"] = "error", ["message"] = problem, ["questionId"] = q.Id }); return; }
                var wasCurrent = Current?.Id == q.Id;
                var before = _s.CurrentQuestionId;
                if (wasCurrent) Barge();
                await Save(q, value, null, 1, "tap");
                using (var c = Interview.Open()) Interview.Turn(c, _s, "person", Interview.Display(q, value) + " (tapped)", q.Id);
                _recent.Add(("person", Interview.Display(q, value)));
                if (_ended || _paused) return;
                if (wasCurrent || _s.CurrentQuestionId != before)
                {
                    if (wasCurrent) Say(_p.Ack(_turns++), q.Id);
                    await AskCurrent();
                }
            }

            async Task Skip(int questionId)
            {
                var q = _qn.Questions.FirstOrDefault(x => x.Id == questionId) ?? Current;
                if (q == null) return;
                Barge();
                await Save(q, null, null, 1, "skip");
                Say(q.Required ? _p.SkippedRequired : _p.SkippedOptional, q.Id);
                await AskCurrent();
            }

            async Task ThinkLoop(CancellationToken ct)
            {
                try
                {
                    while (await _utterances.Reader.WaitToReadAsync(ct))
                    {
                        // join what arrived while we were busy into one utterance
                        var parts = new List<string>();
                        while (_utterances.Reader.TryRead(out var u)) parts.Add(u);
                        var said = string.Join(" ", parts);
                        try { await Think(said, ct); }
                        catch (OperationCanceledException) { throw; }
                        catch (AiException ex)
                        {
                            _ctl._log.LogWarning(ex, "voice interpret");
                            await Send(new JsonObject { ["t"] = "thinking", ["on"] = false });
                            Say(_p.NotProcessed, Current?.Id);
                        }
                        catch (Exception ex)
                        {
                            _ctl._log.LogWarning(ex, "voice turn");
                            await Send(new JsonObject { ["t"] = "thinking", ["on"] = false });
                            await Send(new JsonObject { ["t"] = "error", ["message"] = "Something went wrong with that answer. Please tap it on the screen." });
                        }
                    }
                }
                catch (OperationCanceledException) { }
            }

            static readonly Regex Resume = new(@"\b(continue|resume|ready|go on|carry on|i'?m back|let'?s go|continuer|continuons|prêt|prête|continuar|sigamos|listo|lista|pronto|pronta|weiter|bereit)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

            static readonly Regex Word = new(@"[\p{L}\p{N}']+", RegexOptions.Compiled);
            static List<string> Words(string t) => Word.Matches(t.ToLowerInvariant()).Select(m => m.Value).ToList();

            /// <summary>True when what was "heard" is mostly the interviewer's own recent words (the microphone picked up the
            /// speaker, e.g. browser listening without echo cancellation). Short answers ("yes", "two") are never treated as echo.</summary>
            bool IsEcho(string said, int minWords = 3)
            {
                var words = Words(said);
                if (words.Count == 0) return false;
                var lines = _recent.Where(r => r.Item1 == "agent").TakeLast(3).Select(r => Words(r.Item2)).ToList();
                // short: only an exact repeat of something the interviewer just said ("Thank you." heard back), never "yes" or "two"
                if (words.Count < minWords) return lines.Any(l => l.SequenceEqual(words));
                var agent = new HashSet<string>(lines.SelectMany(l => l));
                return agent.Count > 0 && words.Count(agent.Contains) >= words.Count * 0.7;
            }

            /// <summary>The answer wasn't understood: say why the first time, then offer tapping or typing instead of asking again.</summary>
            async Task Missed(Question q, string reply)
            {
                var n = _misses[q.Id] = _misses.GetValueOrDefault(q.Id) + 1;
                if (n == 1) { Say(reply, q.Id); return; }
                await Send(new JsonObject { ["t"] = "assist", ["questionId"] = q.Id, ["message"] = _p.TroubleShort });
                if (n == 2) Say(_p.Trouble, q.Id);
            }

            async Task Think(string said, CancellationToken ct)
            {
                if (IsEcho(said)) { _ctl._log.LogDebug("voice: ignored echo of the interviewer"); await Send(new JsonObject { ["t"] = "echo", ["text"] = said }); return; }
                var q = Current;
                using (var c = Interview.Open()) Interview.Turn(c, _s, "person", said, q?.Id);
                _recent.Add(("person", said));
                if (_paused)
                {
                    if (!Resume.IsMatch(said)) return;
                    _paused = false;
                    Say(_p.Continue, null);
                    await AskCurrent();
                    return;
                }
                if (q == null)
                {
                    Say(_p.AfterDone, null);
                    return;
                }
                if (!_ai)
                {
                    // no AI: match the words to the question directly
                    if (Interview.TryNormalize(q, said, out var v, out var problem, _p))
                    {
                        await Save(q, v, said, 0.8, "voice");
                        Say(_p.Ack(_turns++), q.Id);
                        await AskCurrent();
                    }
                    else await Missed(q, _p.NotCaught + " " + problem);
                    return;
                }
                await Send(new JsonObject { ["t"] = "thinking", ["on"] = true });
                var byCode = Interview.ByCode(_qn, _answers);
                var upcoming = _qn.Questions.Where(x => x.Id != q.Id && !_answers.ContainsKey(x.Id) && Interview.Applies(x.AskIf, byCode) != false && x.Position > q.Position).ToList();
                var it = await new Interviewer(_ctl._claude, _ctl._ai).Interpret(_cfg, _qn, q, upcoming, _recent.Take(_recent.Count - 1).ToList(), said, ct);
                await Send(new JsonObject { ["t"] = "thinking", ["on"] = false });
                switch (it.Intent)
                {
                    case "answer":
                        if (!Interview.TryNormalize(q, it.Value ?? said, out var value, out var problem, _p))
                        {
                            await Missed(q, string.IsNullOrWhiteSpace(it.Reply) || it.Reply.Length < 4 ? _p.NotCaught + " " + problem : _p.WantRight + " " + problem);
                            return;
                        }
                        await Save(q, value, said, it.Confidence, "voice");
                        foreach (var (code, raw) in it.Extra)
                        {
                            var other = upcoming.FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
                            if (other != null && !_answers.ContainsKey(other.Id) && Interview.TryNormalize(other, raw, out var ov, out _, _p))
                                await Save(other, ov, said, Math.Min(it.Confidence, 0.8), "voice");
                        }
                        Say(string.IsNullOrWhiteSpace(it.Reply) ? _p.Ack(_turns++) : it.Reply, q.Id);
                        await AskCurrent();
                        break;
                    case "skip":
                        await Save(q, null, said, 1, "skip");
                        Say(string.IsNullOrWhiteSpace(it.Reply) ? _p.SkipFine : it.Reply, q.Id);
                        await AskCurrent();
                        break;
                    case "repeat":
                        await AskCurrent(repeat: true);
                        break;
                    case "back":
                        var target = it.Note is { Length: > 0 } code2 ? _qn.Questions.FirstOrDefault(x => x.Code.Equals(code2.Trim(), StringComparison.OrdinalIgnoreCase) && _answers.ContainsKey(x.Id)) : null;
                        if (target != null) { _focus = target.Id; Say(string.IsNullOrWhiteSpace(it.Reply) ? _p.Sure : it.Reply, null); await AskCurrent(); }
                        else Say(_p.SureWhich, q.Id);
                        break;
                    case "pause":
                        _paused = true;
                        Say(string.IsNullOrWhiteSpace(it.Reply) ? _p.Paused : it.Reply, q.Id);
                        break;
                    case "stop":
                        _ended = true;
                        Say(string.IsNullOrWhiteSpace(it.Reply) ? _p.Stopped : it.Reply, null);
                        await Send(new JsonObject { ["t"] = "stopped" });
                        break;
                    case "handoff":
                        _ended = true;
                        using (var c = Interview.Open()) Interview.SetStatus(c, _s, "handoff", flag: it.Note ?? "The person asked for help.");
                        Say(string.IsNullOrWhiteSpace(it.Reply) ? _p.Handoff : it.Reply, null);
                        await Send(new JsonObject { ["t"] = "handoff", ["note"] = it.Note });
                        break;
                    case "question":
                        Say(string.IsNullOrWhiteSpace(it.Reply) ? _p.More : it.Reply, q.Id);
                        break;
                    default: // clarify
                        await Missed(q, string.IsNullOrWhiteSpace(it.Reply) ? _p.More : it.Reply);
                        break;
                }
            }
        }
    }
}
