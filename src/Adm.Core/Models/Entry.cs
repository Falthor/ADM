using System.Text.Json.Serialization;

namespace Adm.Core.Models;

/// <summary>Base class for every node of the user's tree: folders and connections.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(FolderEntry), "folder")]
[JsonDerivedType(typeof(ConnectionEntry), "connection")]
[JsonDerivedType(typeof(RdpEntry), "rdp")]
public abstract class Entry
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>Containing folder; null = root.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>Icon key from <see cref="EntryIcons"/>; empty = default for the type.</summary>
    public string Icon { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;
}
