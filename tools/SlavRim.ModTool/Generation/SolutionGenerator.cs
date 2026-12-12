using System.Text.RegularExpressions;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Generation;

public static class SolutionGenerator
{
    private const string SolutionConfigurationsHeader = "\tGlobalSection(SolutionConfigurationPlatforms) = preSolution";
    private const string ProjectConfigurationsHeader = "\tGlobalSection(ProjectConfigurationPlatforms) = postSolution";
    private const string EndSection = "\tEndGlobalSection";

    public static string Update(string current, VersionTable table, string projectFile, string solutionFile)
    {
        return string.Equals(Path.GetExtension(solutionFile), ".slnx", StringComparison.OrdinalIgnoreCase)
            ? SlnxSolutionGenerator.Update(current, table, projectFile, solutionFile)
            : UpdateSln(current, table, projectFile);
    }

    private static string UpdateSln(string current, VersionTable table, string projectFile)
    {
        var normalized = XmlIo.Normalize(current);
        var lines = normalized.Split('\n').ToList();
        var projectName = Path.GetFileName(projectFile);

        var versions = table.Versions
            .OrderByDescending(version =>
                string.Equals(version.Version, table.DefaultVersion, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var projectLine = lines.FirstOrDefault(line =>
            line.StartsWith("Project(", StringComparison.Ordinal)
            && line.Contains(projectName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Could not find {projectName} in the solution file.");

        var guidMatches = Regex.Matches(projectLine, @"\{([^}]+)\}");
        if (guidMatches.Count == 0)
        {
            throw new InvalidOperationException($"Could not read the project GUID for {projectName}.");
        }

        var guid = guidMatches[^1].Groups[1].Value;

        var solutionConfigurations = new List<string>();
        var projectConfigurations = new List<string>();

        foreach (var version in versions)
        {
            solutionConfigurations.Add($"{version.Version}_DEBUG|Any CPU = {version.Version}_DEBUG|Any CPU");
            solutionConfigurations.Add($"{version.Version}|Any CPU = {version.Version}|Any CPU");

            foreach (var configuration in new[] { $"{version.Version}_DEBUG", version.Version })
            {
                projectConfigurations.Add(
                    $"\t\t{{{guid}}}.{configuration}|Any CPU.ActiveCfg = {configuration}|Any CPU");
                projectConfigurations.Add(
                    $"\t\t{{{guid}}}.{configuration}|Any CPU.Build.0 = {configuration}|Any CPU");
            }
        }

        lines = ReplaceSection(
            lines,
            SolutionConfigurationsHeader,
            solutionConfigurations.Select(configuration => "\t\t" + configuration).ToList());

        lines = ReplaceProjectSection(lines, ProjectConfigurationsHeader, projectConfigurations, guid);

        var result = string.Join('\n', lines);
        return result.EndsWith('\n') ? result : result + "\n";
    }

    private static List<string> ReplaceSection(
        List<string> lines,
        string header,
        IReadOnlyList<string> body)
    {
        var start = lines.FindIndex(line => line == header);
        if (start < 0)
        {
            throw new InvalidOperationException($"Could not find '{header}' in the solution file.");
        }

        var end = lines.FindIndex(start + 1, line => line == EndSection);
        if (end < 0)
        {
            throw new InvalidOperationException($"Unterminated section '{header}' in the solution file.");
        }

        var result = new List<string>();
        result.AddRange(lines.Take(start));
        result.Add(header);
        result.AddRange(body);
        result.AddRange(lines.Skip(end));
        return result;
    }

    private static List<string> ReplaceProjectSection(
        List<string> lines,
        string header,
        IReadOnlyList<string> body,
        string guid)
    {
        var start = lines.FindIndex(line => line == header);
        if (start < 0)
        {
            throw new InvalidOperationException($"Could not find '{header}' in the solution file.");
        }

        var end = lines.FindIndex(start + 1, line => line == EndSection);
        if (end < 0)
        {
            throw new InvalidOperationException($"Unterminated section '{header}' in the solution file.");
        }

        var prefix = "{" + guid + "}.";
        var kept = lines
            .Skip(start + 1)
            .Take(end - start - 1)
            .Where(line => !line.TrimStart().StartsWith(prefix, StringComparison.Ordinal));

        var result = new List<string>();
        result.AddRange(lines.Take(start));
        result.Add(header);
        result.AddRange(body);
        result.AddRange(kept);
        result.AddRange(lines.Skip(end));
        return result;
    }
}
