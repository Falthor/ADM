namespace Adm.Core.Storage;

/// <summary>Per-user locations. %APPDATA% follows the roaming profile on Citrix.</summary>
public static class AppPaths
{
    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ADM");

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string DefaultEntriesFile => Path.Combine(DataDirectory, "entries.json");

    /// <summary>Keeper device key and token (encrypted for the Windows user): the device stays approved.</summary>
    public static string KeeperDeviceFile => Path.Combine(DataDirectory, "keeper-device.dat");

    /// <summary>
    /// IT configuration (platforms, team templates), deployed next to ADM.exe.
    /// The ADM_CONFIG environment variable can point elsewhere, e.g. a share.
    /// </summary>
    public static string ItConfigFile =>
        Environment.GetEnvironmentVariable("ADM_CONFIG") is { Length: > 0 } custom
            ? custom
            : Path.Combine(AppContext.BaseDirectory, "adm-config.json");
}
