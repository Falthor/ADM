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
    /// <summary>Application folder (was "Customer"; the key stays for saved icons).</summary>
    public const string Customer = "customer";
    public const string Rdp = "rdp";
    public const string Psm = "psm";
    public const string Ssh = "ssh";
    public const string Emergency = "emergency";
    public const string VSphere = "vsphere";
    public const string VSphereFolder = "vspherefolder";

    public static IReadOnlyList<string> All { get; } = new[] { Folder, Domain, Site, Company, Customer, VSphereFolder, Rdp, Psm, Ssh, Emergency, VSphere };

    public static bool IsKind(string? key) => key is not null && All.Contains(key);

    public static string Kind(FolderType type) => type switch
    {
        FolderType.Domain => Domain,
        FolderType.Site => Site,
        FolderType.Company => Company,
        FolderType.Application => Customer,
        FolderType.VSphere => VSphereFolder,
        _ => Folder,
    };

    public static string Kind(Entry entry) => entry switch
    {
        FolderEntry f => Kind(f.FolderType),
        RdpEntry => Rdp,
        ConnectionEntry { Protocol: ConnectionProtocol.Ssh } => Ssh,
        ConnectionEntry { Protocol: ConnectionProtocol.VSphere } => VSphere,
        _ => Psm,
    };

    /// <summary>Color used when the entry keeps "Default".</summary>
    public static string DefaultColor(string kind) => kind switch
    {
        Rdp => AutoColors.Default(AutoColors.Rdp),
        Psm => AutoColors.Default(AutoColors.KeePass),
        Ssh => AutoColors.Default(AutoColors.Ssh),
        Emergency => AutoColors.Default(AutoColors.Emergency),
        VSphere or VSphereFolder => AutoColors.Default(AutoColors.VSphere),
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

    /// <summary>Built-in color of a method.</summary>
    public static string MethodColor(string key) => AutoColors.Default(key);

    /// <summary>Method of the entry for the "Automatique" color; null for a folder.</summary>
    public static string? AutoKey(Entry entry) =>
        entry switch
        {
            FolderEntry => null,
            ConnectionEntry { Protocol: ConnectionProtocol.Ssh } => AutoColors.Ssh,
            ConnectionEntry { Protocol: ConnectionProtocol.VSphere } => AutoColors.VSphere,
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

}
