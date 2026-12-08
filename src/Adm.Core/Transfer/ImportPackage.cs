using System.Text.RegularExpressions;
using Adm.Core.Models;

namespace Adm.Core.Transfer;

/// <summary>File formats ADM imports and exports.</summary>
public enum TransferFormat
{
    /// <summary>Remote Desktop Manager export (.rdm, XML).</summary>
    Rdm,

    /// <summary>Microsoft Remote Desktop files (.rdp).</summary>
    Rdp,

    /// <summary>ADM's own export (.json).</summary>
    Json,

    /// <summary>Spreadsheet (.csv).</summary>
    Csv,
}

/// <summary>What the preview says about one line.</summary>
public enum ImportState
{
    New,
    Exists,
    UnknownPlatform,
    Unsupported,
}

/// <summary>What to do with an entry that already exists in the destination.</summary>
public enum DuplicateMode
{
    Ignore,
    Replace,
    KeepBoth,
}

/// <summary>
/// One line read from a file: a folder or a session, with fresh ids. <see cref="Entry.ParentId"/>
/// points to another item of the package, or is null for the top of the import.
/// </summary>
public sealed class ImportItem
{
    public ImportItem(Entry entry)
    {
        Entry = entry;
    }

    public Entry Entry { get; }

    /// <summary>Key of the PSM server (or platform) this connection or folder uses; see <see cref="ImportPackage.PsmServers"/>.</summary>
    public string? PsmServerKey { get; set; }

    /// <summary>Why the line cannot be imported (unknown type, component other than PSM-RDP / PSM-SSH); null = importable.</summary>
    public string? Unsupported { get; set; }

    /// <summary>Type as written in the file (CyberArkPSM, RDPConfigured, SSHShell…), for the preview.</summary>
    public string SourceType { get; set; } = string.Empty;

    public bool IsSupported => Unsupported is null;

    public bool IsFolder => Entry is FolderEntry;
}

/// <summary>A PSM server as the file names it (RDM "CyberArk PSM server" entry, .rdp host, CSV platform column…).</summary>
public sealed class PsmServerRef
{
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Host { get; set; } = string.Empty;
}

/// <summary>Everything read from a file, before anything is added.</summary>
public sealed class ImportPackage
{
    public TransferFormat Format { get; set; }

    /// <summary>File name(s), for the preview.</summary>
    public string SourceName { get; set; } = string.Empty;

    /// <summary>Parents before children.</summary>
    public List<ImportItem> Items { get; } = new();

    public List<PsmServerRef> PsmServers { get; } = new();

    /// <summary>Variables carried by the file (ADM export), with their values when the sender included them.</summary>
    public List<UserVariable> Variables { get; } = new();

    /// <summary>Passwords protected by an export password (ADM export).</summary>
    public ExportProtection? Protection { get; set; }

    public int FolderCount => Items.Count(i => i.IsFolder);

    public int SessionCount => Items.Count(i => !i.IsFolder);

    public ImportItem? Find(Guid id) => Items.FirstOrDefault(i => i.Entry.Id == id);

    /// <summary>Puts parents before children (some files list children first).</summary>
    public void SortParentsFirst()
    {
        var byId = Items.ToDictionary(i => i.Entry.Id);
        int Depth(ImportItem item)
        {
            var depth = 0;
            var seen = new HashSet<Guid>();
            for (var parent = item.Entry.ParentId; parent is { } id && byId.TryGetValue(id, out var p) && seen.Add(id); parent = p.Entry.ParentId)
            {
                depth++;
            }

            return depth;
        }

        var sorted = Items.Select((item, index) => (item, index)).OrderBy(x => Depth(x.item)).ThenBy(x => x.index).Select(x => x.item).ToList();
        Items.Clear();
        Items.AddRange(sorted);
    }
}

/// <summary>User variables ($NAME$) used by entries.</summary>
public static partial class VariableScanner
{
    /// <summary>Names of the user variables used by the importable lines, without the computed ones ($NAME$, $DOMAIN_NAME$…).</summary>
    public static IReadOnlyList<string> UserVariables(IEnumerable<Entry> entries)
    {
        var names = new List<string>();
        foreach (var text in entries.SelectMany(Texts))
        {
            foreach (Match match in Token().Matches(text ?? string.Empty))
            {
                var name = match.Groups[1].Value;
                if (!Workspace.IsBuiltInName(name) && !names.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(name);
                }
            }
        }

        return names;
    }

    /// <summary>How many of <paramref name="entries"/> use <paramref name="name"/>.</summary>
    public static int UseCount(IEnumerable<Entry> entries, string name) =>
        entries.Count(e => Texts(e).Any(t => t?.Contains($"${name}$", StringComparison.OrdinalIgnoreCase) == true));

    private static IEnumerable<string?> Texts(Entry entry) => entry switch
    {
        ConnectionEntry c => new[] { c.Account, c.TargetAddress },
        RdpEntry r => new[] { r.Host, r.Credentials.UserName },
        FolderEntry f => f.CustomFields.Select(x => x.Value).Append(f.Credentials?.UserName),
        _ => Array.Empty<string?>(),
    };

    [GeneratedRegex(@"\$([A-Za-z0-9_]+)\$")]
    private static partial Regex Token();
}

/// <summary>A file the importer cannot read.</summary>
public sealed class TransferException : Exception
{
    public TransferException(string message)
        : base(message)
    {
    }
}
