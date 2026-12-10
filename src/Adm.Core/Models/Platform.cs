namespace Adm.Core.Models;

public enum PlatformKind
{
    OnPrem,
    PrivilegeCloud,
}

/// <summary>A CyberArk platform (PSM and its web portal), defined by IT, never by users.</summary>
public sealed class Platform
{
    /// <summary>Stable identifier referenced by entries, e.g. "psm-paris".</summary>
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public PlatformKind Kind { get; set; } = PlatformKind.OnPrem;

    /// <summary>PSM host the RDP session connects to.</summary>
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

    public IReadOnlyList<string> AccountSafeFilters() =>
        (AccountSafeFilter ?? string.Empty).Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>Content of the IT configuration file deployed with the application.</summary>
public sealed class ItConfig
{
    public List<Platform> Platforms { get; set; } = new();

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
