using Roomy.Core;

namespace Roomy.Tests;

/// <summary>The closer look is what people go by before they delete something, so it has to find what they'd miss.</summary>
public sealed class FindingProbeTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "RoomyTests", Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    string Add(string relative, double daysOld = 30)
    {
        var p = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, "x");
        File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddDays(-daysOld));
        return p;
    }

    Facts Look(FindingKind kind, string detail = "", params (string, string?)[] programs) =>
        FindingProbe.Look(new Finding(kind, "x", _root, 1, detail), programs, TimeSpan.FromSeconds(30));

    [Fact]
    public void FindsFinishedAppsAndKeysInABuildFolder()
    {
        if (!OperatingSystem.IsWindows()) return;
        Add(@"outputs\apk\release\app-release.apk");
        Add(@"flutter-apk\app-release.apk");
        Add(@"outputs\apk\debug\app-debug.apk");
        Add(@"intermediates\apk\half-done.apk");
        Add(@"release\tool.exe");
        Add(@"release\build\helper-123\build-script.exe");
        Add(@"signing\upload.jks");
        var facts = Look(FindingKind.BuildOutput);
        Assert.Equal(["app-release.apk", "tool.exe"], facts.Finished.Order());
        Assert.Equal(["upload.jks"], facts.Keys);
        Assert.True(facts.Complete);
    }

    [Fact]
    public void SaysWhenSomethingLastChanged()
    {
        if (!OperatingSystem.IsWindows()) return;
        Add("old.bin", 90);
        Add(@"deep\er\newer.bin", 10);
        Add("clock-was-wrong.bin", -400);
        Assert.Equal(10, (DateTime.Now - Look(FindingKind.DevCache, "Gradle").LastChanged!.Value).TotalDays, 0.1);
    }

    [Fact]
    public void NamesTheProgramsThatMayBeUsingIt()
    {
        if (!OperatingSystem.IsWindows()) return;
        var inside = Add(@"bin\server.exe");
        (string, string?)[] programs = [("java", null), ("JAVA", null), ("notepad", @"C:\Windows\notepad.exe"), ("server", inside), ("near", _root + @"-other\near.exe")];
        Assert.Equal(["java", "server"], Look(FindingKind.DevCache, "Gradle", programs).Running);
        Assert.Equal(["server"], Look(FindingKind.DevCache, "NuGet", programs).Running);
    }

    [Fact]
    public void FindsAGamesOwnUninstaller()
    {
        if (!OperatingSystem.IsWindows()) return;
        Add("game.exe");
        Add("unins000.exe");
        Assert.Equal("unins000.exe", Look(FindingKind.UnknownGame).Uninstaller);
    }

    [Fact]
    public void SaysSoWhenItCouldNotCheck()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.False(Look(FindingKind.BuildOutput).Complete); // the folder doesn't exist
        Add("a.bin");
        Assert.False(FindingProbe.Look(new Finding(FindingKind.BuildOutput, "x", _root, 1), [], TimeSpan.Zero).Complete);
    }
}
