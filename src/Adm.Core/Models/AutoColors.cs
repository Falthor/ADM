namespace Adm.Core.Models;

/// <summary>
/// "Automatique" icon color: an entry that keeps no color of its own is drawn with the color of its
/// connection method (Settings &gt; Appearance). Folders keep their type's color.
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

    /// <summary>Rows of Settings &gt; Appearance, in this order.</summary>
    public static IReadOnlyList<string> Keys { get; } = new[] { KeePass, Keeper, Manual, Pvwa, Ssh, Rdp, Emergency };

    /// <summary>Built-in color of a method: PVWA purple, classic RDP grey, emergency red, the others blue.</summary>
    public static string Default(string key) => key switch
    {
        Pvwa => "#C239B3",
        Rdp => "#7A7574",
        Emergency => "#D13438",
        Ssh => "#F7630C",
        _ => "#2B88D8",
    };

    /// <summary>Method of a session entry; null for a folder.</summary>
    public static string? KeyOf(Entry entry, Workspace workspace, UserSettings settings) => entry switch
    {
        RdpEntry => Rdp,
        ConnectionEntry { Protocol: ConnectionProtocol.Ssh } => Ssh,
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

    /// <summary>Color of a method: the user's choice, else the built-in one.</summary>
    public static string ColorOf(string key, UserSettings settings) =>
        settings.AutoColors.TryGetValue(key, out var color) && !string.IsNullOrWhiteSpace(color) ? color : Default(key);
}
