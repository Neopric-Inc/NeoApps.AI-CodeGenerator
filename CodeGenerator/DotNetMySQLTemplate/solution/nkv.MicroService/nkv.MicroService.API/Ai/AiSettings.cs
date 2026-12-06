using System;
using nkv.MicroService.Utility;
using System.Data.Common;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace nkv.MicroService.API.Ai
{
    /// <summary>
    /// AI configuration. The API key comes from the ANTHROPIC_API_KEY environment variable (or AI:ApiKey);
    /// behaviour (assistant name, instructions, document tables, tools, workflows) comes from the "ai" section of
    /// ui.config.json shipped with the API, overridden by the copy an admin saved in Admin > Customize UI.
    /// </summary>
    public sealed class AiSettings
    {
        private readonly IConfiguration _configuration;
        private readonly string _contentRoot;
        private readonly string _connectionString;

        public AiSettings(IConfiguration configuration, IWebHostEnvironment env)
        {
            _configuration = configuration;
            _contentRoot = env.ContentRootPath;
            _connectionString = configuration.GetConnectionString("MySQLDatabase");
        }

        /// <summary>"anthropic" (default) or "openai" for any OpenAI-compatible endpoint (NVIDIA NIM / Nemotron, vLLM, Ollama…).
        /// Set AI_PROVIDER, or just OPENAI_API_KEY + OPENAI_BASE_URL without an Anthropic key.</summary>
        public string Provider
        {
            get
            {
                var p = Environment.GetEnvironmentVariable("AI_PROVIDER") ?? _configuration["AI:Provider"];
                if (!string.IsNullOrWhiteSpace(p)) return p.Trim().ToLowerInvariant() is "openai" or "openai-compatible" or "nvidia" or "nim" ? "openai" : "anthropic";
                return string.IsNullOrWhiteSpace(Env("ANTHROPIC_API_KEY")) && !string.IsNullOrWhiteSpace(Env("OPENAI_API_KEY")) ? "openai" : "anthropic";
            }
        }
        public bool IsOpenAi => Provider == "openai";
        public string ProviderName => IsOpenAi ? "AI endpoint" : "Claude";
        public string ApiKey => IsOpenAi
            ? Env("OPENAI_API_KEY") ?? _configuration["AI:ApiKey"]
            : Env("ANTHROPIC_API_KEY") ?? _configuration["AI:ApiKey"];
        public string BaseUrl => IsOpenAi
            ? (Env("OPENAI_BASE_URL") ?? _configuration["AI:BaseUrl"] ?? "https://api.openai.com/v1").TrimEnd('/')
            : _configuration["AI:BaseUrl"] is { Length: > 0 } u ? u.TrimEnd('/') : "https://api.anthropic.com";
        private static string Env(string k) => Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : null;
        public string FilesRoot => _configuration["AI:FilesPath"] is { Length: > 0 } p ? p : Path.Combine(_contentRoot, "App_Data", "files");
        /// <summary>NeoApps Cloud's shared demo AI (a relay the app's owner has no agreement with).</summary>
        public bool IsPlatformDemo => IsOpenAi && BaseUrl.EndsWith("/cloud/ai-demo/v1", StringComparison.OrdinalIgnoreCase);
        // health data safeguards: the shared demo AI is off; the app needs its own AI key
        public bool HasKey => !string.IsNullOrWhiteSpace(ApiKey) && !(IsPlatformDemo && nkv.MicroService.Utility.DataGuard.HipaaBlocksRelay);

        /// <summary>The effective "ai" section for a tenant: file defaults merged with the admin-saved UI config.</summary>
        public JsonObject Config(string tenant)
        {
            var result = new JsonObject();
            var file = Path.Combine(_contentRoot, "ui.config.json");
            if (File.Exists(file) && JsonNode.Parse(File.ReadAllText(file), documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) is JsonObject f)
            {
                if (f["ai"] is JsonObject ai) Merge(result, ai);
                if (f["appName"] != null) result["__appName"] = f["appName"].DeepClone();
                if (f["tagline"] != null) result["__tagline"] = f["tagline"].DeepClone();
            }
            try
            {
                using var conn = Db.Connection(_connectionString);
                conn.Open();
                using var cmd = Db.Command($@"SELECT {Db.Top(1)}layout FROM dnd_ui_versions WHERE dnd_ui_type='neoapps-ui-config' AND createdBy=@o AND isActive=1
                                                   ORDER BY dnd_ui_version_id DESC{Db.LimitEnd(1)}", conn);
                cmd.Parameters.AddWithValue("@o", tenant == null ? "" : tenant.Length <= 45 ? tenant : tenant.Substring(0, 45));
                if (cmd.ExecuteScalar() is string saved && JsonNode.Parse(saved) is JsonObject s)
                {
                    if (s["ai"] is JsonObject ai) Merge(result, ai);
                    if (s["appName"] != null) result["__appName"] = s["appName"].DeepClone();
                }
            }
            catch { /* saved config is optional */ }
            return result;
        }

        public bool Enabled(JsonObject cfg) => HasKey && (cfg["enabled"]?.GetValue<bool>() ?? true);
        /// <summary>AI_MODEL (env) wins over ui.config "model", so switching providers needs no config edit.</summary>
        public string Model(JsonObject cfg) => Env("AI_MODEL") ?? cfg["model"]?.GetValue<string>() ?? _configuration["AI:Model"] ?? "claude-sonnet-5-5";
        /// <summary>Model for reading scans and photos. AI_VISION_MODEL lets a text-only main model pair with a vision model.</summary>
        /// <summary>Model that reads scanned pages and photos. OpenAI-compatible text models can't see images, so NVIDIA's hosted
        /// API defaults to its document vision model; elsewhere set AI_VISION_MODEL (or ui.config ai.visionModel).</summary>
        public string VisionModel(JsonObject cfg) => Env("AI_VISION_MODEL") ?? cfg["visionModel"]?.GetValue<string>()
            ?? (IsOpenAi && IsNvidiaHosted ? "nvidia/nemotron-3.5-super-vl-120b-a12b" : Model(cfg));
        /// <summary>Model for AI workflows (reading documents and proposing records): AI_WORKFLOW_MODEL, ui.config ai.workflowModel,
        /// otherwise the assistant's model. Lets a larger model do the heavy work while chat stays fast.</summary>
        public string WorkflowModel(JsonObject cfg) => Env("AI_WORKFLOW_MODEL") ?? cfg["workflowModel"]?.GetValue<string>() ?? Model(cfg);
        /// <summary>Short notice shown to everyone who uses the assistant or uploads files (AI_NOTICE), e.g. that NeoApps'
        /// demo AI runs on a third-party trial service. Set by the platform, not by the app.</summary>
        public string Notice => Env("AI_NOTICE") is { } n ? (n.Length > 400 ? n[..400] : n) : null;
        public bool IsNvidiaHosted => BaseUrl.Contains("api.nvidia.com", StringComparison.OrdinalIgnoreCase);
        /// <summary>Largest image sent inline: AI_IMAGE_MAX_KB, or 175 KB for NVIDIA's hosted API (it takes up to 180 KB inline).</summary>
        public int ImageMaxBytes => (int.TryParse(Env("AI_IMAGE_MAX_KB"), out var kb) && kb > 0 ? kb : IsOpenAi && IsNvidiaHosted ? 175 : 0) * 1024;

        private static void Merge(JsonObject target, JsonObject patch)
        {
            foreach (var (k, v) in patch)
            {
                if (v is JsonObject po && target[k] is JsonObject to) Merge(to, po);
                else target[k] = v?.DeepClone();
            }
        }
    }
}
