using System.Windows;
using System.Windows.Input;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>"Déplacer…": folder tree with "Racine" first; the entry's own folder is preselected, a folder cannot go inside itself.</summary>
public partial class MoveDialog : Window
{
    public MoveDialog(Workspace workspace, IReadOnlyList<Entry> entries)
    {
        InitializeComponent();
        Title = Loc.T("Move_Title");
        HeaderText.Text = entries.Count == 1 ? Loc.F("Move_Header", entries[0].Name) : Loc.F("Move_HeaderMany", entries.Count);
        var rows = new List<Row> { new(null, Loc.T("Common_Root"), EntryIcons.Folder, ThemeManager.Adapt(EntryIcons.DefaultColor(EntryIcons.Folder)), new Thickness(4, 0, 0, 0)) };
        Add(workspace, null, 1, entries.Select(e => e.Id).ToHashSet(), rows);
        FolderList.ItemsSource = rows;
        FolderList.SelectedItem = rows.FirstOrDefault(r => r.Id == entries[0].ParentId) ?? rows[0];
        Loaded += (_, _) =>
        {
            FolderList.ScrollIntoView(FolderList.SelectedItem);
            FolderList.Focus();
        };
    }

    /// <summary>Chosen folder; null = root.</summary>
    public Guid? FolderId { get; private set; }

    private static void Add(Workspace workspace, Guid? parentId, int depth, ISet<Guid> moved, List<Row> rows)
    {
        foreach (var folder in workspace.Children(parentId).OfType<FolderEntry>())
        {
            if (moved.Contains(folder.Id))
            {
                continue; // a folder is never moved into itself or below
            }

            rows.Add(new Row(folder.Id, folder.Name, EntryIcons.Kind(folder), EntryVisuals.IconColor(folder), new Thickness(4 + depth * 18, 0, 0, 0)));
            Add(workspace, folder.Id, depth + 1, moved, rows);
        }
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e) => OnOk(sender, e);

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (FolderList.SelectedItem is Row row)
        {
            FolderId = row.Id;
            DialogResult = true;
        }
    }

    private sealed record Row(Guid? Id, string Name, string Kind, string Color, Thickness Indent);
}
