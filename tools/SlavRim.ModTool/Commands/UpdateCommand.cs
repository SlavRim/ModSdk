using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Commands;

public static class UpdateCommand
{
    private const string SdkPackageId = "SlavRim.ModSdk";
    private const string ToolPackageId = "SlavRim.ModTool";
    private const string ToolCommandName = "rim-mod-tool";
    private const string NuGetFlatContainer = "https://api.nuget.org/v3-flatcontainer";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    public static int Run(RepoLayout repo, CommandLine cli)
    {
        var check = cli.Has("check");
        var noRestore = cli.Has("no-restore");
        var latestSdk = GetLatestVersion(SdkPackageId);
        var latestTool = GetLatestVersion(ToolPackageId);

        var changes = new List<string>();
        var outdated = new List<string>();

        UpdateGlobalJson(repo, latestSdk, check, changes, outdated);
        UpdateToolManifest(repo, latestTool, check, changes, outdated);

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

            Console.WriteLine("Run: rim-mod-tool update");
            return 1;
        }

        if (changes.Count == 0)
        {
            Console.WriteLine("Package pins are already up to date.");
            return 0;
        }

        Console.WriteLine("Updated package pins:");
        foreach (var line in changes)
        {
            Console.WriteLine($"  {line}");
        }

        if (!noRestore)
        {
            var dotnet = DotnetLocator.Resolve(cli.Get("dotnet"));
            var exitCode = ProcessRunner.Run(dotnet, new[] { "tool", "restore" }, repo.Root);
            if (exitCode != 0)
            {
                throw new InvalidOperationException($"dotnet tool restore failed (exit code {exitCode}).");
            }

            Console.WriteLine("Restored local tools.");
        }

        return 0;
    }

    private static void UpdateGlobalJson(
        RepoLayout repo,
        string latest,
        bool check,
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
        if (current is not null && !IsNewer(latest, current))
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
        bool check,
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
        if (current is not null && !IsNewer(latest, current))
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

    private static string GetLatestVersion(string packageId)
    {
        var url = $"{NuGetFlatContainer}/{packageId.ToLowerInvariant()}/index.json";
        string json;
        try
        {
            json = Http.GetStringAsync(url).GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException(
                $"Could not query NuGet for {packageId}: {exception.Message}");
        }

        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("versions", out var versionsElement))
        {
            throw new InvalidOperationException($"NuGet returned no versions for {packageId}.");
        }

        var versions = versionsElement
            .EnumerateArray()
            .Select(element => element.GetString())
            .Where(version => !string.IsNullOrWhiteSpace(version))
            .Select(version => version!)
            .ToList();

        if (versions.Count == 0)
        {
            throw new InvalidOperationException($"NuGet returned no versions for {packageId}.");
        }

        var stable = versions
            .Where(version => !version.Contains('-'))
            .ToList();

        var candidates = stable.Count > 0 ? stable : versions;
        return candidates
            .OrderBy(version => Version.TryParse(NumericPart(version), out var parsed) ? parsed : new Version(0, 0))
            .Last();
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
