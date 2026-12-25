using Microsoft.Win32;
using Roomy.Localization;

namespace Roomy.Core;

/// <summary>
/// Labels the virtual disks that the big-files list would otherwise show as a bare path,
/// so people know what owns the file and where it is managed. Read-only: nothing here
/// deletes or shrinks a disk.
/// </summary>
public static class DiskLabel
{
    /// <summary>The label for <paramref name="fullPath"/>, or null when it is an ordinary file.</summary>
    public static string? Describe(string fullPath) => Describe(fullPath, WslDisks());

    /// <summary>The same decision over an explicit distro list, so it can be tested without the registry.</summary>
    internal static string? Describe(string fullPath, IEnumerable<(string Distro, string BasePath)> wsl)
    {
        var name = Path.GetFileName(fullPath);
        if (name.EndsWith(".avhdx", StringComparison.OrdinalIgnoreCase)) return S.HyperVCheckpoint;
        if (!name.EndsWith(".vhdx", StringComparison.OrdinalIgnoreCase)) return null;
        // Docker's own WSL distros live under Docker\wsl and are its business, not WSL's.
        if (name.Equals("docker_data.vhdx", StringComparison.OrdinalIgnoreCase)
            || fullPath.Contains(@"\Docker\wsl\", StringComparison.OrdinalIgnoreCase)) return S.DockerDisk;
        foreach (var (distro, basePath) in wsl)
            if (fullPath.StartsWith(Unc(basePath), StringComparison.OrdinalIgnoreCase))
                return Loc.Format("WslDisk", distro);
        return null;
    }

    /// <summary>Who a virtual disk belongs to: Docker, or a WSL distro by name. Null for any other file.</summary>
    public static (bool Docker, string Name)? Owner(string fullPath) => Owner(fullPath, WslDisks());

    internal static (bool Docker, string Name)? Owner(string fullPath, IEnumerable<(string Distro, string BasePath)> wsl)
    {
        if (Describe(fullPath, []) == S.DockerDisk) return (true, "Docker");
        if (!fullPath.EndsWith(".vhdx", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var (distro, basePath) in wsl)
            if (fullPath.StartsWith(Unc(basePath).TrimEnd('\\') + @"\", StringComparison.OrdinalIgnoreCase)) return (false, distro);
        return null;
    }

    // Lxss stores some BasePath values with a \\?\ prefix; the scanned paths never have one.
    static string Unc(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;

    static IEnumerable<(string Distro, string BasePath)> WslDisks()
    {
        List<(string, string)> found = [];
        try
        {
            using var lxss = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
            if (lxss is null) return found;
            foreach (var id in lxss.GetSubKeyNames())
            {
                using var distro = lxss.OpenSubKey(id);
                if (distro?.GetValue("DistributionName") is string name && distro.GetValue("BasePath") is string path)
                    found.Add((name, path));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        return found;
    }
}
