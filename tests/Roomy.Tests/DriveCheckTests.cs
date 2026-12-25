using Roomy.Core;
using Roomy.Localization;

namespace Roomy.Tests;

/// <summary>The drive check tells people what they may clear, so a wrong guess could cost them something.</summary>
public sealed class DriveCheckTests
{
    const double Big = 3;

    /// <summary>A drive made of folders given as "path" and size in GB.</summary>
    static SpaceNode Drive(params (string Path, double Gb)[] folders)
    {
        var root = new SpaceNode { Name = @"C:\", FullPath = @"C:\" };
        foreach (var (path, gb) in folders)
        {
            var node = root;
            foreach (var part in path.Split('\\'))
            {
                var next = node.Children.FirstOrDefault(c => c.Name == part);
                if (next is null) node.Children.Add(next = new SpaceNode { Name = part, FullPath = Path.Combine(node.FullPath, part), Parent = node });
                node = next;
            }
            for (SpaceNode? n = node; n != null; n = n.Parent) n.Size += (long)(gb * (1L << 30));
        }
        return root;
    }

    static IReadOnlyList<Finding> Check(SpaceNode drive, string[]? files = null, SteamGame[]? games = null,
        Dictionary<string, long>? rootFiles = null, BigFile[]? big = null) =>
        new DriveCheck(p => files?.Contains(p, StringComparer.OrdinalIgnoreCase) ?? false, _ => games ?? [],
            p => DiskLabel.Owner(p, [("Ubuntu", @"\\?\C:\Users\me\AppData\Local\wsl\{1}")])).Inspect(drive, rootFiles ?? [], big ?? []);

    [Theory]
    [InlineData(@"dev\app\target", @"C:\dev\app\Cargo.toml", FindingKind.BuildOutput)]
    [InlineData(@"dev\app\build", @"C:\dev\app\pubspec.yaml", FindingKind.BuildOutput)]
    [InlineData(@"dev\app\build", @"C:\dev\app\build.gradle.kts", FindingKind.BuildOutput)]
    [InlineData(@"dev\app\.dart_tool", @"C:\dev\app\pubspec.yaml", FindingKind.BuildOutput)]
    public void KnowsWhatAProjectCanMakeAgain(string folder, string proof, FindingKind kind)
    {
        var f = Assert.Single(Check(Drive((folder, Big)), [proof]));
        Assert.Equal((kind, Verdict.ComesBack, @"C:\" + folder), (f.Kind, f.Verdict, f.FullPath));
    }

    [Theory]
    [InlineData(@"dev\weather\app\build", @"C:\dev\weather\app\build.gradle", @"weather\app\build")]
    [InlineData(@"dev\weather\build", @"C:\dev\weather\build.gradle", @"weather\build")]
    [InlineData(@"app\build", @"C:\app\build.gradle", @"app\build")]
    public void TheTitleSaysWhichProjectItIs(string folder, string proof, string title) =>
        Assert.Equal(title, Assert.Single(Check(Drive((folder, Big)), [proof])).Title);

    /// <summary>They can be installed again, but something that runs from the folder stops working until then.</summary>
    [Theory]
    [InlineData(@"dev\app\node_modules", @"C:\dev\app\package.json")]
    [InlineData(@"dev\app\.venv", @"C:\dev\app\.venv\pyvenv.cfg")]
    public void ProjectPackagesAreYourCall(string folder, string proof)
    {
        var f = Assert.Single(Check(Drive((folder, 0.5)), [proof]));
        Assert.Equal((FindingKind.ProjectPackages, Verdict.YourCall), (f.Kind, f.Verdict));
    }

    [Theory]
    [InlineData(@"Photos\target")]
    [InlineData(@"House plans\build")]
    [InlineData(@"dev\app\venv")]
    public void AFolderNameAloneProvesNothing(string folder) => Assert.Empty(Check(Drive((folder, Big))));

    [Theory]
    [InlineData(@"Program Files\Tool\node_modules", @"C:\Program Files\Tool\package.json")]
    [InlineData(@"Users\me\AppData\Local\Tool\node_modules", @"C:\Users\me\AppData\Local\Tool\package.json")]
    [InlineData(@"Users\me\.claude\plugins\tool\node_modules", @"C:\Users\me\.claude\plugins\tool\package.json")]
    [InlineData(@"Portable\Chat\resources\app\node_modules", @"C:\Portable\Chat\resources\app\package.json")]
    public void AnInstalledAppsOwnPackagesAreNotOffered(string folder, string proof) => Assert.Empty(Check(Drive((folder, Big)), [proof]));

    [Theory]
    [InlineData(@"Users\me\.gradle\caches", FindingKind.DevCache, Verdict.ComesBack)]
    [InlineData(@"Users\me\AppData\Local\npm-cache\_cacache", FindingKind.DevCache, Verdict.ComesBack)]
    [InlineData(@"ProgramData\NVIDIA Corporation\NVIDIA App\UpdateFramework\ota-artifacts", FindingKind.DriverDownloads, Verdict.ComesBack)]
    [InlineData(@"Users\me\.android\avd\phone.avd", FindingKind.AndroidEmulator, Verdict.YourCall)]
    [InlineData(@"Users\me\AppData\Local\Android\Sdk\system-images", FindingKind.AndroidImages, Verdict.YourCall)]
    [InlineData(@"Users\me\Downloads", FindingKind.Downloads, Verdict.YourCall)]
    [InlineData(@"Users\me\AppData\Roaming\Apple Computer\MobileSync\Backup", FindingKind.PhoneBackup, Verdict.YourCall)]
    [InlineData(@"Windows\Installer", FindingKind.InstallerFiles, Verdict.Keep)]
    [InlineData(@"ProgramData\Package Cache", FindingKind.InstallerFiles, Verdict.Keep)]
    [InlineData(@"Windows\WinSxS", FindingKind.WindowsComponents, Verdict.Keep)]
    public void KnowsCommonPlaces(string folder, FindingKind kind, Verdict verdict)
    {
        var f = Assert.Single(Check(Drive((folder, Big))));
        Assert.Equal((kind, verdict), (f.Kind, f.Verdict));
    }

    [Fact]
    public void OtherThingsInTheNpmCacheAreLeftOut() =>
        Assert.Empty(Check(Drive((@"Users\me\AppData\Local\npm-cache\_npx", Big))));

    [Fact]
    public void FindsOllamaModelsWhereverTheyAre() =>
        Assert.Equal(FindingKind.AiModels, Assert.Single(Check(Drive((@"Ollama\models\blobs", Big), (@"Ollama\models\manifests", 0)))).Kind);

    [Fact]
    public void TellsSteamsGamesFromFoldersSteamDoesNotKnow()
    {
        var drive = Drive((@"SteamLibrary\steamapps\common\Raceway", 90), (@"SteamLibrary\steamapps\common\Leftover", 50),
            (@"SteamLibrary\steamapps\common\Steamworks Shared", 2));
        var found = Check(drive, games: [new("1", "Raceway: Deluxe", 1, DateTime.Now, @"C:\SteamLibrary\steamapps\common\raceway")]);
        Assert.Equal([(FindingKind.SteamGame, "Raceway: Deluxe"), (FindingKind.UnknownGame, "Leftover")], found.Select(f => (f.Kind, f.Title)));
        Assert.All(found, f => Assert.Equal(Verdict.YourCall, f.Verdict));
    }

    [Fact]
    public void VirtualDisksAndSystemFilesAreExplained()
    {
        long gb = 1L << 30;
        var found = Check(Drive(), rootFiles: new() { ["pagefile.sys"] = 8 * gb, ["hiberfil.sys"] = 6 * gb, ["notes.txt"] = 5 * gb },
            big: [new(@"C:\Users\me\AppData\Local\wsl\{1}\ext4.vhdx", 14 * gb), new(@"C:\Users\me\AppData\Local\Docker\wsl\disk\docker_data.vhdx", 9 * gb),
                  new(@"C:\VMs\old.vhdx", 20 * gb)]);
        Assert.Equal([FindingKind.HibernationFile, FindingKind.LinuxDisk, FindingKind.DockerDisk, FindingKind.PageFile], found.Select(f => f.Kind));
        Assert.Equal("Ubuntu", found[1].Detail);
    }

    [Fact]
    public void ADistroOnlyOwnsItsOwnFolder() =>
        Assert.Null(DiskLabel.Owner(@"C:\wsl\ubuntu-old\ext4.vhdx", [("Ubuntu", @"C:\wsl\ubuntu")]));

    [Fact]
    public void SmallThingsAreLeftOutAndWhatComesBackIsFirst()
    {
        var found = Check(Drive((@"Users\me\.gradle\caches", 0.5), (@"Users\me\.nuget\packages", 0.1), (@"Users\me\Downloads", 40), (@"Windows\WinSxS", 0.6)));
        Assert.Equal([FindingKind.DevCache, FindingKind.Downloads], found.Select(f => f.Kind));
    }

    [Fact]
    public void EveryKindHasAnExplanation()
    {
        foreach (var kind in Enum.GetValues<FindingKind>())
            foreach (var part in new[] { "Why", "How", "Undo" })
                Assert.NotEqual(part + kind, Loc.Get(part + kind));
    }
}
