namespace Adm.Core.Models;

public sealed class UserSettings
{
    /// <summary>Single .kdbx of earlier builds; moved into <see cref="KeePassDatabases"/> at start-up.</summary>
    public string KeePassPath { get; set; } = string.Empty;

    /// <summary>The user's KeePass bases (Paramètres &gt; KeePass).</summary>
    public List<KeePassDatabase> KeePassDatabases { get; set; } = new();

    /// <summary>"Identifiants": a way to take a login in one base (entry, selection or list).</summary>
    public List<KeePassCredential> KeePassCredentials { get; set; } = new();

    /// <summary>Platforms set to KeePass or Keeper: platform id → id of the Identifiants giving the PSM login.</summary>
    public Dictionary<string, string> PlatformKeePassCredentials
    {
        get => _platformKeePassCredentials;
        set => _platformKeePassCredentials = new Dictionary<string, string>(value ?? new(), StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> _platformKeePassCredentials = new(StringComparer.OrdinalIgnoreCase);

    public KeePassCredential? FindCredential(string? id) =>
        id is null ? null : KeePassCredentials.FirstOrDefault(c => c.Id == id);

    public KeePassDatabase? FindDatabase(string? id) =>
        id is null ? null : KeePassDatabases.FirstOrDefault(d => d.Id == id);

    public KeePassDatabase? DatabaseOf(KeePassCredential credential) => FindDatabase(credential.DatabaseId);

    /// <summary>
    /// "Base" id of the Keeper Identifiants: Keeper is one vault per user, so its Identifiants
    /// (same three modes as KeePass) all point to it.
    /// </summary>
    public const string KeeperVaultId = "keeper";

    /// <summary>Default Keeper data center: Europe (keepersecurity.eu).</summary>
    public const string DefaultKeeperServer = "keepersecurity.eu";

    /// <summary>E-mail of the user's Keeper account (Paramètres &gt; Keeper); SSO then opens the vault.</summary>
    public string KeeperEmail { get; set; } = string.Empty;

    /// <summary>Keeper data center: always Europe now (no choice in Paramètres); kept so older files load.</summary>
    public string KeeperServer { get; set; } = DefaultKeeperServer;

    /// <summary>
    /// Identifiants read in the Keeper vault (Paramètres &gt; Keeper). Same model as KeePass: the
    /// entries are Keeper records (UID and "Dossier\Titre"), the group is a Keeper folder path.
    /// </summary>
    public List<KeePassCredential> KeeperCredentials { get; set; } = new();

    public KeePassCredential? FindKeeperCredential(string? id) =>
        id is null ? null : KeeperCredentials.FirstOrDefault(c => c.Id == id);

    /// <summary>KeePass or Keeper Identifiants.</summary>
    public KeePassCredential? FindAnyCredential(string? id) => FindCredential(id) ?? FindKeeperCredential(id);

    public bool IsKeeperCredential(string? id) => FindKeeperCredential(id) is not null;

    /// <summary>Platforms whose Identifiants (KeePass or Keeper) were deleted go back to "to configure".</summary>
    public void UnlinkMissingCredentials()
    {
        foreach (var (platform, id) in PlatformKeePassCredentials.ToList())
        {
            if (FindAnyCredential(id) is null)
            {
                PlatformKeePassCredentials.Remove(platform);
            }
        }
    }

    /// <summary>The base of that path (same file), added with a name from the file when missing.</summary>
    public KeePassDatabase EnsureDatabase(string path, string? name = null)
    {
        var existing = KeePassDatabases.FirstOrDefault(d => KeePassDatabase.SamePath(d.Path, path));
        if (existing is not null)
        {
            return existing;
        }

        var database = new KeePassDatabase
        {
            Name = UniqueDatabaseName(string.IsNullOrWhiteSpace(name) ? KeePassDatabase.NameFromPath(path) : name.Trim()),
            Path = path.Trim(),
        };
        KeePassDatabases.Add(database);
        return database;
    }

    /// <summary>"Équipe AD", or "Équipe AD (2)" when the name is taken.</summary>
    public string UniqueDatabaseName(string name)
    {
        name = name.Length == 0 ? "KeePass" : name;
        var candidate = name;
        for (var i = 2; KeePassDatabases.Any(d => string.Equals(d.Name, candidate, StringComparison.CurrentCultureIgnoreCase)); i++)
        {
            candidate = $"{name} ({i})";
        }

        return candidate;
    }

    /// <summary>Unique Identifiants name in a base.</summary>
    public string UniqueCredentialName(string databaseId, string name)
    {
        name = name.Length == 0 ? "Identifiants" : name;
        var candidate = name;
        for (var i = 2; KeePassCredentials.Any(c => c.DatabaseId == databaseId && string.Equals(c.Name, candidate, StringComparison.CurrentCultureIgnoreCase)); i++)
        {
            candidate = $"{name} ({i})";
        }

        return candidate;
    }

    /// <summary>
    /// Identifiants "Entrée précise" of that KeePass entry in that base: reused when they exist
    /// (same UUID), created otherwise.
    /// </summary>
    public KeePassCredential EnsureEntryCredential(KeePassDatabase database, KeePassEntryRef entry, string? name = null)
    {
        var existing = KeePassCredentials.FirstOrDefault(c =>
            c.DatabaseId == database.Id && c.Mode == KeePassCredentialMode.Entry
            && c.Entries.Count == 1 && string.Equals(c.Entries[0].Uuid, entry.Uuid, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            return existing;
        }

        var title = string.IsNullOrWhiteSpace(name) ? entry.Path[(entry.Path.LastIndexOf('\\') + 1)..] : name.Trim();
        var credential = new KeePassCredential
        {
            DatabaseId = database.Id,
            Name = UniqueCredentialName(database.Id, title),
            Mode = KeePassCredentialMode.Entry,
            Entries = { entry },
        };
        KeePassCredentials.Add(credential);
        return credential;
    }

    /// <summary>KeePass.exe, started on <see cref="KeePassPath"/> when not running. Empty = usual install folder.</summary>
    public string KeePassExePath { get; set; } = string.Empty;

    /// <summary>Overrides the default data file location when set.</summary>
    public string EntriesPath { get; set; } = string.Empty;

    /// <summary>Journal level chosen in Paramètres › Journal: "info", "debug", or empty = IT default (logLevel), else info.</summary>
    public string LogLevel { get; set; } = string.Empty;

    /// <summary>Journal level in force: the user's choice, else IT's, else Info.</summary>
    public Adm.Core.Logging.AdmLogLevel EffectiveLogLevel(ItConfig? it)
    {
        var level = Adm.Core.Logging.AdmLog.ParseLevel(string.IsNullOrWhiteSpace(LogLevel) ? it?.LogLevel : LogLevel);
        return level > Adm.Core.Logging.AdmLogLevel.Info ? Adm.Core.Logging.AdmLogLevel.Info : level;
    }

    /// <summary>Interface language: "fr", "en", or empty = automatic (IT default, else Windows).</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>
    /// Interface theme: <see cref="Themes.Dark"/> (default), <see cref="Themes.Light"/>,
    /// <see cref="Themes.Gray"/> or <see cref="Themes.Blue"/>. The "Windows" theme of earlier builds (follow the system) is gone:
    /// it is read as dark.
    /// </summary>
    public string Theme
    {
        get => _theme;
        set => _theme = string.Equals(value, Themes.System, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(value) ? Themes.Dark : value;
    }

    private string _theme = Themes.Dark;

    /// <summary>Accent color chosen in Settings &gt; Appearance ("#0F6CBD"); empty = default blue.</summary>
    public string AccentColor { get; set; } = string.Empty;

    /// <summary>Paramètres &gt; Accessibilité: text size per part of ADM, overall size, row height, font.</summary>
    public AccessibilitySettings Accessibility { get; set; } = new();

    /// <summary>SSH proxies (PSMP) already met: host → SHA256 fingerprint of its key. A changed key is refused.</summary>
    public Dictionary<string, string> SshHostKeys
    {
        get => _sshHostKeys;
        set => _sshHostKeys = new Dictionary<string, string>(value ?? new(), StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> _sshHostKeys = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Last "compte # adresse" used for Linux servers, newest first (suggestions of the account field).</summary>
    public List<string> RecentSshAccounts { get; set; } = new();

    /// <summary>Remembers <paramref name="account"/> first among the recent ones (10 kept).</summary>
    public void RememberSshAccount(string account)
    {
        if (string.IsNullOrWhiteSpace(account))
        {
            return;
        }

        RecentSshAccounts.RemoveAll(a => string.Equals(a, account.Trim(), StringComparison.OrdinalIgnoreCase));
        RecentSshAccounts.Insert(0, account.Trim());
        if (RecentSshAccounts.Count > 10)
        {
            RecentSshAccounts.RemoveRange(10, RecentSshAccounts.Count - 10);
        }
    }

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

    /// <summary>Earlier builds: KeePass entry holding the PSM login, per platform id (moved into Identifiants at start-up).</summary>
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

    /// <summary>Earlier builds: platforms set to "Toujours demander avec la liste" (moved into Identifiants at start-up).</summary>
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
        : PlatformKeePassCredentials.TryGetValue(platformId, out var credentialId)
            ? IsKeeperCredential(credentialId) ? PsmLoginMode.Keeper : PsmLoginMode.KeePass
        : PsmLoginMode.None;

    /// <summary>Sets how the PSM login of a platform is obtained, removing what the other methods had saved.</summary>
    public void SetLoginMode(string platformId, PsmLoginMode mode, string? credentialId = null, string? manualLogin = null)
    {
        PlatformKeePassCredentials.Remove(platformId);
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
            case PsmLoginMode.KeePass or PsmLoginMode.Keeper when credentialId is not null:
                // Keeper Identifiants are kept in the same map: their id tells them apart.
                PlatformKeePassCredentials[platformId] = credentialId;
                break;
            case PsmLoginMode.Manual:
                PlatformManualLogins[platformId] = manualLogin ?? string.Empty;
                break;
        }
    }

    public UserSettings Clone() => new()
    {
        KeePassPath = KeePassPath,
        KeePassDatabases = KeePassDatabases.Select(d => d.Clone()).ToList(),
        KeePassCredentials = KeePassCredentials.Select(c => c.Clone()).ToList(),
        PlatformKeePassCredentials = new Dictionary<string, string>(PlatformKeePassCredentials, StringComparer.OrdinalIgnoreCase),
        KeePassExePath = KeePassExePath,
        KeeperEmail = KeeperEmail,
        KeeperServer = KeeperServer,
        KeeperCredentials = KeeperCredentials.Select(c => c.Clone()).ToList(),
        EntriesPath = EntriesPath,
        Language = Language,
        Theme = Theme,
        PersonalCredentials = PersonalCredentials.Clone(),
        RecentEntryTypes = new List<string>(RecentEntryTypes),
        AccentColor = AccentColor,
        SshHostKeys = new Dictionary<string, string>(SshHostKeys, StringComparer.OrdinalIgnoreCase),
        RecentSshAccounts = new List<string>(RecentSshAccounts),
        Accessibility = (Accessibility ?? new()).Clone(),
        Shortcuts = new Dictionary<string, string>(Shortcuts, StringComparer.OrdinalIgnoreCase),
        PlatformCredentials = new Dictionary<string, KeePassEntryRef>(PlatformCredentials, StringComparer.OrdinalIgnoreCase),
        PlatformManualLogins = new Dictionary<string, string>(PlatformManualLogins, StringComparer.OrdinalIgnoreCase),
        PlatformKeePassPrompt = new List<string>(PlatformKeePassPrompt),
        PlatformPvwa = new List<string>(PlatformPvwa),
        PlatformMethodChosen = new List<string>(PlatformMethodChosen),
    };

    /// <summary>
    /// The login method follows the kind of each platform: a "pvwa" platform is always "PVWA (SSO)"
    /// (nothing to set), the others (psm, psmp, privilegeCloud) never are and keep KeePass, Keeper
    /// or typed by hand. True when something changed (to save).
    /// </summary>
    public bool ApplyDefaultMethods(IEnumerable<Platform> platforms)
    {
        var changed = false;
        foreach (var platform in platforms)
        {
            var mode = LoginModeOf(platform.Id);
            if (platform.IsPvwa && mode != PsmLoginMode.Pvwa)
            {
                PlatformKeePassCredentials.Remove(platform.Id);
                PlatformManualLogins.Remove(platform.Id);
                PlatformPvwa.Add(platform.Id);
                changed = true;
            }
            else if (!platform.IsPvwa && mode == PsmLoginMode.Pvwa)
            {
                PlatformPvwa.RemoveAll(id => string.Equals(id, platform.Id, StringComparison.OrdinalIgnoreCase));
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

    /// <summary>KeePass "Identifiants" (an entry, a selection, or the list of a base).</summary>
    KeePass,

    /// <summary>Earlier builds only ("Toujours demander avec la liste"); now Identifiants in mode List.</summary>
    KeePassList,

    /// <summary>Login saved, password typed at connection time and never saved.</summary>
    Manual,

    /// <summary>"PVWA (SSO)": no PSM login; SSO on the PVWA and support account from the vault (PSMConnect).</summary>
    Pvwa,

    /// <summary>Keeper "Identifiants" (a record, a selection, or the list of the vault), vault opened by SSO.</summary>
    Keeper,
}

/// <summary>A KeePass entry picked in KeePass: its UUID, and its path for display.</summary>
public sealed record KeePassEntryRef(string Uuid, string Path)
{
    /// <summary>Login of the entry when it was picked, for display (never the password).</summary>
    public string UserName { get; init; } = string.Empty;

    /// <summary>Last part of the path: the entry's title.</summary>
    public string Title => Path[(Path.LastIndexOf('\\') + 1)..];
}

/// <summary>Values of <see cref="UserSettings.Theme"/>.</summary>
public static class Themes
{
    public const string Dark = "dark";
    public const string Light = "light";

    /// <summary>Dark navy blue (a dark theme: light text).</summary>
    public const string Blue = "blue";

    /// <summary>Light grey (a light theme: dark text, grey surfaces instead of white).</summary>
    public const string Gray = "gray";

    /// <summary>Earlier builds only ("Windows": followed the system); now read as <see cref="Dark"/>.</summary>
    public const string System = "system";
}
