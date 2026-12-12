using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Adm.Core.Models;
using Adm.Core.Transfer;

namespace Adm.App.ViewModels;

/// <summary>A format tile of the Import / Export tabs (.rdm, .rdp, .json, .csv).</summary>
public sealed class FormatTile : ObservableObject
{
    private bool _isSelected;

    public FormatTile(TransferFormat format, string extension, string color, string title)
    {
        Format = format;
        Extension = extension;
        Color = color;
        Title = title;
    }

    public TransferFormat Format { get; }

    public string Extension { get; }

    public string Color { get; }

    public string Title { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}

/// <summary>A folder in the destination / scope lists, "Production › Windows".</summary>
public sealed record TransferFolder(Guid? Id, string Label)
{
    public override string ToString() => Label;

    public static List<TransferFolder> From(Workspace workspace, bool withRoot)
    {
        var list = new List<TransferFolder>();
        if (withRoot)
        {
            list.Add(new TransferFolder(null, Loc.T("Import_Root")));
        }

        void Add(Guid? parent, int depth)
        {
            foreach (var folder in workspace.Children(parent).OfType<FolderEntry>().OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                list.Add(new TransferFolder(folder.Id, string.Join(" › ", workspace.Ancestors(folder.Id).Reverse().Select(f => f.Name))));
                Add(folder.Id, depth + 1);
            }
        }

        Add(null, 0);
        return list;
    }
}

public static class FormatTiles
{
    /// <summary>Badge colors follow the theme: light value on a light theme, dark value on a dark one.</summary>
    public static List<FormatTile> Create(bool export)
    {
        static string Pick(string light, string dark) => ThemeManager.IsDark ? dark : light;
        return new()
        {
            new(TransferFormat.Rdm, ".rdm", Pick("#CA5010", "#F7A26B"), Loc.T("Transfer_RdmTitle")),
            new(TransferFormat.Rdp, ".rdp", Pick("#038387", "#4CC2C4"), Loc.T(export ? "Transfer_RdpTitleExport" : "Transfer_RdpTitle")),
            new(TransferFormat.Json, ".json", Pick("#0F6CBD", "#60CDFF"), Loc.T("Transfer_JsonTitle")),
            new(TransferFormat.Csv, ".csv", Pick("#107C10", "#6CCB5F"), Loc.T("Transfer_CsvTitle")),
        };
    }
}

/// <summary>One line of the import preview.</summary>
public sealed class ImportRow : ObservableObject
{
    private readonly ImportTabViewModel _owner;
    private bool _isChecked = true;
    private ImportState _state;

    public ImportRow(ImportTabViewModel owner, ImportItem item, int depth, string host, string platform)
    {
        _owner = owner;
        Item = item;
        Depth = depth;
        Host = host;
        _platform = platform;
        _isChecked = item.IsSupported;
    }

    private string _platform;

    public ImportItem Item { get; }

    public int Depth { get; }

    public System.Windows.Thickness Indent => new(Depth * 18, 0, 0, 0);

    public string Name => Item.Entry.Name;

    public string Glyph => EntryVisuals.Glyph(Item.Entry);

    public string GlyphColor => Item.Entry is FolderEntry ? ThemeManager.Adapt("#B8860B") : EntryVisuals.IconColor(Item.Entry);

    public string TypeLabel => Item.Entry switch
    {
        FolderEntry => Loc.T("Import_TypeFolder"),
        _ when !Item.IsSupported => Item.SourceType,
        _ when Item.IsCredential => Loc.T("Import_TypeCredential"),
        ConnectionEntry => "PSM",
        _ => "RDP",
    };

    public ImportKind Kind => Item.Kind;

    /// <summary>Colored badge: "PSM ancien shell", "PSM", "RDP direct", "Identifiants", "Non pris en charge".</summary>
    public string KindLabel => IsFolder ? string.Empty : ImportKinds.Label(Kind);

    public System.Windows.Media.Brush KindFg => ImportKinds.Colors(Kind).Fg;

    public System.Windows.Media.Brush KindBg => ImportKinds.Colors(Kind).Bg;

    public bool HasKind => !IsFolder;

    /// <summary>What the line becomes ("→ entrée PSM · login PSM : Équipe AD – admin").</summary>
    public string Detail
    {
        get => _detail;
        set => Set(ref _detail, value);
    }

    private string _detail = string.Empty;

    public string Host { get; }

    public string Platform
    {
        get => _platform;
        set => Set(ref _platform, value);
    }

    public bool IsEnabled => Item.IsSupported;

    public bool IsFolder => Item.IsFolder;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (!IsEnabled || !Set(ref _isChecked, value))
            {
                return;
            }

            _owner.OnRowChecked(this);
        }
    }

    /// <summary>Set without telling the owner (folder ticking its children).</summary>
    public void SetChecked(bool value)
    {
        if (IsEnabled && _isChecked != value)
        {
            _isChecked = value;
            OnPropertyChanged(nameof(IsChecked));
        }
    }

    public ImportState State
    {
        get => _state;
        set
        {
            if (Set(ref _state, value))
            {
                OnPropertyChanged(nameof(StateLabel));
                OnPropertyChanged(nameof(StateKind));
                OnPropertyChanged(nameof(ToolTip));
            }
        }
    }

    /// <summary>"New", "Exists", "Unknown", "Unsupported" or "" (folders): drives the pill color.</summary>
    public string StateKind => IsFolder ? string.Empty : State.ToString();

    public string StateLabel => IsFolder ? string.Empty : State switch
    {
        ImportState.Exists => Loc.T("Import_StateExists"),
        ImportState.UnknownPlatform => Loc.T("Import_StateUnknown"),
        ImportState.Unsupported => Loc.T("Import_StateUnsupported"),
        _ => Loc.T("Import_StateNew"),
    };

    public string? ToolTip => Item.Unsupported ?? (Detail.Length > 0 ? Detail : null);
}

/// <summary>Labels and colors of the import kinds (badges and filter chips).</summary>
public static class ImportKinds
{
    public static IReadOnlyList<ImportKind> Filterable { get; } = new[]
    {
        ImportKind.LegacyPsm, ImportKind.Psm, ImportKind.VSphere, ImportKind.RdpDirect, ImportKind.Credential, ImportKind.Unsupported,
    };

    public static string Label(ImportKind kind) => kind switch
    {
        ImportKind.LegacyPsm => Loc.T("Import_KindLegacyPsm"),
        ImportKind.Psm => "PSM",
        ImportKind.VSphere => "vSphere",
        ImportKind.RdpDirect => Loc.T("Import_KindRdpDirect"),
        ImportKind.Credential => Loc.T("Import_KindCredential"),
        ImportKind.Unsupported => Loc.T("Import_KindUnsupported"),
        _ => Loc.T("Import_TypeFolder"),
    };

    public static (System.Windows.Media.Brush Fg, System.Windows.Media.Brush Bg) Colors(ImportKind kind)
    {
        var dark = ThemeManager.IsDark;
        var (fg, bg) = kind switch
        {
            ImportKind.LegacyPsm => dark ? ("#FCB34B", "#46371F") : ("#9A4A00", "#FCE6CC"),
            ImportKind.Psm => dark ? ("#60CDFF", "#1F3A4D") : ("#0F5A9E", "#D6E8F8"),
            ImportKind.VSphere => dark ? ("#5FD3CB", "#1E3B39") : ("#1D7A73", "#D5F1EE"),
            ImportKind.RdpDirect => dark ? ("#6CCB5F", "#2E3F2B") : ("#0E6A0E", "#D9F0D6"),
            ImportKind.Credential => dark ? ("#C69CFF", "#352A45") : ("#6B2FB8", "#EFE4FB"),
            _ => dark ? ("#C8C8C8", "#3A3A3A") : ("#5C5C5C", "#E8E8E8"),
        };
        return (Frozen(fg), Frozen(bg));
    }

    private static System.Windows.Media.Brush Frozen(string hex)
    {
        var brush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}

/// <summary>A filter chip above the preview: "Tous 128", "PSM ancien shell 41"…</summary>
public sealed class ImportFilter : ObservableObject
{
    private bool _isSelected;
    private int _count;

    public ImportFilter(ImportKind? kind)
    {
        Kind = kind;
    }

    /// <summary>Null = "Tous".</summary>
    public ImportKind? Kind { get; }

    public string Label => Kind is { } k ? ImportKinds.Label(k) : Loc.T("Import_FilterAll");

    public System.Windows.Media.Brush Fg => Kind is { } k ? ImportKinds.Colors(k).Fg : System.Windows.Application.Current?.TryFindResource("Text") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Gray;

    public System.Windows.Media.Brush Bg => Kind is { } k ? ImportKinds.Colors(k).Bg : System.Windows.Media.Brushes.Transparent;

    public int Count
    {
        get => _count;
        set => Set(ref _count, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}

/// <summary>A .kdbx named by the KeePass credentials of the file, and what it becomes here.</summary>
public sealed class ImportDatabase : ObservableObject
{
    private readonly Action _changed;
    private string _path;

    public ImportDatabase(string filePath, int uses, Action changed)
    {
        FilePath = filePath;
        _path = filePath;
        Uses = uses;
        _changed = changed;
        BrowseCommand = new RelayCommand(_ => Browse());
    }

    /// <summary>Path as written in the file (the sender's).</summary>
    public string FilePath { get; }

    public int Uses { get; }

    /// <summary>Path on this computer (the file's, or the one chosen with "Parcourir…").</summary>
    public string Path
    {
        get => _path;
        private set
        {
            if (Set(ref _path, value))
            {
                OnPropertyChanged(string.Empty);
                _changed();
            }
        }
    }

    public bool IsChanged => !KeePassDatabase.SamePath(_path, FilePath);

    public UserSettings? Settings { get; set; }

    public KeePassDatabase? Known => Settings?.KeePassDatabases.FirstOrDefault(d => KeePassDatabase.SamePath(d.Path, _path));

    public string Name => Known?.Name ?? KeePassDatabase.NameFromPath(_path);

    public bool Exists => _path.Length > 0 && File.Exists(_path);

    /// <summary>"déjà connue", "nouvelle" or "introuvable sur ce PC".</summary>
    public string State => Known is not null ? Loc.T("Import_BaseKnown") : Exists ? Loc.T("Import_BaseNew") : Loc.T("Import_BaseMissing");

    /// <summary>"Known", "New" or "Missing": drives the color.</summary>
    public string StateKind => Known is not null ? "Known" : Exists ? "New" : "Missing";

    public bool IsMissing => Known is null && !Exists;

    public string UsesLabel => Uses == 1 ? Loc.T("Import_BaseOneUse") : Loc.F("Import_BaseUses", Uses);

    public RelayCommand BrowseCommand { get; }

    /// <summary>Set by the tab: "Parcourir…" for a .kdbx.</summary>
    public Func<string, string?>? BrowseKdbx { get; set; }

    private void Browse()
    {
        if (BrowseKdbx?.Invoke(_path) is { } chosen)
        {
            Path = chosen;
        }
    }
}

/// <summary>A PSM server of the file and the ADM platform it becomes.</summary>
public sealed class ServerMapping : ObservableObject
{
    private readonly Action _changed;
    private TransferPlatform _selected;

    public ServerMapping(PsmServerRef server, IReadOnlyList<TransferPlatform> choices, string? matched, Action changed)
    {
        Server = server;
        Choices = choices;
        _changed = changed;
        IsAuto = matched is not null;
        _selected = choices.FirstOrDefault(c => c.Id == matched) ?? choices[0];
    }

    public PsmServerRef Server { get; }

    public string Name => Server.Name;

    public string Host => Server.Host;

    public bool HasHost => Server.Host.Length > 0 && !string.Equals(Server.Host, Server.Name, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TransferPlatform> Choices { get; }

    public bool IsAuto { get; }

    public TransferPlatform Selected
    {
        get => _selected;
        set
        {
            if (value is not null && Set(ref _selected, value))
            {
                OnPropertyChanged(nameof(IsMapped));
                _changed();
            }
        }
    }

    public bool IsMapped => Selected.Id is not null;
}

public sealed record TransferPlatform(string? Id, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A personal variable the imported entries use, with the value to give it.</summary>
public sealed class VariableToFill : ObservableObject
{
    private string _value;

    public VariableToFill(string name, string value, int uses)
    {
        Name = name;
        _value = value;
        Uses = uses;
    }

    public string Name { get; }

    public string Token => $"${Name}$";

    public int Uses { get; }

    public string UsesLabel => Uses == 1 ? Loc.T("Import_VariableUsedOnce") : Loc.F("Import_VariableUsedMany", Uses);

    public string Value
    {
        get => _value;
        set => Set(ref _value, value ?? string.Empty);
    }
}

/// <summary>"Importer" tab: format tiles and file, then the preview with options, then the result.</summary>
public sealed class ImportTabViewModel : TabViewModel
{
    private readonly MainViewModel _main;
    private int _step = 1;
    private string[] _files = Array.Empty<string>();
    private TransferFolder _destination;
    private string _error = string.Empty;
    private ImportPackage? _package;
    private DuplicateMode _duplicates = DuplicateMode.Ignore;
    private string _resultText = string.Empty;
    private string _resultWarning = string.Empty;
    private Guid? _firstImported;
    private bool _rebuilding;

    public ImportTabViewModel(MainViewModel main, Guid? destinationId)
    {
        _main = main;
        Tiles = FormatTiles.Create(export: false);
        Tiles[0].IsSelected = true;
        Destinations = TransferFolder.From(main.CurrentWorkspace, withRoot: true);
        _destination = Destinations.FirstOrDefault(d => d.Id == destinationId) ?? Destinations[0];
        SelectFormatCommand = new RelayCommand(p => SelectFormat(p as FormatTile));
        BrowseCommand = new RelayCommand(_ => Browse());
        NextCommand = new RelayCommand(_ => ReadFiles(), _ => _files.Length > 0);
        BackCommand = new RelayCommand(_ => Step = 1);
        ImportCommand = new RelayCommand(_ => Import(), _ => CheckedCount > 0 || CheckedCredentials > 0);
        CancelCommand = new RelayCommand(_ => _main.CloseTabCommand.Execute(this));
        TemplateCommand = new RelayCommand(_ => SaveCsvTemplate());
        AgainCommand = new RelayCommand(_ => Restart());
        ShowImportedCommand = new RelayCommand(_ => _main.ShowImported(_firstImported), _ => _firstImported is not null);
        VariablesCommand = new RelayCommand(_ => _main.SettingsCommand.Execute("Variables"));
        OpenKeePassSettingsCommand = new RelayCommand(_ => _main.SettingsCommand.Execute("KeePass"));
        FilterCommand = new RelayCommand(p => SelectFilter(p as ImportFilter));
        RowsView = System.Windows.Data.CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = o => o is ImportRow row && (_filter is not { } kind ? true : !row.IsFolder && row.Kind == kind);
        CheckAllCommand = new RelayCommand(p => CheckAll(p is bool b ? b : !Rows.Where(r => r.IsEnabled).All(r => r.IsChecked)));
        NewFolderCommand = new RelayCommand(_ =>
        {
            if (_main.CreateFolderNamed(Destination.Id) is { } id)
            {
                UseDestination(id);
            }
        });
    }

    /// <summary>"Nouveau dossier…" next to "Importer dans": created inside the chosen folder, then selected.</summary>
    public RelayCommand NewFolderCommand { get; }

    private ImportKind? _filter;

    private void SelectFilter(ImportFilter? filter)
    {
        if (filter is null)
        {
            return;
        }

        foreach (var f in Filters)
        {
            f.IsSelected = ReferenceEquals(f, filter);
        }

        _filter = filter.Kind;
        RowsView.Refresh();
    }

    private void BuildFilters()
    {
        Filters.Clear();
        var sessions = Rows.Where(r => !r.IsFolder).ToList();
        Filters.Add(new ImportFilter(null) { Count = sessions.Count, IsSelected = true });
        foreach (var kind in ImportKinds.Filterable)
        {
            var count = sessions.Count(r => r.Kind == kind);
            if (count > 0)
            {
                Filters.Add(new ImportFilter(kind) { Count = count });
            }
        }

        _filter = null;
        RowsView.Refresh();
        OnPropertyChanged(nameof(HasFilters));
    }

    private void BuildDatabases(ImportPackage package)
    {
        Databases.Clear();
        foreach (var path in package.DatabasePaths())
        {
            var uses = package.Items.Count(i => i.Credential is { } c && KeePassDatabase.SamePath(c.DatabasePath, path));
            Databases.Add(new ImportDatabase(path, uses, RefreshStates)
            {
                Settings = _main.CurrentSettings,
                BrowseKdbx = current => _main.Dialogs.OpenFiles(Loc.T("Settings_KdbxFilter"), multiple: false) is { Length: > 0 } files ? files[0] : null,
            });
        }

        OnPropertyChanged(nameof(HasDatabases));
        OnPropertyChanged(nameof(DatabasesTitle));
    }

    /// <summary>"→ entrée PSM · login PSM : Équipe AD – admin", per line.</summary>
    private void RefreshDetails(ImportOptions options)
    {
        if (_package is null)
        {
            return;
        }

        var credentials = _package.Items.Where(i => i.Credential is not null).ToDictionary(i => i.Credential!.Key, i => i, StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows)
        {
            var item = row.Item;
            string? credentialName = item.CredentialKey is { } key && credentials.TryGetValue(key, out var c)
                ? (options.Excluded.Contains(c.Entry.Id) ? Loc.T("Import_CredentialSkipped") : c.Credential!.Name)
                : null;
            row.Detail = item.Kind switch
            {
                ImportKind.LegacyPsm => Loc.F("Import_DetailLegacy", item.LegacyPsmHost ?? string.Empty)
                    + (credentialName is null ? string.Empty : " · " + Loc.F("Import_DetailPsmLogin", credentialName)),
                ImportKind.RdpDirect when credentialName is not null => Loc.F("Import_DetailRdpCredential", credentialName),
                ImportKind.Credential => item.Credential is { } cred
                    ? Loc.F("Import_DetailCredential", Databases.FirstOrDefault(d => KeePassDatabase.SamePath(d.FilePath, cred.DatabasePath))?.Name ?? KeePassDatabase.NameFromPath(cred.DatabasePath),
                        cred.EntryPath.Length > 0 ? cred.EntryPath.Replace("\\", " \\ ", StringComparison.Ordinal) : cred.Name)
                        + (cred.HasUuid ? string.Empty : " · " + Loc.T("Import_DetailNoUuid"))
                    : string.Empty,
                _ => string.Empty,
            };
        }
    }

    public override string Title => Loc.T("Import_Title");

    public override string Glyph => "";

    public override string GlyphColor => ThemeManager.IsDark ? "#60CDFF" : "#0F6CBD";

    public List<FormatTile> Tiles { get; }

    public FormatTile SelectedTile => Tiles.First(t => t.IsSelected);

    public List<TransferFolder> Destinations { get; private set; }

    public RelayCommand SelectFormatCommand { get; }

    public RelayCommand BrowseCommand { get; }

    public RelayCommand NextCommand { get; }

    public RelayCommand BackCommand { get; }

    public RelayCommand ImportCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand TemplateCommand { get; }

    public RelayCommand AgainCommand { get; }

    public RelayCommand ShowImportedCommand { get; }

    public RelayCommand VariablesCommand { get; }

    public RelayCommand CheckAllCommand { get; }

    public int Step
    {
        get => _step;
        private set
        {
            if (Set(ref _step, value))
            {
                OnPropertyChanged(nameof(IsStep1));
                OnPropertyChanged(nameof(IsStep2));
                OnPropertyChanged(nameof(IsStep3));
            }
        }
    }

    public bool IsStep1 => Step == 1;

    public bool IsStep2 => Step == 2;

    public bool IsStep3 => Step == 3;

    public TransferFolder Destination
    {
        get => _destination;
        set
        {
            if (value is not null && Set(ref _destination, value))
            {
                OnPropertyChanged(nameof(ImportSummary));
                RefreshStates();
            }
        }
    }

    /// <summary>Right-click "Importer dans ce dossier…": the tab opens (or comes back) on that folder.</summary>
    public void UseDestination(Guid? folderId)
    {
        Destinations = TransferFolder.From(_main.CurrentWorkspace, withRoot: true);
        OnPropertyChanged(nameof(Destinations));
        Destination = Destinations.FirstOrDefault(d => d.Id == folderId) ?? Destinations[0];
        if (Step == 3)
        {
            Restart();
        }
    }

    /// <summary>Rail "Importer" again: a finished import starts over at step 1 (same destination).</summary>
    public void StartOverIfDone()
    {
        if (Step == 3)
        {
            Restart();
        }
    }

    public bool IsCsv => SelectedTile.Format == TransferFormat.Csv;

    public string DropHint => Loc.F("Import_DropHint", SelectedTile.Extension);

    public string FileLabel => _files.Length switch
    {
        0 => string.Empty,
        1 => Path.GetFileName(_files[0]),
        _ => Loc.F("Import_FilesCount", _files.Length),
    };

    public bool HasFile => _files.Length > 0;

    public string Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => Error.Length > 0;

    // ---- Preview

    public ObservableCollection<ImportRow> Rows { get; } = new();

    public ObservableCollection<ServerMapping> Servers { get; } = new();

    public ObservableCollection<VariableToFill> Variables { get; } = new();

    /// <summary>Chips above the list: "Tous", then each kind present in the file.</summary>
    public ObservableCollection<ImportFilter> Filters { get; } = new();

    public bool HasFilters => Filters.Count > 2;

    /// <summary>The rows shown, after the chip filter.</summary>
    public System.ComponentModel.ICollectionView RowsView { get; private set; } = null!;

    public RelayCommand FilterCommand { get; }

    /// <summary>Bases named by the KeePass credentials of the file.</summary>
    public ObservableCollection<ImportDatabase> Databases { get; } = new();

    public bool HasDatabases => Databases.Count > 0;

    public string DatabasesTitle => Loc.F("Import_BasesTitle", Databases.Count);

    public RelayCommand OpenKeePassSettingsCommand { get; }

    public bool HasServers => Servers.Count > 0;

    public bool HasVariables => Variables.Count > 0;

    public string VariablesTitle => Loc.F("Import_VariablesTitle", Variables.Count);

    public string SourceLabel => _package is null ? string.Empty
        : Loc.F("Import_SourceLabel", _package.SourceName, _package.SessionCount, _package.FolderCount);

    public bool NeedsExportPassword => _package?.Protection is not null;

    /// <summary>Set by the view's password box.</summary>
    public string ExportPassword { get; set; } = string.Empty;

    public bool DuplicatesIgnore
    {
        get => _duplicates == DuplicateMode.Ignore;
        set => SetDuplicates(value, DuplicateMode.Ignore);
    }

    public bool DuplicatesReplace
    {
        get => _duplicates == DuplicateMode.Replace;
        set => SetDuplicates(value, DuplicateMode.Replace);
    }

    public bool DuplicatesKeepBoth
    {
        get => _duplicates == DuplicateMode.KeepBoth;
        set => SetDuplicates(value, DuplicateMode.KeepBoth);
    }

    public int CheckedCount => Rows.Count(r => !r.IsFolder && !r.Item.IsCredential && r.IsChecked && !(r.State == ImportState.Exists && _duplicates == DuplicateMode.Ignore));

    /// <summary>KeePass credentials ticked (they become Identifiants even with no entry).</summary>
    public int CheckedCredentials => Rows.Count(r => r.Item.IsCredential && r.IsChecked && r.State != ImportState.Exists);

    public string CountsLabel
    {
        get
        {
            var sessions = Rows.Where(r => !r.IsFolder).ToList();
            return Loc.F(
                "Import_Counts",
                sessions.Count(r => r.State == ImportState.New),
                sessions.Count(r => r.State == ImportState.Exists),
                sessions.Count(r => r.State == ImportState.UnknownPlatform),
                sessions.Count(r => r.State == ImportState.Unsupported));
        }
    }

    public string ImportButtonText => CheckedCount == 1 ? Loc.T("Import_ButtonOne") : Loc.F("Import_ButtonMany", CheckedCount);

    public string ImportSummary => Loc.F("Import_Summary", CheckedCount, Destination.Label);

    // ---- Result

    public string ResultText
    {
        get => _resultText;
        private set => Set(ref _resultText, value);
    }

    public string ResultWarning
    {
        get => _resultWarning;
        private set
        {
            if (Set(ref _resultWarning, value))
            {
                OnPropertyChanged(nameof(HasResultWarning));
            }
        }
    }

    public bool HasResultWarning => ResultWarning.Length > 0;

    /// <summary>"6 identifiants et 1 base KeePass ajoutés dans Paramètres > KeePass."</summary>
    public string KeePassResultText
    {
        get => _keePassResultText;
        private set
        {
            if (Set(ref _keePassResultText, value))
            {
                OnPropertyChanged(nameof(HasKeePassResult));
            }
        }
    }

    private string _keePassResultText = string.Empty;

    public bool HasKeePassResult => KeePassResultText.Length > 0;

    /// <summary>Files dropped on the tab.</summary>
    public void UseFiles(string[] files)
    {
        var extension = Path.GetExtension(files.FirstOrDefault() ?? string.Empty).ToLowerInvariant();
        if (Tiles.FirstOrDefault(t => t.Extension == extension) is { } tile)
        {
            SelectFormat(tile);
        }

        SetFiles(files.Where(f => string.Equals(Path.GetExtension(f), SelectedTile.Extension, StringComparison.OrdinalIgnoreCase)).ToArray());
    }

    private void SelectFormat(FormatTile? tile)
    {
        if (tile is null || tile.IsSelected)
        {
            return;
        }

        foreach (var t in Tiles)
        {
            t.IsSelected = ReferenceEquals(t, tile);
        }

        SetFiles(Array.Empty<string>());
        OnPropertyChanged(nameof(SelectedTile));
        OnPropertyChanged(nameof(IsCsv));
        OnPropertyChanged(nameof(DropHint));
    }

    /// <summary>README screenshots: the preview of an ADM .json file, as after Browse then Next.</summary>
    internal void PreviewFile(string path)
    {
        SelectFormat(Tiles.First(t => t.Format == TransferFormat.Json));
        SetFiles(new[] { path });
        ReadFiles();
    }

    private void SetFiles(string[] files)
    {
        _files = files;
        Error = string.Empty;
        OnPropertyChanged(nameof(FileLabel));
        OnPropertyChanged(nameof(HasFile));
        NextCommand.RaiseCanExecuteChanged();
    }

    private void Browse()
    {
        var tile = SelectedTile;
        var filter = $"{tile.Title} (*{tile.Extension})|*{tile.Extension}|{Loc.T("Import_AllFiles")} (*.*)|*.*";
        if (_main.Dialogs.OpenFiles(filter, multiple: tile.Format == TransferFormat.Rdp) is { Length: > 0 } files)
        {
            SetFiles(files);
        }
    }

    /// <summary>Largest import accepted (all files together).</summary>
    private const long MaxImportBytes = 50L * 1024 * 1024;

    private void ReadFiles()
    {
        try
        {
            var name = string.Join(", ", _files.Select(Path.GetFileName));
            // A forged or wrong file must not fill the memory: exports of thousands of entries stay far below.
            var size = _files.Sum(f => new FileInfo(f).Length);
            if (size > MaxImportBytes)
            {
                AdmLog.Warn(LogCategory.Security, $"Fichier d'import refusé : {Math.Ceiling(size / 1048576.0)} Mo (limite {MaxImportBytes / 1048576} Mo).");
                Error = Loc.F("Import_FileTooBig", Math.Ceiling(size / 1048576.0), MaxImportBytes / 1048576);
                return;
            }

            _package = SelectedTile.Format switch
            {
                TransferFormat.Rdm => RdmFormat.Read(File.ReadAllText(_files[0]), name),
                TransferFormat.Rdp => RdpFileFormat.Read(_files.Select(f => (f, File.ReadAllText(f)))),
                TransferFormat.Json => AdmJsonFormat.Read(File.ReadAllText(_files[0]), name),
                _ => CsvFormat.Read(ReadText(_files[0]), name),
            };
        }
        catch (Exception ex) when (ex is TransferException or IOException or UnauthorizedAccessException)
        {
            AdmLog.Error(LogCategory.Transfer, $"Fichier d'import {SelectedTile.Format} illisible.", ex);
            Error = ex.Message;
            return;
        }

        if (_package.Items.Count == 0)
        {
            Error = Loc.T("Import_NothingFound");
            return;
        }

        BuildPreview(_package);
        Step = 2;
    }

    /// <summary>CSV from Excel is often in the Windows code page; UTF-8 when it decodes cleanly.</summary>
    private static string ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    private void BuildPreview(ImportPackage package)
    {
        var workspace = _main.CurrentWorkspace;
        _rebuilding = true;
        Rows.Clear();
        Servers.Clear();
        Variables.Clear();
        ExportPassword = string.Empty;

        var choices = new List<TransferPlatform> { new(null, Loc.T("Import_ChoosePlatform")) };
        choices.AddRange(workspace.ItConfig.WindowsPlatforms.Select(p => new TransferPlatform(p.Id, p.DisplayName)));
        var usedKeys = package.Items.Where(i => i.IsSupported).Select(i => i.PsmServerKey).Where(k => k is not null).ToHashSet();
        foreach (var server in package.PsmServers.Where(s => usedKeys.Contains(s.Key)))
        {
            Servers.Add(new ServerMapping(server, choices, ImportPlanner.MatchPlatform(server, workspace.Platforms), RefreshStates));
        }

        var depth = new Dictionary<Guid, int>();
        foreach (var item in package.Items)
        {
            var d = item.Entry.ParentId is { } parent && depth.TryGetValue(parent, out var pd) ? pd + 1 : 0;
            depth[item.Entry.Id] = d;
            var host = item.Credential is { } credential ? credential.EntryPath
                : item.Entry switch
                {
                    ConnectionEntry c => c.TargetAddress,
                    RdpEntry r => r.Host,
                    _ => string.Empty,
                };
            Rows.Add(new ImportRow(this, item, d, host, string.Empty));
        }

        BuildDatabases(package);
        BuildFilters();
        var entries = package.Items.Where(i => i.IsSupported && !i.IsCredential).Select(i => i.Entry).ToList();
        foreach (var name in ImportPlanner.VariablesToFill(workspace.Data, package))
        {
            var value = package.Variables.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;
            Variables.Add(new VariableToFill(name, value, VariableScanner.UseCount(entries, name)));
        }

        _rebuilding = false;
        OnPropertyChanged(nameof(HasServers));
        OnPropertyChanged(nameof(HasVariables));
        OnPropertyChanged(nameof(VariablesTitle));
        OnPropertyChanged(nameof(SourceLabel));
        OnPropertyChanged(nameof(NeedsExportPassword));
        RefreshStates();
    }

    private ImportOptions Options()
    {
        var options = new ImportOptions
        {
            DestinationId = Destination.Id,
            Duplicates = _duplicates,
            ExportPassword = ExportPassword,
            ProtectPassword = Secrets.Protect,
            Settings = _main.CurrentSettings,
        };
        foreach (var database in Databases.Where(d => d.IsChanged))
        {
            options.DatabasePaths[KeePassDatabase.NormalizePath(database.FilePath)] = database.Path;
        }

        foreach (var server in Servers)
        {
            options.ServerPlatforms[server.Server.Key] = server.Selected.Id;
        }

        foreach (var variable in Variables)
        {
            options.VariableValues[variable.Name] = variable.Value.Trim();
        }

        foreach (var row in Rows.Where(r => !r.IsChecked))
        {
            options.Excluded.Add(row.Item.Entry.Id);
        }

        return options;
    }

    private void RefreshStates()
    {
        if (_package is null || _rebuilding)
        {
            return;
        }

        var workspace = _main.CurrentWorkspace;
        var options = Options();
        var states = ImportPlanner.Preview(workspace.Data, _package, options, workspace.Platforms);
        RefreshDetails(options);
        foreach (var row in Rows)
        {
            row.State = states.GetValueOrDefault(row.Item.Entry.Id);
            if (row.Item.PsmServerKey is { } key && options.ServerPlatforms.TryGetValue(key, out var id))
            {
                row.Platform = workspace.FindPlatform(id)?.Name ?? Servers.FirstOrDefault(s => s.Server.Key == key)?.Name ?? string.Empty;
            }
        }

        RefreshCounts();
    }

    private void RefreshCounts()
    {
        OnPropertyChanged(nameof(CheckedCount));
        OnPropertyChanged(nameof(CheckedCredentials));
        OnPropertyChanged(nameof(CountsLabel));
        OnPropertyChanged(nameof(ImportButtonText));
        OnPropertyChanged(nameof(ImportSummary));
        ImportCommand.RaiseCanExecuteChanged();
    }

    /// <summary>A folder ticks or unticks everything below it.</summary>
    public void OnRowChecked(ImportRow row)
    {
        if (row.Item.IsCredential)
        {
            // Lines using it show whether their login comes along.
            RefreshStates();
        }

        if (row.IsFolder)
        {
            var below = false;
            foreach (var other in Rows)
            {
                if (ReferenceEquals(other, row))
                {
                    below = true;
                    continue;
                }

                if (below && other.Depth <= row.Depth)
                {
                    break;
                }

                if (below)
                {
                    other.SetChecked(row.IsChecked);
                }
            }
        }

        RefreshCounts();
    }

    private void CheckAll(bool value)
    {
        foreach (var row in Rows)
        {
            row.SetChecked(value);
        }

        RefreshCounts();
    }

    private void SetDuplicates(bool on, DuplicateMode mode)
    {
        if (!on || _duplicates == mode)
        {
            return;
        }

        _duplicates = mode;
        OnPropertyChanged(nameof(DuplicatesIgnore));
        OnPropertyChanged(nameof(DuplicatesReplace));
        OnPropertyChanged(nameof(DuplicatesKeepBoth));
        RefreshCounts();
    }

    private void Import()
    {
        if (_package is null)
        {
            return;
        }

        if (NeedsExportPassword && ExportPassword.Length > 0 && _package.Protection!.Open(ExportPassword) is null)
        {
            _main.Dialogs.ShowError(Loc.T("Import_WrongExportPassword"));
            return;
        }

        var result = _main.ApplyImport(_package, Options());
        AdmLog.Info(LogCategory.Transfer, $"Import : {result.Added} ajoutée(s), {result.Replaced} remplacée(s), {result.Skipped} ignorée(s), {result.CredentialsAdded} identifiant(s) KeePass, {result.EmptyVariables.Count} variable(s) à remplir.");
        _firstImported = result.FirstId;
        ResultText = Loc.F("Import_Result", result.Added, result.Replaced, result.Skipped, Destination.Label);
        KeePassResultText = result.CredentialsAdded == 0 && result.DatabasesAdded == 0 ? string.Empty
            : Loc.F("Import_ResultKeePass", result.CredentialsAdded, result.DatabasesAdded);
        ResultWarning = result.EmptyVariables.Count == 0 ? string.Empty
            : Loc.F("Import_ResultEmptyVariables", string.Join(", ", result.EmptyVariables.Select(v => $"${v}$")));
        ShowImportedCommand.RaiseCanExecuteChanged();
        Step = 3;
    }

    private void Restart()
    {
        _package = null;
        Rows.Clear();
        SetFiles(Array.Empty<string>());
        Destinations = TransferFolder.From(_main.CurrentWorkspace, withRoot: true);
        OnPropertyChanged(nameof(Destinations));
        _destination = Destinations.FirstOrDefault(d => d.Id == _destination.Id) ?? Destinations[0];
        OnPropertyChanged(nameof(Destination));
        Step = 1;
    }

    private void SaveCsvTemplate()
    {
        if (_main.Dialogs.SaveFile($"{Loc.T("Transfer_CsvTitle")} (*.csv)|*.csv", Loc.T("Import_TemplateFileName")) is { } path)
        {
            File.WriteAllText(path, CsvFormat.Template(), new UTF8Encoding(true));
        }
    }
}

/// <summary>"Exporter" tab: format, what to export, passwords and variables options, then "Enregistrer sous".</summary>
public sealed class ExportTabViewModel : TabViewModel
{
    private readonly MainViewModel _main;
    private ExportScope _scope = ExportScope.All;
    private TransferFolder? _folder;
    private Guid? _entryId;
    private bool _withSubFolders = true;
    private bool _withPasswords;
    private bool _withVariables;
    private string _status = string.Empty;

    public ExportTabViewModel(MainViewModel main, Entry? selection)
    {
        _main = main;
        Tiles = FormatTiles.Create(export: true);
        Tiles[2].IsSelected = true;
        Folders = TransferFolder.From(main.CurrentWorkspace, withRoot: false);
        SelectFormatCommand = new RelayCommand(p => SelectFormat(p as FormatTile));
        ExportCommand = new RelayCommand(_ => Export(), _ => Set().SessionCount > 0);
        CancelCommand = new RelayCommand(_ => _main.CloseTabCommand.Execute(this));
        Use(selection);
    }

    public override string Title => Loc.T("Export_Title");

    public override string Glyph => "";

    public override string GlyphColor => ThemeManager.IsDark ? "#60CDFF" : "#0F6CBD";

    public List<FormatTile> Tiles { get; }

    public FormatTile SelectedTile => Tiles.First(t => t.IsSelected);

    public List<TransferFolder> Folders { get; private set; }

    public RelayCommand SelectFormatCommand { get; }

    public RelayCommand ExportCommand { get; }

    public RelayCommand CancelCommand { get; }

    /// <summary>Right-click "Exporter ce dossier / cette entrée…": the tab opens (or comes back) on it.</summary>
    public void Use(Entry? selection)
    {
        Folders = TransferFolder.From(_main.CurrentWorkspace, withRoot: false);
        OnPropertyChanged(nameof(Folders));
        switch (selection)
        {
            case FolderEntry folder:
                _folder = Folders.FirstOrDefault(f => f.Id == folder.Id);
                _scope = ExportScope.Folder;
                break;
            case SessionEntry session:
                _entryId = session.Id;
                _scope = ExportScope.Entry;
                break;
            default:
                _scope = ExportScope.All;
                break;
        }

        _folder ??= Folders.FirstOrDefault();
        Status = string.Empty;
        OnPropertyChanged(nameof(Folder));
        Refresh();
    }

    public bool ScopeAll
    {
        get => _scope == ExportScope.All;
        set => SetScope(value, ExportScope.All);
    }

    public bool ScopeFolder
    {
        get => _scope == ExportScope.Folder;
        set => SetScope(value, ExportScope.Folder);
    }

    public bool ScopeEntry
    {
        get => _scope == ExportScope.Entry;
        set => SetScope(value, ExportScope.Entry);
    }

    public bool HasFolders => Folders.Count > 0;

    public bool HasEntry => _entryId is not null && _main.CurrentWorkspace.Find(_entryId) is SessionEntry;

    public string EntryLabel => _main.CurrentWorkspace.Find(_entryId)?.Name ?? string.Empty;

    public string AllLabel => Loc.F("Export_AllCount", _main.CurrentWorkspace.Data.Entries.Count(e => e is SessionEntry));

    public TransferFolder? Folder
    {
        get => _folder;
        set
        {
            if (value is not null && Set(ref _folder, value))
            {
                if (_scope != ExportScope.Folder)
                {
                    SetScope(true, ExportScope.Folder);
                }

                Refresh();
            }
        }
    }

    public bool WithSubFolders
    {
        get => _withSubFolders;
        set
        {
            if (Set(ref _withSubFolders, value))
            {
                Refresh();
            }
        }
    }

    /// <summary>Passwords and variable values only travel in the ADM .json.</summary>
    public bool IsJson => SelectedTile.Format == TransferFormat.Json;

    public bool WithoutPasswords
    {
        get => !_withPasswords;
        set
        {
            if (value)
            {
                WithPasswords = false;
            }
        }
    }

    public bool WithPasswords
    {
        get => _withPasswords;
        set
        {
            if (Set(ref _withPasswords, value))
            {
                OnPropertyChanged(nameof(WithoutPasswords));
            }
        }
    }

    public bool WithVariables
    {
        get => _withVariables;
        set => Set(ref _withVariables, value);
    }

    /// <summary>Set by the view's password boxes.</summary>
    public string ExportPassword { get; set; } = string.Empty;

    public string ExportPasswordConfirm { get; set; } = string.Empty;

    public string FileName
    {
        get
        {
            var set = Set();
            var top = set.Entries.FirstOrDefault();
            var name = _scope == ExportScope.All || top is null ? "ADM" : $"ADM_{RdpFileFormat.SafeName(top.Name)}";
            var extension = SelectedTile.Format == TransferFormat.Rdp ? ".zip" : SelectedTile.Extension;
            return $"{name}_{DateTime.Now:yyyy-MM-dd}{extension}";
        }
    }

    public string CountLabel
    {
        get
        {
            var set = Set();
            return Loc.F("Export_Count", set.SessionCount, set.FolderCount);
        }
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    private ExportSet Set() => ExportSet.Collect(
        _main.CurrentWorkspace,
        _scope,
        _scope == ExportScope.Folder ? _folder?.Id : _scope == ExportScope.Entry ? _entryId : null,
        _withSubFolders);

    private void SetScope(bool on, ExportScope scope)
    {
        if (!on || _scope == scope)
        {
            return;
        }

        _scope = scope;
        Refresh();
    }

    private void SelectFormat(FormatTile? tile)
    {
        if (tile is null)
        {
            return;
        }

        foreach (var t in Tiles)
        {
            t.IsSelected = ReferenceEquals(t, tile);
        }

        OnPropertyChanged(nameof(SelectedTile));
        OnPropertyChanged(nameof(IsJson));
        OnPropertyChanged(nameof(FileName));
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(ScopeAll));
        OnPropertyChanged(nameof(ScopeFolder));
        OnPropertyChanged(nameof(ScopeEntry));
        OnPropertyChanged(nameof(HasEntry));
        OnPropertyChanged(nameof(EntryLabel));
        OnPropertyChanged(nameof(AllLabel));
        OnPropertyChanged(nameof(HasFolders));
        OnPropertyChanged(nameof(CountLabel));
        OnPropertyChanged(nameof(FileName));
        ExportCommand.RaiseCanExecuteChanged();
    }

    private void Export()
    {
        var format = SelectedTile.Format;
        string? password = null;
        if (format == TransferFormat.Json && _withPasswords)
        {
            if (ExportPassword.Length < 8)
            {
                _main.Dialogs.ShowError(Loc.T("Export_PasswordTooShort"));
                return;
            }

            if (ExportPassword != ExportPasswordConfirm)
            {
                _main.Dialogs.ShowError(Loc.T("Export_PasswordMismatch"));
                return;
            }

            password = ExportPassword;
        }

        var filter = format == TransferFormat.Rdp
            ? $"{Loc.T("Export_ZipTitle")} (*.zip)|*.zip"
            : $"{SelectedTile.Title} (*{SelectedTile.Extension})|*{SelectedTile.Extension}";
        if (_main.Dialogs.SaveFile(filter, FileName) is not { } path)
        {
            return;
        }

        var workspace = _main.CurrentWorkspace;
        var set = Set();
        try
        {
            switch (format)
            {
                case TransferFormat.Rdm:
                    File.WriteAllText(path, RdmFormat.Write(set, workspace), new UTF8Encoding(false));
                    break;
                case TransferFormat.Rdp:
                    using (var stream = File.Create(path))
                    {
                        RdpFileFormat.WriteZip(set, workspace, stream);
                    }

                    break;
                case TransferFormat.Json:
                    File.WriteAllText(path, AdmJsonFormat.Write(set, workspace.Data.Variables, _withVariables, password, Secrets.Unprotect), new UTF8Encoding(false));
                    break;
                default:
                    File.WriteAllText(path, CsvFormat.Write(set, workspace), new UTF8Encoding(true));
                    break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AdmLog.Error(LogCategory.Transfer, $"Export {format} impossible à écrire.", ex);
            _main.Dialogs.ShowError(Loc.F("Export_WriteError", ex.Message));
            return;
        }

        AdmLog.Info(LogCategory.Transfer, $"Export {format} : {set.SessionCount} entrée(s){(password is null ? string.Empty : ", mots de passe protégés")}.");
        Status = Loc.F("Export_Done", set.SessionCount, path);
    }
}
