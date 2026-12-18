using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NeoApps.Mcp.Services;

/// <summary>
/// The phone app of a generated app (React Native, Expo): CodeGenerator/ReactNativeTemplate copied next to the web UI
/// as Mobile_Output, with the app's schema.json and ui.config.json, the web kit's config logic (labels, menu, fields),
/// and workspace/&lt;App&gt;/mobile-custom/ when it exists. CheckAsync runs scripts/check.mjs (type check, config, Android
/// and iPhone bundles) and returns its report: every problem as {step, file, line, column, code, message}, for an AI to fix.
/// </summary>
public sealed class MobileApp(NeoAppsSettings settings)
{
    static readonly string[] Skip = ["node_modules", ".check", "dist", "dist-web", ".expo", "android", "ios", "check-report.json"];
    // the web kit files the phone app shares: resolveAll/resolveMenu, field types and labels
    static readonly string[] KitFiles = ["types.ts", "config.ts", Path.Combine("layout", "types.ts")];

    public string Template => Path.Combine(settings.GeneratorDir, "ReactNativeTemplate");
    string Kit => Path.Combine(settings.GeneratorDir, "ReactUiKit", "src", "neoapps");

    /// <summary>Next to the web UI: 1_&lt;ticks&gt;/&lt;App&gt;/Mobile_Output.</summary>
    public static string OutputDir(ProjectState p) =>
        Path.Combine(Path.GetDirectoryName(p.FrontendPath ?? throw new InvalidOperationException("Generate the app (with its web UI) first."))!, "Mobile_Output");

    public static string Slug(string name) => Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]", "");

    /// <summary>Writes (or refreshes) the phone app. Keeps node_modules so a refresh is quick.</summary>
    public string Generate(ProjectState p, string? apiUrl, string? bundleId, Action<string> log)
    {
        var web = p.FrontendPath is { } f && File.Exists(Path.Combine(f, "public", "schema.json")) ? f
            : throw new InvalidOperationException("The app has no web UI with public/schema.json yet: run `neoapps new` (or `neoapps frontend`) first.");
        var outDir = OutputDir(p);
        Directory.CreateDirectory(outDir);
        // a fresh copy of the template, except what installs and builds leave behind
        foreach (var entry in Directory.EnumerateFileSystemEntries(outDir))
            if (!Skip.Contains(Path.GetFileName(entry)))
            {
                if (Directory.Exists(entry)) Directory.Delete(entry, true); else File.Delete(entry);
            }
        CopyTree(Template, outDir);
        foreach (var k in KitFiles)
        {
            var to = Path.Combine(outDir, "src", "neoapps", k);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(Path.Combine(Kit, k), to, true);
        }
        var appDir = Path.Combine(outDir, "src", "app");
        Directory.CreateDirectory(appDir);
        File.Copy(Path.Combine(web, "public", "schema.json"), Path.Combine(appDir, "schema.json"), true);
        var ui = Path.Combine(web, "public", "ui.config.json");
        File.WriteAllText(Path.Combine(appDir, "ui.config.json"), File.Exists(ui) ? File.ReadAllText(ui) : "{}");
        var custom = Path.Combine(settings.WorkspaceDir, p.Name, "mobile-custom");
        if (Directory.Exists(custom))
        {
            var to = Path.Combine(outDir, "src", "custom");
            Directory.Delete(to, true);
            CopyTree(custom, to);
            log("Copied workspace/" + p.Name + "/mobile-custom into src/custom.");
        }

        var slug = Slug(p.Name);
        var api = apiUrl ?? (p.CloudUrl is { Length: > 0 } c ? c.TrimEnd('/') + "/v1/api/" : p.ApiBaseUrl);
        if (!api.EndsWith('/')) api += "/";
        var id = bundleId ?? $"ai.neoapps.{slug}";
        if (!Regex.IsMatch(id, @"^[a-zA-Z][a-zA-Z0-9]*(\.[a-zA-Z][a-zA-Z0-9]*)+$"))
            throw new ArgumentException($"'{id}' is not a valid app id (reverse domain, e.g. com.yourcompany.{slug}).");
        var appName = JsonNode.Parse(File.ReadAllText(Path.Combine(appDir, "ui.config.json")))?["appName"]?.GetValue<string>()
            ?? Regex.Replace(p.Name, "([a-z])([A-Z])", "$1 $2");
        Replace(Path.Combine(outDir, "app.json"), ("{AppName}", JsonEncodedText.Encode(appName).ToString()), ("{appslug}", slug), ("{bundleId}", id), ("{apiBaseUrl}", api));
        Replace(Path.Combine(outDir, "package.json"), ("{appslug}", slug));
        Replace(Path.Combine(outDir, "package-lock.json"), ("\"neomobile\"", $"\"{slug}\""));
        log($"Phone app written to {outDir} (API {api}, app id {id}).");
        return outDir;
    }

    /// <summary>npm ci when node_modules is missing or older than the lock file.</summary>
    public async Task InstallAsync(string dir, Action<string> log, CancellationToken ct)
    {
        var nm = Path.Combine(dir, "node_modules");
        if (Directory.Exists(nm) && Directory.GetLastWriteTimeUtc(nm) >= File.GetLastWriteTimeUtc(Path.Combine(dir, "package-lock.json")) &&
            File.Exists(Path.Combine(nm, "expo", "package.json")))
            return;
        log("Installing packages (npm ci)...");
        var r = await CommandRunner.RunAsync("npm", ["ci", "--no-audit", "--no-fund"], dir, timeout: TimeSpan.FromMinutes(10), ct: ct);
        if (!r.Ok) throw new InvalidOperationException("npm ci failed:\n" + r.Tail(30));
        Directory.SetLastWriteTimeUtc(nm, DateTime.UtcNow);
    }

    /// <summary>Runs scripts/check.mjs and returns its report (ok, steps, errors). Problems in custom screens say which
    /// file to edit: workspace/&lt;App&gt;/mobile-custom/... (src/custom is replaced by it on every generate).</summary>
    public async Task<JsonNode> CheckAsync(string dir, bool fast, Action<string> log, CancellationToken ct, string? app = null)
    {
        var report = await RunCheckAsync(dir, fast, log, ct);
        if (app != null && Directory.Exists(Path.Combine(settings.WorkspaceDir, app, "mobile-custom")))
            foreach (var e in report["errors"] as JsonArray ?? [])
                if (e?["file"]?.GetValue<string>() is { } f && f.StartsWith("src/custom/"))
                    e["edit"] = $"workspace/{app}/mobile-custom/{f["src/custom/".Length..]}";
        return report;
    }

    async Task<JsonNode> RunCheckAsync(string dir, bool fast, Action<string> log, CancellationToken ct)
    {
        log(fast ? "Type check..." : "Type check, config, Android and iPhone bundles...");
        var args = new List<string> { Path.Combine(dir, "scripts", "check.mjs") };
        if (fast) args.Add("--fast");
        var r = await CommandRunner.RunAsync("node", args, dir, timeout: TimeSpan.FromMinutes(15), ct: ct);
        foreach (var line in r.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(50)) log(line);
        var report = Path.Combine(dir, "check-report.json");
        return File.Exists(report) ? JsonNode.Parse(await File.ReadAllTextAsync(report, ct))!
            : new JsonObject { ["ok"] = false, ["errors"] = new JsonArray(new JsonObject { ["message"] = r.Tail(20) }) };
    }

    static void CopyTree(string from, string to)
    {
        foreach (var dir in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, dir);
            if (rel.Split(Path.DirectorySeparatorChar).Any(Skip.Contains)) continue;
            Directory.CreateDirectory(Path.Combine(to, rel));
        }
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, file);
            if (rel.Split(Path.DirectorySeparatorChar).Any(Skip.Contains)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(to, rel))!);
            File.Copy(file, Path.Combine(to, rel), true);
        }
    }

    static void Replace(string file, params (string From, string To)[] pairs)
    {
        var s = File.ReadAllText(file);
        foreach (var (a, b) in pairs) s = s.Replace(a, b);
        File.WriteAllText(file, s);
    }
}
