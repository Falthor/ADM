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
        // First the KeePass that opens a .kdbx on double-click, then the one already running:
        // ADM must use the same KeePass as the user, even if another copy is installed.
        foreach (var path in Safe(FromKdbxAssociation).Concat(Safe(FromRunningProcess)))
        {
            yield return path;
        }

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

        // Other folder names chosen at install time, such as "C:\Program Files (x86)\KeePass2x".
        foreach (var path in Safe(FromKeePassNamedFolders))
        {
            yield return path;
        }

        foreach (var path in FromRegistry())
        {
            yield return path;
        }

        // Portable copy, other folder or Citrix: shortcuts, ADM's folder.
        foreach (var path in Safe(FromShortcuts).Concat(Safe(FromAdmFolder)))
        {
            yield return path;
        }

        if (!string.IsNullOrWhiteSpace(legacyPath))
        {
            yield return legacyPath;
        }
    }

    private const string ExeName = "KeePass.exe";

    /// <summary>A search that fails (access denied, COM missing...) only skips its own candidates.</summary>
    private static IEnumerable<string> Safe(Func<IEnumerable<string>> search)
    {
        List<string> found;
        try
        {
            found = search().ToList();
        }
        catch (Exception ex)
        {
            Adm.Core.Logging.AdmLog.Warn(Adm.Core.Logging.LogCategory.KeePass, "Recherche de KeePass.exe : un emplacement n'a pas pu être lu.", ex);
            found = new List<string>();
        }

        return found.Where(p => string.Equals(Path.GetFileName(p), ExeName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Any folder whose name contains "KeePass" in the program folders (and one level below it).</summary>
    private static IEnumerable<string> FromKeePassNamedFolders()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
        };
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (var root in roots.Where(r => r.Length > 0 && Directory.Exists(r)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var folder in Directory.EnumerateDirectories(root, "*KeePass*", new EnumerationOptions { IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive }))
            {
                foreach (var exe in Directory.EnumerateFiles(folder, ExeName, options))
                {
                    yield return exe;
                }
            }
        }
    }

    /// <summary>KeePass already running in this session: its own path, wherever it was copied.</summary>
    private static IEnumerable<string> FromRunningProcess()
    {
        foreach (var process in Process.GetProcessesByName("KeePass"))
        {
            string? path = null;
            try
            {
                path = process.MainModule?.FileName;
            }
            catch (Exception)
            {
                // Other user's process or no access.
            }
            finally
            {
                process.Dispose();
            }

            if (path is not null)
            {
                yield return path;
            }
        }
    }

    /// <summary>The program that opens .kdbx files on double-click (user choice, then classes).</summary>
    private static IEnumerable<string> FromKdbxAssociation()
    {
        if (!OperatingSystem.IsWindows())
        {
            yield break;
        }

        var progIds = new List<string>();
        using (var choice = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.kdbx\UserChoice"))
        {
            if (choice?.GetValue("ProgId") is string id)
            {
                progIds.Add(id);
            }
        }

        using (var ext = Registry.ClassesRoot.OpenSubKey(".kdbx"))
        {
            if (ext?.GetValue(null) is string id)
            {
                progIds.Add(id);
            }
        }

        progIds.Add("kdbxfile");
        foreach (var id in progIds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            using var command = Registry.ClassesRoot.OpenSubKey($@"{id}\shell\open\command");
            if (command?.GetValue(null) is string line && ExeOf(line) is { } exe)
            {
                yield return exe;
            }
        }
    }

    /// <summary>First program path of a command line: "C:\x\KeePass.exe" "%1" or C:\x\KeePass.exe %1.</summary>
    public static string? ExeOf(string commandLine)
    {
        var line = Environment.ExpandEnvironmentVariables(commandLine.Trim());
        if (line.StartsWith('"'))
        {
            var end = line.IndexOf('"', 1);
            return end > 1 ? line[1..end] : null;
        }

        var exe = line.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? line[..(exe + 4)] : null;
    }

    /// <summary>KeePass shortcuts of the Start menu and the desktop (user and all users).</summary>
    private static IEnumerable<string> FromShortcuts()
    {
        if (!OperatingSystem.IsWindows() || Type.GetTypeFromProgID("WScript.Shell") is not { } shellType)
        {
            yield break;
        }

        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        };
        var links = new List<string>();
        foreach (var folder in folders.Where(f => f.Length > 0 && Directory.Exists(f)))
        {
            try
            {
                links.AddRange(Directory.EnumerateFiles(folder, "*KeePass*.lnk", SearchOption.AllDirectories));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Next folder.
            }
        }

        if (links.Count == 0)
        {
            yield break;
        }

        dynamic shell = Activator.CreateInstance(shellType)!;
        foreach (var link in links)
        {
            string? target = null;
            try
            {
                target = (string)shell.CreateShortcut(link).TargetPath;
            }
            catch (Exception ex)
            {
                // Broken shortcut.
                Adm.Core.Logging.AdmLog.Debug(Adm.Core.Logging.LogCategory.KeePass, "Raccourci illisible ignoré pendant la recherche de KeePass.", ex);
            }

            if (!string.IsNullOrEmpty(target))
            {
                yield return target;
            }
        }
    }

    /// <summary>KeePass copied next to ADM (same folder or below, 3 levels).</summary>
    private static IEnumerable<string> FromAdmFolder()
    {
        var root = AppContext.BaseDirectory;
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        return Directory.Exists(root) ? Directory.EnumerateFiles(root, ExeName, options) : Enumerable.Empty<string>();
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
