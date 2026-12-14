using System.Text.Json;

namespace Roomy.Core;

/// <summary>Folder sizes from one space map scan. Paths are relative to the drive, so "" is the drive itself.</summary>
public sealed record SpaceSnapshot(DateTimeOffset When, long DriveTotal, long Size,
    Dictionary<string, long> Folders, Dictionary<string, long> OwnFiles, Dictionary<string, long> RootFiles);

/// <param name="Node">The folder, or null when this is a file in the drive's root.</param>
/// <param name="OwnFiles">The growth is in files directly inside the folder, not in its subfolders.</param>
public sealed record Growth(string FullPath, long Bytes, SpaceNode? Node, bool OwnFiles = false);

/// <param name="Total">Change of everything the scan could see. Negative when the drive got emptier.</param>
public sealed record GrowthReport(DateTimeOffset Since, long Total, IReadOnlyList<Growth> Items);

/// <summary>
/// Answers "what filled my drive up again?" by comparing a space map with an earlier one.
/// Growth is named at the level people recognize (a game, an app's folder, .gradle, pagefile.sys)
/// rather than as "Users" or as hundreds of nameless cache folders. Read-only.
/// </summary>
public static class SpaceGrowth
{
    public const long MinGrowth = 100L * 1024 * 1024;
    public const int MaxItems = 20;

    static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    static string Relative(SpaceNode node, SpaceNode root) => node.FullPath[root.FullPath.Length..].Trim('\\');

    /// <summary>Folders that only hold other things, so growth is reported for what's inside them instead.</summary>
    static bool IsContainer(SpaceNode node, string relative)
    {
        if (relative.Length == 0) return true;
        if (Is(node.Name, "steamapps") || node.Children.Any(c => Is(c.Name, "steamapps"))) return true;
        if (Is(node.Name, "common") && node.Parent is { } parent && Is(parent.Name, "steamapps")) return true;

        var p = relative.Split('\\');
        if (p.Length == 1) return Is(p[0], "Users") || Is(p[0], "Program Files") || Is(p[0], "Program Files (x86)") || Is(p[0], "ProgramData");
        if (!Is(p[0], "Users")) return false;
        if (p.Length == 2) return true;
        if (!Is(p[2], "AppData")) return false;
        return p.Length switch
        {
            3 => true,
            4 => Is(p[3], "Local") || Is(p[3], "LocalLow") || Is(p[3], "Roaming"),
            5 => Is(p[3], "Local") && (Is(p[4], "Packages") || Is(p[4], "Programs")),
            _ => false,
        };
    }

    public static SpaceSnapshot Capture(SpaceNode root, IReadOnlyDictionary<string, long> rootFiles, long driveTotal, DateTimeOffset when)
    {
        var snapshot = new SpaceSnapshot(when, driveTotal, root.Size, NewMap(), NewMap(), NewMap(rootFiles));
        void Walk(SpaceNode node, string relative)
        {
            if (!IsContainer(node, relative)) return;
            snapshot.OwnFiles[relative] = node.FileBytes;
            foreach (var child in node.Children)
            {
                var path = Relative(child, root);
                snapshot.Folders[path] = child.Size;
                Walk(child, path);
            }
        }
        Walk(root, "");
        return snapshot;
    }

    public static GrowthReport Compare(SpaceNode root, IReadOnlyDictionary<string, long> rootFiles, SpaceSnapshot before)
    {
        var items = new List<Growth>();

        foreach (var (name, size) in rootFiles)
            if (size - before.RootFiles.GetValueOrDefault(name) is var grown && grown >= MinGrowth)
                items.Add(new(Path.Combine(root.FullPath, name), grown, null));

        void Explain(SpaceNode node, string relative, long grown)
        {
            // Without an earlier look inside, everything in there would wrongly count as new.
            if (!IsContainer(node, relative) || !before.OwnFiles.TryGetValue(relative, out var ownBefore))
            {
                if (grown >= MinGrowth) items.Add(new(node.FullPath, grown, node));
                return;
            }
            int known = items.Count;
            if (relative.Length > 0 && node.FileBytes - ownBefore is var own && own >= MinGrowth)
                items.Add(new(node.FullPath, own, node, OwnFiles: true));
            foreach (var child in node.Children)
            {
                var path = Relative(child, root);
                // Look inside even when it shrank: cleaning one thing must not hide that another grew.
                Explain(child, path, child.Size - before.Folders.GetValueOrDefault(path));
            }
            // Spread thinly over many small folders: the folder around them is the best answer there is.
            if (relative.Length > 0 && grown >= MinGrowth && items.Count == known) items.Add(new(node.FullPath, grown, node));
        }
        Explain(root, "", root.Size - before.Size);

        return new(before.When, root.Size - before.Size, items.OrderByDescending(i => i.Bytes).Take(MaxItems).ToList());
    }

    /// <summary>Windows paths ignore case, and a case-sensitive folder may hold names that differ only in case.</summary>
    internal static Dictionary<string, long> NewMap(IEnumerable<KeyValuePair<string, long>>? from = null)
    {
        var map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in from ?? []) map[k] = v;
        return map;
    }
}

/// <summary>
/// Earlier scans of one drive, in a small file on this PC. Like <see cref="LifetimeStats"/> it never throws:
/// losing history isn't worth breaking a scan over.
/// </summary>
public sealed class SpaceHistory(string path)
{
    public const int MaxSnapshots = 12;
    static readonly TimeSpan OneDay = TimeSpan.FromDays(1);

    /// <summary>An administrator's scan sees more folders, so it gets its own history instead of showing false growth.</summary>
    public static string DefaultPath(string driveRoot, bool elevated) =>
        Env.L("Roomy", $"space-{char.ToUpperInvariant(driveRoot[0])}{(elevated ? "-admin" : "")}.json");

    /// <summary>
    /// The scan to compare with: the newest one at least a day old, so rescanning a few minutes later still
    /// shows what grew since last time. Until there is one, the oldest from today.
    /// </summary>
    public SpaceSnapshot? Baseline(long driveTotal, DateTimeOffset now)
    {
        // A different size means a different disk behind the same letter, such as another USB drive.
        var usable = Load().Where(s => s.DriveTotal == driveTotal && s.When <= now).OrderBy(s => s.When).ToList();
        return usable.LastOrDefault(s => now - s.When >= OneDay) ?? usable.FirstOrDefault();
    }

    public void Add(SpaceSnapshot snapshot)
    {
        try
        {
            var all = Load().Where(s => s.DriveTotal == snapshot.DriveTotal && s.When <= snapshot.When).OrderBy(s => s.When).ToList();
            // Scans made close together would push the useful, older ones out: keep only the latest of those.
            if (all.Count >= 2 && all[^1].When - all[^2].When < OneDay) all.RemoveAt(all.Count - 1);
            all.Add(snapshot);
            if (all.Count > MaxSnapshots) all.RemoveRange(0, all.Count - MaxSnapshots);

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(all));
            File.Move(temp, path, overwrite: true);
        }
        catch { }
    }

    List<SpaceSnapshot> Load()
    {
        try
        {
            if (!File.Exists(path)) return [];
            return (JsonSerializer.Deserialize<List<SpaceSnapshot?>>(File.ReadAllText(path)) ?? [])
                .OfType<SpaceSnapshot>()
                .Where(s => s.Folders is not null && s.OwnFiles is not null && s.RootFiles is not null)
                .Select(s => s with
                {
                    Folders = SpaceGrowth.NewMap(s.Folders),
                    OwnFiles = SpaceGrowth.NewMap(s.OwnFiles),
                    RootFiles = SpaceGrowth.NewMap(s.RootFiles),
                }).ToList();
        }
        catch { return []; }
    }
}
