using Roomy.Core;

namespace Roomy.Tests;

/// <summary>
/// minAge keeps files that are still in use (recently written) out of the measurement,
/// and the same cutoff guards the delete later. These run against the real handle-based
/// checks on Windows; off Windows Measure safely refuses, so they only assert there.
/// </summary>
public sealed class FileOpsTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "RoomyTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void MeasureCountsOnlyFilesOlderThanTheMinimumAge()
    {
        if (!OperatingSystem.IsWindows()) return;

        var dir = Path.Combine(_root, "ages");
        Directory.CreateDirectory(dir);
        var old = Path.Combine(dir, "old.bin");
        var fresh = Path.Combine(dir, "fresh.bin");
        File.WriteAllBytes(old, new byte[1024]);
        File.WriteAllBytes(fresh, new byte[2048]);
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow - TimeSpan.FromDays(2));

        var (bytes, files) = FileOps.Measure(dir, TimeSpan.FromDays(1));
        Assert.Equal(1024, bytes);
        Assert.Equal(1, files);

        var (allBytes, allFiles) = FileOps.Measure(dir, null);
        Assert.Equal(3072, allBytes);
        Assert.Equal(2, allFiles);
    }

    [Fact]
    public void MeasureChecksTheAgeOfASingleFileToo()
    {
        if (!OperatingSystem.IsWindows()) return;

        var oldFile = Path.Combine(_root, "old.bin");
        var freshFile = Path.Combine(_root, "fresh.bin");
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(oldFile, new byte[1024]);
        File.WriteAllBytes(freshFile, new byte[2048]);
        File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow - TimeSpan.FromDays(2));

        var (oldBytes, oldFiles) = FileOps.Measure(oldFile, TimeSpan.FromDays(1));
        Assert.Equal(1024, oldBytes);
        Assert.Equal(1, oldFiles);
        var (freshBytes, freshFiles) = FileOps.Measure(freshFile, TimeSpan.FromDays(1));
        Assert.Equal(0, freshBytes);
        Assert.Equal(0, freshFiles);
    }

    [Fact]
    public void ClaudeSessionFilesInTempAreNeverCountedOrDeleted()
    {
        if (!OperatingSystem.IsWindows()) return;

        var temp = Path.Combine(_root, "Temp");
        string Old(params string[] parts)
        {
            var p = Path.Combine([temp, .. parts]);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllBytes(p, new byte[1024]);
            File.SetLastWriteTimeUtc(p, DateTime.UtcNow - TimeSpan.FromDays(30));
            return p;
        }
        var session = Old("claude", "s", "1", "notes.txt");
        var leftover = Old("setup", "log.txt");
        var sameNameDeeper = Old("setup", "claude", "log.txt");
        var emptySession = Directory.CreateDirectory(Path.Combine(temp, "claude", "s", "2")).FullName;
        var realTemp = SafeFs.TrustedPath(temp)!;

        Assert.Equal((2048L, 2), FileOps.Measure(temp, TimeSpan.FromDays(1), realTemp));
        var r = FileOps.Delete(temp, TimeSpan.FromDays(1), realTemp);

        Assert.Equal((2048L, 2, 0), (r.Freed, r.Files, r.Failed));
        Assert.True(File.Exists(session), "a session's files must survive the cleanup");
        Assert.True(Directory.Exists(emptySession), "a session's empty folders must survive too");
        Assert.False(File.Exists(leftover));
        Assert.False(File.Exists(sameNameDeeper), "only the folder directly in Temp is special");
    }

    [Fact]
    public void DeleteHonorsTheMinimumAgeInsideFolders()
    {
        if (!OperatingSystem.IsWindows()) return;

        var dir = Path.Combine(_root, "mixed");
        Directory.CreateDirectory(Path.Combine(dir, "gone-sub"));   // ends up empty
        Directory.CreateDirectory(Path.Combine(dir, "kept-sub"));   // still holds a fresh file
        var old = Path.Combine(dir, "old.bin");
        var fresh = Path.Combine(dir, "fresh.bin");
        var kept = Path.Combine(dir, "kept-sub", "fresh2.bin");
        File.WriteAllBytes(old, new byte[1024]);
        File.WriteAllBytes(fresh, new byte[2048]);
        File.WriteAllBytes(kept, new byte[512]);
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow - TimeSpan.FromDays(2));

        var r = FileOps.Delete(dir, TimeSpan.FromDays(1));

        Assert.Equal((1024L, 1), (r.Freed, r.Files));
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh), "a fresh file must survive the cleanup");
        Assert.True(File.Exists(kept), "a folder still holding fresh files must not be tidied away");
        Assert.False(Directory.Exists(Path.Combine(dir, "gone-sub")), "empty subfolders are tidied up");
        Assert.True(Directory.Exists(dir), "the folder itself always stays");
    }

    [Fact]
    public void DeleteHonorsTheMinimumAgeForASingleFile()
    {
        if (!OperatingSystem.IsWindows()) return;

        Directory.CreateDirectory(_root);
        var oldFile = Path.Combine(_root, "old-setup.exe");
        var freshFile = Path.Combine(_root, "new-setup.exe");
        File.WriteAllBytes(oldFile, new byte[1024]);
        File.WriteAllBytes(freshFile, new byte[2048]);
        File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow - TimeSpan.FromDays(30));

        var gone = FileOps.Delete(oldFile, TimeSpan.FromDays(7));
        Assert.Equal((1024L, 1, 0), (gone.Freed, gone.Files, gone.Failed));
        Assert.False(File.Exists(oldFile));

        var kept = FileOps.Delete(freshFile, TimeSpan.FromDays(7));
        Assert.Equal((0L, 0, 0), (kept.Freed, kept.Files, kept.Failed));
        Assert.True(File.Exists(freshFile), "a fresh file must not be deleted");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }
}
