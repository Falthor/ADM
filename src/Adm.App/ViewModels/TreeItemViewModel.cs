using System.Collections.ObjectModel;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>Node of the left tree: a folder or a connection.</summary>
public sealed class TreeItemViewModel : ObservableObject
{
    private bool _isExpanded;
    private bool _isSelected;

    private TreeItemViewModel(Entry entry, string glyphBrush, string toolTip)
    {
        Entry = entry;
        GlyphBrush = glyphBrush;
        ToolTip = toolTip;
    }

    public Entry Entry { get; }

    public string Name => Entry.Name;

    public bool IsFolder => Entry is FolderEntry;

    public string Glyph => IconGlyphs.Glyph(EntryIcons.Effective(Entry));

    public string GlyphBrush { get; }

    public string ToolTip { get; }

    /// <summary>Folder variables, shown as small badges.</summary>
    public string Badge => Entry is FolderEntry { Variables.Count: > 0 } f
        ? string.Join(" ", f.Variables.Keys.Take(2).Select(k => $"${k}$")) + (f.Variables.Count > 2 ? " …" : string.Empty)
        : string.Empty;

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

    /// <summary>Builds the tree. With a filter, keeps matching connections and their folders, expanded.</summary>
    public static List<TreeItemViewModel> Build(Workspace workspace, string filter, ISet<Guid> expanded)
    {
        return BuildLevel(workspace, null, filter.Trim(), expanded);
    }

    private static List<TreeItemViewModel> BuildLevel(Workspace workspace, Guid? parentId, string filter, ISet<Guid> expanded)
    {
        var result = new List<TreeItemViewModel>();
        var children = workspace.Children(parentId)
            .OrderBy(e => e is FolderEntry ? 0 : 1)
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase);

        foreach (var entry in children)
        {
            if (entry is FolderEntry folder)
            {
                var sub = BuildLevel(workspace, folder.Id, filter, expanded);
                if (filter.Length > 0 && sub.Count == 0 && !Matches(folder.Name, filter))
                {
                    continue;
                }

                var platform = workspace.FindPlatform(folder.PlatformId);
                var tip = platform is null ? folder.Name : $"{folder.Name} – plateforme : {platform.Name}";
                var node = new TreeItemViewModel(folder, folder.Color, tip) { _isExpanded = filter.Length > 0 || expanded.Contains(folder.Id) };
                sub.ForEach(node.Children.Add);
                result.Add(node);
            }
            else if (entry is ConnectionEntry connection)
            {
                var resolved = workspace.Resolve(connection);
                if (filter.Length > 0 && !Matches(connection.Name, filter) && !Matches(resolved.TargetAddress, filter) && !Matches(resolved.Account, filter))
                {
                    continue;
                }

                var tip = resolved.IsValid
                    ? $"{resolved.Account} @ {resolved.TargetAddress} via {resolved.Platform!.Name} ({connection.EffectiveConnectionComponent})"
                    : string.Join(Environment.NewLine, resolved.Problems);
                var brush = !resolved.IsValid ? "#C50F1F" : connection.Protocol == ConnectionProtocol.Ssh ? "#107C10" : "#0F6CBD";
                result.Add(new TreeItemViewModel(connection, brush, tip));
            }
        }

        return result;
    }

    private static bool Matches(string? text, string filter) =>
        text?.Contains(filter, StringComparison.CurrentCultureIgnoreCase) == true;
}
