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

    /// <summary>"Automatique" icon color per connection method (<see cref="AutoColors"/> key → "#RRGGBB"); missing = built-in.</summary>
    public Dictionary<string, string> AutoColors
    {
        get => _autoColors;
        set => _autoColors = new Dictionary<string, string>(value ?? new(), StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> _autoColors = new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>
    /// Platforms set to "Saisie manuelle": platform id → PSM login. The password is never saved:
    /// it is asked at connection time. A platform listed here ignores its KeePass entry.
    /// </summary>
    public Dictionary<string, string> PlatformManualLogins
    {
        get => _platformManualLogins;
        set => _platformManualLogins = new Dictionary<string, string>(value ?? new(), StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> _platformManualLogins = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Platforms set to KeePass "Toujours demander avec la liste": the KeePass list opens at each connection.</summary>
    public List<string> PlatformKeePassPrompt { get; set; } = new();

    /// <summary>Platforms set to "PVWA (SSO)": SSO on the PVWA, support account found in the vault, no PSM login.</summary>
    public List<string> PlatformPvwa { get; set; } = new();

    /// <summary>Platforms whose method the user chose, so the IT default ("defaultMethod") no longer applies.</summary>
    public List<string> PlatformMethodChosen { get; set; } = new();

    public bool PromptsKeePassList(string platformId) =>
        PlatformKeePassPrompt.Contains(platformId, StringComparer.OrdinalIgnoreCase);

    /// <summary>How the PSM login of <paramref name="platformId"/> is obtained.</summary>
    public PsmLoginMode LoginModeOf(string platformId) =>
        PlatformPvwa.Contains(platformId, StringComparer.OrdinalIgnoreCase) ? PsmLoginMode.Pvwa
        : PlatformManualLogins.ContainsKey(platformId) ? PsmLoginMode.Manual
        : PromptsKeePassList(platformId) ? PsmLoginMode.KeePassList
        : PlatformCredentials.ContainsKey(platformId) ? PsmLoginMode.KeePass
        : PsmLoginMode.None;

    /// <summary>Sets how the PSM login of a platform is obtained, removing what the other methods had saved.</summary>
    public void SetLoginMode(string platformId, PsmLoginMode mode, KeePassEntryRef? entry = null, string? manualLogin = null)
    {
        PlatformCredentials.Remove(platformId);
        PlatformManualLogins.Remove(platformId);
        PlatformKeePassPrompt.RemoveAll(id => string.Equals(id, platformId, StringComparison.OrdinalIgnoreCase));
        PlatformPvwa.RemoveAll(id => string.Equals(id, platformId, StringComparison.OrdinalIgnoreCase));
        if (!PlatformMethodChosen.Contains(platformId, StringComparer.OrdinalIgnoreCase))
        {
            PlatformMethodChosen.Add(platformId);
        }

        switch (mode)
        {
            case PsmLoginMode.Pvwa:
                PlatformPvwa.Add(platformId);
                break;
            case PsmLoginMode.KeePass when entry is not null:
                PlatformCredentials[platformId] = entry;
                break;
            case PsmLoginMode.KeePassList:
                PlatformKeePassPrompt.Add(platformId);
                break;
            case PsmLoginMode.Manual:
                PlatformManualLogins[platformId] = manualLogin ?? string.Empty;
                break;
        }
    }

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
        AutoColors = new Dictionary<string, string>(AutoColors, StringComparer.OrdinalIgnoreCase),
        Shortcuts = new Dictionary<string, string>(Shortcuts, StringComparer.OrdinalIgnoreCase),
        PlatformCredentials = new Dictionary<string, KeePassEntryRef>(PlatformCredentials, StringComparer.OrdinalIgnoreCase),
        PlatformManualLogins = new Dictionary<string, string>(PlatformManualLogins, StringComparer.OrdinalIgnoreCase),
        PlatformKeePassPrompt = new List<string>(PlatformKeePassPrompt),
        PlatformPvwa = new List<string>(PlatformPvwa),
        PlatformMethodChosen = new List<string>(PlatformMethodChosen),
    };

    /// <summary>
    /// IT default method of the platforms the user never configured ("defaultMethod": "pvwa").
    /// True when something changed (to save).
    /// </summary>
    public bool ApplyDefaultMethods(IEnumerable<Platform> platforms)
    {
        var changed = false;
        foreach (var platform in platforms)
        {
            if (platform.DefaultsToPvwa && LoginModeOf(platform.Id) == PsmLoginMode.None
                && !PlatformMethodChosen.Contains(platform.Id, StringComparer.OrdinalIgnoreCase))
            {
                PlatformPvwa.Add(platform.Id);
                changed = true;
            }
        }

        return changed;
    }
}

/// <summary>Where the PSM login of a platform comes from.</summary>
public enum PsmLoginMode
{
    /// <summary>Nothing chosen yet.</summary>
    None,

    /// <summary>A specific KeePass entry (by UUID), read through the plugin without asking.</summary>
    KeePass,

    /// <summary>The list of KeePass entries opens at each connection.</summary>
    KeePassList,

    /// <summary>Login saved, password typed at connection time and never saved.</summary>
    Manual,

    /// <summary>"PVWA (SSO)": no PSM login; SSO on the PVWA and support account from the vault (PSMConnect).</summary>
    Pvwa,
}

/// <summary>A KeePass entry picked in KeePass: its UUID, and its path for display.</summary>
public sealed record KeePassEntryRef(string Uuid, string Path);

/// <summary>Values of <see cref="UserSettings.Theme"/>.</summary>
public static class Themes
{
    public const string Dark = "dark";
    public const string Light = "light";

    /// <summary>Dark navy blue (a dark theme: light text).</summary>
    public const string Blue = "blue";

    /// <summary>Follows the Windows "app mode" (light or dark).</summary>
    public const string System = "system";
}
