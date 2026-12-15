using System.Text.Json;

namespace QuotaPulse.Core.Workspaces;

public sealed record SpecKitWorkspaceInfo(
    string Name,
    string FullPath,
    string ActiveFeature,
    string GitBranch,
    DateTimeOffset? PromptUpdatedLocal,
    bool HasConstitution);

public static class SpecKitWorkspaceScanner
{
    // Directorios raíz configurados -> escanea repositorios nivel 1 leyendo feature.json y .git/HEAD -> lista ordenada
    public static IReadOnlyList<SpecKitWorkspaceInfo> ScanRoots(IEnumerable<string> rootDirectories)
    {
        var results = new List<SpecKitWorkspaceInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in rootDirectories.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d)))
        {
            TryInspectRepo(root, seen, results);

            IEnumerable<string> subDirs;
            try
            {
                subDirs = Directory.EnumerateDirectories(root);
            }
            catch
            {
                continue;
            }

            foreach (var dir in subDirs)
            {
                TryInspectRepo(dir, seen, results);
            }
        }

        return results
            .OrderByDescending(r => r.HasConstitution)
            .ThenByDescending(r => r.PromptUpdatedLocal ?? DateTimeOffset.MinValue)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // Carpeta candidata -> detecta si es repo Spec Kit/AGENTS/Git sin lanzar procesos externos -> agrega resumen
    private static void TryInspectRepo(string path, HashSet<string> seen, List<SpecKitWorkspaceInfo> output)
    {
        var fullPath = Path.GetFullPath(path);
        if (!seen.Add(fullPath))
        {
            return;
        }

        var featureJson = Path.Combine(fullPath, ".specify", "feature.json");
        var constitutionPath = Path.Combine(fullPath, ".specify", "memory", "constitution.md");
        var agentsPath = Path.Combine(fullPath, "AGENTS.md");
        var gitHeadPath = Path.Combine(fullPath, ".git", "HEAD");
        var promptPath = Path.Combine(fullPath, "prompt.txt");

        var isSpecKit = File.Exists(featureJson) || File.Exists(constitutionPath) || File.Exists(agentsPath);
        if (!isSpecKit)
        {
            return;
        }

        var activeFeature = ReadActiveFeature(featureJson);
        var gitBranch = ReadGitBranch(gitHeadPath);
        DateTimeOffset? promptUpdated = File.Exists(promptPath)
            ? new DateTimeOffset(File.GetLastWriteTime(promptPath))
            : null;

        output.Add(new SpecKitWorkspaceInfo(
            Path.GetFileName(fullPath),
            fullPath,
            activeFeature,
            gitBranch,
            promptUpdated,
            File.Exists(constitutionPath)));
    }

    private static string ReadActiveFeature(string featureJsonPath)
    {
        if (!File.Exists(featureJsonPath))
        {
            return "(sin feature.json)";
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(featureJsonPath));
            if (doc.RootElement.TryGetProperty("feature_directory", out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                return prop.GetString() ?? "(vacío)";
            }
        }
        catch
        {
            return "(JSON inválido)";
        }

        return "(no definido)";
    }

    private static string ReadGitBranch(string gitHeadPath)
    {
        if (!File.Exists(gitHeadPath))
        {
            return "(sin git)";
        }

        try
        {
            var line = File.ReadAllText(gitHeadPath).Trim();
            const string refPrefix = "ref: refs/heads/";
            if (line.StartsWith(refPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return line[refPrefix.Length..];
            }

            return line.Length >= 7 ? $"detached:{line[..7]}" : line;
        }
        catch
        {
            return "(ilegible)";
        }
    }
}
