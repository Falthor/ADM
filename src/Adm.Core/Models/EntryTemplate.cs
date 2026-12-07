using System.Text.Json.Serialization;

namespace Adm.Core.Models;

/// <summary>
/// Pre-filled connection, like RDM templates. Users keep theirs in their data file;
/// team templates come read-only with the IT configuration.
/// </summary>
public sealed class EntryTemplate
{
    /// <summary>Placeholder for the server name in <see cref="AddressPattern"/>.</summary>
    public const string ServerPlaceholder = "<serveur>";

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>Folder proposed for new entries; null = the folder selected in the tree.</summary>
    public Guid? ParentId { get; set; }

    public string Icon { get; set; } = string.Empty;

    public ConnectionProtocol Protocol { get; set; } = ConnectionProtocol.Rdp;

    /// <summary>Platform; null = inherit from the folder.</summary>
    public string? PlatformId { get; set; }

    /// <summary>Support account; null = ask when the entry is created.</summary>
    public string? Account { get; set; }

    /// <summary>FQDN pattern, e.g. "&lt;serveur&gt;.$DOMAINE$".</summary>
    public string AddressPattern { get; set; } = ServerPlaceholder;

    public string ConnectionComponent { get; set; } = string.Empty;

    public RdpOptions Options { get; set; } = new();

    /// <summary>True for templates shipped by IT (read-only in the app).</summary>
    [JsonIgnore]
    public bool IsTeam { get; set; }

    public ConnectionEntry CreateEntry(string name, string server, string? account, Guid? parentId) => new()
    {
        Name = name,
        ParentId = parentId ?? ParentId,
        Icon = Icon,
        Protocol = Protocol,
        PlatformId = PlatformId,
        Account = Account ?? account ?? string.Empty,
        TargetAddress = string.IsNullOrWhiteSpace(AddressPattern) || !AddressPattern.Contains(ServerPlaceholder)
            ? server
            : AddressPattern.Replace(ServerPlaceholder, server),
        ConnectionComponent = ConnectionComponent,
        Options = Options.Clone(),
        TemplateId = IsTeam ? null : Id,
    };

    public static EntryTemplate FromEntry(ConnectionEntry entry, string name) => new()
    {
        Name = name,
        ParentId = entry.ParentId,
        Icon = entry.Icon,
        Protocol = entry.Protocol,
        PlatformId = entry.PlatformId,
        Account = string.IsNullOrWhiteSpace(entry.Account) ? null : entry.Account,
        AddressPattern = ServerPlaceholder,
        ConnectionComponent = entry.ConnectionComponent,
        Options = entry.Options.Clone(),
    };
}
