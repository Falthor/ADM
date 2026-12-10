using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Adm.Core.KeePass;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>
/// "Choisis l'entrée KeePass": the open databases as a tree (groups as folders, entries with
/// their login), with search, expand/collapse all and refresh. The plugin never sends passwords.
/// </summary>
public partial class KeePassPickerDialog : Window
{
    private readonly Func<Task<KeePassTree?>> _reload;
    private readonly HashSet<string> _expanded = new(StringComparer.Ordinal);
    private KeePassTree _tree;

    /// <param name="reload">Reads the tree again from KeePass ("Actualiser"); null keeps the current one.</param>
    /// <param name="keeper">Records of the Keeper vault (same tree: folders, then records).</param>
    public KeePassPickerDialog(KeePassTree tree, string platformName, string kdbxPath, Func<Task<KeePassTree?>> reload, string? selectedUuid = null, bool keeper = false)
    {
        InitializeComponent();
        if (keeper)
        {
            Title = Loc.T("Keeper_PickTitle");
            HeaderText.Text = Loc.T("Keeper_PickHeader");
            EmptyText.Text = Loc.T("Keeper_PickEmpty");
            SearchHint.Text = Loc.T("Keeper_PickSearch");
        }

        _tree = tree;
        _reload = reload;
        SubtitleText.Text = string.IsNullOrEmpty(platformName)
            ? Path.GetFileName(kdbxPath)
            : Loc.F("KpPick_For", platformName, Path.GetFileName(kdbxPath));

        // Databases open, and the way to the current entry.
        foreach (var database in tree.Databases)
        {
            _expanded.Add(database.Id);
        }

        var current = selectedUuid is null ? null : tree.Entries.FirstOrDefault(e => string.Equals(e.Uuid, selectedUuid, StringComparison.OrdinalIgnoreCase));
        if (current is not null)
        {
            var byId = tree.Groups.ToDictionary(g => g.Id, StringComparer.Ordinal);
            for (var id = current.GroupId; byId.TryGetValue(id, out var group); id = group.ParentId)
            {
                _expanded.Add(group.Id);
            }
        }

        Rebuild(current?.Uuid);
        Loaded += (_, _) => SearchBox.Focus();
    }

    /// <summary>The chosen entry: its UUID and its path ("Groupe\Titre").</summary>
    public KeePassEntryRef? Selected { get; private set; }

    private void Rebuild(string? selectUuid = null)
    {
        var filter = SearchBox.Text.Trim();
        var rows = new List<Row>();
        foreach (var database in _tree.Databases.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            AddGroup(database, 0, filter, rows);
        }

        RowList.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var toSelect = rows.FirstOrDefault(r => r.Entry is not null && string.Equals(r.Entry.Uuid, selectUuid, StringComparison.OrdinalIgnoreCase));
        if (toSelect is not null)
        {
            RowList.SelectedItem = toSelect;
            RowList.ScrollIntoView(toSelect);
        }
    }

    /// <summary>Adds a group and, when open (or searching), what it holds. False when nothing in it matches the search.</summary>
    private bool AddGroup(KeePassGroupInfo group, int depth, string filter, List<Row> rows)
    {
        var searching = filter.Length > 0;
        var groupMatches = searching && group.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase);
        var children = new List<Row>();
        foreach (var child in _tree.ChildGroups(group.Id))
        {
            AddGroup(child, depth + 1, groupMatches ? string.Empty : filter, children);
        }

        foreach (var entry in _tree.EntriesOf(group.Id))
        {
            if (!searching || groupMatches
                || entry.Title.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
                || entry.UserName.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            {
                children.Add(Row.ForEntry(entry, depth + 1));
            }
        }

        if (searching && !groupMatches && children.Count == 0)
        {
            return false;
        }

        var hasChildren = searching ? children.Count > 0 : _tree.ChildGroups(group.Id).Any() || _tree.EntriesOf(group.Id).Any();
        var expanded = searching || _expanded.Contains(group.Id);
        rows.Add(Row.ForGroup(group, depth, hasChildren, expanded));
        if (expanded)
        {
            rows.AddRange(children);
        }

        return true;
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => Rebuild((RowList.SelectedItem as Row)?.Entry?.Uuid);

    private void OnChevron(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Row { Group: { } group } } && SearchBox.Text.Trim().Length == 0)
        {
            Toggle(group.Id);
        }
    }

    private void Toggle(string groupId)
    {
        if (!_expanded.Remove(groupId))
        {
            _expanded.Add(groupId);
        }

        Rebuild((RowList.SelectedItem as Row)?.Entry?.Uuid);
    }

    private void OnExpandAll(object sender, RoutedEventArgs e)
    {
        foreach (var group in _tree.Groups)
        {
            _expanded.Add(group.Id);
        }

        Rebuild((RowList.SelectedItem as Row)?.Entry?.Uuid);
    }

    private void OnCollapseAll(object sender, RoutedEventArgs e)
    {
        _expanded.Clear();
        foreach (var database in _tree.Databases)
        {
            _expanded.Add(database.Id);
        }

        Rebuild();
    }

    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        IsEnabled = false;
        try
        {
            if (await _reload() is { } tree)
            {
                _tree = tree;
                Rebuild((RowList.SelectedItem as Row)?.Entry?.Uuid);
            }
        }
        finally
        {
            IsEnabled = true;
            Activate();
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ChooseButton.IsEnabled = RowList.SelectedItem is Row { Entry: not null };

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (RowList.SelectedItem is Row { Entry: not null })
        {
            OnOk(sender, e);
        }
        else if (RowList.SelectedItem is Row { Group: { } group } && SearchBox.Text.Trim().Length == 0)
        {
            Toggle(group.Id);
        }
    }

    /// <summary>Right/Left open and close a group, like a tree.</summary>
    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (RowList.SelectedItem is Row { Group: { } group, HasChildren: true } row && SearchBox.Text.Trim().Length == 0
            && ((e.Key == Key.Right && !row.IsExpanded) || (e.Key == Key.Left && row.IsExpanded)))
        {
            Toggle(group.Id);
            RowList.SelectedItem = (RowList.ItemsSource as List<Row>)?.FirstOrDefault(r => r.Group?.Id == group.Id);
            e.Handled = true;
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (RowList.SelectedItem is not Row { Entry: { } entry })
        {
            return;
        }

        Selected = new KeePassEntryRef(entry.Uuid, _tree.PathOf(entry)) { UserName = entry.UserName };
        DialogResult = true;
    }

    /// <summary>One line of the tree: a database, a group or an entry.</summary>
    private sealed class Row
    {
        public KeePassGroupInfo? Group { get; private init; }

        public KeePassEntryInfo? Entry { get; private init; }

        public string Name { get; private init; } = string.Empty;

        public string UserName { get; private init; } = string.Empty;

        public bool HasChildren { get; private init; }

        public bool IsExpanded { get; private init; }

        private bool IsDatabase { get; init; }

        public Thickness Indent { get; private init; }

        public FontWeight Weight => IsDatabase ? FontWeights.SemiBold : FontWeights.Normal;

        public string Chevron => IsExpanded ? "" : "";

        public Visibility ChevronVisibility => HasChildren ? Visibility.Visible : Visibility.Hidden;

        public Visibility DatabaseIconVisibility => IsDatabase ? Visibility.Visible : Visibility.Collapsed;

        public Visibility GroupIconVisibility => Group is not null && !IsDatabase ? Visibility.Visible : Visibility.Collapsed;

        public Visibility EntryIconVisibility => Entry is not null ? Visibility.Visible : Visibility.Collapsed;

        public static Row ForGroup(KeePassGroupInfo group, int depth, bool hasChildren, bool expanded) => new()
        {
            Group = group,
            Name = group.Name,
            HasChildren = hasChildren,
            IsExpanded = expanded,
            IsDatabase = group.ParentId.Length == 0,
            Indent = new Thickness(depth * 20, 0, 0, 0),
        };

        public static Row ForEntry(KeePassEntryInfo entry, int depth) => new()
        {
            Entry = entry,
            Name = entry.Title,
            UserName = entry.UserName,
            Indent = new Thickness(depth * 20, 0, 0, 0),
        };
    }
}
