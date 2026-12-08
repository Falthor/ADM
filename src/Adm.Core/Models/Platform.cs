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

    /// <summary>Web portal (PVWA) URL, used for emergency accounts.</summary>
    public string PvwaUrl { get; set; } = string.Empty;
}

/// <summary>Content of the IT configuration file deployed with the application.</summary>
public sealed class ItConfig
{
    public List<Platform> Platforms { get; set; } = new();

    /// <summary>Default interface language for users who keep "automatic": "fr" or "en"; empty = Windows language.</summary>
    public string DefaultLanguage { get; set; } = string.Empty;
}
