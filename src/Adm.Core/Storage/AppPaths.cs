namespace Adm.Core.Storage;

/// <summary>Per-user locations. %APPDATA% follows the roaming profile on Citrix.</summary>
public static class AppPaths
{
    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ADM");

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string DefaultEntriesFile => Path.Combine(DataDirectory, "entries.json");
}
