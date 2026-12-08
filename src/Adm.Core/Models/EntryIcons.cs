namespace Adm.Core.Models;

/// <summary>
/// Icons follow the type, as in RDM: one per folder type and one per entry type.
/// Only the color can be chosen, among <see cref="Colors"/>.
/// </summary>
public static class EntryIcons
{
    public const string Folder = "folder";
    public const string Domain = "domain";
    public const string Site = "site";
    public const string Company = "company";
    public const string Customer = "customer";
    public const string Rdp = "rdp";
    public const string Psm = "psm";
    public const string Emergency = "emergency";

    public static IReadOnlyList<string> All { get; } = new[] { Folder, Domain, Site, Company, Customer, Rdp, Psm, Emergency };

    public static bool IsKind(string? key) => key is not null && All.Contains(key);

    public static string Kind(FolderType type) => type switch
    {
        FolderType.Domain => Domain,
        FolderType.Site => Site,
        FolderType.Company => Company,
        FolderType.Customer => Customer,
        _ => Folder,
    };

    public static string Kind(Entry entry) => entry switch
    {
        FolderEntry f => Kind(f.FolderType),
        RdpEntry => Rdp,
        _ => Psm,
    };

    /// <summary>Color used when the entry keeps "Default".</summary>
    public static string DefaultColor(string kind) => kind switch
    {
        Rdp => "#038387",
        Psm => "#2B88D8",
        Emergency => "#CA5010",
        _ => "#E8B04B",
    };

    /// <summary>Chosen color, empty = default.</summary>
    public static string ColorOf(Entry entry) => entry switch
    {
        FolderEntry f => f.Color,
        SessionEntry s => s.IconColor,
        _ => string.Empty,
    };

    /// <summary>Color actually drawn (raw value, before theme adaptation).</summary>
    public static string EffectiveColor(Entry entry) =>
        ColorOf(entry) is { Length: > 0 } color ? color : DefaultColor(Kind(entry));

    /// <summary>The 11 colors of RDM. The empty key is "Default" (the type's own color).</summary>
    public static IReadOnlyList<(string Key, string Name)> Colors { get; } = new[]
    {
        ("", "Default"),
        ("#0F6CBD", "Blue"),
        ("#107C41", "Forest"),
        ("#6BB700", "Green"),
        ("#7A7574", "Grey"),
        ("#F7630C", "Orange"),
        ("#C239B3", "Purple"),
        ("#D13438", "Red"),
        ("#4F2AD8", "Royal"),
        ("#F2C200", "Yellow"),
        ("#111111", "Black"),
    };
}
