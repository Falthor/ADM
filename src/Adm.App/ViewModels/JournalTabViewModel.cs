using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>A day of the journal in the day picker.</summary>
public sealed record JournalDay(DateTime Day, string Label);

/// <summary>A choice of the category list ("Toutes" = empty).</summary>
public sealed record JournalCategory(string Value, string Label);

/// <summary>One line of the Journal tab.</summary>
public sealed class JournalRow
{
    public JournalRow(LogRecord record, string? entryName)
    {
        Record = record;
        EntryName = entryName ?? string.Empty;
    }

    public LogRecord Record { get; }

    public string Time => Record.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    public string Level => AdmLog.LevelText(Record.Level);

    public bool IsError => Record.Level == AdmLogLevel.Error;

    public bool IsWarn => Record.Level == AdmLogLevel.Warn;

    public bool IsDebug => Record.Level == AdmLogLevel.Debug;

    public string Category => Record.Category;

    public string Message => Record.Message;

    public bool HasEntry => Record.EntryId is not null;

    /// <summary>"entry 1a2b3c4d".</summary>
    public string EntryShort => Record.EntryId is { } id ? "entry " + id.ToString("D")[..8] : string.Empty;

    /// <summary>Name of the entry, on screen only (never in the file).</summary>
    public string EntryName { get; }

    public bool HasEntryName => EntryName.Length > 0;

    public bool HasSession => Record.SessionId is not null;

    public string SessionShort => Record.SessionId is { } id ? "session " + id.ToString("D")[..8] : string.Empty;

    public bool HasDetail => Record.Detail.Length > 0;

    public string Detail => Record.Detail;

    public bool FromPlugin => Record.Source != "adm";
}

/// <summary>
/// "Journal" tab: the lines of one day (ADM and KeePass plugin), filtered by level, category, text
/// or ID; today's lines arrive live. Opened from Paramètres › Journal and from the right-click
/// "Voir dans le journal" of an entry (filtered on it).
/// </summary>
public sealed class JournalTabViewModel : TabViewModel
{
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _timer;
    private List<LogRecord> _records = new();
    private IReadOnlyList<JournalRow> _rows = Array.Empty<JournalRow>();
    private JournalDay _day;
    private JournalCategory _category;
    private string _search = string.Empty;
    private bool _showError = true;
    private bool _showWarn = true;
    private bool _showInfo = true;
    private bool _showDebug = true;
    private Guid? _entryFilter;
    private Guid? _sessionFilter;
    private JournalRow? _selected;
    private long _loadedLength = -1;
    private string _status = string.Empty;

    public JournalTabViewModel(MainViewModel main)
    {
        _main = main;
        Categories = new[] { new JournalCategory(string.Empty, Loc.T("Journal_AllCategories")) }
            .Concat(LogCategory.All.Select(c => new JournalCategory(c, c)))
            .ToList();
        _category = Categories[0];
        Days = BuildDays();
        _day = Days[0];
        GoToEntryCommand = new RelayCommand(p => GoToEntry(p as JournalRow ?? Selected), p => (p as JournalRow ?? Selected)?.HasEntry == true);
        FilterSessionCommand = new RelayCommand(p => FilterSession(p as JournalRow ?? Selected), p => (p as JournalRow ?? Selected)?.HasSession == true);
        FilterEntryCommand = new RelayCommand(p => FilterEntry((p as JournalRow ?? Selected)?.Record.EntryId), p => (p as JournalRow ?? Selected)?.HasEntry == true);
        ClearFilterCommand = new RelayCommand(_ => ClearIdFilter());
        CopyLineCommand = new RelayCommand(p => Copy(new[] { p as JournalRow ?? Selected }), p => (p as JournalRow ?? Selected) is not null);
        CopyRowsCommand = new RelayCommand(p => Copy((p as System.Collections.IList)?.OfType<JournalRow>() ?? Rows));
        OpenFolderCommand = new RelayCommand(_ => OpenFolder());
        ExportCommand = new RelayCommand(_ => Export());
        RefreshCommand = new RelayCommand(_ => Reload(force: true));
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => Tail();
        Reload(force: true);
        _timer.Start();
    }

    public override string Title => Loc.T("Journal_Title");

    public override string Glyph => "";

    public override string GlyphColor => ThemeManager.IsDark ? "#C8C8C8" : "#424242";

    public IReadOnlyList<JournalDay> Days { get; private set; }

    public JournalDay Day
    {
        get => _day;
        set
        {
            if (value is not null && Set(ref _day, value))
            {
                Reload(force: true);
            }
        }
    }

    public bool IsToday => _day.Day.Date == DateTime.Today;

    public IReadOnlyList<JournalCategory> Categories { get; }

    public JournalCategory Category
    {
        get => _category;
        set
        {
            if (value is not null && Set(ref _category, value))
            {
                Filter();
            }
        }
    }

    /// <summary>Text or ID (even its first 8 characters).</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value ?? string.Empty))
            {
                Filter();
            }
        }
    }

    public bool ShowError
    {
        get => _showError;
        set
        {
            if (Set(ref _showError, value))
            {
                Filter();
            }
        }
    }

    public bool ShowWarn
    {
        get => _showWarn;
        set
        {
            if (Set(ref _showWarn, value))
            {
                Filter();
            }
        }
    }

    public bool ShowInfo
    {
        get => _showInfo;
        set
        {
            if (Set(ref _showInfo, value))
            {
                Filter();
            }
        }
    }

    public bool ShowDebug
    {
        get => _showDebug;
        set
        {
            if (Set(ref _showDebug, value))
            {
                Filter();
            }
        }
    }

    public string ErrorCount => Loc.F("Journal_Errors", Count(AdmLogLevel.Error));

    public string WarnCount => Loc.F("Journal_Warnings", Count(AdmLogLevel.Warn));

    public string InfoCount => Loc.F("Journal_Infos", Count(AdmLogLevel.Info));

    public string DebugCount => Loc.F("Journal_Debugs", Count(AdmLogLevel.Debug));

    private int Count(AdmLogLevel level) => _records.Count(r => r.Level == level);

    public IReadOnlyList<JournalRow> Rows
    {
        get => _rows;
        private set
        {
            Set(ref _rows, value);
            OnPropertyChanged(nameof(HasRows));
            OnPropertyChanged(nameof(CountText));
        }
    }

    public bool HasRows => _rows.Count > 0;

    public string CountText => Loc.F("Journal_Count", _rows.Count, _records.Count);

    public JournalRow? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                OnPropertyChanged(nameof(HasSelected));
                OnPropertyChanged(nameof(SelectedSessionLabel));
            }
        }
    }

    public bool HasSelected => _selected is not null;

    public string SelectedSessionLabel => _selected?.HasSession == true ? Loc.F("Journal_WholeSession", _selected.SessionShort) : string.Empty;

    /// <summary>"Filtré sur l'entrée …" or "… la session …"; empty when no ID filter.</summary>
    public string IdFilterText =>
        _sessionFilter is { } s ? Loc.F("Journal_FilterSession", s.ToString("D")[..8])
        : _entryFilter is { } e ? Loc.F("Journal_FilterEntry", NameOf(e) is { Length: > 0 } name ? $"{name} ({e.ToString("D")[..8]})" : e.ToString("D")[..8])
        : string.Empty;

    public bool HasIdFilter => _entryFilter is not null || _sessionFilter is not null;

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string LiveText => IsToday ? Loc.T("Journal_Live") : string.Empty;

    public RelayCommand GoToEntryCommand { get; }

    public RelayCommand FilterSessionCommand { get; }

    public RelayCommand FilterEntryCommand { get; }

    public RelayCommand ClearFilterCommand { get; }

    public RelayCommand CopyLineCommand { get; }

    public RelayCommand CopyRowsCommand { get; }

    public RelayCommand OpenFolderCommand { get; }

    public RelayCommand ExportCommand { get; }

    public RelayCommand RefreshCommand { get; }

    /// <summary>"Voir dans le journal": today's lines of this entry.</summary>
    public void FilterEntry(Guid? entry)
    {
        _sessionFilter = null;
        _entryFilter = entry;
        RaiseIdFilter();
        Filter();
    }

    public void Stop() => _timer.Stop();

    private static IReadOnlyList<JournalDay> BuildDays()
    {
        var days = AdmLog.Days().ToList();
        if (!days.Contains(DateTime.Today))
        {
            days.Insert(0, DateTime.Today);
        }

        return days.Select(d => new JournalDay(d, d == DateTime.Today ? Loc.T("Journal_Today")
            : d == DateTime.Today.AddDays(-1) ? Loc.T("Journal_Yesterday")
            : d.ToString("dddd d MMMM", CultureInfo.CurrentUICulture))).ToList();
    }

    private void Reload(bool force)
    {
        if (force)
        {
            var current = _day.Day;
            Days = BuildDays();
            OnPropertyChanged(nameof(Days));
            _day = Days.FirstOrDefault(d => d.Day == current) ?? Days[0];
            OnPropertyChanged(nameof(Day));
            OnPropertyChanged(nameof(IsToday));
            OnPropertyChanged(nameof(LiveText));
        }

        _records = LogReader.ReadDay(_day.Day);
        _loadedLength = LengthOf(_day.Day);
        OnPropertyChanged(nameof(ErrorCount));
        OnPropertyChanged(nameof(WarnCount));
        OnPropertyChanged(nameof(InfoCount));
        OnPropertyChanged(nameof(DebugCount));
        Filter();
    }

    private static long LengthOf(DateTime day)
    {
        long total = 0;
        foreach (var file in new[] { AdmLog.FileOf(day), AdmLog.PluginFileOf(day) })
        {
            try
            {
                var info = new FileInfo(file);
                total += info.Exists ? info.Length : 0;
            }
            catch (Exception)
            {
                // Unreadable: counted as empty.
            }
        }

        return total;
    }

    /// <summary>Today: new lines appear by themselves (checked every 2 s, only when the files grew).</summary>
    private void Tail()
    {
        if (IsClosed || !IsToday)
        {
            return;
        }

        AdmLog.Flush();
        if (LengthOf(_day.Day) != _loadedLength)
        {
            var selected = _selected?.Record;
            Reload(force: false);
            if (selected is not null)
            {
                Selected = _rows.FirstOrDefault(r => r.Record.Raw == selected.Raw);
            }
        }
    }

    /// <summary>Set when the tab closes: the live reading stops.</summary>
    public bool IsClosed { get; set; }

    private void Filter()
    {
        var search = _search.Trim();
        var workspace = _main.CurrentWorkspace;
        Rows = _records
            .Where(r => r.Level switch
            {
                AdmLogLevel.Error => _showError,
                AdmLogLevel.Warn => _showWarn,
                AdmLogLevel.Info => _showInfo,
                _ => _showDebug,
            })
            .Where(r => _category.Value.Length == 0 || string.Equals(r.Category, _category.Value, StringComparison.OrdinalIgnoreCase))
            .Where(r => _entryFilter is null || r.EntryId == _entryFilter)
            .Where(r => _sessionFilter is null || r.SessionId == _sessionFilter)
            .Where(r => search.Length == 0 || r.Matches(search) || (r.EntryId is { } id && NameOf(id) is { Length: > 0 } name && name.Contains(search, StringComparison.CurrentCultureIgnoreCase)))
            .Reverse()
            .Select(r => new JournalRow(r, r.EntryId is { } id ? NameOf(id) : null))
            .ToList();
        Status = string.Empty;
    }

    private string? NameOf(Guid id) => _main.CurrentWorkspace.Find(id)?.Name;

    private void GoToEntry(JournalRow? row)
    {
        if (row?.Record.EntryId is not { } id)
        {
            return;
        }

        if (_main.CurrentWorkspace.Find(id) is null)
        {
            Status = Loc.T("Journal_EntryGone");
            return;
        }

        _main.RevealEntry(id);
    }

    private void FilterSession(JournalRow? row)
    {
        if (row?.Record.SessionId is not { } id)
        {
            return;
        }

        _entryFilter = null;
        _sessionFilter = id;
        RaiseIdFilter();
        Filter();
    }

    private void ClearIdFilter()
    {
        _entryFilter = null;
        _sessionFilter = null;
        RaiseIdFilter();
        Filter();
    }

    private void RaiseIdFilter()
    {
        OnPropertyChanged(nameof(IdFilterText));
        OnPropertyChanged(nameof(HasIdFilter));
    }

    private void Copy(IEnumerable<JournalRow?> rows)
    {
        var text = string.Join(Environment.NewLine, rows.Where(r => r is not null).Select(r => r!.Record.Raw));
        if (text.Length == 0)
        {
            return;
        }

        try
        {
            Clipboard.SetText(text);
            Status = Loc.T("Journal_Copied");
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            Status = Loc.T("Journal_ClipboardBusy");
        }
    }

    public static void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(AdmLog.Folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + AdmLog.Folder + "\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            AdmLog.Warn(LogCategory.App, "Dossier du journal impossible à ouvrir.", ex);
        }
    }

    private void Export()
    {
        var name = $"ADM-journal-{_day.Day:yyyy-MM-dd}.zip";
        if (_main.Dialogs.SaveFile($"{Loc.T("Journal_ZipFilter")} (*.zip)|*.zip", name) is not { } path)
        {
            return;
        }

        try
        {
            LogReader.ExportForSupport(_day.Day, path, _main.DiagnosticsText(forSupport: true));
            AdmLog.Info(LogCategory.App, $"Journal du {_day.Day:yyyy-MM-dd} exporté pour le support.");
            Status = Loc.F("Journal_Exported", path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AdmLog.Error(LogCategory.App, "Export du journal pour le support impossible.", ex);
            _main.Dialogs.ShowError(Loc.F("Journal_ExportError", ex.Message));
        }
    }
}
