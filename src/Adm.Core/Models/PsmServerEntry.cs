namespace Adm.Core.Models;

/// <summary>
/// A CyberArk PSM server. Holds where to connect; the login/password used to
/// authenticate on the PSM comes from the user's KeePass file, never from here.
/// </summary>
public sealed class PsmServerEntry : Entry
{
    /// <summary>PSM host (RDP gateway to the PSM), e.g. psm.corp.local.</summary>
    public string Host { get; set; } = string.Empty;

    public int RdpPort { get; set; } = 3389;

    /// <summary>PSM for SSH (PSMP) host. Falls back to <see cref="Host"/> when empty.</summary>
    public string SshHost { get; set; } = string.Empty;

    public int SshPort { get; set; } = 22;

    /// <summary>Reference to the KeePass entry holding the PSM credentials (UUID as hex, KeePass format).</summary>
    public string KeePassEntryUuid { get; set; } = string.Empty;

    /// <summary>Human-readable path of the KeePass entry, shown in the UI and used as a fallback lookup.</summary>
    public string KeePassEntryPath { get; set; } = string.Empty;

    public string EffectiveSshHost => string.IsNullOrWhiteSpace(SshHost) ? Host : SshHost;
}
