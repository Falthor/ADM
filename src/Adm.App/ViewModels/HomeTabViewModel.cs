using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>Home page: favorites, last connections, PSM platforms, incomplete entries, shortcuts.</summary>
public sealed class HomeTabViewModel : TabViewModel
{
    private string _summary = string.Empty;
    private IReadOnlyList<EntryRow> _favorites = Array.Empty<EntryRow>();
    private IReadOnlyList<RecentRow> _recents = Array.Empty<RecentRow>();
    private IReadOnlyList<PlatformRow> _platforms = Array.Empty<PlatformRow>();
    private IReadOnlyList<ShortcutRow> _shortcuts = Array.Empty<ShortcutRow>();
    private string _incompleteTitle = string.Empty;
    private string _incompleteText = string.Empty;
    private EntryRow? _firstIncomplete;

    public HomeTabViewModel(MainViewModel main)
    {
        Main = main;
    }

    public MainViewModel Main { get; }

    public override string Title => Loc.T("Home_Title");

    public override string Glyph => "";

    public override string GlyphColor => ThemeManager.IsDark ? "#C8C8C8" : "#424242";

    public string Greeting => Loc.F("Home_Greeting", UserIdentity.DisplayName);

    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public IReadOnlyList<EntryRow> Favorites
    {
        get => _favorites;
        private set
        {
            Set(ref _favorites, value);
            OnPropertyChanged(nameof(HasFavorites));
        }
    }

    public bool HasFavorites => Favorites.Count > 0;

    public IReadOnlyList<RecentRow> Recents
    {
        get => _recents;
        private set
        {
            Set(ref _recents, value);
            OnPropertyChanged(nameof(HasRecents));
        }
    }

    public bool HasRecents => Recents.Count > 0;

    private int _recentFilter;

    /// <summary>"Dernières connexions" filter: 0 today, 1 last 7 days, 2 all. Set by the view, which refreshes the page.</summary>
    public int RecentFilter
    {
        get => _recentFilter;
        set
        {
            if (Set(ref _recentFilter, value))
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
        get => RecentFilter == 0;
        set
        {
            if (value)
            {
                RecentFilter = 0;
            }
        }
    }

    public bool FilterWeek
    {
        get => RecentFilter == 1;
        set
        {
            if (value)
            {
                RecentFilter = 1;
            }
        }
    }

    public bool FilterAll
    {
        get => RecentFilter == 2;
        set
        {
            if (value)
            {
                RecentFilter = 2;
            }
        }
    }

    private static DateTimeOffset? SinceOf(int filter) => filter switch
    {
        0 => new DateTimeOffset(DateTime.Today),
        1 => new DateTimeOffset(DateTime.Today.AddDays(-6)),
        _ => null,
    };

    public IReadOnlyList<PlatformRow> Platforms
    {
        get => _platforms;
        private set => Set(ref _platforms, value);
    }

    public IReadOnlyList<ShortcutRow> Shortcuts
    {
        get => _shortcuts;
        private set => Set(ref _shortcuts, value);
    }

    public string IncompleteTitle
    {
        get => _incompleteTitle;
        private set => Set(ref _incompleteTitle, value);
    }

    public string IncompleteText
    {
        get => _incompleteText;
        private set => Set(ref _incompleteText, value);
    }

    public bool HasIncomplete => _firstIncomplete is not null;

    /// <summary>Entry opened by "Fix".</summary>
    public EntryRow? FirstIncomplete
    {
        get => _firstIncomplete;
        private set
        {
            Set(ref _firstIncomplete, value);
            OnPropertyChanged(nameof(HasIncomplete));
        }
    }

    public void Refresh(Workspace workspace, UserSettings settings, IEnumerable<SessionTabViewModel> sessions)
    {
        var connections = workspace.Data.Entries.OfType<SessionEntry>().ToList();
        var open = sessions.ToList();
        Favorites = workspace.Data.OrderedFavorites()
            .Select(c => EntryRow.From(workspace, c))
            .ToList();
        Summary = Loc.F("Home_Summary", open.Count, Favorites.Count, connections.Count);

        var openHistory = open.Select(s => s.History).Where(h => h is not null).ToHashSet();
        Recents = workspace.Data.LatestHistory(SinceOf(RecentFilter)).Take(10).Select(h => RecentRow.From(workspace, h, openHistory.Contains(h))).ToList();

        Platforms = workspace.Platforms.Where(p => p.Enabled)
            .Select(p => new PlatformRow(p.Name, settings.LoginModeOf(p.Id)))
            .ToList();

        var incomplete = connections
            .Select(c => (Entry: c, Problems: workspace.ProblemsOf(c)))
            .Where(x => x.Problems.Count > 0)
            .OrderBy(x => x.Entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        FirstIncomplete = incomplete.Count == 0 ? null : EntryRow.From(workspace, incomplete[0].Entry);
        IncompleteTitle = incomplete.Count == 1 ? Loc.T("Home_IncompleteOne") : Loc.F("Home_IncompleteMany", incomplete.Count);
        IncompleteText = incomplete.Count == 0 ? string.Empty : $"{incomplete[0].Entry.Name} : {incomplete[0].Problems[0]}";

        Shortcuts = new[] { ShortcutAction.QuickConnect, ShortcutAction.AddEntry, ShortcutAction.QuickSearch, ShortcutAction.CloseTab }
            .Select(a => new ShortcutRow(Adm.Core.Models.Shortcuts.Label(a), Adm.Core.Models.Shortcuts.Effective(settings, a)))
            .Where(r => r.Gesture.Length > 0)
            .ToList();
        OnPropertyChanged(nameof(GlyphColor));
    }

    /// <summary>Green: KeePass entry linked. Blue: login typed by hand. Orange: to choose.</summary>
    public sealed record PlatformRow(string Name, PsmLoginMode Mode)
    {
        public string State => Mode switch
        {
            PsmLoginMode.KeePass => Loc.T("Home_PlatformLinked"),
            PsmLoginMode.KeePassList => Loc.T("Home_PlatformList"),
            PsmLoginMode.Manual => Loc.T("Home_PlatformManual"),
            PsmLoginMode.Pvwa => Loc.T("Home_PlatformPvwa"),
            PsmLoginMode.Keeper => Loc.T("Home_PlatformKeeper"),
            _ => Loc.T("Home_PlatformToConfigure"),
        };

        public string StateColor => Mode switch
        {
            PsmLoginMode.KeePass or PsmLoginMode.KeePassList => ThemeManager.IsDark ? "#6CCB5F" : "#107C10",
            PsmLoginMode.Manual => ThemeManager.IsDark ? "#60CDFF" : "#0F6CBD",
            PsmLoginMode.Pvwa => ThemeManager.IsDark ? "#C69CFF" : "#7A3EC8",
            PsmLoginMode.Keeper => ThemeManager.IsDark ? "#F2C94C" : "#A07800",
            _ => ThemeManager.IsDark ? "#FCB34B" : "#B4530A",
        };
    }

    public sealed record ShortcutRow(string Label, string Gesture);
}

/// <summary>A connection as shown on cards and in the Favorites and Recent lists.</summary>
public sealed record EntryRow(Entry Entry, string Name, string Address, string Path, string Platform, string Glyph, string GlyphColor, string StripeColor, bool IsValid)
{
    public static EntryRow From(Workspace workspace, Entry item)
    {
        if (item is not SessionEntry entry)
        {
            var folder = (FolderEntry)item;
            return new EntryRow(
                folder,
                folder.Name,
                string.Empty,
                EntryVisuals.Path(workspace, folder.ParentId),
                Workspace.TypeLabel(folder.FolderType),
                EntryVisuals.Glyph(folder),
                EntryVisuals.IconColor(folder),
                ThemeManager.Adapt(EntryVisuals.FolderColor(workspace, folder.Id)),
                true);
        }

        var valid = workspace.ProblemsOf(entry).Count == 0;
        var platform = entry switch
        {
            ConnectionEntry { Protocol: ConnectionProtocol.Ssh or ConnectionProtocol.VSphere } c => $"{workspace.EffectivePlatform(c)?.Name} · {c.ConnectionComponent}",
            ConnectionEntry c => workspace.EffectivePlatform(c)?.Name ?? string.Empty,
            _ => Loc.T("EntryType_RdpShort"),
        };
        return new EntryRow(
            entry,
            entry.Name,
            workspace.AddressOf(entry),
            EntryVisuals.Path(workspace, entry.ParentId),
            platform,
            EntryVisuals.Glyph(entry),
            EntryVisuals.ConnectionColor(entry, valid),
            ThemeManager.Adapt(EntryVisuals.FolderColor(workspace, entry.ParentId)),
            valid);
    }
}

/// <summary>One line of "last connections".</summary>
public sealed record RecentRow(HistoryItem Item, SessionEntry? Entry, string Name, string Account, string When, string Duration, string Glyph, string GlyphColor)
{
    /// <summary>Result dot: green ended normally, red failed, blue still open.</summary>
    public string ResultColor { get; init; } = "#6CCB5F";

    public string ResultTip { get; init; } = string.Empty;

    public static RecentRow From(Workspace workspace, HistoryItem item, bool isOpen)
    {
        var entry = workspace.Find(item.EntryId) as SessionEntry;
        var duration = isOpen ? Loc.T("Home_InProgress") : item.Failed ? "—" : item.Duration is { } d ? Format(d) : string.Empty;
        string color, tip;
        if (isOpen)
        {
            color = ThemeManager.IsDark ? "#60CDFF" : "#0F6CBD";
            tip = Loc.T("History_Open");
        }
        else if (item.Failed)
        {
            color = ThemeManager.IsDark ? "#FF6B6B" : "#C42B1C";
            tip = Loc.T("History_Failed");
        }
        else
        {
            color = ThemeManager.IsDark ? "#6CCB5F" : "#107C10";
            tip = Loc.T("History_Ok");
        }

        return new RecentRow(
            item,
            entry,
            entry?.Name ?? item.Name,
            item.Account,
            FormatWhen(item.Started.ToLocalTime()),
            duration,
            entry is null ? "" : EntryVisuals.Glyph(entry),
            entry is null ? "#8A8A8A" : EntryVisuals.ConnectionColor(entry, true))
        {
            ResultColor = color,
            ResultTip = tip,
        };
    }

    private static string FormatWhen(DateTimeOffset time)
    {
        var today = DateTime.Today;
        var culture = Loc.Culture;
        return time.Date == today ? time.ToString("t", culture)
            : time.Date == today.AddDays(-1) ? Loc.F("Home_Yesterday", time.ToString("t", culture))
            : time.Date > today.AddDays(-7) ? time.ToString("ddd t", culture)
            : time.ToString("d", culture);
    }

    private static string Format(TimeSpan d) =>
        d.TotalMinutes < 1 ? Loc.T("Home_LessThanMinute")
        : d.TotalHours < 1 ? Loc.F("Home_Minutes", (int)d.TotalMinutes)
        : Loc.F("Home_Hours", (int)d.TotalHours, d.Minutes.ToString("00"));
}
