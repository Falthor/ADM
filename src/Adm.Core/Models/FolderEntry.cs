using System.Text.Json.Serialization;

namespace Adm.Core.Models;

/// <summary>
/// A folder, with color and icon, and optionally a CyberArk platform that its
/// connections inherit unless they choose another one.
/// </summary>
public sealed class FolderEntry : Entry
{
    /// <summary>Folder color as #RRGGBB.</summary>
    public string Color { get; set; } = "#0F6CBD";

    /// <summary>Optional platform inherited by connections set to "inherit".</summary>
    public string? PlatformId { get; set; }

    /// <summary>
    /// Folder variables from earlier test builds. Moved to <see cref="DataFile.Variables"/>
    /// when the file is loaded, never written back.
    /// </summary>
    [JsonPropertyName("variables")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? LegacyVariables { get; set; }
}
