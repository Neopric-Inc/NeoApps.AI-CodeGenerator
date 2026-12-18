using ModelContextProtocol;
using System.ComponentModel;
using ModelContextProtocol.Server;
using NeoApps.Mcp.Services;

namespace NeoApps.Mcp.Tools;

[McpServerToolType]
public sealed class NeoAppsTools(
    NeoAppsSettings settings,
    ProjectStore store,
    JobManager jobs,
    GeneratorRunner generator,
    DockerService docker)
{
    private readonly MigrationRunner migrations = new(settings, store);

    // ---------------------------------------------------------------- environment

    [McpServerTool(Name = "neoapps_schema_guidelines", ReadOnly = true, Idempotent = true)]
    [Description("Rules and an example for writing the MySQL schema that NeoApps turns into an app. Read this before calling neoapps_create_app.")]
    public static string SchemaGuidelinesTool() => SchemaGuidelines.Text;

    [McpServerTool(Name = "neoapps_check_environment", ReadOnly = true, Idempotent = true)]
    [Description("Checks the local prerequisites (.NET SDK, Docker, Docker Compose) and the shared MySQL/Redis/RabbitMQ containers.")]
    public async Task<object> CheckEnvironment(CancellationToken ct)
    {
        var dotnet = await CommandRunner.RunAsync("dotnet", ["--list-sdks"], settings.RepoRoot, timeout: TimeSpan.FromSeconds(30), ct: ct);
        var dockerInfo = await CommandRunner.RunAsync("docker", ["version", "--format", "{{.Server.Version}}"], settings.RepoRoot, timeout: TimeSpan.FromSeconds(30), ct: ct);
        var compose = await CommandRunner.RunAsync("docker", ["compose", "version", "--short"], settings.RepoRoot, timeout: TimeSpan.FromSeconds(30), ct: ct);
        var infra = dockerInfo.Ok ? await docker.InfraStatusAsync(ct) : null;

        var hasNet10 = dotnet.Ok && dotnet.Output.Split('\n').Any(l => l.StartsWith("10.", StringComparison.Ordinal));
        var problems = new List<string>();
        if (!hasNet10) problems.Add("Install the .NET 10 SDK: https://dotnet.microsoft.com/download (macOS: brew install --cask dotnet-sdk).");
        if (!dockerInfo.Ok) problems.Add("Docker is not running or not installed. Start Docker Desktop.");
        else if (!compose.Ok) problems.Add("Docker Compose v2 is missing (it ships with Docker Desktop).");

        return new
        {
            ready = problems.Count == 0,
            repoRoot = settings.RepoRoot,
            dotnetSdks = dotnet.Ok ? dotnet.Output.Trim() : dotnet.Tail(5),
            dockerServer = dockerInfo.Ok ? dockerInfo.Output.Trim() : null,
            dockerCompose = compose.Ok ? compose.Output.Trim() : null,
            infrastructure = infra?.Ok == true ? infra.Output.Trim() : "not running (started automatically by neoapps_create_app / neoapps_deploy_app)",
            mysql = $"{settings.MySqlHost}:{settings.MySqlPort} (user {settings.MySqlUser})",
            problems,
        };
    }

    [McpServerTool(Name = "neoapps_start_infrastructure", Idempotent = true)]
    [Description("Starts (or confirms) the shared local MySQL, Redis and RabbitMQ containers used by every generated app.")]
    public Task<object> StartInfrastructure(CancellationToken ct) =>
        jobs.StartAndWaitAsync("infra", "(shared)", async (job, jct) =>
        {
            var r = await docker.InfraUpAsync(job.Log, jct);
            if (!r.Ok) throw new InvalidOperationException("docker compose up failed:\n" + r.Tail());
            return new { status = "running", mysql = $"localhost:{settings.MySqlPort}", rabbitMqUi = "http://localhost:15672 (neoapps/neoapps)" };
        }, ct);

    [McpServerTool(Name = "neoapps_stop_infrastructure", Destructive = true)]
    [Description("Stops the shared MySQL/Redis/RabbitMQ containers. Data is kept unless removeData is true.")]
    public async Task<object> StopInfrastructure(
        [Description("Also delete the database/queue volumes (irreversible).")] bool removeData = false,
        CancellationToken ct = default)
    {
        var r = await docker.InfraDownAsync(removeData, ct);
        return new { ok = r.Ok, output = r.Tail() };
    }

    // ---------------------------------------------------------------- generation

    [McpServerTool(Name = "neoapps_list_sample_schemas", ReadOnly = true, Idempotent = true)]
    [Description("Lists the example SQL schemas shipped with the repo (usable as sqlFilePath in neoapps_create_app).")]
    public object ListSampleSchemas()
    {
        var root = Path.Combine(settings.RepoRoot, "GeneratedApps");
        if (!Directory.Exists(root)) return Array.Empty<object>();
        return Directory.EnumerateFiles(root, "*.sql", SearchOption.AllDirectories)
            .Order()
            .Select(f => new { name = Path.GetFileName(Path.GetDirectoryName(f)), path = f, tables = File.ReadLines(f).Count(l => l.TrimStart().StartsWith("CREATE TABLE", StringComparison.OrdinalIgnoreCase)) })
            .ToList();
    }

    [McpServerTool(Name = "neoapps_create_app")]
    [Description("""
        Generates a full app from a MySQL schema: creates the database, generates the .NET 10 Web API
        (CRUD + relational + reporting endpoints, JWT auth, RBAC) and, by default, the React frontend.
        Provide the schema inline (sqlSchema) or as a file (sqlFilePath). Follow neoapps_schema_guidelines.
        Long-running: returns a job; poll neoapps_job_status until it finishes. Then call neoapps_deploy_app.
        """)]
    public Task<object> CreateApp(
        [Description("App name: letters/digits/underscores, starts with a letter (becomes the C# namespace), e.g. TaskTracker.")] string name,
        [Description("Full MySQL CREATE TABLE script.")] string? sqlSchema = null,
        [Description("Absolute path to a .sql file instead of sqlSchema.")] string? sqlFilePath = null,
        [Description("Also generate the React frontend.")] bool generateFrontend = true,
        [Description("Frontend template: 'app' (ready-made admin UI) or 'dnd' (drag-and-drop page designer).")] string frontendTemplate = "app",
        [Description("Drop and recreate the app's database if it already exists. Default true for a clean generation.")] bool resetDatabase = true,
        [Description("Optional ui.config.json content (see neoapps_ui_config_guide): labels, widgets, menu, theme, dashboard, roles.")] string? uiConfig = null,
        [Description("Where the app's data lives: 'mysql' (default) or 'azuresql' (Azure SQL / SQL Server; the connection string is read from the environment variable in databaseEnv).")] string database = "mysql",
        [Description("For azuresql: environment variable holding the connection string (default NEOAPPS_AZURESQL). Never pass the connection string itself.")] string? databaseEnv = null,
        CancellationToken ct = default)
    {
        name = ProjectStore.ValidateName(name);
        var provider = (database ?? "mysql").Trim().ToLowerInvariant() switch
        {
            "mysql" or "" => "mysql",
            "azuresql" or "sqlserver" or "mssql" => "azuresql",
            var d => throw new McpException($"Unknown database '{d}'. Use mysql or azuresql."),
        };
        var dbEnv = provider == "azuresql" ? (string.IsNullOrWhiteSpace(databaseEnv) ? "NEOAPPS_AZURESQL" : databaseEnv.Trim()) : null;

        var template = NormalizeTemplate(frontendTemplate);
        if (string.IsNullOrWhiteSpace(sqlSchema) == string.IsNullOrWhiteSpace(sqlFilePath))
            throw new McpException("Provide exactly one of sqlSchema or sqlFilePath.");
        if (sqlFilePath is not null && !File.Exists(sqlFilePath))
            throw new McpException($"SQL file not found: {sqlFilePath}");

        var existing = store.Get(name);
        var (apiPort, webPort) = existing is { ApiPort: > 0 } ? (existing.ApiPort, existing.WebPort) : store.AllocatePorts();
        var schemaFile = Path.Combine(store.ProjectDir(name), "schema.sql");
        Directory.CreateDirectory(store.ProjectDir(name));
        File.WriteAllText(schemaFile, sqlSchema ?? File.ReadAllText(sqlFilePath!));
        if (!string.IsNullOrWhiteSpace(uiConfig))
            File.WriteAllText(store.UiConfigFile(name), UiConfigTools.Normalize(uiConfig));

        // NEOAPPS_DATABASE: a build server chooses the database name (e.g. bld_<slug> on a shared MySQL)
        var state = existing ?? new ProjectState { Name = name, DatabaseName = Environment.GetEnvironmentVariable("NEOAPPS_DATABASE") is { Length: > 0 } db ? db : ProjectStore.ToDatabaseName(name), SchemaFile = schemaFile };
        state.SchemaFile = schemaFile;
        state.ApiPort = apiPort;
        state.WebPort = webPort;
        state.DbProvider = provider;
        state.DbEnv = dbEnv;
        store.Save(state);

        return jobs.StartAndWaitAsync("create", name, async (job, jct) =>
        {
            await EnsureInfraAsync(job, jct);

            var backend = await GenerateBackendCoreAsync(state, databaseExists: false, resetDatabase, job, jct);
            if (resetDatabase && migrations.HasMigrations(name))
            {
                // The database was just built from the full schema.sql, which already contains every migration's change.
                job.Log("Recording existing migrations as applied (baseline)...");
                var b = await migrations.RunAsync(state, "baseline", job.Log, jct);
                if (!b.Ok) throw new InvalidOperationException("Could not baseline migrations:\n" + b.Tail());
            }

            List<string>? azureWarnings = null;
            if (provider == "azuresql")
            {
                // The app sets up its own database on first start (Db.InitializeIfEmpty), as its own identity.
                azureWarnings = new List<string>();
                var script = AzureSqlTarget.Script(migrations.ConnectionString(state), azureWarnings);
                var dbDir = Path.Combine(state.BackendPath!, $"{state.Name}.API", "db");
                Directory.CreateDirectory(dbDir);
                File.WriteAllText(Path.Combine(dbDir, "init.azuresql.sql"), script);
                job.Log($"Wrote {state.Name}.API/db/init.azuresql.sql: the app creates its tables on first start.");
                foreach (var w in azureWarnings) job.Log("note: " + w);
                var cs = Environment.GetEnvironmentVariable(dbEnv!);
                if (resetDatabase && !string.IsNullOrWhiteSpace(cs))
                {
                    var dropped = AzureSqlTarget.Reset(cs, job.Log);
                    if (dropped > 0) job.Log($"Emptied the Azure SQL database ({dropped} tables) for the fresh app.");
                }
                SetDatabaseProvider(state, job);
            }

            GeneratorResult? frontend = null;
            if (generateFrontend)
                frontend = await GenerateFrontendCoreAsync(state, template, job, jct);

            return new
            {
                app = name,
                database_provider = provider,
                azureSqlNotes = azureWarnings,
                run = provider == "azuresql" ? $"Run the API with ConnectionStrings__MySQLDatabase set to ${dbEnv} (the app reads Database:Provider=azuresql from appsettings.json)." : null,
                backendSucceeded = backend.Success,
                backendPath = state.BackendPath,
                backendWarnings = backend.Errors,
                frontendPath = state.FrontendPath,
                frontendWarnings = frontend?.Errors,
                database = state.DatabaseName,
                admin = new { username = state.AdminUsername, password = state.AdminPassword },
                next = "Call neoapps_deploy_app to build and run it in Docker.",
            };
        }, ct);
    }

    [McpServerTool(Name = "neoapps_evolve_app")]
    [Description("""
        Applies a requirements change to an existing app WITHOUT losing its data. Compares the live database with the new
        schema.sql, writes the difference as a versioned C# migration (FluentMigrator, Up/Down) in
        workspace/<name>/migrations/, backs up the database, applies the migration, grants new tables to existing roles
        (from ui.config "roles"), adds them to saved menus, regenerates the API and UI on the kept data, and records the
        version. The generated API applies the same migrations on startup, so deploying moves other databases forward in
        place. Dropping tables/columns needs allowDestructive. Renames need hints ({"old_table":"new_table",
        "table.old_col":"new_col"}, or workspace/<name>/migrate.json). Use planOnly=true first to show the user the plan.
        Long-running: returns a job.
        """)]
    public Task<object> EvolveApp(
        [Description("App name.")] string name,
        [Description("New full MySQL schema; omit to use workspace/<name>/schema.sql as edited.")] string? sqlSchema = null,
        [Description("Absolute path to a .sql file instead of sqlSchema.")] string? sqlFilePath = null,
        [Description("New ui.config.json content; omit to use workspace/<name>/ui.config.json as edited.")] string? uiConfig = null,
        [Description("Short name for the migration, e.g. 'add equipment tracking'.")] string migrationName = "schema change",
        [Description("Allow dropping tables and columns (deletes their data).")] bool allowDestructive = false,
        [Description("Rename hints as JSON, e.g. {\"tasks.title\":\"name\"}.")] string? renames = null,
        [Description("Only compute and return the plan and the migration code; change nothing.")] bool planOnly = false,
        CancellationToken ct = default)
    {
        var state = store.Require(name);
        if (sqlSchema is not null && sqlFilePath is not null) throw new McpException("Provide at most one of sqlSchema or sqlFilePath.");
        var desiredSql = sqlSchema ?? (sqlFilePath is not null ? File.ReadAllText(sqlFilePath) : File.ReadAllText(state.SchemaFile));
        var uiJson = uiConfig is not null ? UiConfigTools.Normalize(uiConfig) : (File.Exists(store.UiConfigFile(name)) ? File.ReadAllText(store.UiConfigFile(name)) : null);
        // The last approved requirements (history/vN), else the files as they are before this change.
        var historyDir = Path.Combine(store.ProjectDir(name), "history");
        var lastVersion = Directory.Exists(historyDir) ? Directory.GetDirectories(historyDir, "v*").Select(d => int.TryParse(Path.GetFileName(d)[1..], out var v) ? v : 0).DefaultIfEmpty(0).Max() : 0;
        var previousUiFile = lastVersion > 0 ? Path.Combine(historyDir, $"v{lastVersion}", "ui.config.json") : store.UiConfigFile(name);
        var previousUiJson = File.Exists(previousUiFile) ? File.ReadAllText(previousUiFile) : null;
        var renamesJson = renames ?? (File.Exists(Path.Combine(store.ProjectDir(name), "migrate.json")) ? File.ReadAllText(Path.Combine(store.ProjectDir(name), "migrate.json")) : null);

        return jobs.StartAndWaitAsync(planOnly ? "plan" : "evolve", state.Name, async (job, jct) =>
        {
            await EnsureInfraAsync(job, jct);
            var cs = migrations.ConnectionString(state);

            // Hand-written or earlier migrations that aren't applied yet go first, so the diff starts from the real state.
            if (migrations.HasMigrations(name) && planOnly)
            {
                var status = await migrations.RunAsync(state, "status", job.Log, jct);
                var pending = status.Output.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("pending ")).ToArray();
                if (pending.Length > 0)
                    return new { app = name, pending, note = $"Apply these first (neoapps migrate {name} up, or run evolve without --plan, which applies them before comparing); the plan would otherwise repeat their changes." };
            }
            else if (migrations.HasMigrations(name))
            {
                job.Log("Applying pending migrations before comparing...");
                var pre = await migrations.RunAsync(state, "up", job.Log, jct);
                if (!pre.Ok) throw new InvalidOperationException("Pending migrations failed:\n" + pre.Tail());
            }

            var ui = string.IsNullOrWhiteSpace(uiJson) ? null : System.Text.Json.Nodes.JsonNode.Parse(uiJson) as System.Text.Json.Nodes.JsonObject;
            var plan = SchemaMigrations.Build(SchemaMigrations.ReadLive(cs), AppPreview.Parse(desiredSql), ui,
                string.IsNullOrWhiteSpace(renamesJson) ? null : System.Text.Json.Nodes.JsonNode.Parse(renamesJson) as System.Text.Json.Nodes.JsonObject,
                allowDestructive, SchemaMigrations.RoleNames(cs), t => SchemaMigrations.TableHasRows(cs, t), migrationName, DateTimeOffset.Now,
                string.IsNullOrWhiteSpace(previousUiJson) ? null : System.Text.Json.Nodes.JsonNode.Parse(previousUiJson) as System.Text.Json.Nodes.JsonObject);
            if (planOnly)
                return new { app = name, changes = plan.Changes, warnings = plan.Warnings, skipped = plan.Skipped, migration = plan.Code ?? "(no database changes)" };

            // From here on the change is real: save the new requirements.
            File.WriteAllText(state.SchemaFile, desiredSql);
            if (uiConfig is not null) File.WriteAllText(store.UiConfigFile(name), uiJson!);

            string? migrationFile = null, backup = null;
            if (plan.HasChanges)
            {
                Directory.CreateDirectory(migrations.MigrationsDir(name));
                migrationFile = Path.Combine(migrations.MigrationsDir(name), plan.ClassName + ".cs");
                File.WriteAllText(migrationFile, plan.Code);
                job.Log($"Wrote {migrationFile}");
                backup = await BackupAsync(state, plan.Version, job, jct);
                var r = await migrations.RunAsync(state, "up", job.Log, jct);
                if (!r.Ok)
                {
                    // MySQL can't roll back DDL: keep the file for reference and let the next evolve diff the remainder.
                    var failedDir = Path.Combine(migrations.MigrationsDir(name), "failed");
                    Directory.CreateDirectory(failedDir);
                    File.Move(migrationFile, Path.Combine(failedDir, Path.GetFileName(migrationFile)), overwrite: true);
                    throw new InvalidOperationException($"Migration failed (backup: {backup ?? "none"}). Steps before the failure stay applied; fix schema.sql and run evolve again.\n" + r.Tail());
                }
            }
            else job.Log("No database changes; regenerating the API and UI only.");

            var backend = await GenerateBackendCoreAsync(state, databaseExists: true, resetDatabase: false, job, jct);
            GeneratorResult? frontend = null;
            if (state.FrontendPath is not null)
                frontend = await GenerateFrontendCoreAsync(state, state.FrontendTemplate ?? "app", job, jct);
            var version = Requirements.Preview(store, name, saveVersion: true);

            return new
            {
                app = name,
                changes = plan.Changes,
                warnings = plan.Warnings,
                skipped = plan.Skipped,
                migrationFile,
                backup,
                backendPath = state.BackendPath,
                backendWarnings = backend.Errors,
                frontendPath = state.FrontendPath,
                frontendWarnings = frontend?.Errors,
                version,
                next = "Restart the API (or redeploy with neoapps_deploy_app). Other environments get the change when the new API starts: it applies pending migrations first.",
            };
        }, ct);
    }

    [McpServerTool(Name = "neoapps_migrate_app")]
    [Description("Runs an app's migrations against its database: status (default), up (apply pending), baseline (mark all applied), or down:<version> (roll back to that version). Long-running: returns a job.")]
    public Task<object> MigrateApp(
        [Description("App name.")] string name,
        [Description("status | up | baseline | down:<version>")] string mode = "status",
        CancellationToken ct = default)
    {
        var state = store.Require(name);
        return jobs.StartAndWaitAsync("migrate", state.Name, async (job, jct) =>
        {
            await EnsureInfraAsync(job, jct);
            var r = await migrations.RunAsync(state, mode, job.Log, jct);
            if (!r.Ok) throw new InvalidOperationException(r.Tail());
            if (mode.StartsWith("down", StringComparison.OrdinalIgnoreCase))
                job.Log("Rolled back. Regenerate the app (neoapps_evolve_app with the matching schema.sql) so the code matches the database.");
            return new { app = name, mode, output = r.Tail(60).Split('\n').Where(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("---")).ToArray() };
        }, ct);
    }

    [McpServerTool(Name = "neoapps_import_db")]
    [Description("""
        Builds an app on top of an existing database (MySQL, PostgreSQL, SQL Server or SQLite) and copies its data in.
        step "map": reads the source schema and writes workspace/<name>/import.map.json (source -> app names; editable:
        rename targets or set "skip": true), schema.sql following the NeoApps rules, and a starter ui.config.json (only if
        none exists). Then preview and create the app as usual with that schema.sql and ui.config.json.
        step "copy": copies the rows into the app's database, keeping ids so relations hold. Safe to run again: rows are
        updated by key. When the source schema changes: run "map" again (names already in the map are kept), apply the new
        schema.sql with neoapps_evolve_app, then "copy".
        The source address is read from an environment variable on this computer (default NEOAPPS_SOURCE_DB, e.g.
        postgres://user:password@host:5432/db) or is a SQLite file path. Never ask the user to paste a password into the
        chat: have them set the variable in their own terminal. Long-running: returns a job.
        """)]
    public Task<object> ImportDb(
        [Description("App name (PascalCase), e.g. Chinook.")] string name,
        [Description("map | copy | tables (list/search the mapped tables with their size)")] string step = "map",
        [Description("Name of the environment variable holding the source address (default NEOAPPS_SOURCE_DB).")] string? sourceEnv = null,
        [Description("Path to a SQLite file, instead of sourceEnv.")] string? sqliteFile = null,
        [Description("Advanced (NeoApps Cloud): name of an environment variable holding the mysql:// address of the database to copy into, instead of this computer's app.")] string? targetEnv = null,
        [Description("map: keep only these source tables (comma-separated); the rest are skipped.")] string? only = null,
        [Description("map: row filters as JSON, {\"Gene\": {\"where\": \"biotype = 'protein_coding'\", \"limit\": 5000}}; where is one condition, limit a row count; null removes it.")] string? filters = null,
        [Description("tables: words to look for in table and column names.")] string? search = null,
        CancellationToken ct = default)
    {
        name = ProjectStore.ValidateName(name);
        step = step.Trim().ToLowerInvariant();
        if (step is not ("map" or "copy" or "tables")) throw new McpException("step is map, copy or tables.");
        var dir = store.ProjectDir(name);
        var mapFile = Path.Combine(dir, "import.map.json");
        if (step == "tables")
        {
            if (!File.Exists(mapFile)) throw new McpException("No import.map.json yet: run step map first.");
            var m = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(mapFile)) as System.Text.Json.Nodes.JsonObject ?? throw new McpException("import.map.json is not a JSON object.");
            return Task.FromResult<object>(new { app = name, notice = DbImport.Notice, tables = DbImport.Tables(m, search) });
        }
        var source = DbImport.ResolveSource(sqliteFile, sourceEnv);
        var onlyList = only?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var filterJson = string.IsNullOrWhiteSpace(filters) ? null : System.Text.Json.Nodes.JsonNode.Parse(filters) as System.Text.Json.Nodes.JsonObject
            ?? throw new McpException("filters must be a JSON object of table name to {where, limit}.");
        return jobs.StartAndWaitAsync("import-db", name, async (job, jct) =>
        {
            if (step == "map")
            {
                job.Log($"Reading the {source.Engine} database '{source.Database}'…");
                var tables = await Task.Run(() => DbImport.ReadSchema(source), jct);
                var existing = File.Exists(mapFile) ? System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(mapFile, jct)) as System.Text.Json.Nodes.JsonObject : null;
                var warnings = new List<string>();
                var map = DbImport.BuildMap(source, tables, existing, warnings);
                if (onlyList is { Count: > 0 } || filterJson != null)
                {
                    DbImport.Choose(map, onlyList, null, null, filterJson);
                    warnings = warnings.Where(w => !w.Contains("tables: apps work best") && !w.Contains(" is large ") && !w.Contains("tables kept hold")).ToList();
                    var recheck = new List<string>();
                    DbImport.BuildMap(source, tables, map, recheck); // size notes for what is kept now
                    warnings.AddRange(recheck.Where(w => w.Contains("tables: apps work best") || w.Contains(" is large ") || w.Contains("tables kept hold")));
                }
                DbImport.Validate(map); // a refused filter or name changes nothing on disk
                Directory.CreateDirectory(dir);
                await File.WriteAllTextAsync(mapFile, DbImport.MapJson(map), jct);
                await File.WriteAllTextAsync(Path.Combine(dir, "schema.sql"), DbImport.SchemaSql(map), jct);
                var uiFile = Path.Combine(dir, "ui.config.json");
                var wroteUi = !File.Exists(uiFile);
                if (wroteUi) await File.WriteAllTextAsync(uiFile, DbImport.MapJson(DbImport.StarterUi(name, map)), jct);
                var built = store.Get(name) != null;
                return new
                {
                    app = name, source = new { source.Engine, source.Database, source.Schema }, tables = tables.Count,
                    kept = DbImport.Tables(map, null).Count(t => !t.Skipped), warnings, notice = DbImport.Notice,
                    files = wroteUi ? new[] { mapFile, Path.Combine(dir, "schema.sql"), uiFile } : new[] { mapFile, Path.Combine(dir, "schema.sql") },
                    next = built
                        ? $"The app exists: preview, then apply the schema with `neoapps evolve {name} --name 'source changes'`, then run step copy."
                        : $"Preview (`neoapps preview {name}`), then `neoapps new {name} --schema workspace/{name}/schema.sql --ui workspace/{name}/ui.config.json`, then run step copy.",
                };
            }
            if (!File.Exists(mapFile)) throw new InvalidOperationException("No import.map.json yet: run step map first.");
            var saved = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(mapFile, jct)) as System.Text.Json.Nodes.JsonObject
                ?? throw new InvalidOperationException("import.map.json is not a JSON object.");
            string target, owner = null!;
            if (!string.IsNullOrWhiteSpace(targetEnv)) target = DbImport.TargetConnection(targetEnv);
            else
            {
                var state = store.Require(name);
                await EnsureInfraAsync(job, jct);
                target = migrations.ConnectionString(state);
                owner = state.AdminUsername ?? "admin";
            }
            job.Log($"Copying from the {source.Engine} database '{source.Database}'…");
            var counts = await Task.Run(() => DbImport.Copy(source, saved, target, owner, job.Log, jct), jct);
            return new
            {
                app = name, tables = counts,
                mismatches = counts.Where(c => c.App < c.Source).Select(c => $"{c.Table}: {c.Source} in source, only {c.App} in app").ToArray(),
                extra = counts.Where(c => c.App > c.Source).Select(c => $"{c.Table}: {c.App - c.Source} more row(s) in the app than this copy brought (added in the app or by an earlier copy; nothing is deleted)").ToArray(),
                notice = DbImport.Notice,
                note = "Rows removed from the source are not removed from the app. If the app is running, refresh the page to see the data.",
            };
        }, ct);
    }

    [McpServerTool(Name = "neoapps_generate_frontend")]
    [Description("(Re)generates the React frontend for an existing app, wired to its API URL. Long-running: returns a job to poll.")]
    public Task<object> GenerateFrontend(
        [Description("App name used in neoapps_create_app.")] string name,
        [Description("'app' (ready-made admin UI) or 'dnd' (drag-and-drop designer).")] string frontendTemplate = "app",
        CancellationToken ct = default)
    {
        var state = store.Require(name);
        var template = NormalizeTemplate(frontendTemplate);
        return jobs.StartAndWaitAsync("frontend", state.Name, async (job, jct) =>
        {
            await EnsureInfraAsync(job, jct);
            var r = await GenerateFrontendCoreAsync(state, template, job, jct);
            return new { app = state.Name, frontendPath = state.FrontendPath, warnings = r.Errors, apiBaseUrl = state.ApiBaseUrl };
        }, ct);
    }

    // ---------------------------------------------------------------- UI configuration

    [McpServerTool(Name = "neoapps_preview_app")]
    [Description("""
        Plans an app before generating it (and re-plans when requirements change). Saves the schema/ui config into
        workspace/<name>/ and writes preview.html: data-model diagram, screens, who-can-do-what matrix, AI features,
        issues to fix, and what changed since the last saved version. Show it to the user and iterate; when they approve,
        call again with saveVersion=true, then neoapps_create_app. Keep workspace/<name>/requirements.md up to date too.
        """)]
    public object PreviewApp(
        [Description("App name (PascalCase), e.g. SplitBills.")] string name,
        [Description("Full MySQL CREATE TABLE script; omit to reuse workspace/<name>/schema.sql.")] string? sqlSchema = null,
        [Description("ui.config.json content; omit to reuse the saved one.")] string? uiConfig = null,
        [Description("Record this plan as the next approved version (history/vN).")] bool saveVersion = false) =>
        Requirements.Preview(store, name, sqlSchema, uiConfig, saveVersion);

    [McpServerTool(Name = "neoapps_ui_config_guide", ReadOnly = true, Idempotent = true)]
    [Description("Format of ui.config.json: how to set labels, field widgets (select/checkbox/currency/textarea/reference...), list columns, form order, menu groups, icons, dashboard cards, theme and RBAC roles.")]
    public static string UiConfigGuide() => UiConfigTools.Guide;

    [McpServerTool(Name = "neoapps_mobile_app")]
    [Description("""
        Generates (or refreshes) the app's native phone app (React Native / Expo, iPhone and Android) next to its web UI
        (Mobile_Output), then checks it: type check, app config, and the Android and iPhone bundles a store build makes.
        Returns ok plus every problem as {step, file, line, column, code, message, edit?}. When ok is false, fix each
        problem in the file named by edit (custom screens: workspace/<name>/mobile-custom/, laid out like src/custom; import
        the kit as "../neoapps/api", "../neoapps/ui", "../neoapps/theme") or file, and call again. Custom screens listed in
        extensions.screens appear under More. Screens come
        from the same schema and ui.config as the web app: sign-in (two-step too), tabs from the menu, lists with search,
        record pages with related lists, add/edit forms with pickers, delete.
        """)]
    public Task<object> MobileApp(
        [Description("App name.")] string name,
        [Description("API address the phone app calls, e.g. https://app.run.neoapps.ai/v1/api/ (default: the cloud address when deployed, else the local API).")] string? apiUrl = null,
        [Description("App id in the stores, reverse domain (default ai.neoapps.<name>). Use the customer's own, e.g. com.acme.gear.")] string? bundleId = null,
        [Description("Type check only (seconds) instead of the full check with bundles (about a minute).")] bool fast = false,
        [Description("Build from a live app's web address instead of a generated project, e.g. https://geardesk.run.neoapps.ai (its API is used too).")] string? appUrl = null,
        [Description("After a clean check, compile Android here: \"apk\" (install directly) or \"aab\" (Google Play). Needs Java 17 and ANDROID_HOME; signs with ORG_GRADLE_PROJECT_NEOAPPS_UPLOAD_* when set.")] string? android = null,
        CancellationToken ct = default) =>
        jobs.StartAndWaitAsync("mobile", name, async (job, jct) =>
        {
            var mobile = new MobileApp(settings);
            if (android is not (null or "apk" or "aab")) throw new ArgumentException("android must be \"apk\" or \"aab\".");
            var dir = appUrl != null
                ? await mobile.GenerateFromUrlAsync(name, appUrl, null, bundleId, job.Log, jct)
                : mobile.Generate(store.Require(name), apiUrl, bundleId, job.Log);
            await mobile.InstallAsync(dir, job.Log, jct);
            var report = await mobile.CheckAsync(dir, fast, job.Log, jct, name);
            var ok = report["ok"]?.GetValue<bool>() ?? false;
            if (!ok)
                return new { path = dir, ok, report = report["steps"], errors = report["errors"], next = "Fix the files listed in errors, then call neoapps_mobile_app again." };
            if (android == null)
                return new { path = dir, ok, report = report["steps"], errors = report["errors"],
                    next = "Ready to build: android: \"apk\" or \"aab\" compiles Android here; or `npx eas build -p android|ios` in that folder (the customer's own accounts)." };
            var built = await mobile.AndroidAsync(dir, android == "aab", job.Log, jct);
            var builtOk = built["ok"]?.GetValue<bool>() ?? false;
            return new { path = dir, ok = builtOk, artifact = built["artifactPath"], signedWith = built["signedWith"], report = built["steps"], errors = built["errors"],
                next = builtOk ? (android == "aab" ? "Upload the .aab to Google Play (internal testing first)." : "Install the .apk on an Android phone.")
                    : "Fix the files listed in errors, then call neoapps_mobile_app again." };
        }, ct);

    [McpServerTool(Name = "neoapps_get_ui_config", ReadOnly = true, Idempotent = true)]
    [Description("Returns an app's current ui.config.json plus a compact summary of its tables and columns, to plan UI changes.")]
    public object GetUiConfig([Description("App name.")] string name)
    {
        var state = store.Require(name);
        return new
        {
            app = state.Name,
            uiConfigFile = store.UiConfigFile(state.Name),
            uiConfig = UiConfigTools.Read(store.UiConfigFile(state.Name)),
            tables = UiConfigTools.SchemaSummary(state.FrontendPath),
            note = "Admins can also change the UI in the running app (Admin > Customize UI); that saved copy overrides this file.",
        };
    }

    [McpServerTool(Name = "neoapps_update_ui_config")]
    [Description("""
        Changes an app's UI: deep-merges the given JSON into ui.config.json (null removes a key; replace=true overwrites the
        whole file), then regenerates the frontend. Redeploy (neoapps_deploy_app) to see it in Docker. Long-running: returns a job.
        Role changes in "roles" apply to newly created databases (neoapps_create_app); for a running app use Admin > Roles,
        or neoapps_evolve_app to add new roles and grant new tables.
        """)]
    public Task<object> UpdateUiConfig(
        [Description("App name.")] string name,
        [Description("JSON object with the changes, e.g. {\"tables\":{\"studies\":{\"fields\":{\"status\":{\"widget\":\"select\",\"options\":[\"startup\",\"enrolling\"]}}}}}")] string changes,
        [Description("Replace the whole config instead of merging.")] bool replace = false,
        CancellationToken ct = default)
    {
        var state = store.Require(name);
        var file = store.UiConfigFile(state.Name);
        File.WriteAllText(file, UiConfigTools.Merge(replace ? null : UiConfigTools.Read(file), changes));
        return jobs.StartAndWaitAsync("frontend", state.Name, async (job, jct) =>
        {
            await EnsureInfraAsync(job, jct);
            var r = await GenerateFrontendCoreAsync(state, state.FrontendTemplate ?? "app", job, jct);
            return new { app = state.Name, uiConfigFile = file, frontendPath = state.FrontendPath, warnings = r.Errors, next = "Rebuild/redeploy to see the change (neoapps_deploy_app)." };
        }, ct);
    }

    // ---------------------------------------------------------------- deployment

    [McpServerTool(Name = "neoapps_deploy_app")]
    [Description("Deploys the app. target 'local' (default) builds Docker images and runs them on this machine next to the shared MySQL/Redis/RabbitMQ. " +
                 "target 'cloud' publishes it to NeoApps Cloud at https://<app>.<region>.neoapps.ai: packs the generated code (no local secrets), uploads it and follows the deploy; " +
                 "the region is fixed after the first cloud deploy (data residency). If this computer isn't signed in, it opens the browser at cloud.neoapps.ai where the user signs up or signs in, " +
                 "picks a plan and approves this computer; the job log shows the link and code, so show them to the user while the job waits. " +
                 "Long-running: returns a job to poll.")]
    public Task<object> DeployApp(
        [Description("App name.")] string name,
        [Description("Also run the RabbitMQ consumer/workflow worker (only needed for workflow automations; local only).")] bool includeConsumer = false,
        [Description("'local' or 'cloud'.")] string target = "local",
        [Description("Cloud region: 'us' or 'ca'. Ask the user where their data must live on the first cloud deploy; later deploys reuse the app's region.")] string? region = null,
        CancellationToken ct = default)
    {
        var state = store.Require(name);
        if (string.Equals(target, "cloud", StringComparison.OrdinalIgnoreCase)) return DeployToCloud(state, region, ct);
        if (!string.Equals(target, "local", StringComparison.OrdinalIgnoreCase)) throw new McpException("target must be 'local' or 'cloud'.");
        return jobs.StartAndWaitAsync("deploy", state.Name, async (job, jct) =>
        {
            var r = await docker.DeployAsync(state, includeConsumer, job.Log, jct);
            if (!r.Ok) throw new InvalidOperationException("docker compose failed:\n" + r.Tail(60));
            return Urls(state, deployed: true);
        }, ct);
    }

    private Task<object> DeployToCloud(ProjectState state, string? region, CancellationToken ct)
    {
        region = region?.Trim().ToLowerInvariant();
        if (state.CloudRegion is { } fixedRegion && region is not null && region != fixedRegion)
            throw new McpException($"{state.Name} already lives in region '{fixedRegion}'. Its data stays there; deploy without a region, or create a new app for '{region}'.");
        region ??= state.CloudRegion ?? throw new McpException("Choose a region for the first cloud deploy: 'us' or 'ca' (where the app's data will live).");
        if (!CloudClient.Regions.Contains(region)) throw new McpException("region must be 'us' or 'ca'.");
        return jobs.StartAndWaitAsync("cloud-deploy", state.Name, async (job, jct) =>
        {
            // not signed in yet: open the browser to sign up / sign in, pay if needed and approve this computer
            if (CloudClient.ReadToken() is null || !await CloudClient.TokenWorksAsync(jct)) await CloudClient.DeviceLoginAsync(job.Log, jct);
            var bundle = await new CloudBundle(settings).PackAsync(state, region, job.Log, jct);
            try
            {
                using var cloud = new CloudClient();
                var r = await cloud.DeployAsync(state, region, bundle, job.Log, jct);
                if (r.CheckoutUrl is not null) return new { app = state.Name, region, needsPayment = true, checkoutUrl = r.CheckoutUrl, next = r.Message };
                state.CloudRegion = region;
                state.CloudUrl = r.Url;
                state.CloudDeployedAt = DateTimeOffset.Now;
                if (r.AdminPassword is not null) { state.CloudAdminUsername = r.AdminUsername; state.CloudAdminPassword = r.AdminPassword; }
                else if (r.Message is not null) { state.CloudAdminUsername = r.AdminUsername; state.CloudAdminPassword = null; } // signs in with the NeoApps account
                store.Save(state);
                return new
                {
                    app = state.Name, region, url = r.Url,
                    signIn = r.Message,
                    cloudAdmin = state.CloudAdminPassword is null ? null : new { username = state.CloudAdminUsername, password = state.CloudAdminPassword },
                    note = r.Message is not null
                        ? "First deploy. The app's admin is the user's own NeoApps login: tell them the signIn line. Never show the local admin password for the cloud app."
                        : r.AdminPassword is null
                            ? "Updated in place; data kept. The cloud app's login is unchanged (the user's NeoApps login, or cloudAdmin if shown)."
                            : "First deploy. Sign in with cloudAdmin (NOT the local admin login). If it doesn't work, use neoapps_cloud_reset_admin.",
                };
            }
            finally { try { File.Delete(bundle); } catch (IOException) { } }
        }, ct);
    }

    [McpServerTool(Name = "neoapps_cloud_reset_admin")]
    [Description("Gives the live NeoApps Cloud copy of an app a new admin password (shown once; also saved in the app's project.json), unlocks the admin and ends its other sessions. " +
                 "Use when the user can't sign in to <app>.<region>.neoapps.ai: the cloud copy never uses the local admin password.")]
    public async Task<object> CloudResetAdmin([Description("App name.")] string name, CancellationToken ct = default)
    {
        var state = store.Require(name);
        if (state.CloudUrl is null) throw new McpException($"{name} hasn't been deployed to NeoApps Cloud from this computer.");
        using var cloud = new CloudClient();
        var (user, password) = await cloud.ResetAdminAsync(CloudBundle.Slug(state.Name), ct);
        state.CloudAdminUsername = user; state.CloudAdminPassword = password; store.Save(state);
        return new { app = name, url = state.CloudUrl, admin = new { username = user, password }, note = "Show this login to the user once and ask them to change the password after signing in." };
    }

    [McpServerTool(Name = "neoapps_app_status", ReadOnly = true)]
    [Description("Shows an app's containers, URLs, ports, paths and login.")]
    public async Task<object> AppStatus([Description("App name.")] string name, CancellationToken ct = default)
    {
        var state = store.Require(name);
        var ps = docker.IsDeployed(state) ? await docker.StatusAsync(state, ct) : null;
        return new
        {
            info = Urls(state, deployed: docker.IsDeployed(state)),
            containers = ps is null ? "not deployed" : ps.Output.Trim(),
            backendPath = state.BackendPath,
            frontendPath = state.FrontendPath,
            schemaFile = state.SchemaFile,
            database = state.DatabaseName,
        };
    }

    [McpServerTool(Name = "neoapps_app_logs", ReadOnly = true)]
    [Description("Returns recent container logs for a deployed app.")]
    public async Task<string> AppLogs(
        [Description("App name.")] string name,
        [Description("Service: api, web or consumer. Omit for all.")] string? service = null,
        [Description("Number of lines per service.")] int tail = 100,
        CancellationToken ct = default)
    {
        var state = store.Require(name);
        if (!docker.IsDeployed(state)) return "The app is not deployed. Call neoapps_deploy_app first.";
        var r = await docker.LogsAsync(state, service, Math.Clamp(tail, 10, 2000), ct);
        return r.Output;
    }

    [McpServerTool(Name = "neoapps_stop_app", Destructive = true, Idempotent = true)]
    [Description("Stops and removes an app's containers. Generated code and database are kept.")]
    public async Task<object> StopApp([Description("App name.")] string name, CancellationToken ct = default)
    {
        var state = store.Require(name);
        if (!docker.IsDeployed(state)) return new { ok = true, output = "Not deployed." };
        var r = await docker.StopAsync(state, ct);
        return new { ok = r.Ok, output = r.Tail() };
    }

    [McpServerTool(Name = "neoapps_list_apps", ReadOnly = true, Idempotent = true)]
    [Description("Lists apps created through this server with their URLs and paths.")]
    public object ListApps() => store.All().Select(p => new
    {
        p.Name,
        p.DatabaseName,
        api = $"http://localhost:{p.ApiPort}/swagger",
        web = p.FrontendPath is null ? null : $"http://localhost:{p.WebPort}",
        p.BackendPath,
        p.FrontendPath,
        p.CreatedAt,
    }).ToList();

    [McpServerTool(Name = "neoapps_job_status", ReadOnly = true)]
    [Description("Status, result and recent log of a background job started by create/generate/deploy/start tools. Waits up to waitSeconds for it to finish.")]
    public async Task<object> JobStatus(
        [Description("Job id returned by a previous call.")] string jobId,
        [Description("Seconds to wait for completion before returning (0-50).")] int waitSeconds = 30,
        [Description("Log lines to include.")] int logLines = 30,
        CancellationToken ct = default)
    {
        var job = jobs.Get(jobId);
        if (job is null)
            return new { error = $"Unknown job '{jobId}'. Jobs are kept in memory and are lost when Claude Desktop restarts.", recent = jobs.All.Take(5).Select(j => new { j.Id, j.Kind, j.Project, state = j.State.ToString() }) };
        if (job.State == JobState.Running && waitSeconds > 0)
            await Task.WhenAny(job.Completion, Task.Delay(TimeSpan.FromSeconds(Math.Clamp(waitSeconds, 0, 50)), ct));
        return job.Summary(Math.Clamp(logLines, 5, 400));
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>
    /// App-specific backend code: workspace/App/custom-api/**/*.cs is copied into the generated API's Custom/ folder on every
    /// generate (so it survives regeneration), with the template namespace "nkv.MicroService" replaced by the app name.
    /// Background job kinds (JobHandler subclasses) placed there are registered automatically.
    /// custom-api/packages.json adds NuGet packages and, for browser automation, browsers to the API image:
    ///   { "packages": { "Microsoft.Playwright": "1.52.0" }, "browsers": ["chromium"] }
    /// ("browsers" defaults to ["chromium"] when Microsoft.Playwright is listed.)
    /// Returns the number of files copied plus packages added, so the caller rebuilds when anything changed.
    /// </summary>
    private int CopyCustomApi(ProjectState state, Job job)
    {
        if (state.BackendPath is null) return 0;
        var source = Path.Combine(store.ProjectDir(state.Name), "custom-api");
        var apiDir = Path.Combine(state.BackendPath, $"{state.Name}.API");
        var target = Path.Combine(apiDir, "Custom");
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
        var n = 0;
        if (Directory.Exists(source))
            foreach (var file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories))
            {
                var dest = Path.Combine(target, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.WriteAllText(dest, File.ReadAllText(file).Replace("nkv.MicroService", state.Name));
                n++;
            }

        var (packages, browsers) = ReadCustomPackages(Path.Combine(source, "packages.json"));
        WriteCustomPackages(Path.Combine(apiDir, $"{state.Name}.API.csproj"), packages);
        WriteBrowserInstall(Path.Combine(state.BackendPath, "Dockerfile"), state.Name, browsers);
        if (packages.Count > 0) job.Log($"Added {packages.Count} custom package(s): {string.Join(", ", packages.Select(p => $"{p.Key} {p.Value}"))}.");
        if (browsers.Count > 0) job.Log($"The API image installs browser(s): {string.Join(", ", browsers)}.");
        return n + packages.Count;
    }

    private static readonly System.Text.RegularExpressions.Regex PackageName = new(@"^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,99}$");
    private static readonly System.Text.RegularExpressions.Regex PackageVersion = new(@"^[0-9A-Za-z.\-+*\[\](), ]{1,50}$");
    private static readonly string[] KnownBrowsers = { "chromium", "firefox", "webkit" };

    private static (Dictionary<string, string> packages, List<string> browsers) ReadCustomPackages(string file)
    {
        var packages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var browsers = new List<string>();
        if (!File.Exists(file)) return (packages, browsers);
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file),
            documentOptions: new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true })
            as System.Text.Json.Nodes.JsonObject ?? throw new InvalidOperationException("custom-api/packages.json must be a JSON object.");
        foreach (var (name, version) in json["packages"] as System.Text.Json.Nodes.JsonObject ?? new System.Text.Json.Nodes.JsonObject())
        {
            var v = version?.ToString() ?? "";
            if (!PackageName.IsMatch(name) || !PackageVersion.IsMatch(v))
                throw new InvalidOperationException($"custom-api/packages.json: '{name}': '{v}' isn't a valid NuGet package name and version.");
            packages[name] = v;
        }
        if (json["browsers"] is System.Text.Json.Nodes.JsonArray list)
            foreach (var b in list.Select(x => x?.ToString().ToLowerInvariant()))
            {
                if (!KnownBrowsers.Contains(b)) throw new InvalidOperationException($"custom-api/packages.json: unknown browser '{b}' (chromium, firefox or webkit).");
                browsers.Add(b!);
            }
        else if (packages.ContainsKey("Microsoft.Playwright")) browsers.Add("chromium");
        return (packages, browsers.Distinct().ToList());
    }

    /// <summary>Replaces the custom-api ItemGroup of the API project with the requested packages (removing it when none).</summary>
    private static void WriteCustomPackages(string csproj, Dictionary<string, string> packages)
    {
        if (!File.Exists(csproj)) return;
        var text = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(csproj),
            @"\s*<ItemGroup Label=""custom-api"">.*?</ItemGroup>", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        if (packages.Count > 0)
        {
            var group = "\n  <ItemGroup Label=\"custom-api\">\n" +
                string.Concat(packages.Select(p => $"    <PackageReference Include=\"{p.Key}\" Version=\"{p.Value}\" />\n")) + "  </ItemGroup>\n";
            text = text.Replace("</Project>", group.TrimStart('\n') + "</Project>");
        }
        File.WriteAllText(csproj, text);
    }

    /// <summary>Adds (or removes) the step that installs Playwright browsers and their system libraries in the API image.</summary>
    private static void WriteBrowserInstall(string dockerfile, string app, List<string> browsers)
    {
        if (!File.Exists(dockerfile)) return;
        const string begin = "# >>> custom-api browsers", end = "# <<< custom-api browsers";
        var text = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(dockerfile),
            $@"{System.Text.RegularExpressions.Regex.Escape(begin)}.*?{System.Text.RegularExpressions.Regex.Escape(end)}\n?", "",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        if (browsers.Count > 0)
        {
            var step = $"{begin} (from custom-api/packages.json; rewritten on every generate)\n" +
                       "ENV PLAYWRIGHT_BROWSERS_PATH=/ms-playwright\n" +
                       $"RUN dotnet {app}.API.dll --install-browsers --with-deps {string.Join(" ", browsers)} && rm -rf /var/lib/apt/lists/*\n" +
                       $"{end}\n";
            var anchor = "COPY --from=build /app/publish .\n";
            if (!text.Contains(anchor)) throw new InvalidOperationException("Can't add the browser install step: the API Dockerfile has no 'COPY --from=build /app/publish .' line.");
            text = text.Replace(anchor, anchor + step);
        }
        File.WriteAllText(dockerfile, text);
    }

    /// <summary>Points the generated API at Azure SQL: Database:Provider=azuresql. The connection string is not written to
    /// the file; the API gets it from ConnectionStrings__MySQLDatabase in its environment.</summary>
    private static void SetDatabaseProvider(ProjectState state, Job job)
    {
        if (state.DbProvider != "azuresql") return;
        var file = Path.Combine(state.BackendPath!, $"{state.Name}.API", "appsettings.json");
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        if (json["Database"] is not System.Text.Json.Nodes.JsonObject db) json["Database"] = db = new System.Text.Json.Nodes.JsonObject();
        db["Provider"] = "azuresql";
        if (json["ConnectionStrings"] is System.Text.Json.Nodes.JsonObject cs) cs["MySQLDatabase"] = "";
        File.WriteAllText(file, json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        job.Log("appsettings.json: Database:Provider = azuresql (connection string comes from the environment).");
    }

    /// <summary>The generated API only accepts browser calls from its own UI (Cors:AllowedOrigins), not from any website.</summary>
    private static void AllowUiOrigin(ProjectState state, Job job)
    {
        var file = Path.Combine(state.BackendPath!, $"{state.Name}.API", "appsettings.json");
        if (!File.Exists(file)) return;
        try
        {
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            if (json["Cors"] is not System.Text.Json.Nodes.JsonObject cors) json["Cors"] = cors = new System.Text.Json.Nodes.JsonObject();
            cors["AllowedOrigins"] = $"http://localhost:{state.WebPort},http://127.0.0.1:{state.WebPort}";
            File.WriteAllText(file, json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { job.Log("Could not set Cors:AllowedOrigins: " + ex.Message); }
    }

    private async Task<GeneratorResult> GenerateBackendCoreAsync(ProjectState state, bool databaseExists, bool resetDatabase, Job job, CancellationToken ct)
    {
        var p = generator.BaseParameters(state);
        p["DBexists"] = databaseExists ? "YES" : "No";   // YES: keep the database and its data, only read its schema
        p["resetDatabase"] = resetDatabase ? "Yes" : "No";
        p["Backend_technology"] = "dotnet";
        p["Technology_Frontend"] = null;
        p["projectType"] = null;
        p["rabbitMQConn"] = settings.HostRabbitMqUrl;
        p["redisConn"] = settings.HostRedis;
        var backend = await generator.RunAsync(state.Name, "backend", p, job, ct);
        if (backend.OutputPath is null)
            throw new InvalidOperationException("Backend generation failed:\n" + string.Join('\n', backend.Errors));

        state.BackendPath = Path.Combine(backend.OutputPath, "DotNet_Output", "solution", state.Name);
        // The generator only creates its admin account in a new (or reset) database. When the data is kept, the account
        // it reports doesn't exist, so keep the credentials of the admin that does.
        if (!databaseExists || resetDatabase || state.AdminUsername is null)
        {
            state.AdminUsername = backend.AdminUsername ?? state.AdminUsername;
            state.AdminPassword = backend.AdminPassword ?? state.AdminPassword;
        }
        store.Save(state);
        AllowUiOrigin(state, job);
        var n = migrations.CopyIntoApi(state);
        if (n > 0) job.Log($"Copied {n} migration(s) into {state.Name}.API/Migrations.");
        var custom = CopyCustomApi(state, job);
        if (custom > 0) job.Log($"Installed custom API code from workspace/{state.Name}/custom-api.");

        // The generator compiled the solution before the migrations were copied in; rebuild so the output includes them
        // (and so a broken hand-written migration, or a column named after a C# keyword, fails here, not at deploy).
        if (n > 0 || custom > 0 || databaseExists)
        {
            job.Log("Building the API...");
            var build = await CommandRunner.RunAsync("dotnet", ["build", $"{state.Name}.sln", "-nologo", "-v", "q", "-clp:ErrorsOnly"], state.BackendPath, job.Log, timeout: TimeSpan.FromMinutes(10), ct: ct);
            if (!build.Ok)
                throw new InvalidOperationException((databaseExists ? "The database was migrated, but the regenerated API doesn't compile. " : "The generated API doesn't compile. ") +
                    "A column named after a C# keyword or an error in a hand-written migration is the usual cause. Fix it (for a column already in the " +
                    "database use a rename hint) and run again.\n" + string.Join('\n', build.Output.Split('\n').Where(l => l.Contains("error CS")).Distinct().Take(8)));
        }
        return backend;
    }

    /// <summary>mysqldump before a migration (MySQL can't roll back DDL). Returns the file, or null if mysqldump isn't available.</summary>
    private async Task<string?> BackupAsync(ProjectState state, long version, Job job, CancellationToken ct)
    {
        if (!CommandRunner.Exists("mysqldump")) { job.Log("mysqldump not found: no backup taken before migrating."); return null; }
        var dir = Path.Combine(store.ProjectDir(state.Name), "backups");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"{state.DatabaseName}-before-{version}.sql");
        var r = await CommandRunner.RunAsync("mysqldump",
            ["-h", settings.MySqlHost, "-P", settings.MySqlPort.ToString(), "-u", settings.MySqlUser, "--single-transaction", "--routines", "--triggers", $"--result-file={file}", state.DatabaseName],
            store.ProjectDir(state.Name), null, new Dictionary<string, string> { ["MYSQL_PWD"] = settings.MySqlPassword }, TimeSpan.FromMinutes(30), ct);
        if (!r.Ok) { job.Log("Backup failed, continuing without one: " + r.Tail(3)); return null; }
        job.Log($"Backed up {state.DatabaseName} to {file}");
        return file;
    }

    private async Task<GeneratorResult> GenerateFrontendCoreAsync(ProjectState state, string template, Job job, CancellationToken ct)
    {
        var p = generator.BaseParameters(state);
        p["DBexists"] = "Yes";
        p["Backend_technology"] = null;
        p["Technology_Frontend"] = "reactts";
        p["projectType"] = template == "dnd" ? "dnd" : null;
        p["rabbitMQConn"] = state.ApiBaseUrl; // the frontend generator reads the API base URL from this key
        var r = await generator.RunAsync(state.Name, "frontend", p, job, ct);
        if (r.OutputPath is null)
            throw new InvalidOperationException("Frontend generation failed:\n" + string.Join('\n', r.Errors));
        state.FrontendPath = Path.Combine(r.OutputPath, template == "dnd" ? "ReactTs_Output1" : "ReactTs_Output3");
        state.FrontendTemplate = template;
        store.Save(state);
        return r;
    }

    private async Task EnsureInfraAsync(Job job, CancellationToken ct)
    {
        if (settings.SkipInfra)
            return; // user runs their own MySQL/Redis/RabbitMQ
        job.Log("Ensuring shared infrastructure (MySQL, Redis, RabbitMQ) is running...");
        var r = await docker.InfraUpAsync(job.Log, ct);
        if (!r.Ok)
            throw new InvalidOperationException("Could not start the shared containers. Is Docker Desktop running?\n" + r.Tail());
    }

    private object Urls(ProjectState p, bool deployed) => new
    {
        app = p.Name,
        deployed,
        web = p.FrontendPath is null ? null : $"http://localhost:{p.WebPort}",
        swagger = $"http://localhost:{p.ApiPort}/swagger",
        apiBaseUrl = p.ApiBaseUrl,
        health = $"http://localhost:{p.ApiPort}/health",
        admin = new { username = p.AdminUsername, password = p.AdminPassword },
        cloud = p.CloudUrl is null ? null : new
        {
            url = p.CloudUrl, region = p.CloudRegion,
            admin = p.CloudAdminPassword is null ? null : new { username = p.CloudAdminUsername, password = p.CloudAdminPassword },
            signIn = p.CloudAdminPassword is null && p.CloudAdminUsername is not null ? $"Sign in with your NeoApps username ({p.CloudAdminUsername}) and password." : null,
        },
        note = "admin is for the local copy only. The cloud copy signs in with the NeoApps account (cloud.signIn) or cloud.admin; if neither works, use neoapps_cloud_reset_admin.",
    };

    private static string NormalizeTemplate(string t) => t?.Trim().ToLowerInvariant() switch
    {
        null or "" or "app" or "frontend" or "admin" => "app",
        "dnd" or "designer" or "drag-and-drop" => "dnd",
        _ => throw new McpException("frontendTemplate must be 'app' or 'dnd'."),
    };
}
