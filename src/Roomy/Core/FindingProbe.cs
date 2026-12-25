using System.Diagnostics;
using System.IO.Enumeration;

namespace Roomy.Core;

/// <summary>What a closer look at one finding turned up. Everything a careful person checks before deleting a folder.</summary>
/// <param name="Finished">Finished apps in a build folder: the one thing there you may want to keep.</param>
/// <param name="Keys">Signing keys, which nobody can make again.</param>
/// <param name="Running">Programs running now that work with this folder.</param>
/// <param name="Complete">False when there were too many files to go through all of them.</param>
public sealed record Facts(DateTime? LastChanged, IReadOnlyList<string> Finished, IReadOnlyList<string> Keys,
    IReadOnlyList<string> Running, string? Uninstaller, bool Complete);

/// <summary>Looks into a finding's folder before somebody deletes it. Read-only.</summary>
public static class FindingProbe
{
    static readonly HashSet<string> AppFiles = new(StringComparer.OrdinalIgnoreCase) { ".apk", ".aab", ".msi", ".msix", ".msixbundle", ".appx" };
    static readonly HashSet<string> KeyFiles = new(StringComparer.OrdinalIgnoreCase) { ".jks", ".keystore", ".pfx", ".p12" };

    /// <summary>The programs that work with a finding, by process name.</summary>
    static string[] Users(Finding f) => f.Kind switch
    {
        FindingKind.BuildOutput => ["cargo", "rustc", "java", "dart", "dartvm", "studio64"],
        FindingKind.DevCache => f.Detail switch
        {
            "Gradle" => ["java", "studio64"],
            "NuGet" => ["dotnet", "MSBuild", "devenv"],
            "npm" or "Yarn" or "pnpm" => ["node"],
            "pip" or "uv" => ["python", "pip", "uv"],
            "Dart" => ["dart", "dartvm"],
            "Cargo" => ["cargo", "rustc"],
            "Go" => ["go"],
            _ => [],
        },
        FindingKind.ProjectPackages => f.FullPath.EndsWith("node_modules", StringComparison.OrdinalIgnoreCase) ? ["node"] : ["python"],
        FindingKind.AndroidEmulator or FindingKind.AndroidImages => ["qemu-system-x86_64", "emulator"],
        FindingKind.AiModels => f.Detail switch { "Ollama" => ["ollama", "ollama app"], "LM Studio" => ["LM Studio"], _ => ["python"] },
        _ => [],
    };

    public static Facts Look(Finding finding) => Look(finding, RunningPrograms(), TimeSpan.FromSeconds(8));

    internal static Facts Look(Finding finding, IReadOnlyList<(string Name, string? Path)> programs, TimeSpan limit)
    {
        var running = programs
            .Where(p => Users(finding).Contains(p.Name, StringComparer.OrdinalIgnoreCase) || (p.Path is { } at && SafeFs.IsInside(at, finding.FullPath)))
            .Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

        DateTime? newest = null;
        List<string> finished = [], keys = [];
        string? uninstaller = null;
        var complete = true;
        var clock = Stopwatch.StartNew();
        var build = finding.Kind == FindingKind.BuildOutput;
        try
        {
            var files = new FileSystemEnumerable<(string Path, DateTime Changed)>(finding.FullPath,
                (ref FileSystemEntry x) => (x.ToFullPath(), x.LastWriteTimeUtc.UtcDateTime),
                new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
            {
                ShouldIncludePredicate = (ref FileSystemEntry x) => !x.IsDirectory,
            };
            foreach (var (path, changed) in files)
            {
                if (clock.Elapsed > limit) { complete = false; break; }
                // A wrong clock can leave dates in the future, which would say nothing about when it was used.
                if (changed <= DateTime.UtcNow && (newest is null || changed > newest)) newest = changed;
                if (build)
                {
                    if (KeyFiles.Contains(Path.GetExtension(path))) keys.Add(Path.GetFileName(path));
                    else if (IsFinishedApp(path, finding.FullPath)) finished.Add(Path.GetFileName(path));
                }
                else if (finding.Kind == FindingKind.UnknownGame && uninstaller is null && IsUninstaller(path)) uninstaller = Path.GetFileName(path);
            }
        }
        catch { complete = false; }

        return new(newest?.ToLocalTime(), Unique(finished), Unique(keys), running, uninstaller, complete);
    }

    static List<string> Unique(List<string> names) => names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    static bool IsFinishedApp(string path, string root)
    {
        var inside = path[root.Length..];
        if (inside.Contains("debug", StringComparison.OrdinalIgnoreCase) || inside.Contains(@"\intermediates\", StringComparison.OrdinalIgnoreCase)) return false;
        var ext = Path.GetExtension(path);
        // Build tools leave helper programs everywhere; the finished one sits right in "release".
        return AppFiles.Contains(ext)
            || (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "release", StringComparison.OrdinalIgnoreCase));
    }

    static bool IsUninstaller(string path)
    {
        var name = Path.GetFileName(path);
        return name.StartsWith("unins", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    static List<(string, string?)> RunningPrograms()
    {
        var list = new List<(string, string?)>();
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                string? path = null;
                try { path = p.MainModule?.FileName; } catch { /* another user's or a protected program */ }
                try { list.Add((p.ProcessName, path)); } catch { }
            }
        return list;
    }
}
