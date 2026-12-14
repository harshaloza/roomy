using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Roomy.Core;

public sealed record SteamGame(string AppId, string Name, long Size, DateTime? LastPlayed, string InstallPath);

/// <summary>Reads Steam's own library files. Read-only: uninstalling is left to Steam.</summary>
public static class Steam
{
    const string RedistributablesAppId = "228980";

    public static string? Root()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (k?.GetValue("SteamPath") is string s && Directory.Exists(s))
                return Path.GetFullPath(s.Replace('/', '\\'));
        }
        catch { }
        var d = Path.Combine(Env.ProgramFilesX86, "Steam");
        return Directory.Exists(d) ? d : null;
    }

    public static List<string> Libraries()
    {
        var root = Root();
        if (root is null) return [];
        var libs = new List<string> { root };
        try
        {
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch { }
        return libs.Where(Directory.Exists)
                   .Select(p => Path.GetFullPath(p).TrimEnd('\\'))
                   .Distinct(StringComparer.OrdinalIgnoreCase)
                   .ToList();
    }

    public static List<SteamGame> Games() => Games(Libraries());

    /// <summary>
    /// The games really installed in these libraries. A manifest can outlive its game: an old library on
    /// another drive may still list one whose files are gone, with an old "last played" date. Uninstalling
    /// goes by app id, so trusting it would offer to remove the copy that is still being played.
    /// </summary>
    internal static List<SteamGame> Games(IEnumerable<string> libraries)
    {
        var list = new List<SteamGame>();
        foreach (var lib in libraries)
        {
            var apps = Path.Combine(lib, "steamapps");
            List<string> manifests;
            try { manifests = Directory.EnumerateFiles(apps, "appmanifest_*.acf").ToList(); }
            catch { continue; }

            foreach (var acf in manifests)
            {
                try
                {
                    var text = File.ReadAllText(acf);
                    string? V(string key)
                    {
                        var m = Regex.Match(text, "\"" + key + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
                        return m.Success ? m.Groups[1].Value : null;
                    }

                    var id = V("appid");
                    var name = V("name");
                    var dir = V("installdir");
                    if (id is null || name is null || dir is null || id == RedistributablesAppId) continue;
                    var install = Path.Combine(apps, "common", dir);
                    if (!Directory.Exists(install)) continue;

                    long.TryParse(V("SizeOnDisk"), out var size);
                    // Steam only writes LastPlayed after the first launch, so a game that was
                    // installed but never opened has no key at all, not a zero. Either way, and
                    // whether the value fails to parse, there is nothing to show but "never played".
                    var lastPlayed = V("LastPlayed");
                    DateTime? lp = long.TryParse(lastPlayed, out var t) && t > 0
                        ? DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime
                        : null;
                    list.Add(new SteamGame(id, name, size, lp, install));
                }
                catch { }
            }
        }
        // The same game in two libraries: go by the copy that was played last.
        return list.GroupBy(g => g.AppId)
                   .Select(g => g.OrderByDescending(x => x.LastPlayed ?? DateTime.MinValue).First())
                   .ToList();
    }
}
