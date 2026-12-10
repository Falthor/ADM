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
    public const string Ssh = "ssh";
    public const string Emergency = "emergency";

    public static IReadOnlyList<string> All { get; } = new[] { Folder, Domain, Site, Company, Customer, Rdp, Psm, Ssh, Emergency };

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
        ConnectionEntry { Protocol: ConnectionProtocol.Ssh } => Ssh,
        _ => Psm,
    };

    /// <summary>Color used when the entry keeps "Default".</summary>
    public static string DefaultColor(string kind) => kind switch
    {
        Rdp => AutoColors.Default(AutoColors.Rdp),
        Psm => AutoColors.Default(AutoColors.KeePass),
        Ssh => AutoColors.Default(AutoColors.Ssh),
        Emergency => AutoColors.Default(AutoColors.Emergency),
        _ => "#B8860B",
    };

    /// <summary>Chosen color, empty = default.</summary>
    public static string ColorOf(Entry entry) => entry switch
    {
        FolderEntry f => f.Color,
        SessionEntry s => s.IconColor,
        _ => string.Empty,
    };

    /// <summary>Method of an entry for the "Automatique" color (<see cref="AutoColors"/>); set by the app.</summary>
    public static Func<Entry, string?>? AutoKeyResolver { get; set; }

    /// <summary>Color of a method (user's choice or built-in); set by the app.</summary>
    public static Func<string, string>? AutoColorResolver { get; set; }

    /// <summary>Color of a method, as set in Settings &gt; Appearance.</summary>
    public static string MethodColor(string key) => AutoColorResolver?.Invoke(key) ?? AutoColors.Default(key);

    /// <summary>Method of the entry for the "Automatique" color; null for a folder.</summary>
    public static string? AutoKey(Entry entry) =>
        entry switch
        {
            FolderEntry => null,
            ConnectionEntry { Protocol: ConnectionProtocol.Ssh } => AutoColors.Ssh,
            _ => AutoKeyResolver?.Invoke(entry) ?? (entry is RdpEntry ? AutoColors.Rdp : AutoColors.KeePass),
        };

    /// <summary>"Automatique" color of the entry: its method's color, the type's color for a folder.</summary>
    public static string AutoColor(Entry entry) =>
        AutoKey(entry) is { } key ? MethodColor(key) : DefaultColor(Kind(entry));

    /// <summary>Color actually drawn (raw value, before theme adaptation).</summary>
    public static string EffectiveColor(Entry entry) =>
        ColorOf(entry) is { Length: > 0 } color ? color : AutoColor(entry);

    /// <summary>The 11 colors of RDM. The empty key is "Automatique" (the method's or the type's color).</summary>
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

    /// <summary>Colors that a method can take in Settings &gt; Appearance: the default blue ("Sky") and the 10 named colors.</summary>
    public static IReadOnlyList<(string Key, string Name)> MethodPalette { get; } =
        new[] { ("#2B88D8", "Sky") }.Concat(Colors.Skip(1)).ToList();

    /// <summary>Name key of a color ("Purple"), or null when it is not one of the palette.</summary>
    public static string? ColorName(string color) =>
        MethodPalette.FirstOrDefault(c => string.Equals(c.Key, color, StringComparison.OrdinalIgnoreCase)).Name;
}
