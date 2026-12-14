using Roomy.Core;

namespace Roomy.Tests;

/// <summary>"Unplayed games" leads to an uninstall, so it must never be based on an outdated Steam record.</summary>
public sealed class SteamTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "RoomyTests", Guid.NewGuid().ToString("N"));

    string Library(string name, string appId, DateTimeOffset? played, bool installed)
    {
        var apps = Path.Combine(_root, name, "steamapps");
        Directory.CreateDirectory(apps);
        if (installed) Directory.CreateDirectory(Path.Combine(apps, "common", "Game"));
        var last = played is { } p ? $"\"LastPlayed\" \"{p.ToUnixTimeSeconds()}\"" : "";
        File.WriteAllText(Path.Combine(apps, $"appmanifest_{appId}.acf"),
            $"\"AppState\" {{ \"appid\" \"{appId}\" \"name\" \"Game\" \"installdir\" \"Game\" \"SizeOnDisk\" \"100\" {last} }}");
        return Path.Combine(_root, name);
    }

    static readonly DateTimeOffset Recent = DateTimeOffset.UtcNow.AddDays(-6), Old = DateTimeOffset.UtcNow.AddDays(-120);

    [Fact]
    public void IgnoresARecordWhoseGameIsGone()
    {
        var played = Library("D", "1", Recent, installed: true);
        var stale = Library("E", "1", Old, installed: false);

        var game = Assert.Single(Steam.Games([stale, played]));
        Assert.StartsWith(played, game.InstallPath);
        Assert.True(game.LastPlayed > DateTime.Now.AddDays(-7));
    }

    [Fact]
    public void WithTwoCopiesTheLastPlayedOneCounts()
    {
        var old = Library("D", "1", Old, installed: true);
        var played = Library("E", "1", Recent, installed: true);
        Assert.StartsWith(played, Assert.Single(Steam.Games([old, played])).InstallPath);
    }

    [Fact]
    public void KeepsInstalledGamesThatWereNeverPlayed() =>
        Assert.Null(Assert.Single(Steam.Games([Library("D", "1", null, installed: true)])).LastPlayed);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }
}
