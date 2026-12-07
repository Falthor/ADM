using System.Collections.ObjectModel;
using Adm.Core;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>Node of the left tree: either a folder or an entry.</summary>
public sealed class TreeItemViewModel : ObservableObject
{
    private bool _isExpanded = true;

    private TreeItemViewModel(string name, string folderPath, Entry? entry)
    {
        Name = name;
        FolderPath = folderPath;
        Entry = entry;
    }

    public string Name { get; }

    /// <summary>Folder of this node (for an entry, the folder that contains it).</summary>
    public string FolderPath { get; }

    public Entry? Entry { get; }

    public bool IsFolder => Entry is null;

    public string Glyph => Entry switch
    {
        null => "",                                                    // folder
        PsmServerEntry => "",                                          // shield / vault
        PsmConnectionEntry { Protocol: ConnectionProtocol.Ssh } => "", // command prompt
        _ => "",                                                       // monitor
    };

    public string Subtitle => Entry switch
    {
        PsmConnectionEntry c => $"{c.TargetAccount} @ {c.TargetAddress}",
        PsmServerEntry s => s.Host,
        _ => string.Empty,
    };

    public ObservableCollection<TreeItemViewModel> Children { get; } = new();

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    public static IEnumerable<TreeItemViewModel> FromFolder(FolderNode node)
    {
        foreach (var folder in node.Folders)
        {
            var vm = new TreeItemViewModel(folder.Name, folder.Path, null);
            foreach (var child in FromFolder(folder))
            {
                vm.Children.Add(child);
            }

            yield return vm;
        }

        foreach (var entry in node.Entries)
        {
            yield return new TreeItemViewModel(entry.Name, entry.Folder, entry);
        }
    }
}
