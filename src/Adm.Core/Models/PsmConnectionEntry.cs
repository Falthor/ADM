namespace Adm.Core.Models;

public enum ConnectionProtocol
{
    Rdp,
    Ssh,
}

/// <summary>A connection to a target server through a <see cref="PsmServerEntry"/>.</summary>
public sealed class PsmConnectionEntry : Entry
{
    public Guid PsmServerId { get; set; }

    public ConnectionProtocol Protocol { get; set; } = ConnectionProtocol.Rdp;

    /// <summary>CyberArk support account used on the target (the /u of the PSM command).</summary>
    public string TargetAccount { get; set; } = string.Empty;

    /// <summary>Target server FQDN (the /a of the PSM command).</summary>
    public string TargetAddress { get; set; } = string.Empty;

    /// <summary>CyberArk connection component. Empty = default for the protocol.</summary>
    public string ConnectionComponent { get; set; } = string.Empty;

    public string EffectiveConnectionComponent =>
        !string.IsNullOrWhiteSpace(ConnectionComponent)
            ? ConnectionComponent
            : Protocol == ConnectionProtocol.Ssh ? "PSM-SSH" : "PSM-RDP";
}
