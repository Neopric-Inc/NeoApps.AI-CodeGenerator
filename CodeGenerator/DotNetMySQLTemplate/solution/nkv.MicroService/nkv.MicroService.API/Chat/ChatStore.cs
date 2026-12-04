using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using nkv.MicroService.Utility;

namespace nkv.MicroService.API.Chat
{
    /// <summary>
    /// Team chat (ui.config.json "chat": true): direct and group conversations between the app's members, with read receipts,
    /// typing, presence and voice/video calls of up to 4 people (WebRTC between the browsers; this server only passes the
    /// short connection messages). Built-in tables, created on first use and kept out of generated screens:
    ///   chat_conversations, chat_members, chat_messages
    /// Who can talk to whom: everyone in the workspace; people of a tenant (customer portals) see their own tenant's people
    /// and the platform staff, never another tenant's.
    /// </summary>
    public static class ChatStore
    {
        public sealed record Person(int Id, string Name, int? Tenant);
        public sealed record Message(long Id, int ConversationId, int UserId, string UserName, string Body, string Kind, DateTime At);
        public sealed class Conversation
        {
            public int Id; public string Title; public bool IsGroup; public int? Tenant; public DateTime LastAt;
            public List<Person> Members = new();
            public Message Last; public int Unread;
            public Dictionary<int, long> ReadUpTo = new();
        }

        static bool _ensured;
        public static DbConnection Open()
        {
            var c = Db.Connection(DataGuard.ConnectionString);
            c.Open();
            if (!_ensured)
            {
                foreach (var (table, body) in new[]
                {
                    ("chat_conversations", $@"conversation_id {Db.AutoId}, owner_name VARCHAR(255) NOT NULL, title VARCHAR(200) NULL,
                        is_group {Db.BoolType} NOT NULL DEFAULT 0, data_tenant INT NULL, created_by_user_id INT NOT NULL,
                        last_message_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP"),
                    ("chat_members", $@"conversation_id INT NOT NULL, user_id INT NOT NULL, owner_name VARCHAR(255) NOT NULL,
                        last_read_message_id BIGINT NOT NULL DEFAULT 0, joined_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                        PRIMARY KEY (conversation_id, user_id), KEY chat_members_user (user_id)"),
                    ("chat_messages", $@"message_id {Db.BigAutoId}, conversation_id INT NOT NULL, owner_name VARCHAR(255) NOT NULL,
                        user_id INT NOT NULL, user_name VARCHAR(255) NOT NULL, body {Db.TextType} NOT NULL, kind VARCHAR(10) NOT NULL DEFAULT 'text',
                        createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, KEY chat_messages_conv (conversation_id, message_id)"),
                })
                {
                    using var cmd = Db.Command(Db.CreateTableIfMissing(table, body), c);
                    Db.Execute(cmd);
                }
                _ensured = true;
            }
            return c;
        }

        static DbCommand Cmd(DbConnection c, string sql, params (string, object)[] ps)
        {
            var cmd = Db.Command(sql, c);
            foreach (var (k, v) in ps) cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
            return cmd;
        }

        /// <summary>The people this caller may chat with (active members of the workspace, tenant rules applied), themselves included.</summary>
        public static List<Person> People(DbConnection c, DataGuard.Caller me)
        {
            var list = new List<Person>();
            using var cmd = Cmd(c, @"SELECT u.user_id, u.username, ut.tenant_id FROM users u LEFT JOIN user_tenants ut ON ut.user_id = u.user_id
                WHERE u.isActive = 1 AND u.user_id IN (SELECT DISTINCT p.user_id FROM permissionmatrix p WHERE p.owner_name = @o AND p.user_id IS NOT NULL)
                ORDER BY u.username", ("@o", me.Owner));
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var p = new Person(Convert.ToInt32(r[0]), (string)r[1], r[2] is DBNull ? null : Convert.ToInt32(r[2]));
                // tenant people: their own tenant and platform staff; platform staff: everyone
                if (me.Tenant == null || p.Tenant == null || p.Tenant == me.Tenant) list.Add(p);
            }
            return list;
        }

        public static List<int> MemberIds(DbConnection c, int conversationId)
        {
            var ids = new List<int>();
            using var cmd = Cmd(c, "SELECT user_id FROM chat_members WHERE conversation_id = @c", ("@c", conversationId));
            using var r = cmd.ExecuteReader();
            while (r.Read()) ids.Add(Convert.ToInt32(r[0]));
            return ids;
        }

        public static bool IsMember(DbConnection c, string owner, int conversationId, int userId)
        {
            using var cmd = Cmd(c, @"SELECT 1 FROM chat_members m JOIN chat_conversations v ON v.conversation_id = m.conversation_id
                WHERE m.conversation_id = @c AND m.user_id = @u AND v.owner_name = @o", ("@c", conversationId), ("@u", userId), ("@o", owner));
            return cmd.ExecuteScalar() != null;
        }

        /// <summary>The direct conversation between two people, created if needed; or a new group.</summary>
        public static int Create(DbConnection c, DataGuard.Caller me, List<int> others, string title)
        {
            others = others.Where(id => id != me.UserId).Distinct().ToList();
            if (others.Count == 1 && string.IsNullOrWhiteSpace(title))
            {
                using var find = Cmd(c, @"SELECT v.conversation_id FROM chat_conversations v
                    WHERE v.owner_name = @o AND v.is_group = 0
                      AND EXISTS (SELECT 1 FROM chat_members a WHERE a.conversation_id = v.conversation_id AND a.user_id = @me)
                      AND EXISTS (SELECT 1 FROM chat_members b WHERE b.conversation_id = v.conversation_id AND b.user_id = @other)",
                    ("@o", me.Owner), ("@me", me.UserId), ("@other", others[0]));
                if (find.ExecuteScalar() is { } existing and not DBNull) return Convert.ToInt32(existing);
            }
            var isGroup = others.Count > 1 || !string.IsNullOrWhiteSpace(title);
            using var tx = c.BeginTransaction();
            using var ins = Cmd(c, $@"INSERT INTO chat_conversations (owner_name, title, is_group, data_tenant, created_by_user_id, last_message_at)
                VALUES (@o, @t, @g, @tn, @u, {Db.UtcNow})", ("@o", me.Owner), ("@t", string.IsNullOrWhiteSpace(title) ? null : title.Trim()[..Math.Min(200, title.Trim().Length)]),
                ("@g", isGroup ? 1 : 0), ("@tn", me.Tenant), ("@u", me.UserId));
            ins.Transaction = tx;
            var id = Convert.ToInt32(Db.InsertReturningId(ins));
            foreach (var u in others.Append(me.UserId))
            {
                using var m = Cmd(c, "INSERT INTO chat_members (conversation_id, user_id, owner_name) VALUES (@c, @u, @o)", ("@c", id), ("@u", u), ("@o", me.Owner));
                m.Transaction = tx;
                m.ExecuteNonQuery();
            }
            tx.Commit();
            return id;
        }

        public static void AddMembers(DbConnection c, string owner, int conversationId, IEnumerable<int> userIds)
        {
            var existing = MemberIds(c, conversationId).ToHashSet();
            foreach (var u in userIds.Where(u => !existing.Contains(u)).Distinct())
            {
                using var m = Cmd(c, "INSERT INTO chat_members (conversation_id, user_id, owner_name) VALUES (@c, @u, @o)", ("@c", conversationId), ("@u", u), ("@o", owner));
                m.ExecuteNonQuery();
            }
            using var g = Cmd(c, "UPDATE chat_conversations SET is_group = 1 WHERE conversation_id = @c", ("@c", conversationId));
            g.ExecuteNonQuery();
        }

        public static void Rename(DbConnection c, int conversationId, string title)
        {
            using var u = Cmd(c, "UPDATE chat_conversations SET title = @t WHERE conversation_id = @c",
                ("@t", string.IsNullOrWhiteSpace(title) ? null : title.Trim()[..Math.Min(200, title.Trim().Length)]), ("@c", conversationId));
            u.ExecuteNonQuery();
        }

        /// <summary>The caller's conversations, most recent first, with members, last message and unread count.</summary>
        public static List<Conversation> List(DbConnection c, DataGuard.Caller me, int? only = null)
        {
            var convs = new Dictionary<int, Conversation>();
            using (var cmd = Cmd(c, $@"SELECT v.conversation_id, v.title, v.is_group, v.data_tenant, v.last_message_at, m.last_read_message_id
                FROM chat_conversations v JOIN chat_members m ON m.conversation_id = v.conversation_id AND m.user_id = @u
                WHERE v.owner_name = @o{(only != null ? " AND v.conversation_id = @only" : "")} ORDER BY v.last_message_at DESC",
                ("@u", me.UserId), ("@o", me.Owner), ("@only", only)))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    var conv = new Conversation
                    {
                        Id = Convert.ToInt32(r[0]), Title = r[1] as string, IsGroup = Convert.ToInt32(r[2]) == 1,
                        Tenant = r[3] is DBNull ? null : Convert.ToInt32(r[3]), LastAt = (DateTime)r[4],
                    };
                    conv.ReadUpTo[me.UserId] = Convert.ToInt64(r[5]);
                    convs[conv.Id] = conv;
                }
            if (convs.Count == 0) return new();
            var ids = string.Join(",", convs.Keys);
            using (var cmd = Cmd(c, $@"SELECT m.conversation_id, u.user_id, u.username, m.last_read_message_id FROM chat_members m JOIN users u ON u.user_id = m.user_id
                WHERE m.conversation_id IN ({ids}) ORDER BY u.username"))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    var conv = convs[Convert.ToInt32(r[0])];
                    conv.Members.Add(new Person(Convert.ToInt32(r[1]), (string)r[2], null));
                    conv.ReadUpTo[Convert.ToInt32(r[1])] = Convert.ToInt64(r[3]);
                }
            using (var cmd = Cmd(c, $@"SELECT x.message_id, x.conversation_id, x.user_id, x.user_name, x.body, x.kind, x.createdAt FROM chat_messages x
                JOIN (SELECT conversation_id, MAX(message_id) mid FROM chat_messages WHERE conversation_id IN ({ids}) GROUP BY conversation_id) l ON l.mid = x.message_id"))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) convs[Convert.ToInt32(r[1])].Last = ReadMessage(r);
            using (var cmd = Cmd(c, $@"SELECT x.conversation_id, COUNT(*) FROM chat_messages x JOIN chat_members m ON m.conversation_id = x.conversation_id AND m.user_id = @u
                WHERE x.conversation_id IN ({ids}) AND x.message_id > m.last_read_message_id AND x.user_id <> @u GROUP BY x.conversation_id", ("@u", me.UserId)))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) convs[Convert.ToInt32(r[0])].Unread = Convert.ToInt32(r[1]);
            return convs.Values.ToList();
        }

        static Message ReadMessage(DbDataReader r) => new(Convert.ToInt64(r["message_id"]), Convert.ToInt32(r["conversation_id"]), Convert.ToInt32(r["user_id"]),
            (string)r["user_name"], (string)r["body"], (string)r["kind"], DateTime.SpecifyKind((DateTime)r["createdAt"], DateTimeKind.Utc));

        public static List<Message> Messages(DbConnection c, int conversationId, long? before, int limit)
        {
            var list = new List<Message>();
            using var cmd = Cmd(c, $@"SELECT {Db.Top(limit)}message_id, conversation_id, user_id, user_name, body, kind, createdAt FROM chat_messages
                WHERE conversation_id = @c{(before != null ? " AND message_id < @b" : "")} ORDER BY message_id DESC{Db.LimitEnd(limit)}",
                ("@c", conversationId), ("@b", before));
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(ReadMessage(r));
            list.Reverse();
            return list;
        }

        public static Message Add(DbConnection c, string owner, int conversationId, int userId, string userName, string body, string kind = "text")
        {
            using var ins = Cmd(c, $@"INSERT INTO chat_messages (conversation_id, owner_name, user_id, user_name, body, kind, createdAt)
                VALUES (@c, @o, @u, @n, @b, @k, {Db.UtcNow})", ("@c", conversationId), ("@o", owner), ("@u", userId), ("@n", userName), ("@b", body), ("@k", kind));
            var id = Convert.ToInt64(Db.InsertReturningId(ins));
            using var up = Cmd(c, $"UPDATE chat_conversations SET last_message_at = {Db.UtcNow} WHERE conversation_id = @c", ("@c", conversationId));
            up.ExecuteNonQuery();
            if (kind == "text") MarkRead(c, conversationId, userId, id);
            return new Message(id, conversationId, userId, userName, body, kind, DateTime.UtcNow);
        }

        public static void MarkRead(DbConnection c, int conversationId, int userId, long messageId)
        {
            using var up = Cmd(c, @"UPDATE chat_members SET last_read_message_id = @m WHERE conversation_id = @c AND user_id = @u AND last_read_message_id < @m",
                ("@m", messageId), ("@c", conversationId), ("@u", userId));
            up.ExecuteNonQuery();
        }
    }
}
