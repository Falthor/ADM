using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>
/// "Historique" tab (rail button): every connection made, newest first, with a search on the
/// name or account and a date filter. Same right-click as "Dernières connexions".
/// </summary>
public sealed class HistoryTabViewModel : TabViewModel
{
    private string _search = string.Empty;
    private int _filter = 2;
    private IReadOnlyList<RecentRow> _rows = Array.Empty<RecentRow>();
    private string _countText = string.Empty;

    public HistoryTabViewModel(MainViewModel main)
    {
        Main = main;
    }

    public MainViewModel Main { get; }

    public override string Title => Loc.T("History_Title");

    public override string Glyph => "";

    public override string GlyphColor => ThemeManager.IsDark ? "#C8C8C8" : "#424242";

    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value))
            {
                Main.RefreshHomePage();
            }
        }
    }

    /// <summary>0 today, 1 last 7 days, 2 all.</summary>
    public int Filter
    {
        get => _filter;
        set
        {
            if (Set(ref _filter, value))
            {
                OnPropertyChanged(nameof(FilterToday));
                OnPropertyChanged(nameof(FilterWeek));
                OnPropertyChanged(nameof(FilterAll));
                Main.RefreshHomePage();
            }
        }
    }

    public bool FilterToday
    {
        get => Filter == 0;
        set
        {
            if (value)
            {
                Filter = 0;
            }
        }
    }

    public bool FilterWeek
    {
        get => Filter == 1;
        set
        {
            if (value)
            {
                Filter = 1;
            }
        }
    }

    public bool FilterAll
    {
        get => Filter == 2;
        set
        {
            if (value)
            {
                Filter = 2;
            }
        }
    }

    public IReadOnlyList<RecentRow> Rows
    {
        get => _rows;
        private set
        {
            Set(ref _rows, value);
            OnPropertyChanged(nameof(HasRows));
        }
    }

    public bool HasRows => Rows.Count > 0;

    public string CountText
    {
        get => _countText;
        private set => Set(ref _countText, value);
    }

    public void Refresh(Workspace workspace, IEnumerable<SessionTabViewModel> sessions)
    {
        var open = sessions.Select(s => s.History).Where(h => h is not null).ToHashSet();
        DateTimeOffset? since = Filter switch
        {
            0 => new DateTimeOffset(DateTime.Today),
            1 => new DateTimeOffset(DateTime.Today.AddDays(-6)),
            _ => null,
        };
        var search = Search.Trim();
        Rows = workspace.Data.History
            .Where(h => since is null || h.Started >= since)
            .Select(h => RecentRow.From(workspace, h, open.Contains(h)))
            .Where(r => search.Length == 0
                || r.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || r.Account.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
        CountText = Loc.F("History_Count", Rows.Count);
    }
}
