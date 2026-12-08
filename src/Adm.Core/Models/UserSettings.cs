namespace Adm.Core.Models;

public sealed class UserSettings
{
    /// <summary>Path of the user's own KeePass (.kdbx) file holding the PSM credentials.</summary>
    public string KeePassPath { get; set; } = string.Empty;

    /// <summary>KeePass.exe, started on <see cref="KeePassPath"/> when not running. Empty = usual install folder.</summary>
    public string KeePassExePath { get; set; } = string.Empty;

    /// <summary>Overrides the default data file location when set.</summary>
    public string EntriesPath { get; set; } = string.Empty;

    /// <summary>Interface language: "fr", "en", or empty = automatic (IT default, else Windows).</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>Interface theme: <see cref="Themes.Dark"/> (default), <see cref="Themes.Light"/> or <see cref="Themes.System"/>.</summary>
    public string Theme { get; set; } = Themes.Dark;

    /// <summary>Accent color chosen in Settings &gt; Appearance ("#0F6CBD"); empty = default blue.</summary>
    public string AccentColor { get; set; } = string.Empty;

    /// <summary>Login used by RDP entries set to "Mes identifiants".</summary>
    public PersonalCredentials PersonalCredentials { get; set; } = new();

    /// <summary>Entry types last created, newest first ("rdp", "psm", "folder:Domain"), for "Récents".</summary>
    public List<string> RecentEntryTypes { get; set; } = new();

    /// <summary>The user's own shortcuts: action name → gesture ("Ctrl+N"; empty = disabled). Missing = default.</summary>
    public Dictionary<string, string> Shortcuts
    {
        get => _shortcuts;
        set => _shortcuts = new Dictionary<string, string>(value ?? new(), StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> _shortcuts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>KeePass entry holding the PSM login, per platform id.</summary>
    public Dictionary<string, KeePassEntryRef> PlatformCredentials
    {
        get => _platformCredentials;
        set => _platformCredentials = new Dictionary<string, KeePassEntryRef>(value ?? new(), StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, KeePassEntryRef> _platformCredentials = new(StringComparer.OrdinalIgnoreCase);

    public UserSettings Clone() => new()
    {
        KeePassPath = KeePassPath,
        KeePassExePath = KeePassExePath,
        EntriesPath = EntriesPath,
        Language = Language,
        Theme = Theme,
        PersonalCredentials = PersonalCredentials.Clone(),
        RecentEntryTypes = new List<string>(RecentEntryTypes),
        AccentColor = AccentColor,
        Shortcuts = new Dictionary<string, string>(Shortcuts, StringComparer.OrdinalIgnoreCase),
        PlatformCredentials = new Dictionary<string, KeePassEntryRef>(PlatformCredentials, StringComparer.OrdinalIgnoreCase),
    };
}

/// <summary>A KeePass entry picked in KeePass: its UUID, and its path for display.</summary>
public sealed record KeePassEntryRef(string Uuid, string Path);

/// <summary>Values of <see cref="UserSettings.Theme"/>.</summary>
public static class Themes
{
    public const string Dark = "dark";
    public const string Light = "light";

    /// <summary>Follows the Windows "app mode" (light or dark).</summary>
    public const string System = "system";
}
