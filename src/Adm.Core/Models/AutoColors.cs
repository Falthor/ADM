namespace Adm.Core.Models;

/// <summary>
/// "Automatique" icon color: an entry that keeps no color of its own is drawn with the color of its
/// connection method (built-in colors). Folders keep their type's color.
/// </summary>
public static class AutoColors
{
    public const string KeePass = "keepass";
    public const string Keeper = "keeper";
    public const string Manual = "manual";
    public const string Pvwa = "pvwa";
    public const string Rdp = "rdp";
    public const string Emergency = "emergency";

    /// <summary>Linux servers (PSM-SSH): orange, whatever the login method, so Windows and Linux stand apart.</summary>
    public const string Ssh = "ssh";

    /// <summary>vSphere entries (PSM-VSPHERE): teal, whatever the login method.</summary>
    public const string VSphere = "vsphere";

    /// <summary>Built-in color of a method: PVWA purple, classic RDP grey, emergency red, the others blue.</summary>
    public static string Default(string key) => key switch
    {
        Pvwa => "#C239B3",
        Rdp => "#7A7574",
        Emergency => "#D13438",
        Ssh => "#F7630C",
        VSphere => "#3FB8AF",
        _ => "#2B88D8",
    };

    /// <summary>Method of a session entry; null for a folder.</summary>
    public static string? KeyOf(Entry entry, Workspace workspace, UserSettings settings) => entry switch
    {
        RdpEntry => Rdp,
        ConnectionEntry { Protocol: ConnectionProtocol.Ssh } => Ssh,
        ConnectionEntry { Protocol: ConnectionProtocol.VSphere } => VSphere,
        ConnectionEntry connection => workspace.EffectivePlatform(connection) is { } platform
            ? settings.LoginModeOf(platform.Id) switch
            {
                PsmLoginMode.Pvwa => Pvwa,
                PsmLoginMode.Manual => Manual,
                PsmLoginMode.Keeper => Keeper,
                _ => KeePass,
            }
            : KeePass,
        _ => null,
    };
}
