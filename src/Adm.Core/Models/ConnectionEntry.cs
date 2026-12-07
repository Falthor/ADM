namespace Adm.Core.Models;

public enum ConnectionProtocol
{
    Rdp,
    Ssh,
}

/// <summary>A connection to a target server through a CyberArk PSM.</summary>
public sealed class ConnectionEntry : Entry
{
    public ConnectionProtocol Protocol { get; set; } = ConnectionProtocol.Rdp;

    /// <summary>Platform from the IT list; null = inherit from the closest folder that sets one.</summary>
    public string? PlatformId { get; set; }

    /// <summary>CyberArk support account (the /u of the PSM command); may contain $VARIABLES$.</summary>
    public string Account { get; set; } = string.Empty;

    /// <summary>Target FQDN (the /a of the PSM command); may contain $VARIABLES$.</summary>
    public string TargetAddress { get; set; } = string.Empty;

    /// <summary>CyberArk connection component. Empty = PSM-RDP / PSM-SSH.</summary>
    public string ConnectionComponent { get; set; } = string.Empty;

    public RdpOptions Options { get; set; } = new();

    /// <summary>Template the entry was created from, for information.</summary>
    public Guid? TemplateId { get; set; }

    public string EffectiveConnectionComponent =>
        !string.IsNullOrWhiteSpace(ConnectionComponent)
            ? ConnectionComponent
            : Protocol == ConnectionProtocol.Ssh ? "PSM-SSH" : "PSM-RDP";
}

public sealed class RdpOptions
{
    public bool StartFullScreen { get; set; }

    public bool AutoResize { get; set; } = true;

    public bool UseMultimon { get; set; }

    public bool RedirectClipboard { get; set; } = true;

    public bool RedirectDrives { get; set; } = true;

    public bool RedirectPrinters { get; set; } = true;

    public bool RedirectSmartCards { get; set; } = true;

    public RdpOptions Clone() => (RdpOptions)MemberwiseClone();
}
