using System.Text.Json.Serialization;

namespace Adm.Core.Models;

/// <summary>Base class for every entry stored in the user's data file.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(PsmServerEntry), "psmServer")]
[JsonDerivedType(typeof(PsmConnectionEntry), "psmConnection")]
public abstract class Entry
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>Folder path, segments separated by '\' (same convention as RDM groups). Empty = root.</summary>
    public string Folder { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;
}
