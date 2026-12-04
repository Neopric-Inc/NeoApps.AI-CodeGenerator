using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using nkv.MicroService.API.Ai;

namespace nkv.MicroService.API.Voice
{
    /// <summary>What the interviewer understood from the person's words.</summary>
    public sealed class Interpretation
    {
        /// <summary>answer | clarify | question | skip | repeat | back | pause | stop | handoff</summary>
        public string Intent = "clarify";
        public JsonNode Value;
        public double Confidence = 1;
        /// <summary>What to say now (an acknowledgement for answers; the follow-up or reply otherwise).</summary>
        public string Reply;
        public string Note;
        /// <summary>Answers the person gave to later questions in passing ("I'm 45 and I smoke"), by question code.</summary>
        public List<(string Code, JsonNode Value)> Extra = new();
    }

    /// <summary>
    /// Turns what the person said into an answer to the current question, with a short, warm reply. One model call per turn,
    /// on the app's AI (AI_VOICE_MODEL, or ui.config ai.voiceModel, or the assistant's model). The engine checks every value.
    /// </summary>
    public sealed class Interviewer
    {
        readonly ClaudeClient _ai;
        readonly AiSettings _settings;
        public Interviewer(ClaudeClient ai, AiSettings settings) { _ai = ai; _settings = settings; }

        public string Model(JsonObject cfg) =>
            Environment.GetEnvironmentVariable("AI_VOICE_MODEL") is { Length: > 0 } m ? m : cfg["voiceModel"]?.GetValue<string>() ?? _settings.Model(cfg);

        static readonly JsonObject Tool = new()
        {
            ["name"] = "interpret",
            ["description"] = "Report what the person's latest words mean for the current question, and what to say to them now.",
            ["input_schema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["intent"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray("answer", "clarify", "question", "skip", "repeat", "back", "pause", "stop", "handoff"),
                        ["description"] = "answer: they answered the current question. clarify: the answer is unclear, partial or doesn't fit the options; ask one short follow-up. question: they asked something (why we ask, what a word means). skip: they prefer not to answer. repeat: they want the question again. back: they want to change an earlier answer. pause / stop: take a break / end the interview. handoff: they are in distress, in danger, describe an emergency, or ask for a person.",
                    },
                    ["value"] = new JsonObject { ["anyOf"] = new JsonArray(new JsonObject { ["type"] = "string" }, new JsonObject { ["type"] = "number" }, new JsonObject { ["type"] = "boolean" }, new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } }), ["description"] = "For intent answer: the answer in the question's form. choice: one option exactly as written. multi: an array of options exactly as written. yesno: \"Yes\" or \"No\". number/scale: a number. date: YYYY-MM-DD. text: their answer in a clear sentence, in their words." },
                    ["confidence"] = new JsonObject { ["type"] = "number", ["description"] = "0 to 1: how sure you are the value is what they meant." },
                    ["reply"] = new JsonObject { ["type"] = "string", ["description"] = "What to say now, spoken aloud, at most two short sentences. answer: a brief, natural acknowledgement (empathetic if they shared something hard); do NOT ask the next question, the app does that. clarify: the one follow-up question. question: answer briefly, then invite them to answer. skip: 'That's fine.' handoff: calm, kind words that someone from the team will follow up; if it sounds like an emergency, tell them to contact emergency services now." },
                    ["other_answers"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["description"] = "Clear answers they gave in passing to OTHER upcoming questions (by code). Only when unambiguous.",
                        ["items"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject { ["code"] = new JsonObject { ["type"] = "string" }, ["value"] = new JsonObject { ["anyOf"] = new JsonArray(new JsonObject { ["type"] = "string" }, new JsonObject { ["type"] = "number" }, new JsonObject { ["type"] = "boolean" }, new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } }) } }, ["required"] = new JsonArray("code", "value") },
                    },
                    ["note"] = new JsonObject { ["type"] = "string", ["description"] = "handoff: one line for the staff on why. back: the code of the question to change, if clear." },
                },
                ["required"] = new JsonArray("intent", "reply"),
            },
        };

        public static string Describe(Question q)
        {
            var sb = new StringBuilder();
            sb.Append($"[{q.Code}] {q.Prompt} (type: {q.Kind}");
            if (q.Options.Count > 0) sb.Append("; options: " + string.Join(" | ", q.Options));
            if (q.Min != null || q.Max != null) sb.Append($"; range {q.Min?.ToString() ?? "any"} to {q.Max?.ToString() ?? "any"}");
            if (q.Unit != null) sb.Append("; unit " + q.Unit);
            if (!q.Required) sb.Append("; optional");
            sb.Append(')');
            return sb.ToString();
        }

        public async Task<Interpretation> Interpret(JsonObject cfg, Questionnaire qn, Question current, IReadOnlyList<Question> upcoming,
            IReadOnlyList<(string Speaker, string Text)> recent, string said, CancellationToken ct)
        {
            var system = new StringBuilder();
            system.AppendLine($"You are a warm, professional interviewer taking someone through the questionnaire \"{qn.Name}\" by voice.");
            if (!string.IsNullOrWhiteSpace(qn.Purpose)) system.AppendLine("Purpose: " + qn.Purpose);
            if (!string.IsNullOrWhiteSpace(qn.Tone)) system.AppendLine("How to speak: " + qn.Tone);
            system.AppendLine("The app decides which question comes next: never invent questions, never skip ahead, never read out the next question.");
            system.AppendLine("Speak plainly and briefly, like a kind person on a call. No lists, no markdown, no emojis. Don't repeat their words back at length.");
            system.AppendLine("Never diagnose, judge, give medical, legal or financial advice, or promise outcomes. If they share something hard, acknowledge it with care.");
            system.AppendLine("Speech-to-text can mishear: if a value seems odd for the question, ask to confirm instead of guessing.");
            if (!string.IsNullOrWhiteSpace(qn.Language) && !qn.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                system.AppendLine($"Write the reply in the interview's language ({qn.Language}); the person may answer in it or in English. Values for choice and multi questions must be the options exactly as written.");
            system.AppendLine("Always answer by calling the interpret tool.");

            var user = new StringBuilder();
            user.AppendLine("Current question: " + Describe(current));
            if (!string.IsNullOrWhiteSpace(current.Help)) user.AppendLine("Why we ask / help: " + current.Help);
            if (upcoming.Count > 0)
            {
                user.AppendLine("Upcoming questions (only for other_answers):");
                foreach (var q in upcoming.Take(60)) user.AppendLine("  " + Describe(q));
            }
            if (recent.Count > 0)
            {
                user.AppendLine("Conversation so far (latest last):");
                foreach (var (sp, t) in recent.TakeLast(8)) user.AppendLine($"  {(sp == "agent" ? "Interviewer" : "Person")}: {t}");
            }
            user.AppendLine("The person just said: \"" + said.Replace("\"", "'") + "\"");

            var body = new JsonObject
            {
                ["model"] = Model(cfg),
                ["max_tokens"] = 1500, // reasoning models spend part of this before answering
                ["system"] = system.ToString(),
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = user.ToString() }),
                ["tools"] = new JsonArray(Tool.DeepClone()),
                ["tool_choice"] = new JsonObject { ["type"] = "tool", ["name"] = "interpret" },
            };
            var res = await _ai.CreateAsync(body, ct);
            var call = (res["content"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(b => b["type"]?.GetValue<string>() == "tool_use");
            var input = call?["input"] as JsonObject;
            var result = new Interpretation();
            if (input == null)
            {
                result.Reply = "Sorry, could you say that again?";
                return result;
            }
            result.Intent = input["intent"]?.GetValue<string>() ?? "clarify";
            result.Value = input["value"]?.DeepClone();
            result.Confidence = input["confidence"] is JsonValue cv && cv.TryGetValue<double>(out var c) ? Math.Clamp(c, 0, 1) : 1;
            result.Reply = (input["reply"]?.GetValue<string>() ?? "").Trim();
            result.Note = input["note"]?.GetValue<string>();
            if (input["other_answers"] is JsonArray others)
                foreach (var o in others.OfType<JsonObject>())
                    if (o["code"]?.GetValue<string>() is { Length: > 0 } code && o["value"] != null) result.Extra.Add((code, o["value"].DeepClone()));
            return result;
        }

        static readonly string[] Acks = { "Got it.", "Thank you.", "Okay.", "Thanks.", "Noted." };
        public static string QuickAck(int turn) => Acks[turn % Acks.Length];

        /// <summary>How a question is spoken: its wording, plus the choices when they are few, or a pointer to the screen.</summary>
        public static string Spoken(Question q)
        {
            var p = q.Prompt.Trim();
            if (q.Kind == "choice" || q.Kind == "multi")
            {
                if (q.Options.Count <= 4 && !q.Options.Any(o => p.Contains(o, StringComparison.OrdinalIgnoreCase)))
                    p += (q.Kind == "multi" ? " For example: " : " Is it ") + string.Join(", ", q.Options.Take(q.Options.Count - 1)) + (q.Kind == "multi" ? ", or " : ", or ") + q.Options.Last() + "?";
                else if (q.Options.Count > 4) p += q.Kind == "multi" ? " You can name several, or pick them on the screen." : " You can pick from the options on the screen.";
            }
            else if (q.Kind == "scale" && q.Min != null && q.Max != null && !p.Contains(q.Max.Value.ToString()))
                p += $" On a scale from {q.Min} to {q.Max}.";
            return p;
        }
    }
}
