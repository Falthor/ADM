namespace Adm.Core.Models;

/// <summary>
/// A folder. Holds variables visible to everything below it, and optionally a
/// CyberArk platform that its connections inherit unless they choose another one.
/// </summary>
public sealed class FolderEntry : Entry
{
    /// <summary>Folder color as #RRGGBB.</summary>
    public string Color { get; set; } = "#0F6CBD";

    /// <summary>Optional platform inherited by connections set to "inherit".</summary>
    public string? PlatformId { get; set; }

    /// <summary>Variables used as $NAME$ in connections below. Names without the $ signs.</summary>
    public Dictionary<string, string> Variables
    {
        get => _variables;
        set => _variables = new Dictionary<string, string>(value ?? new(), StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> _variables = new(StringComparer.OrdinalIgnoreCase);
}
