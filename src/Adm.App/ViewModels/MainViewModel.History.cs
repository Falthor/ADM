using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>History ("Dernières connexions", rail "Récents") and favorites of the home page.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Home page or History tab filter changed.</summary>
    public void RefreshHomePage() => RefreshHome();

    /// <summary>Rail "Historique": opens the History tab (one only).</summary>
    private void OpenHistory()
    {
        if (Tabs.OfType<HistoryTabViewModel>().FirstOrDefault() is not { } tab)
        {
            tab = new HistoryTabViewModel(this);
            Tabs.Add(tab);
        }

        tab.Refresh(_workspace, Tabs.OfType<SessionTabViewModel>());
        SelectedTab = tab;
    }

    /// <summary>"Retirer de l'historique": every line of this entry.</summary>
    public void RemoveFromHistory(RecentRow row)
    {
        if (_workspace.Data.RemoveHistory(row.Item.EntryId) > 0)
        {
            SaveQuietly();
            RefreshHome();
        }
    }

    /// <summary>"Vider l'historique", after confirmation. Lines of open sessions are kept.</summary>
    public void ClearHistory()
    {
        if (_workspace.Data.History.Count == 0 || !_dialogs.Confirm(Loc.T("History_ClearConfirm")))
        {
            return;
        }

        var open = Tabs.OfType<SessionTabViewModel>().Select(s => s.History).Where(h => h is not null).ToHashSet();
        _workspace.Data.History.RemoveAll(h => !open.Contains(h));
        SaveQuietly();
        RefreshHome();
    }

    /// <summary>"Ajouter aux favoris" / "Retirer des favoris" from a history line.</summary>
    public void ToggleFavorite(Guid entryId)
    {
        if (_workspace.Find(entryId) is { } entry)
        {
            entry.IsFavorite = !entry.IsFavorite;
            SaveAndRefresh(SelectedItem?.Entry.Id);
        }
    }

    public bool IsFavorite(Guid entryId) => _workspace.Find(entryId)?.IsFavorite == true;

    /// <summary>Favorite card dropped on another one: takes its place.</summary>
    public void MoveFavorite(Guid moved, Guid target)
    {
        _workspace.Data.MoveFavorite(moved, target);
        SaveAndRefresh(SelectedItem?.Entry.Id);
    }

    /// <summary>
    /// Right-click on a favorite (home page or rail "Favoris"): the entry becomes the selection,
    /// without changing the left pane, so the tree menu acts on it.
    /// </summary>
    public bool SelectForMenu(Guid id)
    {
        if (_workspace.Find(id) is not { } entry)
        {
            return false;
        }

        if (IsFiltering)
        {
            _filter = string.Empty;
            OnPropertyChanged(nameof(Filter));
            OnPropertyChanged(nameof(IsFiltering));
        }

        foreach (var folder in _workspace.Ancestors(entry.ParentId))
        {
            _expanded.Add(folder.Id);
        }

        RebuildTree(id);
        if (Find(Tree, id) is not { } item)
        {
            return false;
        }

        SelectedItem = item;
        return true;
    }
}
