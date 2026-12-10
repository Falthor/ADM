using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Models;
using Adm.Core.Transfer;

namespace Adm.App.ViewModels;

/// <summary>A format tile of the Import / Export tabs (.rdm, .rdp, .json, .csv).</summary>
public sealed class FormatTile : ObservableObject
{
    private bool _isSelected;

    public FormatTile(TransferFormat format, string extension, string color, string title, string description)
    {
        Format = format;
        Extension = extension;
        Color = color;
        Title = title;
        Description = description;
    }

    public TransferFormat Format { get; }

    public string Extension { get; }

    public string Color { get; }

    public string Title { get; }

    public string Description { get; }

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
    public static List<FormatTile> Create(bool export) => new()
    {
        new(TransferFormat.Rdm, ".rdm", "#E8743B", Loc.T("Transfer_RdmTitle"), Loc.T(export ? "Export_RdmHint" : "Import_RdmHint")),
        new(TransferFormat.Rdp, ".rdp", "#4FC1C4", Loc.T(export ? "Transfer_RdpTitleExport" : "Transfer_RdpTitle"), Loc.T(export ? "Export_RdpHint" : "Import_RdpHint")),
        new(TransferFormat.Json, ".json", "#60CDFF", Loc.T("Transfer_JsonTitle"), Loc.T(export ? "Export_JsonHint" : "Import_JsonHint")),
        new(TransferFormat.Csv, ".csv", "#6CCB5F", Loc.T("Transfer_CsvTitle"), Loc.T(export ? "Export_CsvHint" : "Import_CsvHint")),
    };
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
        ConnectionEntry => "PSM",
        _ => "RDP",
    };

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

    public string? ToolTip => Item.Unsupported;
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
        ImportCommand = new RelayCommand(_ => Import(), _ => CheckedCount > 0);
        CancelCommand = new RelayCommand(_ => _main.CloseTabCommand.Execute(this));
        TemplateCommand = new RelayCommand(_ => SaveCsvTemplate());
        AgainCommand = new RelayCommand(_ => Restart());
        ShowImportedCommand = new RelayCommand(_ => _main.ShowImported(_firstImported), _ => _firstImported is not null);
        VariablesCommand = new RelayCommand(_ => _main.SettingsCommand.Execute("Variables"));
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

    public int CheckedCount => Rows.Count(r => !r.IsFolder && r.IsChecked && !(r.State == ImportState.Exists && _duplicates == DuplicateMode.Ignore));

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

    private void ReadFiles()
    {
        try
        {
            var name = string.Join(", ", _files.Select(Path.GetFileName));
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
        choices.AddRange(workspace.Platforms.Select(p => new TransferPlatform(p.Id, p.Name)));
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
            var host = item.Entry switch
            {
                ConnectionEntry c => c.TargetAddress,
                RdpEntry r => r.Host,
                _ => string.Empty,
            };
            Rows.Add(new ImportRow(this, item, d, host, string.Empty));
        }

        var entries = package.Items.Where(i => i.IsSupported).Select(i => i.Entry).ToList();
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
        };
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
        OnPropertyChanged(nameof(CountsLabel));
        OnPropertyChanged(nameof(ImportButtonText));
        OnPropertyChanged(nameof(ImportSummary));
        ImportCommand.RaiseCanExecuteChanged();
    }

    /// <summary>A folder ticks or unticks everything below it.</summary>
    public void OnRowChecked(ImportRow row)
    {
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
        _firstImported = result.FirstId;
        ResultText = Loc.F("Import_Result", result.Added, result.Replaced, result.Skipped, Destination.Label);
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
            _main.Dialogs.ShowError(Loc.F("Export_WriteError", ex.Message));
            return;
        }

        Status = Loc.F("Export_Done", set.SessionCount, path);
    }
}
