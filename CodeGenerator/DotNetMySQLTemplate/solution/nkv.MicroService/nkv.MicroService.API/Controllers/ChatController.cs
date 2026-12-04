using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using nkv.MicroService.API.Chat;
using nkv.MicroService.Utility;

namespace nkv.MicroService.API.Controllers
{
    /// <summary>
    /// Team chat and calls (see Chat/ChatStore.cs). Turned on by ui.config.json "chat": true (or {"calls": false} for chat
    /// only). Messages are saved; everything live goes over one WebSocket per open tab: GET /Chat/socket
    ///   server → you  {"t":"hello", me, online}  {"t":"message", message}  {"t":"read", conversationId, userId, messageId}
    ///                 {"t":"typing", conversationId, userId, name}  {"t":"presence", userId, online}  {"t":"conversation", id}
    ///                 calls: {"t":"call-ring", callId, conversationId, from, video}  {"t":"call-joined", callId, peers:[{conn,userId,name}]}
    ///                        {"t":"call-peer-joined", callId, conn, userId, name}  {"t":"call-peer-left", callId, conn}
    ///                        {"t":"call-signal", callId, from, data}  {"t":"call-ended", callId}  {"t":"call-declined", callId, userId}
    ///                        {"t":"call-full", callId}  {"t":"call-state", conversationId, callId, count, video} (a call is on)
    ///   you → server  {"t":"typing", conversationId}
    ///                 {"t":"call-start", conversationId, video}  {"t":"call-join", callId}  {"t":"call-leave", callId}
    ///                 {"t":"call-decline", callId}  {"t":"call-signal", callId, to, data}  (data: an SDP offer/answer or an ICE candidate)
    /// Calls are WebRTC between the browsers (up to 4 people, each connected to each); this server only relays the small
    /// connection messages. Strict networks need a TURN relay: CLOUDFLARE_TURN_KEY_ID + CLOUDFLARE_TURN_API_TOKEN, or
    /// CHAT_TURN_URLS + CHAT_TURN_USERNAME + CHAT_TURN_CREDENTIAL. Live state is kept in this process, so apps with chat
    /// run as one copy (like live rooms).
    /// </summary>
    [ApiController]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class ChatController : ControllerBase
    {
        const string Route = APIEndpoint.Version + "/" + APIEndpoint.APIRoute + "/Chat";
        public const int MaxCall = 4;
        readonly ILogger<ChatController> _log;
        readonly string[] _allowedOrigins;
        public ChatController(ILogger<ChatController> log, IConfiguration config)
        {
            _log = log;
            _allowedOrigins = (config["Cors:AllowedOrigins"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        DataGuard.Caller Me => DataGuard.Current;
        static JsonNode Cfg => DataGuard.Config?["chat"];
        static bool Enabled => Cfg is JsonValue v ? v.GetValueKind() == JsonValueKind.True : Cfg is JsonObject;
        static bool CallsOn => Enabled && !(Cfg is JsonObject o && o["calls"]?.GetValueKind() == JsonValueKind.False);
        static ActionResult Problem(string message, int status = 400) => new ObjectResult(new { message }) { StatusCode = status };
        ActionResult Off() => Problem("Chat isn't turned on for this app.", 404);

        // ------------------------------------------------------------------ REST

        [Authorize, HttpGet, Route(Route + "/status")]
        public ActionResult Status() => Ok(new { enabled = Enabled, calls = CallsOn, maxCall = MaxCall, me = new { id = Me?.UserId, name = Me?.User } });

        [Authorize, HttpGet, Route(Route + "/people")]
        public ActionResult People()
        {
            if (!Enabled) return Off();
            using var c = ChatStore.Open();
            return Ok(ChatStore.People(c, Me).Select(p => new { id = p.Id, name = p.Name, online = Hub.IsOnline(p.Id), you = p.Id == Me.UserId }));
        }

        [Authorize, HttpGet, Route(Route + "/conversations")]
        public ActionResult Conversations()
        {
            if (!Enabled) return Off();
            using var c = ChatStore.Open();
            return Ok(ChatStore.List(c, Me).Select(Json));
        }

        JsonObject Json(ChatStore.Conversation v)
        {
            var others = v.Members.Where(m => m.Id != Me.UserId).ToList();
            return new JsonObject
            {
                ["id"] = v.Id, ["isGroup"] = v.IsGroup,
                ["title"] = v.Title ?? (others.Count == 0 ? Me.User : string.Join(", ", others.Select(m => m.Name))),
                ["members"] = new JsonArray(v.Members.Select(m => (JsonNode)new JsonObject { ["id"] = m.Id, ["name"] = m.Name, ["online"] = Hub.IsOnline(m.Id) }).ToArray()),
                ["readUpTo"] = new JsonObject(v.ReadUpTo.Select(kv => KeyValuePair.Create(kv.Key.ToString(), (JsonNode)kv.Value))),
                ["last"] = v.Last == null ? null : MessageJson(v.Last), ["unread"] = v.Unread,
                ["lastAt"] = DateTime.SpecifyKind(v.LastAt, DateTimeKind.Utc),
                ["call"] = Calls.ForConversation(v.Id) is { } call ? new JsonObject { ["callId"] = call.Id, ["count"] = call.Peers.Count, ["video"] = call.Video } : null,
            };
        }

        static JsonObject MessageJson(ChatStore.Message m) => new()
        {
            ["id"] = m.Id, ["conversationId"] = m.ConversationId, ["userId"] = m.UserId, ["userName"] = m.UserName,
            ["body"] = m.Body, ["kind"] = m.Kind, ["at"] = m.At,
        };

        public sealed class NewConversation { public List<int> userIds { get; set; } public string title { get; set; } }

        [Authorize, HttpPost, Route(Route + "/conversations")]
        public ActionResult Create([FromBody] NewConversation body)
        {
            if (!Enabled) return Off();
            var ids = (body?.userIds ?? new()).Where(i => i != Me.UserId).Distinct().ToList();
            if (ids.Count == 0) return Problem("Pick at least one person.");
            if (ids.Count > 49) return Problem("A conversation can have up to 50 people.");
            using var c = ChatStore.Open();
            var allowed = ChatStore.People(c, Me).Select(p => p.Id).ToHashSet();
            if (ids.Any(i => !allowed.Contains(i))) return Problem("You can't start a conversation with some of these people.", 403);
            var id = ChatStore.Create(c, Me, ids, body.title);
            Hub.Send(ChatStore.MemberIds(c, id), new JsonObject { ["t"] = "conversation", ["id"] = id });
            return Ok(Json(ChatStore.List(c, Me, id).Single()));
        }

        public sealed class ConversationChange { public string title { get; set; } public List<int> addUserIds { get; set; } }

        [Authorize, HttpPut, Route(Route + "/conversations/{id:int}")]
        public ActionResult Change(int id, [FromBody] ConversationChange body)
        {
            if (!Enabled) return Off();
            using var c = ChatStore.Open();
            if (!ChatStore.IsMember(c, Me.Owner, id, Me.UserId)) return Problem("Not found.", 404);
            if (body?.title != null) ChatStore.Rename(c, id, body.title);
            var add = (body?.addUserIds ?? new()).Distinct().ToList();
            if (add.Count > 0)
            {
                var allowed = ChatStore.People(c, Me).Select(p => p.Id).ToHashSet();
                if (add.Any(i => !allowed.Contains(i))) return Problem("You can't add some of these people.", 403);
                if (ChatStore.MemberIds(c, id).Union(add).Count() > 50) return Problem("A conversation can have up to 50 people.");
                ChatStore.AddMembers(c, Me.Owner, id, add);
                var names = ChatStore.People(c, Me).Where(p => add.Contains(p.Id)).Select(p => p.Name);
                Post(c, id, $"{Me.User} added {string.Join(", ", names)}", "system");
            }
            Hub.Send(ChatStore.MemberIds(c, id), new JsonObject { ["t"] = "conversation", ["id"] = id });
            return Ok(Json(ChatStore.List(c, Me, id).Single()));
        }

        [Authorize, HttpGet, Route(Route + "/conversations/{id:int}/messages")]
        public ActionResult Messages(int id, long? before = null, int limit = 50)
        {
            if (!Enabled) return Off();
            using var c = ChatStore.Open();
            if (!ChatStore.IsMember(c, Me.Owner, id, Me.UserId)) return Problem("Not found.", 404);
            return Ok(ChatStore.Messages(c, id, before, Math.Clamp(limit, 1, 200)).Select(MessageJson));
        }

        public sealed class NewMessage { public string body { get; set; } }

        [Authorize, HttpPost, Route(Route + "/conversations/{id:int}/messages")]
        public ActionResult Send(int id, [FromBody] NewMessage body)
        {
            if (!Enabled) return Off();
            var text = body?.body?.Trim();
            if (string.IsNullOrEmpty(text)) return Problem("Write a message.");
            if (text.Length > 4000) return Problem("Messages can be up to 4,000 characters.");
            using var c = ChatStore.Open();
            if (!ChatStore.IsMember(c, Me.Owner, id, Me.UserId)) return Problem("Not found.", 404);
            if (!Hub.Allow(Me.UserId)) return Problem("You're sending messages too fast. Wait a moment.", 429);
            var m = Post(c, id, text, "text");
            // people who aren't connected get a bell notification (and an email if they set one up)
            var offline = ChatStore.MemberIds(c, id).Where(u => u != Me.UserId && !Hub.IsOnline(u)).ToList();
            if (offline.Count > 0)
                try { DataGuard.NotifyUsers(offline, $"{Me.User}: {(text.Length > 80 ? text[..80] + "…" : text)}", "chat", id.ToString(), email: false, actor: Me.User); }
                catch (Exception ex) { _log.LogWarning(ex, "chat notification"); }
            return Ok(MessageJson(m));
        }

        ChatStore.Message Post(System.Data.Common.DbConnection c, int conversationId, string text, string kind)
        {
            var m = ChatStore.Add(c, Me.Owner, conversationId, Me.UserId, Me.User, text, kind);
            Hub.Send(ChatStore.MemberIds(c, conversationId), new JsonObject { ["t"] = "message", ["message"] = MessageJson(m) });
            return m;
        }

        public sealed class ReadMark { public long messageId { get; set; } }

        [Authorize, HttpPost, Route(Route + "/conversations/{id:int}/read")]
        public ActionResult Read(int id, [FromBody] ReadMark body)
        {
            if (!Enabled) return Off();
            using var c = ChatStore.Open();
            if (!ChatStore.IsMember(c, Me.Owner, id, Me.UserId)) return Problem("Not found.", 404);
            ChatStore.MarkRead(c, id, Me.UserId, body?.messageId ?? 0);
            Hub.Send(ChatStore.MemberIds(c, id), new JsonObject { ["t"] = "read", ["conversationId"] = id, ["userId"] = Me.UserId, ["messageId"] = body?.messageId ?? 0 });
            return Ok(new { ok = true });
        }

        /// <summary>STUN/TURN servers for calls. TURN credentials are short-lived (generated per request).</summary>
        [Authorize, HttpGet, Route(Route + "/ice")]
        public async Task<ActionResult> Ice()
        {
            if (!CallsOn) return Off();
            return Ok(new { iceServers = await IceServers.Get(_log, HttpContext.RequestAborted) });
        }

        // ------------------------------------------------------------------ live connection

        bool OriginAllowed()
        {
            var origin = Request.Headers.Origin.ToString();
            if (string.IsNullOrEmpty(origin)) return true;
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var o)) return false;
            if (string.Equals(o.Authority, Request.Host.Value, StringComparison.OrdinalIgnoreCase)) return true;
            return _allowedOrigins.Any(a => a == "*" || string.Equals(a.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
        }

        [Authorize, HttpGet, Route(Route + "/socket")]
        public async Task Socket()
        {
            if (!HttpContext.WebSockets.IsWebSocketRequest) { Response.StatusCode = 400; return; }
            if (!Enabled) { Response.StatusCode = 404; return; }
            if (!OriginAllowed()) { Response.StatusCode = 403; return; }
            var me = Me;
            HashSet<int> contacts;
            using (var c = ChatStore.Open()) contacts = ChatStore.People(c, me).Select(p => p.Id).ToHashSet();
            using var ws = await HttpContext.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(20) });
            var conn = new Hub.Conn(ws, me);
            var first = Hub.Add(conn);
            if (first) Hub.Send(contacts.Where(id => id != me.UserId), new JsonObject { ["t"] = "presence", ["userId"] = me.UserId, ["online"] = true });
            await conn.Send(new JsonObject
            {
                ["t"] = "hello", ["conn"] = conn.Id, ["calls"] = CallsOn, ["maxCall"] = MaxCall,
                ["me"] = new JsonObject { ["id"] = me.UserId, ["name"] = me.User },
                ["online"] = new JsonArray(contacts.Where(Hub.IsOnline).Select(i => (JsonNode)i).ToArray()),
            });
            // calls already going on in this person's conversations (so a page opened later can join)
            using (var c = ChatStore.Open())
                foreach (var v in ChatStore.List(c, me))
                    if (Calls.ForConversation(v.Id) is { } call)
                        await conn.Send(new JsonObject { ["t"] = "call-state", ["conversationId"] = v.Id, ["callId"] = call.Id, ["count"] = call.Peers.Count, ["video"] = call.Video });
            var buffer = new byte[64 * 1024];
            try
            {
                while (ws.State == WebSocketState.Open)
                {
                    int count = 0; WebSocketReceiveResult r;
                    do
                    {
                        r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer, count, buffer.Length - count), HttpContext.RequestAborted);
                        if (r.MessageType == WebSocketMessageType.Close) return;
                        count += r.Count;
                    } while (!r.EndOfMessage && count < buffer.Length);
                    if (r.MessageType != WebSocketMessageType.Text || !r.EndOfMessage) continue; // over 64 KB: ignored
                    JsonObject m;
                    try { m = JsonNode.Parse(Encoding.UTF8.GetString(buffer, 0, count)) as JsonObject; } catch (JsonException) { continue; }
                    if (m == null || !conn.Allow()) continue;
                    try { await Handle(conn, m); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogWarning(ex, "chat socket message"); }
                }
            }
            catch (Exception) { }
            finally
            {
                Calls.LeaveAll(conn);
                if (Hub.Remove(conn)) Hub.Send(contacts.Where(id => id != me.UserId), new JsonObject { ["t"] = "presence", ["userId"] = me.UserId, ["online"] = false });
            }
        }

        async Task Handle(Hub.Conn conn, JsonObject m)
        {
            var me = conn.Caller;
            int Int(string k) => m[k] is JsonValue v && v.TryGetValue<int>(out var i) ? i : 0;
            string Str(string k) => m[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
            switch (Str("t"))
            {
                case "typing":
                {
                    var cid = Int("conversationId");
                    using var c = ChatStore.Open();
                    if (!ChatStore.IsMember(c, me.Owner, cid, me.UserId)) return;
                    Hub.Send(ChatStore.MemberIds(c, cid).Where(u => u != me.UserId), new JsonObject { ["t"] = "typing", ["conversationId"] = cid, ["userId"] = me.UserId, ["name"] = me.User });
                    break;
                }
                case "call-start":
                {
                    if (!CallsOn) return;
                    var cid = Int("conversationId");
                    var video = m["video"] is JsonValue vv && vv.TryGetValue<bool>(out var b) && b;
                    List<int> members;
                    using (var c = ChatStore.Open())
                    {
                        if (!ChatStore.IsMember(c, me.Owner, cid, me.UserId)) return;
                        members = ChatStore.MemberIds(c, cid);
                    }
                    var (call, isNew) = Calls.Start(cid, video, me);
                    if (isNew)
                    {
                        using var c = ChatStore.Open();
                        var msg = ChatStore.Add(c, me.Owner, cid, me.UserId, me.User, video ? "Video call" : "Voice call", "call");
                        Hub.Send(members, new JsonObject { ["t"] = "message", ["message"] = MessageJson(msg) });
                        Hub.Send(members.Where(u => u != me.UserId), new JsonObject
                        {
                            ["t"] = "call-ring", ["callId"] = call.Id, ["conversationId"] = cid, ["video"] = video,
                            ["from"] = new JsonObject { ["id"] = me.UserId, ["name"] = me.User },
                        });
                    }
                    await Join(conn, call, members);
                    break;
                }
                case "call-join":
                {
                    var call = Calls.Get(Str("callId"));
                    if (call == null) { await conn.Send(new JsonObject { ["t"] = "call-ended", ["callId"] = Str("callId") }); return; }
                    List<int> members;
                    using (var c = ChatStore.Open())
                    {
                        if (!ChatStore.IsMember(c, me.Owner, call.ConversationId, me.UserId)) return;
                        members = ChatStore.MemberIds(c, call.ConversationId);
                    }
                    await Join(conn, call, members);
                    break;
                }
                case "call-signal":
                {
                    var call = Calls.Get(Str("callId"));
                    var to = Str("to");
                    if (call == null || to == null || !call.Peers.ContainsKey(conn.Id) || !call.Peers.TryGetValue(to, out var target)) return;
                    await target.Send(new JsonObject { ["t"] = "call-signal", ["callId"] = call.Id, ["from"] = conn.Id, ["data"] = m["data"]?.DeepClone() });
                    break;
                }
                case "call-leave":
                {
                    if (Calls.Get(Str("callId")) is { } call) Leave(conn, call);
                    break;
                }
                case "call-decline":
                {
                    var call = Calls.Get(Str("callId"));
                    if (call == null) return;
                    foreach (var p in call.Peers.Values) await p.Send(new JsonObject { ["t"] = "call-declined", ["callId"] = call.Id, ["userId"] = me.UserId, ["name"] = me.User });
                    // stop it ringing on this person's other tabs
                    Hub.Send(new[] { me.UserId }, new JsonObject { ["t"] = "call-ring-stop", ["callId"] = call.Id });
                    break;
                }
            }
        }

        async Task Join(Hub.Conn conn, Calls.Call call, List<int> members)
        {
            Calls.Call.Peer[] existing;
            lock (call)
            {
                if (call.Peers.ContainsKey(conn.Id)) existing = call.Peers.Values.Where(p => p.Conn.Id != conn.Id).Select(p => p.Info).ToArray();
                else if (call.Peers.Count >= MaxCall) existing = null;
                else
                {
                    existing = call.Peers.Values.Select(p => p.Info).ToArray();
                    call.Peers[conn.Id] = new Calls.Call.Member(conn);
                    if (call.Peers.Count > 1) call.Answered = true;
                }
            }
            if (existing == null) { await conn.Send(new JsonObject { ["t"] = "call-full", ["callId"] = call.Id, ["max"] = MaxCall }); return; }
            conn.Calls.Add(call.Id);
            await conn.Send(new JsonObject
            {
                ["t"] = "call-joined", ["callId"] = call.Id, ["conversationId"] = call.ConversationId, ["video"] = call.Video,
                ["peers"] = new JsonArray(existing.Select(p => (JsonNode)new JsonObject { ["conn"] = p.Conn, ["userId"] = p.UserId, ["name"] = p.Name }).ToArray()),
            });
            foreach (var p in call.Peers.Values.Where(p => p.Conn.Id != conn.Id))
                await p.Send(new JsonObject { ["t"] = "call-peer-joined", ["callId"] = call.Id, ["conn"] = conn.Id, ["userId"] = conn.Caller.UserId, ["name"] = conn.Caller.User });
            // stop ringing on the person's other tabs, and tell everyone in the conversation how many are in the call
            Hub.Send(new[] { conn.Caller.UserId }, new JsonObject { ["t"] = "call-ring-stop", ["callId"] = call.Id });
            Hub.Send(members, new JsonObject { ["t"] = "call-state", ["conversationId"] = call.ConversationId, ["callId"] = call.Id, ["count"] = call.Peers.Count, ["video"] = call.Video });
        }

        static void Leave(Hub.Conn conn, Calls.Call call)
        {
            if (!call.Peers.TryRemove(conn.Id, out _)) return;
            conn.Calls.Remove(call.Id);
            foreach (var p in call.Peers.Values) _ = p.Send(new JsonObject { ["t"] = "call-peer-left", ["callId"] = call.Id, ["conn"] = conn.Id });
            List<int> members;
            using (var c = ChatStore.Open()) members = ChatStore.MemberIds(c, call.ConversationId);
            if (call.Peers.IsEmpty && Calls.End(call))
            {
                var minutes = Math.Max(1, (int)Math.Round((DateTime.UtcNow - call.StartedAt).TotalMinutes));
                using var c = ChatStore.Open();
                var msg = ChatStore.Add(c, conn.Caller.Owner, call.ConversationId, conn.Caller.UserId, conn.Caller.User,
                    call.Answered ? $"Call ended ({minutes} min)" : "Missed call", "call");
                Hub.Send(members, new JsonObject { ["t"] = "message", ["message"] = MessageJson(msg) });
                Hub.Send(members, new JsonObject { ["t"] = "call-ended", ["callId"] = call.Id, ["conversationId"] = call.ConversationId });
            }
            else Hub.Send(members, new JsonObject { ["t"] = "call-state", ["conversationId"] = call.ConversationId, ["callId"] = call.Id, ["count"] = call.Peers.Count, ["video"] = call.Video });
        }

        // ------------------------------------------------------------------ in-process state

        /// <summary>Open chat connections by person (several tabs each).</summary>
        public static class Hub
        {
            public sealed class Conn
            {
                public readonly string Id = Guid.NewGuid().ToString("N")[..12];
                public readonly WebSocket Ws;
                public readonly DataGuard.Caller Caller;
                public readonly HashSet<string> Calls = new();
                readonly SemaphoreSlim _lock = new(1, 1);
                int _window; long _windowStart;
                public Conn(WebSocket ws, DataGuard.Caller caller) { Ws = ws; Caller = caller; }
                public async Task Send(JsonObject msg)
                {
                    if (Ws.State != WebSocketState.Open) return;
                    var bytes = Encoding.UTF8.GetBytes(msg.ToJsonString());
                    await _lock.WaitAsync();
                    try { using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10)); await Ws.SendAsync(bytes, WebSocketMessageType.Text, true, cts.Token); }
                    catch (Exception) { }
                    finally { _lock.Release(); }
                }
                /// <summary>At most 100 messages a second per connection (call set-up sends bursts of connection candidates).</summary>
                public bool Allow()
                {
                    var now = Environment.TickCount64;
                    if (now - _windowStart > 1000) { _windowStart = now; _window = 0; }
                    return ++_window <= 100;
                }
            }

            static readonly ConcurrentDictionary<int, ConcurrentDictionary<string, Conn>> ByUser = new();
            static readonly ConcurrentDictionary<int, (long Start, int Count)> Rate = new();

            /// <summary>Adds a connection; true when it is the person's first (they just came online).</summary>
            public static bool Add(Conn c)
            {
                var set = ByUser.GetOrAdd(c.Caller.UserId, _ => new());
                set[c.Id] = c;
                return set.Count == 1;
            }
            /// <summary>Removes a connection; true when it was the person's last (they went offline).</summary>
            public static bool Remove(Conn c)
            {
                if (!ByUser.TryGetValue(c.Caller.UserId, out var set)) return false;
                set.TryRemove(c.Id, out _);
                return set.IsEmpty;
            }
            public static bool IsOnline(int userId) => ByUser.TryGetValue(userId, out var set) && !set.IsEmpty;
            public static void Send(IEnumerable<int> userIds, JsonObject msg)
            {
                foreach (var u in userIds.Distinct())
                    if (ByUser.TryGetValue(u, out var set))
                        foreach (var c in set.Values) _ = c.Send(msg);
            }
            /// <summary>At most 30 chat messages a minute per person.</summary>
            public static bool Allow(int userId)
            {
                var now = Environment.TickCount64;
                var (start, count) = Rate.AddOrUpdate(userId, (now, 1), (_, v) => now - v.Start > 60_000 ? (now, 1) : (v.Start, v.Count + 1));
                return count <= 30;
            }
        }

        /// <summary>Calls going on, one per conversation.</summary>
        public static class Calls
        {
            public sealed class Call
            {
                public readonly string Id = Guid.NewGuid().ToString("N")[..16];
                public int ConversationId; public bool Video; public DateTime StartedAt = DateTime.UtcNow; public bool Answered;
                public readonly ConcurrentDictionary<string, Member> Peers = new();
                public sealed record Peer(string Conn, int UserId, string Name);
                public sealed class Member
                {
                    public readonly Hub.Conn Conn;
                    public Member(Hub.Conn conn) { Conn = conn; }
                    public Peer Info => new(Conn.Id, Conn.Caller.UserId, Conn.Caller.User);
                    public Task Send(JsonObject m) => Conn.Send(m);
                }
            }

            static readonly ConcurrentDictionary<string, Call> ById = new();
            static readonly ConcurrentDictionary<int, Call> ByConversation = new();

            public static Call Get(string id) => id != null && ById.TryGetValue(id, out var c) ? c : null;
            public static Call ForConversation(int conversationId) => ByConversation.TryGetValue(conversationId, out var c) ? c : null;

            /// <summary>The conversation's call, started if there is none (one call per conversation).</summary>
            public static (Call, bool isNew) Start(int conversationId, bool video, DataGuard.Caller by)
            {
                var created = false;
                var call = ByConversation.GetOrAdd(conversationId, _ => { created = true; return new Call { ConversationId = conversationId, Video = video }; });
                if (created) ById[call.Id] = call;
                return (call, created);
            }

            public static bool End(Call call)
            {
                ByConversation.TryRemove(new KeyValuePair<int, Call>(call.ConversationId, call));
                return ById.TryRemove(call.Id, out _);
            }

            public static void LeaveAll(Hub.Conn conn)
            {
                foreach (var id in conn.Calls.ToList())
                    if (Get(id) is { } call) ChatController.Leave(conn, call);
            }
        }

        /// <summary>ICE servers for calls: public STUN, plus TURN from Cloudflare (short-lived credentials) or a configured server.</summary>
        static class IceServers
        {
            static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
            static (DateTime Until, JsonArray Servers) _cached;

            static string Env(string k) => Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : null;

            public static async Task<JsonArray> Get(ILogger log, CancellationToken ct)
            {
                var list = new JsonArray(new JsonObject { ["urls"] = new JsonArray("stun:stun.cloudflare.com:3478", "stun:stun.l.google.com:19302") });
                if (Env("CHAT_TURN_URLS") is { } urls)
                {
                    list.Add(new JsonObject
                    {
                        ["urls"] = new JsonArray(urls.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(u => (JsonNode)u).ToArray()),
                        ["username"] = Env("CHAT_TURN_USERNAME"), ["credential"] = Env("CHAT_TURN_CREDENTIAL"),
                    });
                    return list;
                }
                if (Env("CLOUDFLARE_TURN_KEY_ID") is { } keyId && Env("CLOUDFLARE_TURN_API_TOKEN") is { } token)
                {
                    if (_cached.Until > DateTime.UtcNow) return (JsonArray)_cached.Servers.DeepClone();
                    try
                    {
                        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://rtc.live.cloudflare.com/v1/turn/keys/{keyId}/credentials/generate-ice-servers")
                        { Content = new StringContent("{\"ttl\":43200}", Encoding.UTF8, "application/json") };
                        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                        using var res = await Http.SendAsync(req, ct);
                        var body = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct));
                        if (res.IsSuccessStatusCode && body?["iceServers"] is JsonArray servers)
                        {
                            _cached = (DateTime.UtcNow.AddHours(6), (JsonArray)servers.DeepClone()); // half the credential's life
                            return servers;
                        }
                        log.LogWarning("Cloudflare TURN credentials: {Status}", (int)res.StatusCode);
                    }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { log.LogWarning(ex, "Cloudflare TURN credentials"); }
                }
                return list;
            }
        }
    }
}
