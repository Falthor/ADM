namespace Adm.Core.Models;

/// <summary>What a platform of the IT list is ("kind" in adm-config.json).</summary>
public enum PlatformKind
{
    /// <summary>Earlier configurations only; turned into <see cref="Psm"/> or <see cref="Pvwa"/> at load (<see cref="ItConfig.Normalize"/>).</summary>
    OnPrem,

    /// <summary>Privilege Cloud (SaaS): PSM in the cloud, for Windows and vSphere entries.</summary>
    PrivilegeCloud,

    /// <summary>On-premises PSM: RDP to the PSM host with the user's PSM login (KeePass, Keeper or typed).</summary>
    Psm,

    /// <summary>PVWA web portal: SSO sign-in, the PVWA opens the session (PSMConnect); no PSM login.</summary>
    Pvwa,

    /// <summary>SSH proxy (PSMP) for Linux entries, with the MFA caching key got from the PVWA.</summary>
    Psmp,
}

/// <summary>A CyberArk platform (PSM and its web portal), defined by IT, never by users.</summary>
public sealed class Platform
{
    /// <summary>Stable identifier referenced by entries, e.g. "psm-paris".</summary>
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public PlatformKind Kind { get; set; } = PlatformKind.Psm;

    /// <summary>
    /// False: shown greyed "inactif" and never used (e.g. Privilege Cloud announced but not open yet).
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>PSM host the RDP session connects to; for a "psmp" platform, the PSMP host may be given here too.</summary>
    public string PsmHost { get; set; } = string.Empty;

    public int RdpPort { get; set; } = 3389;

    /// <summary>
    /// SSH proxy of the PSM (PSMP). Set: PSM-SSH entries open an SSH session in ADM through it
    /// ("login@compte#adresse@serveur" on this host, MFA caching key). Empty: PSM-SSH goes through the PSM in RDP.
    /// </summary>
    public string PsmpHost { get; set; } = string.Empty;

    public int SshPort { get; set; } = 22;

    /// <summary>Web portal (PVWA) URL, used for emergency accounts and the "PVWA (SSO)" method.</summary>
    public string PvwaUrl { get; set; } = string.Empty;

    /// <summary>
    /// Method used when the user has not chosen one: "pvwa" = "PVWA (SSO)" (ready without any
    /// setting). Empty: the user chooses.
    /// </summary>
    public string DefaultMethod { get; set; } = string.Empty;

    /// <summary>"PVWA (SSO)": only safes whose name contains one of these parts (";" list); empty = all.</summary>
    public string AccountSafeFilter { get; set; } = string.Empty;

    public bool DefaultsToPvwa => string.Equals(DefaultMethod?.Trim(), "pvwa", StringComparison.OrdinalIgnoreCase);

    /// <summary>Host of the SSH proxy: "psmpHost", else "psmHost" on a "psmp" platform.</summary>
    public string SshHost => !string.IsNullOrWhiteSpace(PsmpHost) ? PsmpHost.Trim()
        : Kind == PlatformKind.Psmp ? (PsmHost ?? string.Empty).Trim() : string.Empty;

    /// <summary>Platform for Windows and vSphere entries (PSM, PVWA or Privilege Cloud).</summary>
    public bool IsForWindows => Kind is PlatformKind.OnPrem or PlatformKind.Psm or PlatformKind.Pvwa or PlatformKind.PrivilegeCloud;

    /// <summary>The PVWA opens the session: no PSM login to configure.</summary>
    public bool IsPvwa => Kind == PlatformKind.Pvwa;

    /// <summary>Label in lists: "Privilege Cloud (SaaS) · inactif" when disabled.</summary>
    public string DisplayName => Enabled ? Name : $"{Name} · {Adm.Core.Localization.Loc.T("Platform_Disabled")}";

    public IReadOnlyList<string> AccountSafeFilters() =>
        (AccountSafeFilter ?? string.Empty).Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>Content of the IT configuration file deployed with the application.</summary>
public sealed class ItConfig
{
    public List<Platform> Platforms { get; set; } = new();

    /// <summary>Platforms Windows and vSphere entries (and folders) can use.</summary>
    public IEnumerable<Platform> WindowsPlatforms => Platforms.Where(p => p.IsForWindows);

    /// <summary>The SSH proxy of Linux entries: the first enabled "psmp" platform (one PSMP per company).</summary>
    public Platform? PsmpPlatform => Platforms.FirstOrDefault(p => p.Kind == PlatformKind.Psmp && p.Enabled && p.SshHost.Length > 0);

    /// <summary>
    /// Turns earlier configurations into kinds: "onPrem" becomes "pvwa" ("defaultMethod": "pvwa", or
    /// a PVWA URL without PSM host) or "psm"; its "psmpHost" gives a "psmp" platform when none exists.
    /// Platforms without an id get one from their name. Returns this configuration.
    /// </summary>
    public ItConfig Normalize()
    {
        Platforms ??= new();
        Platforms.RemoveAll(p => p is null);
        var hasPsmp = Platforms.Any(p => p.Kind == PlatformKind.Psmp);
        foreach (var platform in Platforms.ToList())
        {
            if (string.IsNullOrWhiteSpace(platform.Id))
            {
                platform.Id = string.IsNullOrWhiteSpace(platform.Name) ? $"platform-{Platforms.IndexOf(platform) + 1}" : platform.Name.Trim();
            }

            if (string.IsNullOrWhiteSpace(platform.Name))
            {
                platform.Name = platform.Id;
            }

            if (platform.Kind is not (PlatformKind.OnPrem or PlatformKind.Psm))
            {
                continue;
            }

            platform.Kind = platform.DefaultsToPvwa || (string.IsNullOrWhiteSpace(platform.PsmHost) && !string.IsNullOrWhiteSpace(platform.PvwaUrl))
                ? PlatformKind.Pvwa
                : PlatformKind.Psm;
            if (!hasPsmp && !string.IsNullOrWhiteSpace(platform.PsmpHost))
            {
                Platforms.Add(new Platform
                {
                    Id = platform.Id + "-psmp",
                    Name = platform.Name + " (PSMP)",
                    Kind = PlatformKind.Psmp,
                    PsmpHost = platform.PsmpHost,
                    SshPort = platform.SshPort,
                    PvwaUrl = platform.PvwaUrl,
                    Enabled = platform.Enabled,
                });
                hasPsmp = true;
            }
        }

        return this;
    }

    /// <summary>Journal level by default: "info" (default) or "debug". The user can turn Debug on in Paramètres › Journal.</summary>
    public string LogLevel { get; set; } = string.Empty;

    /// <summary>Days the journal files are kept (1 to 365, default 14).</summary>
    public int LogRetentionDays { get; set; } = 14;

    /// <summary>Optional support page shown in Paramètres › À propos.</summary>
    public string SupportUrl { get; set; } = string.Empty;

    /// <summary>Optional support e-mail shown in Paramètres › À propos.</summary>
    public string SupportEmail { get; set; } = string.Empty;

    /// <summary>Default interface language for users who keep "automatic": "fr" or "en"; empty = Windows language.</summary>
    public string DefaultLanguage { get; set; } = string.Empty;

    /// <summary>
    /// PVWA used for emergency accounts ("https://pvwa/PasswordVault"). Empty: the first platform
    /// that has a PVWA URL.
    /// </summary>
    public string EmergencyPvwaUrl { get; set; } = string.Empty;

    /// <summary>
    /// Optional page that starts the sign-in at the identity provider (IdP-initiated, e.g.
    /// "https://idp/idp/startSSO.ping?PartnerSpId=..."). Empty: start from the PVWA SAML page.
    /// </summary>
    public string EmergencySamlStartUrl { get; set; } = string.Empty;

    /// <summary>
    /// False (default): ADM lets the PVWA web sign-in finish and uses its session. True: ADM
    /// catches the SAMLResponse and calls /API/auth/SAML/Logon (needs the PVWA to accept it).
    /// </summary>
    public bool EmergencySamlApiLogon { get; set; }

    /// <summary>
    /// End of the names of the emergency safes (several separated by ";"). The emergency search
    /// looks only in those safes, for the computer typed. Default "WIN_SRVADM_EMG".
    /// </summary>
    public string EmergencySafeSuffix { get; set; } = "WIN_SRVADM_EMG";

    public IReadOnlyList<string> EmergencySafeSuffixes() =>
        (EmergencySafeSuffix ?? string.Empty).Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 0 } list
            ? list
            : new[] { "WIN_SRVADM_EMG" };

    /// <summary>PVWA of the emergency connection, or empty when IT did not give any.</summary>
    public string ResolveEmergencyPvwaUrl() =>
        !string.IsNullOrWhiteSpace(EmergencyPvwaUrl)
            ? EmergencyPvwaUrl.Trim()
            : Platforms.Select(p => p.PvwaUrl).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))?.Trim() ?? string.Empty;
}
