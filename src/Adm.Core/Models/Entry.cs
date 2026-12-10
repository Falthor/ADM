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

    /// <summary>Former free icon choice, read from old files and no longer written: the icon now follows the type.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Icon { get; set; }

    public string Description { get; set; } = string.Empty;

    /// <summary>Shown in Favorites (connections and folders).</summary>
    public bool IsFavorite { get; set; }

    /// <summary>Place among the favorites, set by drag and drop on the home page (null: after the others, by name).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FavoriteOrder { get; set; }
}
