namespace Adm.Core.Models;

/// <summary>Icon keys users can pick for folders and entries; the app maps them to glyphs.</summary>
public static class EntryIcons
{
    public const string Folder = "folder";
    public const string Windows = "windows";
    public const string Linux = "linux";
    public const string Database = "database";
    public const string Web = "web";
    public const string Shield = "shield";
    public const string Network = "network";
    public const string Storage = "storage";
    public const string Cloud = "cloud";
    public const string Star = "star";

    public static IReadOnlyList<string> All { get; } =
        new[] { Folder, Windows, Linux, Database, Web, Shield, Network, Storage, Cloud, Star };

    public static string Default(Entry entry) => entry switch
    {
        FolderEntry => Folder,
        ConnectionEntry { Protocol: ConnectionProtocol.Ssh } => Linux,
        _ => Windows,
    };

    public static string Effective(Entry entry) =>
        string.IsNullOrWhiteSpace(entry.Icon) ? Default(entry) : entry.Icon;
}
