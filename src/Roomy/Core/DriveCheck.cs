namespace Roomy.Core;

/// <summary>What to do about something big, from "clear it any time" to "don't touch it".</summary>
public enum Verdict { ComesBack, YourCall, Keep }

public enum FindingKind
{
    BuildOutput, DevCache, DriverDownloads,
    ProjectPackages, AndroidEmulator, AndroidImages, AiModels, SteamGame, UnknownGame, PhoneBackup, Downloads, HibernationFile,
    LinuxDisk, DockerDisk, PageFile, InstallerFiles, WindowsComponents,
}

/// <param name="Detail">What the explanation needs to name: the project, the tool or the Linux distro.</param>
/// <param name="Node">The folder in the space map, or null when this is a file.</param>
/// <param name="Game">Set for games Steam knows about.</param>
public sealed record Finding(FindingKind Kind, string Title, string FullPath, long Bytes,
    string Detail = "", SpaceNode? Node = null, SteamGame? Game = null)
{
    public Verdict Verdict => Kind switch
    {
        FindingKind.BuildOutput or FindingKind.DevCache or FindingKind.DriverDownloads => Verdict.ComesBack,
        FindingKind.LinuxDisk or FindingKind.DockerDisk or FindingKind.PageFile
            or FindingKind.InstallerFiles or FindingKind.WindowsComponents => Verdict.Keep,
        _ => Verdict.YourCall,
    };
}

/// <summary>
/// Goes through a finished space map and names the big things people can't judge from a folder name:
/// build output, tool downloads, emulators, virtual disks, games, and Windows files that must stay.
/// Read-only: it never deletes or changes anything, it only explains.
/// </summary>
/// <param name="fileExists">Used to confirm a guess, so a folder isn't called build output just for being named "build".</param>
/// <param name="gamesIn">The games Steam has installed in a library folder.</param>
/// <param name="diskOwner">The Linux distro or Docker that owns a virtual disk, or null.</param>
public sealed class DriveCheck(
    Func<string, bool> fileExists,
    Func<string, IReadOnlyList<SteamGame>> gamesIn,
    Func<string, (bool Docker, string Name)?> diskOwner)
{
    public const long MinBytes = 250L * 1024 * 1024;
    /// <summary>Things that stay or that you'd weigh up are only worth a line when they're really big.</summary>
    public const long MinBig = 1024L * 1024 * 1024;

    public static DriveCheck Default { get; } = new(File.Exists, lib => Steam.Games([lib]), DiskLabel.Owner);

    /// <summary>Folders a tool fills with downloads and fills again when they're gone.</summary>
    static readonly (string Path, string Tool)[] ToolCaches =
    [
        (@".gradle\caches", "Gradle"), (@".gradle\wrapper\dists", "Gradle"),
        (@".nuget\packages", "NuGet"), (@"NuGet\v3-cache", "NuGet"),
        (@"npm-cache\_cacache", "npm"), (@"Yarn\Cache", "Yarn"), (@"pnpm\store", "pnpm"),
        (@"pip\cache", "pip"), (@"uv\cache", "uv"),
        (@"Pub\Cache\hosted", "Dart"), (@".cargo\registry", "Cargo"), (@"go\pkg\mod", "Go"),
    ];

    static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    static bool EndsWith(string path, string tail) =>
        path.EndsWith(@"\" + tail, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<Finding> Inspect(SpaceNode root, IReadOnlyDictionary<string, long> rootFiles, IEnumerable<BigFile> bigFiles)
    {
        var found = new List<Finding>();

        foreach (var (name, size) in rootFiles)
        {
            if (size < MinBig) continue;
            var path = Path.Combine(root.FullPath, name);
            if (Is(name, "pagefile.sys")) found.Add(new(FindingKind.PageFile, name, path, size));
            else if (Is(name, "hiberfil.sys")) found.Add(new(FindingKind.HibernationFile, name, path, size));
        }

        foreach (var file in bigFiles)
            if (file.Size >= MinBig && diskOwner(file.FullPath) is { } owner)
                found.Add(new(owner.Docker ? FindingKind.DockerDisk : FindingKind.LinuxDisk,
                    Path.GetFileName(file.FullPath), file.FullPath, file.Size, owner.Name));

        foreach (var top in root.Children) Walk(top, found, projects: !IsSystem(top.Name));
        return found.OrderBy(f => f.Verdict).ThenByDescending(f => f.Bytes).ToList();
    }

    static bool IsSystem(string topFolder) =>
        Is(topFolder, "Windows") || Is(topFolder, "Windows.old") || Is(topFolder, "ProgramData")
        || Is(topFolder, "Program Files") || Is(topFolder, "Program Files (x86)")
        || topFolder.StartsWith('$') || Is(topFolder, "System Volume Information");

    /// <param name="projects">Whether people keep their own projects here. An installed app may ship folders with the same names, and needs them.</param>
    void Walk(SpaceNode node, List<Finding> found, bool projects)
    {
        if (node.Size < MinBytes) return;
        if (Is(node.Name, "steamapps")) { Games(node, found); return; }
        if ((Known(node) ?? (projects ? Project(node) : null)) is { } known)
        {
            if (known.Verdict == Verdict.ComesBack || known.Kind == FindingKind.ProjectPackages || known.Bytes >= MinBig) found.Add(known);
            return;
        }
        // AppData and the dot-folders beside it (.claude, .vscode…) hold installed tools, not someone's projects.
        if (Is(node.Name, "AppData") || (node.Name.StartsWith('.') && node.Parent?.Parent is { } users && Is(users.Name, "Users"))) projects = false;
        foreach (var child in node.Children) Walk(child, found, projects);
    }

    static Finding? Known(SpaceNode node)
    {
        var path = node.FullPath;
        Finding Make(FindingKind kind, string detail = "", string? title = null) => new(kind, title ?? node.Name, path, node.Size, detail, node);

        foreach (var (cache, tool) in ToolCaches)
            if (EndsWith(path, cache)) return Make(FindingKind.DevCache, tool, cache);

        if (EndsWith(path, @"NVIDIA App\UpdateFramework\ota-artifacts") || EndsWith(path, @"NVIDIA Corporation\Downloader"))
            return Make(FindingKind.DriverDownloads, "NVIDIA", "NVIDIA");
        if (Is(Path.GetExtension(node.Name), ".avd")) return Make(FindingKind.AndroidEmulator, Path.GetFileNameWithoutExtension(node.Name));
        if (EndsWith(path, @"Sdk\system-images")) return Make(FindingKind.AndroidImages);
        if (Is(node.Name, "models") && node.Children.Any(c => Is(c.Name, "blobs")) && node.Children.Any(c => Is(c.Name, "manifests")))
            return Make(FindingKind.AiModels, "Ollama", "Ollama");
        if (EndsWith(path, @".lmstudio\models")) return Make(FindingKind.AiModels, "LM Studio", "LM Studio");
        if (EndsWith(path, @".cache\huggingface")) return Make(FindingKind.AiModels, "Hugging Face", "Hugging Face");
        if (EndsWith(path, @"MobileSync\Backup")) return Make(FindingKind.PhoneBackup);
        if (Is(node.Name, "Downloads") && node.Parent?.Parent is { } users && Is(users.Name, "Users")) return Make(FindingKind.Downloads);
        if (EndsWith(path, @"Windows\Installer") || EndsWith(path, @"ProgramData\Package Cache")) return Make(FindingKind.InstallerFiles);
        if (EndsWith(path, @"Windows\WinSxS")) return Make(FindingKind.WindowsComponents);
        return null;
    }

    Finding? Project(SpaceNode node)
    {
        if (node.Parent is not { } parent) return null;
        bool Beside(params string[] names) => names.Any(n => fileExists(Path.Combine(parent.FullPath, n)));
        var name = node.Name.ToLowerInvariant();

        FindingKind? kind = name switch
        {
            "target" when Beside("Cargo.toml", "pom.xml") => FindingKind.BuildOutput,
            "build" when Beside("pubspec.yaml", "build.gradle", "build.gradle.kts") => FindingKind.BuildOutput,
            ".dart_tool" when Beside("pubspec.yaml") => FindingKind.BuildOutput,
            // An Electron app carries its packages in resources\app, and can't run without them.
            "node_modules" when !EndsWith(parent.FullPath, @"resources\app") && Beside("package.json") => FindingKind.ProjectPackages,
            ".venv" or "venv" when fileExists(Path.Combine(node.FullPath, "pyvenv.cfg")) => FindingKind.ProjectPackages,
            _ => null,
        };
        return kind is { } k ? new(k, $@"{ProjectName(parent)}\{node.Name}", node.FullPath, node.Size, parent.FullPath, node) : null;
    }

    /// <summary>Half of all projects keep their code in a folder called "app", so that name alone tells you nothing.</summary>
    static string ProjectName(SpaceNode folder) =>
        folder.Name.ToLowerInvariant() is "app" or "src" or "android" or "web" or "website" or "client" or "server" or "frontend" or "backend"
        && folder.Parent is { Parent: not null } project ? $@"{project.Name}\{folder.Name}" : folder.Name;

    void Games(SpaceNode steamapps, List<Finding> found)
    {
        if (steamapps.Parent is not { } library || steamapps.Children.FirstOrDefault(c => Is(c.Name, "common")) is not { } common) return;
        var games = gamesIn(library.FullPath);
        foreach (var folder in common.Children)
        {
            if (folder.Size < MinBig || Is(folder.Name, "Steamworks Shared")) continue;
            var game = games.FirstOrDefault(g => Is(Path.GetFileName(g.InstallPath.TrimEnd('\\')), folder.Name));
            found.Add(new(game is null ? FindingKind.UnknownGame : FindingKind.SteamGame,
                game?.Name ?? folder.Name, folder.FullPath, folder.Size, Node: folder, Game: game));
        }
    }
}
