using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>
/// Several rows of the tree selected with Ctrl / Shift + click: connect them all, move them
/// (menu or drag and drop), delete, copy and paste them. Edit, Rename and the other one-entry
/// actions are off while several rows are selected.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly HashSet<Guid> _selection = new();
    private HashSet<Guid>? _restoreSelection;
    private bool _extendingSelection;
    private List<Guid> _copiedIds = new();

    /// <summary>More than one row is selected.</summary>
    public bool IsMultiSelection => _selection.Count > 1;

    /// <summary>"Se connecter", or "Se connecter aux 3 sessions" for a multiple selection.</summary>
    public string ConnectMenuLabel => IsMultiSelection
        ? Loc.F("Menu_ConnectAll", SelectedEntries.OfType<SessionEntry>().Count())
        : Loc.T("Menu_Connect");

    /// <summary>The selected entries, in tree order; one entry when a single row is selected.</summary>
    internal IReadOnlyList<Entry> SelectedEntries
    {
        get
        {
            if (!IsMultiSelection)
            {
                return SelectedItem is { } item ? new[] { item.Entry } : Array.Empty<Entry>();
            }

            return VisibleRows().Where(r => _selection.Contains(r.Entry.Id)).Select(r => r.Entry).ToList();
        }
    }

    /// <summary>The selected entries without those already inside a selected folder (they move with it).</summary>
    private IReadOnlyList<Entry> TopSelectedEntries() => TopOnly(SelectedEntries);

    private IReadOnlyList<Entry> TopOnly(IEnumerable<Entry> entries)
    {
        var list = entries.ToList();
        var ids = list.Select(e => e.Id).ToHashSet();
        return list.Where(e => !_workspace.Ancestors(e.ParentId).Any(a => ids.Contains(a.Id))).ToList();
    }

    /// <summary>Plain click: this row only.</summary>
    public void SelectOnly(TreeItemViewModel item)
    {
        _selection.Clear();
        _selection.Add(item.Entry.Id);
        SetAnchor(item);
        ApplySelectionMarks();
    }

    /// <summary>Ctrl + click: adds or removes the row (the last row always stays).</summary>
    public void ToggleInSelection(TreeItemViewModel item)
    {
        if (_selection.Count == 0 && SelectedItem is { } anchor)
        {
            _selection.Add(anchor.Entry.Id);
        }

        if (_selection.Contains(item.Entry.Id))
        {
            if (_selection.Count == 1)
            {
                return;
            }

            _selection.Remove(item.Entry.Id);
            if (ReferenceEquals(SelectedItem, item) && FindRow(_selection.First()) is { } other)
            {
                SetAnchor(other);
            }
        }
        else
        {
            _selection.Add(item.Entry.Id);
            SetAnchor(item);
        }

        ApplySelectionMarks();
    }

    /// <summary>Shift + click: every visible row between the selected row and this one.</summary>
    public void SelectRangeTo(TreeItemViewModel item)
    {
        var rows = VisibleRows();
        var from = SelectedItem is { } anchor ? rows.IndexOf(anchor) : -1;
        var to = rows.IndexOf(item);
        if (from < 0 || to < 0)
        {
            SelectOnly(item);
            return;
        }

        _selection.Clear();
        foreach (var row in rows.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1))
        {
            _selection.Add(row.Entry.Id);
        }

        ApplySelectionMarks();
    }

    public bool IsInSelection(TreeItemViewModel item) => _selection.Contains(item.Entry.Id) || ReferenceEquals(item, SelectedItem);

    /// <summary>Moves the tree's own selection (focus, scrolling) without resetting the multiple selection.</summary>
    private void SetAnchor(TreeItemViewModel item)
    {
        _extendingSelection = true;
        try
        {
            item.IsSelected = true;
            SelectedItem = item;
        }
        finally
        {
            _extendingSelection = false;
        }
    }

    /// <summary>Called when the tree's own selection changes (click, arrows, rebuild).</summary>
    private void OnAnchorChanged(TreeItemViewModel? value)
    {
        if (_extendingSelection)
        {
            return;
        }

        _selection.Clear();
        if (value is not null)
        {
            if (_restoreSelection is { } restore && restore.Contains(value.Entry.Id))
            {
                // After a move or a paste of several rows, they stay selected.
                _selection.UnionWith(restore.Where(id => FindRow(id) is not null));
            }

            _selection.Add(value.Entry.Id);
        }

        _restoreSelection = null;
        ApplySelectionMarks();
    }

    private void ApplySelectionMarks()
    {
        foreach (var row in AllRows(Tree))
        {
            row.InSelection = _selection.Contains(row.Entry.Id);
        }

        OnPropertyChanged(nameof(IsMultiSelection));
        OnPropertyChanged(nameof(ConnectMenuLabel));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private TreeItemViewModel? FindRow(Guid id) => Find(Tree, id);

    /// <summary>Rows as shown, top to bottom (children of collapsed folders are skipped).</summary>
    private List<TreeItemViewModel> VisibleRows()
    {
        var result = new List<TreeItemViewModel>();
        void Walk(IEnumerable<TreeItemViewModel> items)
        {
            foreach (var item in items)
            {
                result.Add(item);
                if (item.IsExpanded)
                {
                    Walk(item.Children);
                }
            }
        }

        Walk(Tree);
        return result;
    }

    private static IEnumerable<TreeItemViewModel> AllRows(IEnumerable<TreeItemViewModel> items)
    {
        foreach (var item in items)
        {
            yield return item;
            foreach (var child in AllRows(item.Children))
            {
                yield return child;
            }
        }
    }

    // ---- Actions on the selection ----

    /// <summary>Opens every selected session, one after the other.</summary>
    private async Task ConnectSelectionAsync()
    {
        foreach (var session in SelectedEntries.OfType<SessionEntry>().ToList())
        {
            if (OpenSessionOf(session.Id) is { } open && IsMultiSelection)
            {
                SelectedTab = open;
                continue;
            }

            await ConnectAsync(session);
        }
    }

    private bool CanConnectSelection() => !IsBusy && SelectedEntries.Any(e => e is SessionEntry);

    /// <summary>"Déplacer…": the folder window, then every selected row moves there.</summary>
    private void MoveSelection()
    {
        var entries = TopSelectedEntries();
        if (entries.Count == 0 || _dialogs.ChooseFolder(_workspace, entries) is not { } target)
        {
            return;
        }

        MoveEntries(entries, target.FolderId, confirmContents: false);
    }

    /// <summary>
    /// Moves entries under a folder (null = root). With <paramref name="confirmContents"/>
    /// (drag and drop), moving a folder that holds entries asks first.
    /// </summary>
    internal bool MoveEntries(IReadOnlyList<Entry> entries, Guid? targetId, bool confirmContents)
    {
        var moving = TopOnly(entries).Where(e => e.ParentId != targetId).ToList();
        if (moving.Count == 0)
        {
            return false;
        }

        if (moving.Any(e => targetId is { } t && _workspace.IsSelfOrDescendant(t, e)))
        {
            _dialogs.ShowError(Loc.T("Move_IntoItself"));
            return false;
        }

        var targetName = targetId is { } id && _workspace.Find(id) is { } folder ? folder.Name : Loc.T("Common_Root");
        if (confirmContents)
        {
            var contents = moving.OfType<FolderEntry>().Sum(f => _workspace.Descendants(f.Id).Count);
            if (contents > 0)
            {
                var message = moving.Count == 1
                    ? Loc.F("Move_ConfirmFolder", moving[0].Name, contents, targetName)
                    : Loc.F("Move_ConfirmMany", moving.Count, contents, targetName);
                if (!_dialogs.Confirm(message))
                {
                    return false;
                }
            }
        }

        foreach (var entry in moving)
        {
            _workspace.Move(entry, targetId);
        }

        if (targetId is { } parent)
        {
            _expanded.Add(parent);
        }

        _restoreSelection = moving.Select(e => e.Id).ToHashSet();
        SaveAndRefresh(moving[0].Id);
        Status = moving.Count == 1 ? Loc.F("Move_Done", moving[0].Name, targetName) : Loc.F("Move_DoneMany", moving.Count, targetName);
        return true;
    }

    /// <summary>True when the entries can be dropped on this folder (null = root).</summary>
    internal bool CanDrop(IReadOnlyList<Entry> entries, Guid? targetId) =>
        entries.Count > 0
        && entries.Any(e => e.ParentId != targetId)
        && !entries.Any(e => targetId is { } t && _workspace.IsSelfOrDescendant(t, e));

    internal IReadOnlyList<Entry> EntriesByIds(IEnumerable<Guid> ids) =>
        ids.Select(id => _workspace.Find(id)).OfType<Entry>().ToList();

    private void DeleteSelection()
    {
        var entries = TopSelectedEntries();
        if (entries.Count == 0)
        {
            return;
        }

        string message;
        if (entries.Count == 1)
        {
            var entry = entries[0];
            message = entry is FolderEntry && _workspace.Children(entry.Id).Any()
                ? Loc.F("Main_DeleteFolder", entry.Name)
                : Loc.F("Main_DeleteEntry", entry.Name);
        }
        else
        {
            message = Loc.F("Main_DeleteMany", entries.Count);
        }

        if (_dialogs.Confirm(message))
        {
            foreach (var entry in entries)
            {
                _workspace.Remove(entry);
            }

            SaveAndRefresh();
        }
    }

    private void CopySelection()
    {
        var entries = TopSelectedEntries();
        if (entries.Count == 0)
        {
            return;
        }

        _copiedIds = entries.Select(e => e.Id).ToList();
        Status = entries.Count == 1
            ? Loc.F("Clipboard_EntryCopied", entries[0].Name)
            : Loc.F("Clipboard_EntriesCopied", entries.Count);
    }

    private bool CanPaste() => _copiedIds.Any(id => _workspace.Find(id) is not null);

    /// <summary>Ctrl+V: copies of the copied rows (folders with their contents) in the current folder.</summary>
    private void PasteSelection()
    {
        var sources = EntriesByIds(_copiedIds);
        if (sources.Count == 0)
        {
            return;
        }

        var parent = CurrentFolderId;
        if (parent is { } p)
        {
            _expanded.Add(p);
        }

        var copies = sources.Select(source => _workspace.Paste(source, parent)).ToList();
        _restoreSelection = copies.Select(c => c.Id).ToHashSet();
        SaveAndRefresh(copies[0].Id);
    }

    // ---- Rename in place ----

    /// <summary>F2 / "Renommer": the name becomes editable in the tree.</summary>
    private void BeginRename()
    {
        if (IsMultiSelection || SelectedItem is not { } item)
        {
            return;
        }

        item.EditName = item.Entry.Name;
        item.IsRenaming = true;
    }

    /// <summary>Enter or leaving the field saves the name; Escape (<paramref name="save"/> false) keeps the old one.</summary>
    public void EndRename(TreeItemViewModel item, bool save)
    {
        if (!item.IsRenaming)
        {
            return;
        }

        item.IsRenaming = false;
        var name = item.EditName.Trim();
        if (!save || name.Length == 0 || name == item.Entry.Name || _workspace.Find(item.Entry.Id) is not { } entry)
        {
            return;
        }

        entry.Name = name;
        SaveAndRefresh(entry.Id);
    }
}
