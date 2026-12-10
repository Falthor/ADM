using System.Text.Json.Serialization;

namespace Adm.Core.Models;

public enum ConnectionProtocol
{
    Rdp,
    Ssh,
}

/// <summary>A connection to a target server through a CyberArk PSM.</summary>
public sealed class ConnectionEntry : SessionEntry
{
    public ConnectionProtocol Protocol { get; set; } = ConnectionProtocol.Rdp;

    /// <summary>Platform from the IT list; null = inherit from the closest folder that sets one.</summary>
    public string? PlatformId { get; set; }

    /// <summary>
    /// CyberArk support account (the /u of the PSM command); may contain $VARIABLES$. For PSM-SSH:
    /// "compte#adresse" of the vault account ("lin_ops#012345_P"). Empty: the closest folder's.
    /// </summary>
    public string Account { get; set; } = string.Empty;

    /// <summary>Target FQDN (the /a of the PSM command); may contain $VARIABLES$.</summary>
    public string TargetAddress { get; set; } = string.Empty;

    /// <summary>
    /// "PVWA (SSO)": support account chosen at a previous connection (PVWA account id), reused
    /// while the account and machine of the entry give the same search (<see cref="PvwaAccountKey"/>).
    /// </summary>
    public string? PvwaAccountId { get; set; }

    /// <summary>Shown in the entry: "ZZAGOP001 @ dom3.corp · safe".</summary>
    public string? PvwaAccountLabel { get; set; }

    /// <summary>Search the remembered account answers ("account|domain", lower case).</summary>
    public string? PvwaAccountKey { get; set; }

    /// <summary>
    /// PSM login of this entry only, from earlier test builds. No longer used: the PSM login
    /// belongs to the platform. Kept so older files load.
    /// </summary>
    public string? PsmCredentialId { get; set; }

    /// <summary>Template the entry was created from, for information.</summary>
    public Guid? TemplateId { get; set; }

    /// <summary>CyberArk connection component (the /c of the PSM command), given by the protocol.</summary>
    [JsonIgnore]
    public string ConnectionComponent => ConnectionComponents.For(Protocol);
}

/// <summary>The two CyberArk connection components ADM uses.</summary>
public static class ConnectionComponents
{
    public const string Rdp = "PSM-RDP";

    public const string Ssh = "PSM-SSH";

    public static IReadOnlyList<string> All { get; } = new[] { Rdp, Ssh };

    public static string For(ConnectionProtocol protocol) => protocol == ConnectionProtocol.Ssh ? Ssh : Rdp;

    public static ConnectionProtocol ProtocolOf(string? component) =>
        string.Equals(component, Ssh, StringComparison.OrdinalIgnoreCase) ? ConnectionProtocol.Ssh : ConnectionProtocol.Rdp;
}

public sealed class RdpOptions
{
    public bool StartFullScreen { get; set; }

    public bool AutoResize { get; set; } = true;

    public bool RedirectClipboard { get; set; } = true;

    public bool RedirectDrives { get; set; } = true;

    public bool RedirectPrinters { get; set; } = true;

    public bool RedirectSmartCards { get; set; } = true;

    public RdpOptions Clone() => (RdpOptions)MemberwiseClone();
}
