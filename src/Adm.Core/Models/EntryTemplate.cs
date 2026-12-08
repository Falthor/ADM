using System.Text.Json.Serialization;

namespace Adm.Core.Models;

/// <summary>
/// Pre-filled connection, like RDM templates, kept in the user's data file.
/// </summary>
public sealed class EntryTemplate
{
    /// <summary>Placeholder for the server name in <see cref="AddressPattern"/>.</summary>
    public const string ServerPlaceholder = "<serveur>";

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>Folder proposed for new entries; null = the folder selected in the tree.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>Former free icon choice, no longer written.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Icon { get; set; }

    /// <summary>Icon color given to new entries; empty = default.</summary>
    public string IconColor { get; set; } = string.Empty;

    public ConnectionProtocol Protocol { get; set; } = ConnectionProtocol.Rdp;

    /// <summary>Platform; null = inherit from the folder.</summary>
    public string? PlatformId { get; set; }

    /// <summary>Support account; null = ask when the entry is created.</summary>
    public string? Account { get; set; }

    /// <summary>FQDN pattern, e.g. "&lt;serveur&gt;.$DOMAINE$".</summary>
    public string AddressPattern { get; set; } = ServerPlaceholder;

    [JsonIgnore]
    public string ConnectionComponent => ConnectionComponents.For(Protocol);

    /// <summary>RDP options given to new entries; null = they inherit their folder's settings.</summary>
    public RdpOptions? Options { get; set; }

    public ConnectionEntry CreateEntry(string name, string server, string? account, Guid? parentId) => new()
    {
        Name = name,
        ParentId = parentId ?? ParentId,
        IconColor = IconColor,
        Protocol = Protocol,
        PlatformId = PlatformId,
        Account = Account ?? account ?? string.Empty,
        TargetAddress = string.IsNullOrWhiteSpace(AddressPattern) || !AddressPattern.Contains(ServerPlaceholder)
            ? server
            : AddressPattern.Replace(ServerPlaceholder, server),
        Options = Options?.Clone(),
        TemplateId = Id,
    };

    public static EntryTemplate FromEntry(ConnectionEntry entry, string name) => new()
    {
        Name = name,
        ParentId = entry.ParentId,
        IconColor = entry.IconColor,
        Protocol = entry.Protocol,
        PlatformId = entry.PlatformId,
        Account = string.IsNullOrWhiteSpace(entry.Account) ? null : entry.Account,
        AddressPattern = ServerPlaceholder,
        Options = entry.Options?.Clone(),
    };
}
