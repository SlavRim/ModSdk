using System.CommandLine;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Commands;

public static class UpdateCommand
{
    private const string SdkPackageId = "SlavRim.ModSdk";
    internal const string ToolPackageId = "SlavRim.ModTool";
    private const string ToolCommandName = "rim-mod-tool";
    private const string NuGetServiceIndex = "https://api.nuget.org/v3/index.json";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    private static readonly Option<bool> Check = new("--check")
    {
        Description = "Only check the pins; exit with 1 if a newer version is published.",
    };

    private static readonly Option<bool> NoRestore = new("--no-restore")
    {
        Description = "Do not run dotnet tool restore after updating the tool manifest.",
    };

    private static readonly Option<string?> PackageVersion = new("--package-version")
    {
        Description = $"Pin exactly this version of both {SdkPackageId} and {ToolPackageId} instead of the latest on NuGet, " +
                      "without querying NuGet. It may be unpublished (for a local feed) or older than the current pins. " +
                      "With --check, fail unless both pins equal it.",
        HelpName = "VERSION",
    };

    private static readonly Option<bool> Global = new("--global", "-g")
    {
        Description = $"Also update the globally installed {ToolPackageId} (dotnet tool update -g) to the same version, " +
                      "installing it when missing. With --check, also fail when the global tool is out of date.",
    };

    public static Command Create() =>
        new Command("update", $"Pin the latest listed {SdkPackageId} in global.json and {ToolPackageId} in the local tool manifest, creating either file when missing.")
            .With(Check, NoRestore, PackageVersion, Global, CommonOptions.Dotnet)
            .WithAction(Run);

    private static int Run(ParseResult result)
    {
        var repo = CommonOptions.Repo(result);
        var check = result.GetValue(Check);

        var exact = result.GetValue(PackageVersion)?.Trim();
        string targetSdk, targetTool;
        if (!string.IsNullOrEmpty(exact))
        {
            if (!IsValidVersion(exact))
            {
                throw new ToolException($"--package-version: '{exact}' is not a valid package version.");
            }

            targetSdk = targetTool = exact;
        }
        else
        {
            var searchService = GetSearchService();
            targetSdk = GetLatestVersion(searchService, SdkPackageId);
            targetTool = GetLatestVersion(searchService, ToolPackageId);
        }

        var isExact = !string.IsNullOrEmpty(exact);
        var changes = new List<string>();
        var outdated = new List<string>();

        UpdateGlobalJson(repo, targetSdk, isExact, check, missingOnly: false, changes, outdated);
        UpdateToolManifest(repo, targetTool, isExact, check, missingOnly: false, changes, outdated);

        var global = result.GetValue(Global);
        if (global && check)
        {
            CheckGlobalTool(repo, CommonOptions.DotnetPath(result), targetTool, isExact, outdated);
        }

        if (check)
        {
            if (outdated.Count == 0)
            {
                Console.WriteLine("Package pins are up to date.");
                return 0;
            }

            Console.WriteLine("Package pins are out of date:");
            foreach (var line in outdated)
            {
                Console.WriteLine($"  {line}");
            }

            var command = isExact ? $"rim-mod-tool update --package-version {exact}" : "rim-mod-tool update";
            Console.WriteLine(global ? $"Run: {command} -g" : $"Run: {command}");
            return 1;
        }

        if (changes.Count == 0)
        {
            Console.WriteLine("Package pins are already up to date.");
        }
        else
        {
            Console.WriteLine("Updated package pins:");
            foreach (var line in changes)
            {
                Console.WriteLine($"  {line}");
            }

            if (!result.GetValue(NoRestore))
            {
                RestoreTools(repo, CommonOptions.DotnetPath(result));
            }
        }

        if (global)
        {
            UpdateGlobalTool(repo, CommonOptions.DotnetPath(result), targetTool, isExact);
        }

        return 0;
    }

    /// <summary>
    /// Runs <c>dotnet tool update -g</c>, which also installs the tool when it is missing.
    /// An exact version may be older than the installed one, so it allows a downgrade.
    /// </summary>
    private static void UpdateGlobalTool(RepoLayout repo, string dotnet, string version, bool exact)
    {
        // dotnet tool update reinstalls even the same version, which fails when that copy is the one running.
        var current = GetGlobalToolVersion(repo, dotnet);
        if (current is not null && !NeedsChange(version, current, exact))
        {
            Console.WriteLine($"Global tool {ToolPackageId} is already {current}.");
            return;
        }

        List<string> arguments = ["tool", "update", "--global", ToolPackageId, "--version", version];
        if (exact)
        {
            arguments.Add("--allow-downgrade");
        }

        // Windows locks the files of a running program, so the global tool cannot replace itself while it runs.
        // Hand the update to a process that waits for this one to exit.
        if (OperatingSystem.IsWindows() && IsUnderDirectory(AppContext.BaseDirectory, GlobalToolStoreDirectory()))
        {
            StartDeferredGlobalUpdate(repo, dotnet, arguments);
            Console.WriteLine(
                $"The global {ToolCommandName} is running this command, so it cannot replace itself now. " +
                $"Updating it to {version} once this command exits; the result is printed below.");
            return;
        }

        var exitCode = ProcessRunner.Run(dotnet, arguments, repo.Root);
        if (exitCode != 0)
        {
            throw new ToolException(
                $"dotnet tool update --global failed (exit code {exitCode}). " +
                $"Run it yourself: dotnet {string.Join(' ', arguments)}");
        }
    }

    /// <summary>Where dotnet installs this package as a global tool: .dotnet/tools/.store/&lt;id&gt; under DOTNET_CLI_HOME or the user profile.</summary>
    private static string GlobalToolStoreDirectory()
    {
        var home = Environment.GetEnvironmentVariable("DOTNET_CLI_HOME");
        if (string.IsNullOrEmpty(home))
        {
            home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        return Path.Combine(home, ".dotnet", "tools", ".store", ToolPackageId.ToLowerInvariant());
    }

    /// <summary>Whether <paramref name="path"/> is <paramref name="directory"/> or inside it, ignoring case and trailing separators.</summary>
    internal static bool IsUnderDirectory(string path, string directory)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        return full.Equals(parent, StringComparison.OrdinalIgnoreCase)
               || full.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Starts Windows PowerShell, sharing this console, to wait for this process to exit and then run
    /// <c>dotnet</c> with <paramref name="arguments"/>.
    /// </summary>
    private static void StartDeferredGlobalUpdate(RepoLayout repo, string dotnet, IReadOnlyList<string> arguments)
    {
        var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(powershell))
        {
            powershell = "powershell.exe";
        }

        var startInfo = new System.Diagnostics.ProcessStartInfo
        {
            FileName = powershell,
            WorkingDirectory = repo.Root,
            UseShellExecute = false,
        };
        foreach (var argument in (string[])["-NoLogo", "-NoProfile", "-NonInteractive", "-Command",
                     DeferredUpdateScript(Environment.ProcessId, dotnet, arguments)])
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = System.Diagnostics.Process.Start(startInfo);
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new ToolException(
                $"Could not start PowerShell to update the global tool ({exception.Message}). " +
                $"After this command exits, run: dotnet {string.Join(' ', arguments)}");
        }
    }

    /// <summary>The PowerShell script that waits for process <paramref name="processId"/> to exit, then runs the update and reports how it went.</summary>
    internal static string DeferredUpdateScript(int processId, string dotnet, IReadOnlyList<string> arguments)
    {
        static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

        var command = $"dotnet {string.Join(' ', arguments)}";
        return string.Join(
            "; ",
            $"Wait-Process -Id {processId} -Timeout 120 -ErrorAction SilentlyContinue",
            $"& {Quote(dotnet)} {string.Join(' ', arguments.Select(Quote))}",
            $"if ($LASTEXITCODE -ne 0) {{ Write-Host {Quote($"{ToolCommandName}: updating the global tool failed. Close every running {ToolCommandName} and run: {command}")} -ForegroundColor Red; exit $LASTEXITCODE }}");
    }

    private static void CheckGlobalTool(RepoLayout repo, string dotnet, string target, bool exact, List<string> outdated)
    {
        var current = GetGlobalToolVersion(repo, dotnet);
        if (current is null)
        {
            outdated.Add($"global tool: {ToolPackageId} is not installed -> {target}");
        }
        else if (NeedsChange(target, current, exact))
        {
            outdated.Add($"global tool: {ToolPackageId} {current} -> {target}");
        }
    }

    /// <summary>The version of the globally installed tool from <c>dotnet tool list -g</c>, or null when it is not installed.</summary>
    private static string? GetGlobalToolVersion(RepoLayout repo, string dotnet)
    {
        var (exitCode, output, error) = ProcessRunner.Capture(dotnet, ["tool", "list", "--global"], repo.Root);
        if (exitCode != 0)
        {
            throw new ToolException($"dotnet tool list --global failed (exit code {exitCode}): {error.Trim()}");
        }

        return ParseToolListVersion(output, ToolPackageId);
    }

    /// <summary>Finds a package's version in <c>dotnet tool list</c> output: a table of package id, version and commands.</summary>
    internal static string? ParseToolListVersion(string output, string packageId)
    {
        foreach (var line in output.Split('\n'))
        {
            var columns = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (columns.Length >= 2 && string.Equals(columns[0], packageId, StringComparison.OrdinalIgnoreCase))
            {
                return columns[1];
            }
        }

        return null;
    }

    /// <summary>
    /// Pins <paramref name="version"/> of the SDK in global.json and of the tool in the local tool manifest where
    /// either pin is missing, creating the files as needed. Existing pins are kept; <c>update</c> changes them.
    /// </summary>
    /// <returns>The changes made, one line each.</returns>
    internal static List<string> PinMissing(RepoLayout repo, string version)
    {
        var changes = new List<string>();
        var outdated = new List<string>();
        UpdateGlobalJson(repo, version, exact: true, check: false, missingOnly: true, changes, outdated);
        UpdateToolManifest(repo, version, exact: true, check: false, missingOnly: true, changes, outdated);
        return changes;
    }

    internal static void RestoreTools(RepoLayout repo, string dotnet)
    {
        var exitCode = ProcessRunner.Run(dotnet, ["tool", "restore"], repo.Root);
        if (exitCode != 0)
        {
            throw new ToolException($"dotnet tool restore failed (exit code {exitCode}).");
        }

        Console.WriteLine("Restored local tools.");
    }

    private static void UpdateGlobalJson(
        RepoLayout repo,
        string latest,
        bool exact,
        bool check,
        bool missingOnly,
        List<string> changes,
        List<string> outdated)
    {
        var path = Path.Combine(repo.Root, "global.json");

        if (!File.Exists(path))
        {
            if (check)
            {
                outdated.Add("global.json is missing");
                return;
            }

            var created = new JsonObject
            {
                ["msbuild-sdks"] = new JsonObject
                {
                    [SdkPackageId] = latest,
                },
            };

            Save(path, created);
            changes.Add($"global.json: {SdkPackageId} -> {latest}");
            return;
        }

        var root = Load(path);
        var sdks = root["msbuild-sdks"] as JsonObject;
        if (sdks is null)
        {
            if (check)
            {
                outdated.Add($"global.json: missing msbuild-sdks entry for {SdkPackageId}");
                return;
            }

            sdks = new JsonObject();
            root["msbuild-sdks"] = sdks;
        }

        var current = ReadVersion(sdks, SdkPackageId);
        if (current is not null && (missingOnly || !NeedsChange(latest, current, exact)))
        {
            return;
        }

        if (check)
        {
            outdated.Add($"global.json: {SdkPackageId} {current ?? "(missing)"} -> {latest}");
            return;
        }

        sdks[SdkPackageId] = latest;
        Save(path, root);
        changes.Add($"global.json: {SdkPackageId} {current ?? "(missing)"} -> {latest}");
    }

    private static void UpdateToolManifest(
        RepoLayout repo,
        string latest,
        bool exact,
        bool check,
        bool missingOnly,
        List<string> changes,
        List<string> outdated)
    {
        var path = ResolveToolManifest(repo);
        var relativePath = Path.GetRelativePath(repo.Root, path).Replace('\\', '/');

        if (!File.Exists(path))
        {
            if (check)
            {
                outdated.Add($"{relativePath} is missing");
                return;
            }

            var created = new JsonObject
            {
                ["version"] = 1,
                ["isRoot"] = true,
                ["tools"] = new JsonObject
                {
                    [ToolPackageId] = new JsonObject
                    {
                        ["version"] = latest,
                        ["commands"] = new JsonArray { ToolCommandName },
                    },
                },
            };

            Save(path, created);
            changes.Add($"{relativePath}: {ToolPackageId} -> {latest}");
            return;
        }

        var root = Load(path);
        var tools = root["tools"] as JsonObject;
        if (tools is null)
        {
            if (check)
            {
                outdated.Add($"{relativePath}: missing tools section for {ToolPackageId}");
                return;
            }

            tools = new JsonObject();
            root["tools"] = tools;
        }

        var existing = tools
            .FirstOrDefault(pair => string.Equals(pair.Key, ToolPackageId, StringComparison.OrdinalIgnoreCase))
            .Value as JsonObject;

        var current = existing is null ? null : ReadVersion(existing, "version");
        if (current is not null && (missingOnly || !NeedsChange(latest, current, exact)))
        {
            return;
        }

        if (check)
        {
            outdated.Add($"{relativePath}: {ToolPackageId} {current ?? "(missing)"} -> {latest}");
            return;
        }

        if (existing is null)
        {
            existing = new JsonObject();
            tools[ToolPackageId] = existing;
        }

        existing["version"] = latest;
        existing["commands"] = new JsonArray { ToolCommandName };
        Save(path, root);
        changes.Add($"{relativePath}: {ToolPackageId} {current ?? "(missing)"} -> {latest}");
    }

    private static string ResolveToolManifest(RepoLayout repo)
    {
        var config = Path.Combine(repo.Root, ".config", "dotnet-tools.json");
        if (File.Exists(config))
        {
            return config;
        }

        var root = Path.Combine(repo.Root, "dotnet-tools.json");
        if (File.Exists(root))
        {
            return root;
        }

        return config;
    }

    private static string? ReadVersion(JsonObject node, string key)
    {
        var value = node[key];
        if (value is null)
        {
            return null;
        }

        try
        {
            return value.GetValue<string>();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// An exact pin changes any different version (including a downgrade); the latest published
    /// version only replaces an older pin.
    /// </summary>
    private static bool NeedsChange(string target, string current, bool exact) =>
        exact ? !string.Equals(target, current, StringComparison.OrdinalIgnoreCase) : IsNewer(target, current);

    /// <summary>A NuGet version: numeric 2–4 part core, optional -prerelease and +metadata labels.</summary>
    private static bool IsValidVersion(string version) =>
        System.Text.RegularExpressions.Regex.IsMatch(
            version,
            @"^\d+(\.\d+){1,3}(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$");

    private static bool IsNewer(string latest, string current)
    {
        if (string.Equals(latest, current, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !Version.TryParse(NumericPart(current), out var currentVersion)
               || !Version.TryParse(NumericPart(latest), out var latestVersion)
               || latestVersion > currentVersion;
    }

    private static string NumericPart(string version) => version.Split('-', 2)[0];

    private static string GetSearchService()
    {
        using var index = JsonDocument.Parse(Fetch(NuGetServiceIndex, "the NuGet service index"));
        foreach (var resource in index.RootElement.GetProperty("resources").EnumerateArray())
        {
            var type = resource.GetProperty("@type").GetString() ?? string.Empty;
            if (type.StartsWith("SearchQueryService", StringComparison.Ordinal))
            {
                return resource.GetProperty("@id").GetString()
                    ?? throw new ToolException("The NuGet service index has an empty search endpoint.");
            }
        }

        throw new ToolException("The NuGet service index has no search endpoint.");
    }

    /// <summary>
    /// The latest listed version from NuGet search. The flat-container index would also return
    /// unlisted (pulled) versions, which must never be pinned.
    /// </summary>
    private static string GetLatestVersion(string searchService, string packageId)
    {
        foreach (var prerelease in new[] { false, true })
        {
            var url = $"{searchService}?q=packageid:{Uri.EscapeDataString(packageId)}&prerelease={(prerelease ? "true" : "false")}&semVerLevel=2.0.0&take=1";
            using var document = JsonDocument.Parse(Fetch(url, packageId));
            var match = document.RootElement.GetProperty("data")
                .EnumerateArray()
                .FirstOrDefault(element => string.Equals(element.GetProperty("id").GetString(), packageId, StringComparison.OrdinalIgnoreCase));

            if (match.ValueKind == JsonValueKind.Object && match.GetProperty("version").GetString() is { Length: > 0 } version)
            {
                return version;
            }
        }

        throw new ToolException($"NuGet has no listed versions of {packageId}.");
    }

    private static string Fetch(string url, string what)
    {
        try
        {
            return Http.GetStringAsync(url).GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            throw new ToolException($"Could not query NuGet for {what}: {exception.Message}");
        }
    }

    private static JsonObject Load(string path)
    {
        var text = File.ReadAllText(path);
        var node = JsonNode.Parse(
            text,
            documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });

        return node as JsonObject
            ?? throw new InvalidOperationException($"{path} must contain a JSON object.");
    }

    private static void Save(string path, JsonObject root)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(
            path,
            root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);
    }
}
