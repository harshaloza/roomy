using Roomy.Core;

namespace Roomy.Tests;

/// <summary>"What grew": growth has to be named usefully, never invented, and losing history must never break a scan.</summary>
public sealed class SpaceHistoryTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "RoomyTests", Guid.NewGuid().ToString("N"));
    string FilePath => Path.Combine(_folder, "space-C.json");

    const long MB = 1L << 20, GB = 1L << 30;
    const long Drive = 255 * GB;
    static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
    static readonly Dictionary<string, long> NoFiles = [];

    /// <summary>A drive where each path holds that many bytes directly inside it.</summary>
    static SpaceNode Tree(params (string Path, long Bytes)[] folders)
    {
        var root = new SpaceNode { Name = "C:", FullPath = @"C:\" };
        foreach (var (path, bytes) in folders)
        {
            var node = root;
            foreach (var part in path.Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                var next = node.Children.Find(c => c.Name == part);
                if (next is null)
                    node.Children.Add(next = new SpaceNode { Name = part, FullPath = Path.Combine(node.FullPath, part), Parent = node });
                node = next;
            }
            node.FileBytes += bytes;
            for (SpaceNode? n = node; n != null; n = n.Parent) n.Size += bytes;
        }
        return root;
    }

    static GrowthReport Compare(SpaceNode before, SpaceNode after) =>
        SpaceGrowth.Compare(after, NoFiles, SpaceGrowth.Capture(before, NoFiles, Drive, Now.AddDays(-30)));

    static SpaceSnapshot Scan(double daysAgo, long drive = Drive) =>
        SpaceGrowth.Capture(Tree((@"Windows", GB)), NoFiles, drive, Now.AddDays(-daysAgo));

    [Fact]
    public void NamesTheFolderThatGrewNotItsParents()
    {
        var r = Compare(
            Tree((@"Users\me\.gradle\caches\a", GB), (@"Users\me\AppData\Local\pip", GB), ("Windows", 30 * GB)),
            Tree((@"Users\me\.gradle\caches\a", GB), (@"Users\me\.gradle\caches\b", 5 * GB),
                (@"Users\me\AppData\Local\pip", 3 * GB), ("Windows", 30 * GB)));

        Assert.Equal(new[] { @"C:\Users\me\.gradle", @"C:\Users\me\AppData\Local\pip" }, r.Items.Select(i => i.FullPath));
        Assert.Equal(new[] { 5 * GB, 2 * GB }, r.Items.Select(i => i.Bytes));
        Assert.Equal(7 * GB, r.Total);
    }

    [Fact]
    public void NamesANewSteamGame()
    {
        const string common = @"Program Files (x86)\Steam\steamapps\common";
        var r = Compare(
            Tree(($@"{common}\Old Game", 20 * GB)),
            Tree(($@"{common}\Old Game", 20 * GB), ($@"{common}\UnravelTwo\Sounds", 7 * GB)));

        var game = Assert.Single(r.Items);
        Assert.Equal($@"C:\{common}\UnravelTwo", game.FullPath);
        Assert.Equal(7 * GB, game.Bytes);
        Assert.NotNull(game.Node);
    }

    [Fact]
    public void NamesFilesInTheDriveRoot()
    {
        var tree = Tree(("Windows", GB));
        var before = SpaceGrowth.Capture(tree, new Dictionary<string, long> { ["swapfile.sys"] = 256 * MB }, Drive, Now.AddDays(-30));
        var after = new Dictionary<string, long> { ["swapfile.sys"] = 256 * MB, ["pagefile.sys"] = 9 * GB };

        var file = Assert.Single(SpaceGrowth.Compare(tree, after, before).Items);
        Assert.Equal(@"C:\pagefile.sys", file.FullPath);
        Assert.Equal(9 * GB, file.Bytes);
        Assert.Null(file.Node);
    }

    [Fact]
    public void FilesPutStraightIntoAContainerAreReportedAsItsOwnFiles()
    {
        var r = Compare(Tree((@"Users\me", MB), (@"Users\me\Music", GB)), Tree((@"Users\me", 3 * GB), (@"Users\me\Music", GB)));
        var own = Assert.Single(r.Items);
        Assert.Equal(@"C:\Users\me", own.FullPath);
        Assert.True(own.OwnFiles);
    }

    [Fact]
    public void GrowthSpreadOverManySmallFoldersIsNotLost()
    {
        var before = Tree((@"Users\me\AppData\Local\app0", MB));
        var after = Tree(Enumerable.Range(0, 5).Select(i => ($@"Users\me\AppData\Local\app{i}", 60 * MB)).ToArray());
        Assert.Equal(@"C:\Users\me\AppData\Local", Assert.Single(Compare(before, after).Items).FullPath);
    }

    [Fact]
    public void AFolderNotLookedInsideBeforeIsReportedAsAWhole()
    {
        // D:\Games only became a Steam library after the first scan: its old contents are not new.
        var r = Compare(
            Tree((@"Games\Old", 50 * GB)),
            Tree((@"Games\Old", 50 * GB), (@"Games\steamapps\common\New", 8 * GB)));
        var item = Assert.Single(r.Items);
        Assert.Equal(@"C:\Games", item.FullPath);
        Assert.Equal(8 * GB, item.Bytes);
    }

    [Fact]
    public void SmallChangesAndShrinkingFoldersAreNotListed()
    {
        var r = Compare(
            Tree(("Windows", 30 * GB), ("Tools", GB)),
            Tree(("Windows", 28 * GB), ("Tools", GB + 99 * MB)));
        Assert.Empty(r.Items);
        Assert.True(r.Total < 0);
    }

    [Fact]
    public void GrowthIsStillFoundWhenTheDriveGotEmptierOverall()
    {
        var r = Compare(
            Tree((@"Users\me\Videos", 20 * GB), (@"Users\me\.nuget", GB)),
            Tree((@"Users\me\.nuget", 3 * GB)));
        // "me" as a whole shrank, but that must not hide what grew inside it.
        Assert.Equal(-18 * GB, r.Total);
        Assert.Equal(@"C:\Users\me\.nuget", Assert.Single(r.Items).FullPath);
    }

    [Fact]
    public void SnapshotsSurviveSavingAndIgnoreCase()
    {
        var history = new SpaceHistory(FilePath);
        history.Add(SpaceGrowth.Capture(Tree((@"Users\Me\.gradle", GB)), NoFiles, Drive, Now.AddDays(-3)));

        var loaded = new SpaceHistory(FilePath).Baseline(Drive, Now);
        Assert.NotNull(loaded);
        var r = SpaceGrowth.Compare(Tree((@"Users\me\.gradle", 3 * GB)), NoFiles, loaded);
        Assert.Equal(2 * GB, Assert.Single(r.Items).Bytes);
    }

    [Fact]
    public void TheFirstScanHasNothingToCompareWith() =>
        Assert.Null(new SpaceHistory(FilePath).Baseline(Drive, Now));

    [Fact]
    public void RescanningTheSameDayStillComparesWithTheEarlierDay()
    {
        var history = new SpaceHistory(FilePath);
        foreach (var daysAgo in new[] { 37, 0.3, 0.2, 0.1 }) history.Add(Scan(daysAgo));
        Assert.Equal(Now.AddDays(-37), history.Baseline(Drive, Now)!.When);
    }

    [Fact]
    public void OnTheFirstDayItComparesWithTheOldestScan()
    {
        var history = new SpaceHistory(FilePath);
        history.Add(Scan(0.3));
        history.Add(Scan(0.1));
        Assert.Equal(Now.AddDays(-0.3), history.Baseline(Drive, Now)!.When);
    }

    [Fact]
    public void AnotherDiskBehindTheSameLetterIsNotCompared()
    {
        var history = new SpaceHistory(FilePath);
        history.Add(Scan(5));
        Assert.Null(history.Baseline(64 * GB, Now));
    }

    [Fact]
    public void KeepsALimitedNumberOfScans()
    {
        var history = new SpaceHistory(FilePath);
        for (int d = 60; d >= 2; d -= 2) history.Add(Scan(d));
        Assert.Equal(SpaceHistory.MaxSnapshots, File.ReadAllText(FilePath).Split("\"When\"").Length - 1);
        Assert.Equal(Now.AddDays(-2), history.Baseline(Drive, Now)!.When);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[null]")]
    [InlineData("[{\"When\":\"2026-12-01T00:00:00+00:00\",\"DriveTotal\":1}]")]
    public void ADamagedFileIsTreatedAsNoHistory(string content)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, content);
        var history = new SpaceHistory(FilePath);
        Assert.Null(history.Baseline(1, Now));
        history.Add(Scan(2));
        Assert.NotNull(history.Baseline(Drive, Now));
    }

    [Fact]
    public void AdminScansHaveTheirOwnHistory() =>
        Assert.NotEqual(SpaceHistory.DefaultPath(@"C:\", false), SpaceHistory.DefaultPath(@"c:\", true));

    [Fact]
    public void TheScannerReportsFilesInTheRootOnly()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "sub"));
        File.WriteAllBytes(Path.Combine(_folder, "top.bin"), new byte[10]);
        File.WriteAllBytes(Path.Combine(_folder, "sub", "inner.bin"), new byte[20]);
        var scanner = new SpaceScanner();
        scanner.Scan(_folder);
        Assert.Equal(10, Assert.Single(scanner.RootFiles).Value);
    }

    [Fact]
    public void DemoDataHasSomethingToShow()
    {
        var r = SpaceGrowth.Compare(DemoData.SpaceTree(), DemoData.RootFiles, DemoData.EarlierScan());
        Assert.Contains(r.Items, i => i.FullPath == @"C:\pagefile.sys");
        Assert.Contains(r.Items, i => i.FullPath.EndsWith("npm-cache"));
        Assert.True(Math.Abs(r.Total - r.Items.Sum(i => i.Bytes)) < MB);
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }
}
