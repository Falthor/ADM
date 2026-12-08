using System.Diagnostics;
using Microsoft.Win32;

namespace Adm.Core.KeePass;

/// <summary>KeePass 2 found on this computer.</summary>
/// <param name="ExePath">Full path of KeePass.exe.</param>
/// <param name="Version">Version shown to the user, such as "2.59", or "" when unknown.</param>
/// <param name="HasPlugin">The ADM KeePass Bridge plugin is in KeePass's folder (Plugins or elsewhere below it).</param>
public sealed record KeePassInstall(string ExePath, string Version, bool HasPlugin);

/// <summary>
/// Finds KeePass 2 by itself: the user never types the path of KeePass.exe.
/// Looks in the usual install folders, then in the registry (installer and App Paths keys, machine then user).
/// </summary>
public static class KeePassLocator
{
    public const string PluginFile = "AdmKeePassBridge.dll";
    public const string PluginPlgx = "AdmKeePassBridge.plgx";

    /// <summary>KeePass on this computer, or null when it is not installed.</summary>
    /// <param name="legacyPath">Path saved by older ADM versions, used only when nothing else is found.</param>
    public static KeePassInstall? Find(string? legacyPath = null) =>
        Candidates(legacyPath).Select(Describe).FirstOrDefault(i => i is not null);

    /// <summary>Path of KeePass.exe, or "" when it is not installed.</summary>
    public static string FindExe(string? legacyPath = null) => Find(legacyPath)?.ExePath ?? string.Empty;

    /// <summary>Details of the KeePass.exe at <paramref name="exePath"/>, or null when the file is missing.</summary>
    public static KeePassInstall? Describe(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return null;
        }

        var folder = Path.GetDirectoryName(Path.GetFullPath(exePath)) ?? string.Empty;
        return new KeePassInstall(Path.GetFullPath(exePath), VersionOf(exePath), HasPlugin(folder));
    }

    /// <summary>True when the plugin (DLL or PLGX) is somewhere below the KeePass folder, as KeePass looks for it.</summary>
    public static bool HasPlugin(string keePassFolder)
    {
        try
        {
            return Directory.Exists(keePassFolder)
                && (Directory.EnumerateFiles(keePassFolder, PluginFile, SearchOption.AllDirectories).Any()
                    || Directory.EnumerateFiles(keePassFolder, PluginPlgx, SearchOption.AllDirectories).Any());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string VersionOf(string exePath)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            return info.FileMajorPart > 0 ? $"{info.FileMajorPart}.{info.FileMinorPart:00}" : string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    private static IEnumerable<string> Candidates(string? legacyPath)
    {
        foreach (var root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                 })
        {
            if (!string.IsNullOrEmpty(root))
            {
                yield return Path.Combine(root, "KeePass Password Safe 2", "KeePass.exe");
            }
        }

        foreach (var path in FromRegistry())
        {
            yield return path;
        }

        if (!string.IsNullOrWhiteSpace(legacyPath))
        {
            yield return legacyPath;
        }
    }

    private static IEnumerable<string> FromRegistry()
    {
        if (!OperatingSystem.IsWindows())
        {
            yield break;
        }

        var found = new List<string>();
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive == Registry.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, view);
                    using (var appPath = baseKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\KeePass.exe"))
                    {
                        if (appPath?.GetValue(null) is string exe)
                        {
                            found.Add(exe.Trim('"'));
                        }
                    }

                    using (var uninstall = baseKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\KeePassPasswordSafe2_is1"))
                    {
                        if (uninstall?.GetValue("InstallLocation") is string folder && folder.Length > 0)
                        {
                            found.Add(Path.Combine(folder.Trim('"'), "KeePass.exe"));
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    // Key not readable: try the next one.
                }
            }
        }

        foreach (var path in found)
        {
            yield return path;
        }
    }
}
