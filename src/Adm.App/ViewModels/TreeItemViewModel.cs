using System.Collections.ObjectModel;
using System.Windows;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>Filter of the tree by system: Windows (RDP, PSM-RDP) or Linux (PSM-SSH).</summary>
public enum TreeSystem
{
    All,
    Windows,
    Linux,
}

/// <summary>Node of the left tree: a folder or a connection.</summary>
public sealed class TreeItemViewModel : ObservableObject
{
    private bool _isExpanded;
    private bool _isSelected;
    private bool _inSelection;
    private bool _isDropTarget;
    private bool _isRenaming;
    private bool _hasSession;
    private string _editName = string.Empty;

    private TreeItemViewModel(Entry entry, int depth, string glyphColor, string toolTip)
    {
        Entry = entry;
        Depth = depth;
        GlyphColor = glyphColor;
        ToolTip = toolTip;
    }

    public Entry Entry { get; }

    public string Name => Entry.Name;

    public bool IsFolder => Entry is FolderEntry;

    public int Depth { get; }

    /// <summary>Left padding of the row: the tree draws full-width rows and indents their content.</summary>
    public Thickness Indent => new(8 + (Depth * 16), 0, 10, 0);

    public string Glyph => EntryVisuals.Glyph(Entry);

    public string GlyphColor { get; }

    /// <summary>Colored bar in front of top-level folders.</summary>
    public string? StripeColor { get; private init; }

    public bool HasStripe => StripeColor is not null;

    /// <summary>Muted text after the name: folder type, or the domain of the server.</summary>
    public string Suffix { get; private init; } = string.Empty;

    /// <summary>Number of connections below a folder.</summary>
    public int Count { get; private set; }

    public bool HasCount => IsFolder && Count > 0;

    public bool HasProblem { get; private init; }

    /// <summary>Text color of the name (Appearance › Left panel), as its pastille shows it; null = ADM's colors.</summary>
    public string? TextColor { get; private init; }

    public bool HasTextColor => TextColor is not null;

    /// <summary>Tab color of a session entry (Appearance › Tab): small square after the name; null = none.</summary>
    public string? TabColor { get; private init; }

    public bool HasTabColor => TabColor is not null;

    /// <summary>Linux server: its CyberArk address (appID), always shown in grey after the name.</summary>
    public string Tag { get; private init; } = string.Empty;

    public bool HasTag => Tag.Length > 0;

    /// <summary>Folder holding only Linux (or only Windows) servers: "Linux" / "Windows" badge, computed; null = none.</summary>
    public string? SystemBadge { get; private set; }

    public bool HasSystemBadge => SystemBadge is not null;

    public bool IsLinuxBadge => SystemBadge == "Linux";

    /// <summary>System of a session entry; null for a folder.</summary>
    public static TreeSystem? SystemOf(Entry entry) => entry switch
    {
        ConnectionEntry { Protocol: ConnectionProtocol.Ssh } => TreeSystem.Linux,
        SessionEntry => TreeSystem.Windows,
        _ => null,
    };

    public bool IsFavorite => Entry.IsFavorite;

    public string ToolTip { get; }

    public ObservableCollection<TreeItemViewModel> Children { get; } = new();

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    /// <summary>An open session tab shows this entry: the name is bold, a click shows the session.</summary>
    public bool HasSession
    {
        get => _hasSession;
        set => Set(ref _hasSession, value);
    }

    /// <summary>Highlighted: the selected row, or one of the rows picked with Ctrl / Shift + click.</summary>
    public bool InSelection
    {
        get => _inSelection;
        set => Set(ref _inSelection, value);
    }

    /// <summary>Folder under the mouse while entries are dragged onto it.</summary>
    public bool IsDropTarget
    {
        get => _isDropTarget;
        set => Set(ref _isDropTarget, value);
    }

    /// <summary>The name is edited in place (F2 / Renommer).</summary>
    public bool IsRenaming
    {
        get => _isRenaming;
        set => Set(ref _isRenaming, value);
    }

    public string EditName
    {
        get => _editName;
        set => Set(ref _editName, value);
    }

    /// <summary>Builds the tree. With a filter, keeps matching connections and their folders, expanded.</summary>
    /// <param name="system">Only Windows or only Linux servers (and their folders); All = every entry.</param>
    public static List<TreeItemViewModel> Build(Workspace workspace, string filter, ISet<Guid> expanded, TreeSystem system = TreeSystem.All)
    {
        // Badges only make sense when both systems are present.
        var mixed = workspace.Data.Entries.Any(e => SystemOf(e) == TreeSystem.Linux) && workspace.Data.Entries.Any(e => SystemOf(e) == TreeSystem.Windows);
        return BuildLevel(workspace, null, 0, filter.Trim(), expanded, system, mixed);
    }

    private static List<TreeItemViewModel> BuildLevel(Workspace workspace, Guid? parentId, int depth, string filter, ISet<Guid> expanded, TreeSystem system, bool badges)
    {
        var result = new List<TreeItemViewModel>();
        var children = workspace.Children(parentId)
            .OrderBy(e => e is FolderEntry ? 0 : 1)
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase);

        foreach (var entry in children)
        {
            if (entry is FolderEntry folder)
            {
                var sub = BuildLevel(workspace, folder.Id, depth + 1, filter, expanded, system, badges);
                if (filter.Length > 0 && sub.Count == 0 && !Matches(folder.Name, filter))
                {
                    continue;
                }

                if (system != TreeSystem.All && sub.Count == 0)
                {
                    continue;
                }

                var platform = workspace.FindPlatform(folder.PlatformId);
                var tip = platform is null ? folder.Name : Loc.F("Tree_FolderPlatform", folder.Name, platform.Name);
                var color = string.IsNullOrWhiteSpace(folder.Color) ? EntryVisuals.FolderColor(workspace, folder.ParentId) : folder.Color;
                var node = new TreeItemViewModel(folder, depth, EntryVisuals.IconColor(folder), tip)
                {
                    _isExpanded = filter.Length > 0 || expanded.Contains(folder.Id),
                    StripeColor = depth == 0 ? ThemeManager.Adapt(color) : null,
                    Suffix = folder.FolderType == FolderType.Folder ? string.Empty : Workspace.TypeLabel(folder.FolderType),
                    TextColor = Adapted(workspace.EffectiveTextColor(folder)),
                };
                sub.ForEach(node.Children.Add);
                node.Count = sub.Sum(c => c.IsFolder ? c.Count : 1);
                if (badges)
                {
                    var systems = workspace.Descendants(folder.Id).Select(SystemOf).OfType<TreeSystem>().Distinct().ToList();
                    node.SystemBadge = systems.Count == 1 ? systems[0].ToString() : null;
                }
                result.Add(node);
            }
            else if (system != TreeSystem.All && SystemOf(entry) != system)
            {
                continue;
            }
            else if (entry is ConnectionEntry connection)
            {
                var resolved = workspace.Resolve(connection);
                if (filter.Length > 0 && !Matches(connection.Name, filter) && !Matches(resolved.TargetAddress, filter) && !Matches(resolved.Account, filter) && !connection.HasIdPrefix(filter))
                {
                    continue;
                }

                var tip = resolved.IsValid
                    ? $"{resolved.Account} @ {resolved.TargetAddress} via {resolved.Platform!.Name} ({connection.ConnectionComponent})"
                    : string.Join(Environment.NewLine, resolved.Problems);
                result.Add(new TreeItemViewModel(connection, depth, EntryVisuals.ConnectionColor(connection, resolved.IsValid), tip)
                {
                    Suffix = EntryVisuals.Domain(resolved.TargetAddress),
                    HasProblem = !resolved.IsValid,
                    Tag = resolved.AccountAddress,
                    TextColor = Adapted(workspace.EffectiveTextColor(connection)),
                    TabColor = Adapted(workspace.EffectiveTabColor(connection)),
                });
            }
            else if (entry is RdpEntry rdp)
            {
                var resolved = workspace.Resolve(rdp);
                if (filter.Length > 0 && !Matches(rdp.Name, filter) && !Matches(resolved.Host, filter) && !Matches(resolved.UserName, filter) && !rdp.HasIdPrefix(filter))
                {
                    continue;
                }

                var tip = resolved.IsValid
                    ? Loc.F("Tree_RdpTip", resolved.Host, RdpEntry.Port)
                    : string.Join(Environment.NewLine, resolved.Problems);
                result.Add(new TreeItemViewModel(rdp, depth, EntryVisuals.ConnectionColor(rdp, resolved.IsValid), tip)
                {
                    Suffix = EntryVisuals.Domain(resolved.Host),
                    HasProblem = !resolved.IsValid,
                    TextColor = Adapted(workspace.EffectiveTextColor(rdp)),
                    TabColor = Adapted(workspace.EffectiveTabColor(rdp)),
                });
            }
        }

        return result;
    }

    /// <summary>As the pastille shows it (lighter on the dark theme).</summary>
    private static string? Adapted(string? color) => color is null ? null : ThemeManager.Adapt(color);

    private static bool Matches(string? text, string filter) =>
        text?.Contains(filter, StringComparison.CurrentCultureIgnoreCase) == true;
}
