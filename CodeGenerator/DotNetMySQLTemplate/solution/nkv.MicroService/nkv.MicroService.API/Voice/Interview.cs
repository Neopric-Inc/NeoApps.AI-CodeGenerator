using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using nkv.MicroService.Utility;

namespace nkv.MicroService.API.Voice
{
    /// <summary>
    /// Voice interviews: questionnaires an admin designs in the app (no config, no code), taken by talking with an AI
    /// interviewer, tapping options, or typing. The questionnaire (order, branching, answer types, required) is run by this
    /// engine, not by the AI: the AI only words replies, asks follow-ups and turns what the person said into a value, which
    /// the engine checks before it is saved. Built-in tables (created on first use, kept out of generated screens):
    ///   voice_questionnaires, voice_questions, voice_sessions, voice_answers, voice_turns
    /// Branching ("ask_if" on a question), JSON:
    ///   {"q":"smoker","eq":"Yes"}  {"q":"age","gte":65}  {"q":"symptoms","in":["Fever","Cough"]}  {"q":"x","answered":true}
    ///   {"all":[...]}  {"any":[...]}   ("q" is another question's code; "in" on a multi-choice answer = any overlap)
    /// </summary>
    public sealed class Question
    {
        public int Id, Position;
        public string Code, Prompt, Kind, Unit, Help, TargetColumn;
        public List<string> Options = new();
        public double? Min, Max;
        public bool Required;
        public JsonNode AskIf;

        public static readonly string[] Kinds = { "text", "number", "yesno", "choice", "multi", "scale", "date" };

        public JsonObject ToJson() => new()
        {
            ["id"] = Id, ["position"] = Position, ["code"] = Code, ["prompt"] = Prompt, ["kind"] = Kind,
            ["options"] = new JsonArray(Options.Select(o => (JsonNode)o).ToArray()), ["min"] = Min, ["max"] = Max, ["unit"] = Unit,
            ["required"] = Required, ["askIf"] = AskIf?.DeepClone(), ["help"] = Help, ["targetColumn"] = TargetColumn,
        };
    }

    public sealed class Questionnaire
    {
        public int Id;
        public string Name, Purpose, Intro, Closing, Tone, VoiceName, TargetTable, Who, Language;
        public bool Published;
        public List<Question> Questions = new();

        public JsonObject ToJson(bool withQuestions = true)
        {
            var o = new JsonObject
            {
                ["id"] = Id, ["name"] = Name, ["purpose"] = Purpose, ["intro"] = Intro, ["closing"] = Closing, ["tone"] = Tone,
                ["voice"] = VoiceName, ["language"] = Language, ["targetTable"] = TargetTable, ["who"] = Who, ["published"] = Published,
                ["questionCount"] = Questions.Count,
            };
            if (withQuestions) o["questions"] = new JsonArray(Questions.Select(q => (JsonNode)q.ToJson()).ToArray());
            return o;
        }
    }

    public sealed record Answer(int QuestionId, JsonNode Value, string Said, double Confidence, string Source);

    public static class Interview
    {
        // ------------------------------------------------------------------ tables

        static bool _ensured;
        public static DbConnection Open()
        {
            var c = Db.Connection(DataGuard.ConnectionString);
            c.Open();
            if (!_ensured)
            {
                foreach (var (table, body) in new[]
                {
                    ("voice_questionnaires", $@"questionnaire_id {Db.AutoId}, owner_name VARCHAR(255) NOT NULL, name VARCHAR(200) NOT NULL,
                        purpose {Db.TextType} NULL, intro {Db.TextType} NULL, closing {Db.TextType} NULL, tone {Db.TextType} NULL,
                        voice VARCHAR(100) NULL, language VARCHAR(20) NULL, target_table VARCHAR(64) NULL, who VARCHAR(20) NOT NULL DEFAULT 'members',
                        is_published {Db.BoolType} NOT NULL DEFAULT 0, created_by_user VARCHAR(255) NOT NULL,
                        createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP"),
                    ("voice_questions", $@"question_id {Db.AutoId}, questionnaire_id INT NOT NULL, owner_name VARCHAR(255) NOT NULL,
                        position INT NOT NULL, code VARCHAR(64) NOT NULL, prompt {Db.TextType} NOT NULL, kind VARCHAR(20) NOT NULL,
                        options {Db.TextType} NULL, min_value DOUBLE NULL, max_value DOUBLE NULL, unit VARCHAR(30) NULL,
                        required {Db.BoolType} NOT NULL DEFAULT 1, ask_if {Db.TextType} NULL, help {Db.TextType} NULL,
                        target_column VARCHAR(64) NULL, KEY voice_questions_q (questionnaire_id)"),
                    ("voice_sessions", $@"session_id {Db.AutoId}, owner_name VARCHAR(255) NOT NULL, questionnaire_id INT NOT NULL,
                        user_id INT NOT NULL, user_name VARCHAR(255) NOT NULL, data_tenant INT NULL, status VARCHAR(20) NOT NULL, current_question_id INT NULL,
                        answered INT NOT NULL DEFAULT 0, total INT NOT NULL DEFAULT 0, record_id VARCHAR(64) NULL, flag {Db.TextType} NULL,
                        started_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, ended_at DATETIME NULL,
                        modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, KEY voice_sessions_q (questionnaire_id)"),
                    ("voice_answers", $@"answer_id {Db.AutoId}, session_id INT NOT NULL, owner_name VARCHAR(255) NOT NULL, question_id INT NOT NULL,
                        value {Db.TextType} NULL, said {Db.TextType} NULL, confidence DOUBLE NULL, source VARCHAR(10) NOT NULL,
                        createdAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, modifiedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                        UNIQUE KEY voice_answers_sq (session_id, question_id)"),
                    ("voice_turns", $@"turn_id {Db.BigAutoId}, session_id INT NOT NULL, owner_name VARCHAR(255) NOT NULL, speaker VARCHAR(10) NOT NULL,
                        text {Db.TextType} NOT NULL, question_id INT NULL, at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, KEY voice_turns_s (session_id)"),
                })
                {
                    using var cmd = Db.Command(Db.CreateTableIfMissing(table, body), c);
                    Db.Execute(cmd);
                }
                // columns added after the first release
                foreach (var (table, col, def) in new[] { ("voice_questionnaires", "language", "VARCHAR(20) NULL"), ("voice_questionnaires", "seed_hash", "VARCHAR(64) NULL") })
                {
                    try { using var probe = Db.Command($"SELECT {col} FROM {table} WHERE 1 = 0", c); probe.ExecuteNonQuery(); }
                    catch (DbException) { using var add = Db.Command($"ALTER TABLE {table} ADD {col} {def}", c); add.ExecuteNonQuery(); }
                }
                _ensured = true;
            }
            return c;
        }

        /// <summary>The app table's name as stored, or null (never a built-in table).</summary>
        public static string KnownTable(string name) => DataGuard.KnownTable(name);

        static DbCommand Cmd(DbConnection c, string sql, params (string, object)[] ps)
        {
            var cmd = Db.Command(sql, c);
            foreach (var (k, v) in ps) cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
            return cmd;
        }

        // ------------------------------------------------------------------ questionnaires

        public static List<Questionnaire> List(DbConnection c, string owner)
        {
            var list = new List<Questionnaire>();
            using (var cmd = Cmd(c, "SELECT * FROM voice_questionnaires WHERE owner_name = @o ORDER BY name", ("@o", owner)))
            using (var r = cmd.ExecuteReader()) while (r.Read()) list.Add(ReadQn(r));
            var counts = new Dictionary<int, int>();
            using (var cmd = Cmd(c, "SELECT questionnaire_id, COUNT(*) n FROM voice_questions WHERE owner_name = @o GROUP BY questionnaire_id", ("@o", owner)))
            using (var r = cmd.ExecuteReader()) while (r.Read()) counts[Convert.ToInt32(r[0])] = Convert.ToInt32(r[1]);
            foreach (var q in list) q.Questions = Enumerable.Range(0, counts.GetValueOrDefault(q.Id)).Select(_ => (Question)null).ToList();
            return list;
        }

        static Questionnaire ReadQn(DbDataReader r) => new()
        {
            Id = Convert.ToInt32(r["questionnaire_id"]), Name = (string)r["name"], Purpose = r["purpose"] as string, Intro = r["intro"] as string,
            Closing = r["closing"] as string, Tone = r["tone"] as string, VoiceName = r["voice"] as string, TargetTable = r["target_table"] as string,
            Who = r["who"] as string ?? "members", Language = r["language"] as string, Published = Convert.ToInt32(r["is_published"]) == 1,
        };

        public static Questionnaire Load(DbConnection c, string owner, int id)
        {
            Questionnaire qn = null;
            using (var cmd = Cmd(c, "SELECT * FROM voice_questionnaires WHERE questionnaire_id = @id AND owner_name = @o", ("@id", id), ("@o", owner)))
            using (var r = cmd.ExecuteReader()) if (r.Read()) qn = ReadQn(r);
            if (qn == null) return null;
            using (var cmd = Cmd(c, "SELECT * FROM voice_questions WHERE questionnaire_id = @id AND owner_name = @o ORDER BY position, question_id", ("@id", id), ("@o", owner)))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                    qn.Questions.Add(new Question
                    {
                        Id = Convert.ToInt32(r["question_id"]), Position = Convert.ToInt32(r["position"]), Code = (string)r["code"],
                        Prompt = (string)r["prompt"], Kind = (string)r["kind"], Unit = r["unit"] as string, Help = r["help"] as string,
                        TargetColumn = r["target_column"] as string, Required = Convert.ToInt32(r["required"]) == 1,
                        Min = r["min_value"] is DBNull ? null : Convert.ToDouble(r["min_value"]),
                        Max = r["max_value"] is DBNull ? null : Convert.ToDouble(r["max_value"]),
                        Options = r["options"] is string os && os.Length > 0 ? JsonSerializer.Deserialize<List<string>>(os) ?? new() : new(),
                        AskIf = r["ask_if"] is string ai && ai.Length > 0 ? JsonNode.Parse(ai) : null,
                    });
            return qn;
        }

        /// <summary>Checks and normalises a questionnaire sent by the editor (or imported as JSON). Returns problems in plain words.</summary>
        public static List<string> Validate(JsonObject body, out Questionnaire qn)
        {
            var problems = new List<string>();
            string S(JsonNode n, int max) { var s = n is JsonValue v && v.TryGetValue<string>(out var x) ? x.Trim() : null; return string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max] : s; }
            qn = new Questionnaire
            {
                Name = S(body["name"], 200), Purpose = S(body["purpose"], 4000), Intro = S(body["intro"], 4000), Closing = S(body["closing"], 4000),
                Tone = S(body["tone"], 4000), VoiceName = S(body["voice"], 100), TargetTable = S(body["targetTable"], 64),
                Language = S(body["language"], 20),
                Who = S(body["who"], 20) is "admins" ? "admins" : "members",
                Published = body["published"] is JsonValue pv && pv.TryGetValue<bool>(out var pb) && pb,
            };
            if (qn.Name == null) problems.Add("Give the questionnaire a name.");
            if (qn.TargetTable != null && KnownTable(qn.TargetTable) is not { } tt) { problems.Add($"There is no table called {qn.TargetTable}."); qn.TargetTable = null; }
            else if (qn.TargetTable != null) qn.TargetTable = KnownTable(qn.TargetTable);
            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pos = 0;
            foreach (var n in body["questions"] as JsonArray ?? new JsonArray())
            {
                if (n is not JsonObject o) continue;
                pos++;
                var q = new Question
                {
                    Id = o["id"] is JsonValue iv && iv.TryGetValue<int>(out var id) ? id : 0, Position = pos,
                    Prompt = S(o["prompt"], 2000), Kind = (S(o["kind"], 20) ?? "text").ToLowerInvariant(), Unit = S(o["unit"], 30),
                    Help = S(o["help"], 2000), TargetColumn = S(o["targetColumn"], 64),
                    Required = o["required"] is not JsonValue rv || !rv.TryGetValue<bool>(out var rb) || rb,
                    Min = o["min"] is JsonValue mn && mn.TryGetValue<double>(out var mnv) ? mnv : null,
                    Max = o["max"] is JsonValue mx && mx.TryGetValue<double>(out var mxv) ? mxv : null,
                    AskIf = o["askIf"] is JsonObject a && a.Count > 0 ? a.DeepClone() : null,
                };
                q.Code = Slug(S(o["code"], 64) ?? q.Prompt ?? ("q" + pos), pos);
                while (!codes.Add(q.Code)) q.Code += "_" + pos;
                if (o["options"] is JsonArray opts)
                    q.Options = opts.Select(x => S(x, 200)).Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase).Take(50).ToList();
                if (q.Prompt == null) problems.Add($"Question {pos} has no wording.");
                if (!Question.Kinds.Contains(q.Kind)) problems.Add($"Question {pos}: the answer type must be one of {string.Join(", ", Question.Kinds)}.");
                if ((q.Kind is "choice" or "multi") && q.Options.Count < 2) problems.Add($"Question {pos} needs at least two options.");
                if (q.Kind == "scale") { q.Min ??= 0; q.Max ??= 10; }
                if (q.Min != null && q.Max != null && q.Min > q.Max) problems.Add($"Question {pos}: the lowest value is above the highest.");
                if (q.TargetColumn != null)
                {
                    if (qn.TargetTable == null) q.TargetColumn = null;
                    else if (DataGuard.TryKnownColumn(qn.TargetTable, q.TargetColumn) is { } col) q.TargetColumn = col;
                    else { problems.Add($"Question {pos}: {qn.TargetTable} has no column {q.TargetColumn}."); q.TargetColumn = null; }
                }
                qn.Questions.Add(q);
            }
            if (qn.Questions.Count == 0) problems.Add("Add at least one question.");
            if (qn.Questions.Count > 200) problems.Add("A questionnaire can have up to 200 questions.");
            foreach (var q in qn.Questions.Where(q => q.AskIf != null))
                foreach (var refCode in Refs(q.AskIf))
                {
                    var target = qn.Questions.FirstOrDefault(x => x.Code.Equals(refCode, StringComparison.OrdinalIgnoreCase));
                    if (target == null) problems.Add($"Question {q.Position} depends on \"{refCode}\", which isn't a question code.");
                    else if (target.Position >= q.Position) problems.Add($"Question {q.Position} depends on question {target.Position}, which comes after it.");
                }
            return problems;
        }

        static string Slug(string s, int pos)
        {
            var words = new string(s.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : ' ').ToArray())
                .Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(4);
            var slug = string.Join("_", words);
            if (slug.Length == 0 || char.IsDigit(slug[0])) slug = "q" + pos + (slug.Length > 0 ? "_" + slug : "");
            return slug.Length > 40 ? slug[..40] : slug;
        }

        static IEnumerable<string> Refs(JsonNode cond)
        {
            if (cond is not JsonObject o) yield break;
            if (o["q"] is JsonValue v && v.TryGetValue<string>(out var code)) yield return code;
            foreach (var key in new[] { "all", "any" })
                if (o[key] is JsonArray arr) foreach (var x in arr) foreach (var r in Refs(x)) yield return r;
        }

        /// <summary>Saves a questionnaire. Existing questions keep their ids (so past answers stay linked); removed ones are deleted.</summary>
        public static int Save(DbConnection c, string owner, string by, int? id, Questionnaire qn, string seedHash = null)
        {
            using var tx = c.BeginTransaction();
            if (id == null)
            {
                using var ins = Cmd(c, @"INSERT INTO voice_questionnaires (owner_name, name, purpose, intro, closing, tone, voice, language, target_table, who, is_published, created_by_user, seed_hash)
                    VALUES (@o, @n, @p, @i, @cl, @t, @v, @lg, @tt, @w, @pub, @by, @sh)", ("@o", owner), ("@lg", qn.Language), ("@sh", seedHash), ("@n", qn.Name), ("@p", qn.Purpose), ("@i", qn.Intro),
                    ("@cl", qn.Closing), ("@t", qn.Tone), ("@v", qn.VoiceName), ("@tt", qn.TargetTable), ("@w", qn.Who), ("@pub", qn.Published ? 1 : 0), ("@by", by));
                ins.Transaction = tx;
                id = Convert.ToInt32(Db.InsertReturningId(ins));
            }
            else
            {
                using var up = Cmd(c, $@"UPDATE voice_questionnaires SET name=@n, purpose=@p, intro=@i, closing=@cl, tone=@t, voice=@v, language=@lg, target_table=@tt, who=@w,
                    is_published=@pub, seed_hash=@sh, modifiedAt={Db.Now} WHERE questionnaire_id=@id AND owner_name=@o", ("@o", owner), ("@id", id), ("@n", qn.Name),
                    ("@p", qn.Purpose), ("@i", qn.Intro), ("@cl", qn.Closing), ("@t", qn.Tone), ("@v", qn.VoiceName), ("@tt", qn.TargetTable), ("@w", qn.Who),
                    ("@pub", qn.Published ? 1 : 0), ("@lg", qn.Language), ("@sh", seedHash));
                up.Transaction = tx;
                if (up.ExecuteNonQuery() == 0) { tx.Rollback(); return 0; }
            }
            var existing = new HashSet<int>();
            using (var cmd = Cmd(c, "SELECT question_id FROM voice_questions WHERE questionnaire_id=@id AND owner_name=@o", ("@id", id), ("@o", owner)))
            {
                cmd.Transaction = tx;
                using var r = cmd.ExecuteReader();
                while (r.Read()) existing.Add(Convert.ToInt32(r[0]));
            }
            var kept = new HashSet<int>();
            foreach (var q in qn.Questions)
            {
                var ps = new (string, object)[] { ("@qid", id), ("@o", owner), ("@pos", q.Position), ("@code", q.Code), ("@pr", q.Prompt), ("@k", q.Kind),
                    ("@opt", q.Options.Count > 0 ? JsonSerializer.Serialize(q.Options) : null), ("@mn", q.Min), ("@mx", q.Max), ("@u", q.Unit),
                    ("@req", q.Required ? 1 : 0), ("@ai", q.AskIf?.ToJsonString()), ("@h", q.Help), ("@tc", q.TargetColumn), ("@id", q.Id) };
                if (q.Id > 0 && existing.Contains(q.Id))
                {
                    using var up = Cmd(c, @"UPDATE voice_questions SET position=@pos, code=@code, prompt=@pr, kind=@k, options=@opt, min_value=@mn, max_value=@mx,
                        unit=@u, required=@req, ask_if=@ai, help=@h, target_column=@tc WHERE question_id=@id AND questionnaire_id=@qid AND owner_name=@o", ps);
                    up.Transaction = tx;
                    up.ExecuteNonQuery();
                    kept.Add(q.Id);
                }
                else
                {
                    using var ins = Cmd(c, @"INSERT INTO voice_questions (questionnaire_id, owner_name, position, code, prompt, kind, options, min_value, max_value, unit,
                        required, ask_if, help, target_column) VALUES (@qid, @o, @pos, @code, @pr, @k, @opt, @mn, @mx, @u, @req, @ai, @h, @tc)", ps);
                    ins.Transaction = tx;
                    ins.ExecuteNonQuery();
                }
            }
            foreach (var gone in existing.Except(kept))
            {
                using var del = Cmd(c, "DELETE FROM voice_questions WHERE question_id=@id AND owner_name=@o", ("@id", gone), ("@o", owner));
                del.Transaction = tx;
                del.ExecuteNonQuery();
            }
            tx.Commit();
            return id.Value;
        }

        // ------------------------------------------------------------------ questionnaires from the app plan

        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _seeded = new();

        /// <summary>
        /// Questionnaires written in the app plan (ui.config.json "voice": {"questionnaires": [...]}) appear in the app without
        /// an import: created on first use and updated when the plan changes, unless an admin has edited them in the app since
        /// (then the app's version is kept). Matched by name; question ids are kept by code, so past answers stay linked.
        /// </summary>
        public static void EnsureSeeded(DbConnection c, string owner, string by, Action<string> warn = null)
        {
            if (owner == null || DataGuard.Config?["voice"]?["questionnaires"] is not JsonArray list || list.Count == 0) return;
            var all = Hash(list.ToJsonString());
            if (_seeded.TryGetValue(owner, out var done) && done == all) return;
            foreach (var node in list.OfType<JsonObject>())
            {
                var body = (JsonObject)node.DeepClone();
                if (body["published"] == null) body["published"] = true;
                var problems = Validate(body, out var qn);
                if (problems.Count > 0) { warn?.Invoke($"voice questionnaire \"{body["name"]}\" in the app plan: {problems[0]}"); continue; }
                var h = Hash(body.ToJsonString());
                int? id = null; string current = null;
                using (var cmd = Cmd(c, "SELECT questionnaire_id, seed_hash FROM voice_questionnaires WHERE owner_name = @o AND name = @n", ("@o", owner), ("@n", qn.Name)))
                using (var r = cmd.ExecuteReader())
                    if (r.Read()) { id = Convert.ToInt32(r[0]); current = r[1] as string; }
                if (id == null) { Save(c, owner, by ?? "app plan", null, qn, h); continue; }
                if (current == null || current == h) continue; // edited in the app, or unchanged
                var existing = Load(c, owner, id.Value);
                foreach (var q in qn.Questions)
                    q.Id = existing?.Questions.FirstOrDefault(x => x.Code.Equals(q.Code, StringComparison.OrdinalIgnoreCase))?.Id ?? 0;
                Save(c, owner, by ?? "app plan", id, qn, h);
            }
            _seeded[owner] = all;
        }

        static string Hash(string s) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

        // ------------------------------------------------------------------ branching and progress

        public static Dictionary<string, JsonNode> ByCode(Questionnaire qn, Dictionary<int, Answer> answers) =>
            qn.Questions.Where(q => answers.ContainsKey(q.Id)).ToDictionary(q => q.Code, q => answers[q.Id].Value, StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether a question applies: true, false, or null when it depends on a question not answered yet.</summary>
        public static bool? Applies(JsonNode cond, Dictionary<string, JsonNode> byCode)
        {
            if (cond is not JsonObject o) return true;
            if (o["all"] is JsonArray all)
            {
                var rs = all.Select(x => Applies(x, byCode)).ToList();
                return rs.Any(r => r == false) ? false : rs.Any(r => r == null) ? null : true;
            }
            if (o["any"] is JsonArray any)
            {
                var rs = any.Select(x => Applies(x, byCode)).ToList();
                return rs.Any(r => r == true) ? true : rs.Any(r => r == null) ? null : false;
            }
            var code = o["q"]?.GetValue<string>();
            if (code == null) return true;
            if (!byCode.TryGetValue(code, out var v)) return null;
            if (o["answered"] is JsonValue av && av.TryGetValue<bool>(out var ab)) return (v != null) == ab;
            if (v == null) return false; // skipped: conditions on its value don't hold
            var values = v is JsonArray arr ? arr.Select(Str).ToList() : new List<string> { Str(v) };
            bool Eq(JsonNode x) => values.Any(s => string.Equals(s, Str(x), StringComparison.OrdinalIgnoreCase));
            if (o["eq"] != null) return Eq(o["eq"]);
            if (o["ne"] != null) return !Eq(o["ne"]);
            if (o["in"] is JsonArray inArr) return inArr.Any(Eq);
            if (o["gte"] != null || o["lte"] != null || o["gt"] != null || o["lt"] != null)
            {
                if (!double.TryParse(Str(v), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return false;
                double? Num(string k) => o[k] is JsonValue x && x.TryGetValue<double>(out var d) ? d : null;
                return (Num("gte") is not { } a || n >= a) && (Num("lte") is not { } b || n <= b)
                    && (Num("gt") is not { } c || n > c) && (Num("lt") is not { } e || n < e);
            }
            return true;
        }

        static string Str(JsonNode n) => n is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToJsonString()) : n?.ToJsonString();

        /// <summary>The next question to ask: the first one, in order, that applies and isn't answered (or skipped) yet.</summary>
        public static Question Next(Questionnaire qn, Dictionary<int, Answer> answers)
        {
            var byCode = ByCode(qn, answers);
            return qn.Questions.FirstOrDefault(q => !answers.ContainsKey(q.Id) && Applies(q.AskIf, byCode) != false);
        }

        /// <summary>(answered, total): total counts questions that apply so far (ones waiting on an earlier answer count too).</summary>
        public static (int answered, int total) Progress(Questionnaire qn, Dictionary<int, Answer> answers)
        {
            var byCode = ByCode(qn, answers);
            var applicable = qn.Questions.Where(q => answers.ContainsKey(q.Id) || Applies(q.AskIf, byCode) != false).ToList();
            return (applicable.Count(q => answers.ContainsKey(q.Id)), applicable.Count);
        }

        public static List<Question> MissingRequired(Questionnaire qn, Dictionary<int, Answer> answers)
        {
            var byCode = ByCode(qn, answers);
            return qn.Questions.Where(q => q.Required && Applies(q.AskIf, byCode) == true
                && (!answers.TryGetValue(q.Id, out var a) || a.Value == null)).ToList();
        }

        // ------------------------------------------------------------------ answer checking

        // yes/no in English, French, Spanish, Portuguese, Italian, German and Dutch (the AI handles other wordings)
        static readonly string[] Yes = { "yes", "y", "yeah", "yep", "yup", "true", "sure", "correct", "i do", "i have", "affirmative", "1",
            "oui", "ouais", "bien sûr", "sí", "si", "claro", "sim", "sì", "ja", "jawohl" };
        static readonly string[] No = { "no", "n", "nope", "nah", "false", "never", "i don't", "i do not", "i haven't", "none", "0",
            "non", "jamais", "nunca", "não", "nao", "nein", "nee", "nooit" };

        /// <summary>Checks a value against the question's type and options and returns it in its stored form, or a problem.</summary>
        public static bool TryNormalize(Question q, JsonNode raw, out JsonNode value, out string problem, Phrases p = null)
        {
            value = null; problem = null;
            p ??= Phrases.For("en");
            if (raw == null || raw is JsonValue rv0 && rv0.TryGetValue<string>(out var s0) && string.IsNullOrWhiteSpace(s0)) { problem = "No answer was given."; return false; }
            var text = Str(raw)?.Trim();
            switch (q.Kind)
            {
                case "text":
                    value = text.Length > 4000 ? text[..4000] : text; return true;
                case "yesno":
                {
                    if (raw is JsonValue bv && bv.TryGetValue<bool>(out var b)) { value = b ? "Yes" : "No"; return true; }
                    var t = text.ToLowerInvariant().Trim('.', '!', '?', '¡', '¿', ' ');
                    if (Yes.Contains(t) || Yes.Any(y => t.StartsWith(y + " ") || t.StartsWith(y + ","))) { value = "Yes"; return true; }
                    if (No.Contains(t) || No.Any(y => t.StartsWith(y + " ") || t.StartsWith(y + ","))) { value = "No"; return true; }
                    problem = p.YesNo; return false;
                }
                case "number":
                case "scale":
                {
                    if (!double.TryParse(new string(text.Where(ch => char.IsDigit(ch) || ch is '.' or '-').ToArray()), NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                    { problem = q.Kind == "scale" ? string.Format(p.Between, q.Min, q.Max) : p.GiveNumber; return false; }
                    if (q.Min is { } mn && n < mn || q.Max is { } mx && n > mx) { problem = string.Format(p.Between, q.Min?.ToString() ?? "-∞", q.Max?.ToString() ?? "∞"); return false; }
                    value = Math.Round(n, 4); return true;
                }
                case "date":
                {
                    if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d)
                        || DateTime.TryParse(text, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.AllowWhiteSpaces, out d))
                    { value = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); return true; }
                    problem = p.GiveDate; return false;
                }
                case "choice":
                {
                    var m = Match(q, text);
                    if (m == null) { problem = string.Format(p.PickOne, string.Join(", ", q.Options)); return false; }
                    value = m; return true;
                }
                case "multi":
                {
                    var parts = raw is JsonArray arr ? arr.Select(Str).ToList()
                        : text.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();
                    var picked = new List<string>();
                    foreach (var part in parts)
                    {
                        var m = Match(q, part);
                        if (m == null) { problem = string.Format(p.PickOne, string.Join(", ", q.Options)); return false; }
                        if (!picked.Contains(m)) picked.Add(m);
                    }
                    if (picked.Count == 0) { problem = p.PickAtLeastOne; return false; }
                    value = new JsonArray(picked.Select(x => (JsonNode)x).ToArray()); return true;
                }
            }
            problem = "Unknown answer type."; return false;
        }

        static string Match(Question q, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var t = text.Trim().Trim('.', '!', '?', '¡', '¿', '"').ToLowerInvariant();
            return q.Options.FirstOrDefault(o => o.ToLowerInvariant() == t)
                ?? q.Options.FirstOrDefault(o => o.ToLowerInvariant().StartsWith(t) || t.StartsWith(o.ToLowerInvariant()))
                ?? (q.Options.Where(o => t.Contains(o.ToLowerInvariant())).ToList() is { Count: 1 } one ? one[0] : null);
        }

        /// <summary>How an answer reads on screen and in the transcript.</summary>
        public static string Display(Question q, JsonNode v) =>
            v == null ? "Skipped" : v is JsonArray a ? string.Join(", ", a.Select(Str)) : Str(v) + (q.Unit != null && q.Kind is "number" or "scale" ? " " + q.Unit : "");

        // ------------------------------------------------------------------ sessions

        public sealed class Session
        {
            public int Id, QuestionnaireId, UserId, Answered, Total;
            public int? CurrentQuestionId, Tenant;
            public string Owner, UserName, Status, RecordId, Flag;
            public DateTime StartedAt; public DateTime? EndedAt;
            public JsonObject ToJson() => new()
            {
                ["id"] = Id, ["questionnaireId"] = QuestionnaireId, ["userName"] = UserName, ["status"] = Status,
                ["currentQuestionId"] = CurrentQuestionId, ["answered"] = Answered, ["total"] = Total, ["recordId"] = RecordId, ["flag"] = Flag,
                ["startedAt"] = DateTime.SpecifyKind(StartedAt, DateTimeKind.Utc), ["endedAt"] = EndedAt is { } e ? DateTime.SpecifyKind(e, DateTimeKind.Utc) : null,
            };
        }

        static Session ReadSession(DbDataReader r) => new()
        {
            Id = Convert.ToInt32(r["session_id"]), QuestionnaireId = Convert.ToInt32(r["questionnaire_id"]), UserId = Convert.ToInt32(r["user_id"]),
            Owner = (string)r["owner_name"], UserName = (string)r["user_name"], Status = (string)r["status"],
            Tenant = r["data_tenant"] is DBNull ? null : Convert.ToInt32(r["data_tenant"]),
            CurrentQuestionId = r["current_question_id"] is DBNull ? null : Convert.ToInt32(r["current_question_id"]),
            Answered = Convert.ToInt32(r["answered"]), Total = Convert.ToInt32(r["total"]), RecordId = r["record_id"] as string,
            Flag = r["flag"] as string, StartedAt = (DateTime)r["started_at"], EndedAt = r["ended_at"] is DateTime e ? e : null,
        };

        public static int StartSession(DbConnection c, string owner, Questionnaire qn, int userId, string userName, int? tenant)
        {
            var first = Next(qn, new());
            var (_, total) = Progress(qn, new());
            using var ins = Cmd(c, @"INSERT INTO voice_sessions (owner_name, questionnaire_id, user_id, user_name, data_tenant, status, current_question_id, answered, total)
                VALUES (@o, @q, @u, @n, @tn, 'in_progress', @cq, 0, @t)", ("@o", owner), ("@q", qn.Id), ("@u", userId), ("@n", userName), ("@tn", tenant), ("@cq", first?.Id), ("@t", total));
            return Convert.ToInt32(Db.InsertReturningId(ins));
        }

        public static Session LoadSession(DbConnection c, string owner, int id)
        {
            using var cmd = Cmd(c, "SELECT * FROM voice_sessions WHERE session_id = @id AND owner_name = @o", ("@id", id), ("@o", owner));
            using var r = cmd.ExecuteReader();
            return r.Read() ? ReadSession(r) : null;
        }

        /// <summary>Sessions of a workspace: one person's (userId), or everyone's in a tenant (anyTenant = all tenants).</summary>
        public static List<Session> Sessions(DbConnection c, string owner, int? userId, int? questionnaireId, int max, int? tenant, bool anyTenant)
        {
            var list = new List<Session>();
            using var cmd = Cmd(c, $@"SELECT {Db.Top(max)}* FROM voice_sessions WHERE owner_name = @o{(userId != null ? " AND user_id = @u" : "")}
                {(questionnaireId != null ? " AND questionnaire_id = @q" : "")}{(anyTenant ? "" : tenant == null ? " AND data_tenant IS NULL" : " AND data_tenant = @tn")}
                ORDER BY session_id DESC{Db.LimitEnd(max)}", ("@o", owner), ("@u", userId), ("@q", questionnaireId), ("@tn", tenant));
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(ReadSession(r));
            return list;
        }

        public static Dictionary<int, Answer> Answers(DbConnection c, int sessionId)
        {
            var d = new Dictionary<int, Answer>();
            using var cmd = Cmd(c, "SELECT * FROM voice_answers WHERE session_id = @s", ("@s", sessionId));
            using var r = cmd.ExecuteReader();
            while (r.Read())
                d[Convert.ToInt32(r["question_id"])] = new Answer(Convert.ToInt32(r["question_id"]),
                    r["value"] is string v && v.Length > 0 ? JsonNode.Parse(v) : null, r["said"] as string,
                    r["confidence"] is DBNull ? 1 : Convert.ToDouble(r["confidence"]), (string)r["source"]);
            return d;
        }

        /// <summary>Saves (or replaces) one answer and moves the session on. Returns the next question (null when done).</summary>
        public static Question Record(DbConnection c, Session s, Questionnaire qn, Answer a)
        {
            using (var up = Cmd(c, $"UPDATE voice_answers SET value=@v, said=@sd, confidence=@cf, source=@src, modifiedAt={Db.Now} WHERE session_id=@s AND question_id=@q",
                ("@v", a.Value?.ToJsonString()), ("@sd", a.Said), ("@cf", a.Confidence), ("@src", a.Source), ("@s", s.Id), ("@q", a.QuestionId)))
                if (up.ExecuteNonQuery() == 0)
                {
                    using var ins = Cmd(c, "INSERT INTO voice_answers (session_id, owner_name, question_id, value, said, confidence, source) VALUES (@s, @o, @q, @v, @sd, @cf, @src)",
                        ("@s", s.Id), ("@o", s.Owner), ("@q", a.QuestionId), ("@v", a.Value?.ToJsonString()), ("@sd", a.Said), ("@cf", a.Confidence), ("@src", a.Source));
                    ins.ExecuteNonQuery();
                }
            // an edit can change which later questions apply: answers to questions that no longer apply are removed
            var answers = Answers(c, s.Id);
            var byCode = ByCode(qn, answers);
            foreach (var q in qn.Questions.Where(q => answers.ContainsKey(q.Id) && Applies(q.AskIf, byCode) == false).ToList())
            {
                using var del = Cmd(c, "DELETE FROM voice_answers WHERE session_id=@s AND question_id=@q", ("@s", s.Id), ("@q", q.Id));
                del.ExecuteNonQuery();
                answers.Remove(q.Id);
            }
            return Advance(c, s, qn, answers);
        }

        public static Question Advance(DbConnection c, Session s, Questionnaire qn, Dictionary<int, Answer> answers)
        {
            var next = Next(qn, answers);
            var (answered, total) = Progress(qn, answers);
            using var up = Cmd(c, $"UPDATE voice_sessions SET current_question_id=@cq, answered=@a, total=@t, modifiedAt={Db.Now} WHERE session_id=@s",
                ("@cq", next?.Id), ("@a", answered), ("@t", total), ("@s", s.Id));
            up.ExecuteNonQuery();
            s.CurrentQuestionId = next?.Id; s.Answered = answered; s.Total = total;
            return next;
        }

        public static void SetStatus(DbConnection c, Session s, string status, string flag = null, string recordId = null)
        {
            var ending = status is "submitted" or "abandoned";
            using var up = Cmd(c, $@"UPDATE voice_sessions SET status=@st, flag={(flag != null ? "@f" : "flag")}, record_id={(recordId != null ? "@r" : "record_id")}
                {(ending ? $", ended_at={Db.Now}" : "")}, modifiedAt={Db.Now} WHERE session_id=@s", ("@st", status), ("@f", flag), ("@r", recordId), ("@s", s.Id));
            up.ExecuteNonQuery();
            s.Status = status; if (flag != null) s.Flag = flag; if (recordId != null) s.RecordId = recordId;
        }

        public static void Turn(DbConnection c, Session s, string speaker, string text, int? questionId)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            using var ins = Cmd(c, "INSERT INTO voice_turns (session_id, owner_name, speaker, text, question_id) VALUES (@s, @o, @sp, @t, @q)",
                ("@s", s.Id), ("@o", s.Owner), ("@sp", speaker), ("@t", text.Length > 4000 ? text[..4000] : text), ("@q", questionId));
            ins.ExecuteNonQuery();
        }

        public static JsonArray Turns(DbConnection c, int sessionId, int max = 500)
        {
            var a = new JsonArray();
            using var cmd = Cmd(c, $"SELECT {Db.Top(max)}speaker, text, question_id, at FROM voice_turns WHERE session_id=@s ORDER BY turn_id{Db.LimitEnd(max)}", ("@s", sessionId));
            using var r = cmd.ExecuteReader();
            while (r.Read())
                a.Add(new JsonObject { ["speaker"] = (string)r[0], ["text"] = (string)r[1], ["questionId"] = r[2] is DBNull ? null : Convert.ToInt32(r[2]),
                    ["at"] = DateTime.SpecifyKind((DateTime)r[3], DateTimeKind.Utc) });
            return a;
        }

        /// <summary>Creates the questionnaire's target record from the answers, as the person who took the interview (their
        /// permissions, validations and audit apply). Returns the new id, or null when the questionnaire has no target.</summary>
        public static string CreateRecord(DbConnection c, Session s, Questionnaire qn, Dictionary<int, Answer> answers)
        {
            if (qn.TargetTable == null) return null;
            var table = KnownTable(qn.TargetTable) ?? throw new InvalidOperationException("The questionnaire's table no longer exists.");
            var types = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = Cmd(c, "SELECT column_name, data_type FROM information_schema.columns WHERE table_schema = " + (Db.IsSqlServer ? "SCHEMA_NAME()" : "DATABASE()") + " AND table_name = @t", ("@t", table)))
            using (var r = cmd.ExecuteReader()) while (r.Read()) types[(string)r[0]] = ((string)r[1]).ToLowerInvariant();
            var cols = new List<string>(); var values = new List<object>();
            foreach (var q in qn.Questions)
            {
                if (q.TargetColumn == null || !answers.TryGetValue(q.Id, out var a) || a.Value == null) continue;
                var col = DataGuard.TryKnownColumn(table, q.TargetColumn);
                if (col == null || cols.Contains(col, StringComparer.OrdinalIgnoreCase)) continue;
                var type = types.GetValueOrDefault(col, "varchar");
                object v = a.Value is JsonArray arr ? string.Join(", ", arr.Select(Str)) : Str(a.Value);
                if (q.Kind == "yesno" && type is "tinyint" or "bit" or "boolean" or "smallint" or "int") v = (string)v == "Yes" ? 1 : 0;
                else if (q.Kind is "number" or "scale" && a.Value is JsonValue nv && nv.TryGetValue<double>(out var d)) v = d;
                cols.Add(col); values.Add(v);
            }
            foreach (var audit in new[] { "createdBy", "modifiedBy" })
                if (DataGuard.TryKnownColumn(table, audit) is { } ac && !cols.Contains(ac, StringComparer.OrdinalIgnoreCase)) { cols.Add(ac); values.Add(s.Owner); }
            using var ins = c.CreateCommand();
            ins.CommandText = $"INSERT INTO {Db.Q(table)} ({string.Join(", ", cols.Select(Db.Q))}) VALUES ({string.Join(", ", cols.Select((_, i) => "@p" + i))})";
            for (var i = 0; i < values.Count; i++) ins.Parameters.AddWithValue("@p" + i, values[i] ?? DBNull.Value);
            DataGuard.NonQuery(ins);
            return Convert.ToString(Db.LastInsertedId(ins));
        }
    }
}
