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

    /// <summary>
    /// True when <paramref name="text"/> is this entry's ID or its start (8 characters at least),
    /// as the journal shows it (entry=…): quick search and tree filter find an entry by its ID.
    /// </summary>
    public bool HasIdPrefix(string? text)
    {
        var t = (text ?? string.Empty).Trim();
        if (t.StartsWith("entry=", StringComparison.OrdinalIgnoreCase) || t.StartsWith("entry ", StringComparison.OrdinalIgnoreCase))
        {
            t = t[6..].Trim();
        }

        return t.Length >= 8
            && (Id.ToString("D").StartsWith(t, StringComparison.OrdinalIgnoreCase) || Id.ToString("N").StartsWith(t, StringComparison.OrdinalIgnoreCase));
    }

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

    /// <summary>Appearance › Left panel › Text color: color of the name in the tree.</summary>
    public ColorMode TextColorMode { get; set; } = ColorMode.Automatic;

    /// <summary>"#RRGGBB" used when <see cref="TextColorMode"/> is Custom.</summary>
    public string TextColor { get; set; } = string.Empty;

    /// <summary>Appearance › Tab › Tab color: color of the session tab and of the frame around the session.</summary>
    public ColorMode TabColorMode { get; set; } = ColorMode.Automatic;

    /// <summary>"#RRGGBB" used when <see cref="TabColorMode"/> is Custom.</summary>
    public string TabColor { get; set; } = string.Empty;
}

/// <summary>Text color / Tab color of an entry or folder.</summary>
public enum ColorMode
{
    /// <summary>ADM's own colors (text) or nothing (tab); the color can't be changed.</summary>
    Automatic,

    Custom,

    /// <summary>The setting of the folder just above (at the root: Automatic).</summary>
    Inherited,
}
