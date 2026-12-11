using System.Collections.ObjectModel;
using System.IO;
using Adm.Core.KeePass;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>
/// Paramètres &gt; KeePass: the bases (name and path of this user) and, under each one, its
/// "Identifiants" (Entrée précise, Sélection, Toute la liste). Works on copies, written back on OK.
/// </summary>
public sealed class KeePassSettingsViewModel : ObservableObject
{
    private readonly List<KeePassBaseItem> _bases = new();
    private readonly DataFile _data;
    private readonly UserSettings _settings;
    private readonly Func<KeePassDatabase, string?, Task<KeePassEntryRef?>> _pickEntry;
    private readonly Func<KeePassDatabase, Task<KeePassTree?>> _listTree;
    private readonly Func<string, string?> _browseKdbx;
    private readonly Func<string, bool> _confirm;
    private readonly Func<string, IReadOnlyList<string>> _platformsUsing;
    private KeePassItem? _selected;
    private bool _busy;

    /// <summary>
    /// Paramètres &gt; Keeper: the same Identifiants (three modes) on the Keeper vault. One fixed
    /// "base" (the vault), not shown in the list; entries are Keeper records, groups Keeper folders.
    /// </summary>
    public bool IsKeeper { get; }

    /// <summary>
    /// Asked by "Nouvel identifiant": the mode (Entrée précise, Sélection, Toute la liste), fixed
    /// afterwards. Null answer = cancelled. Not set: Entrée précise.
    /// </summary>
    public Func<KeePassCredentialMode?>? ChooseMode { get; set; }

    /// <param name="pickEntry">ADM's KeePass list for a base (current UUID given); null = cancelled.</param>
    /// <param name="listTree">Reads the groups and entries of a base (never a password).</param>
    /// <param name="browseKdbx">"Parcourir…" for a .kdbx (current path given).</param>
    /// <param name="platformsUsing">Platforms using Identifiants (by id), as set on the PSM page.</param>
    public KeePassSettingsViewModel(UserSettings settings, DataFile data,
        Func<KeePassDatabase, string?, Task<KeePassEntryRef?>> pickEntry,
        Func<KeePassDatabase, Task<KeePassTree?>> listTree,
        Func<string, string?> browseKdbx,
        Func<string, bool> confirm,
        Func<string, IReadOnlyList<string>> platformsUsing,
        bool keeper = false)
    {
        IsKeeper = keeper;
        _platformsUsing = platformsUsing;
        _settings = settings;
        _data = data;
        _pickEntry = pickEntry;
        _listTree = listTree;
        _browseKdbx = browseKdbx;
        _confirm = confirm;
        if (keeper)
        {
            var vault = new KeePassBaseItem(this, new KeePassDatabase { Id = UserSettings.KeeperVaultId, Name = "Keeper" });
            _bases.Add(vault);
            foreach (var credential in settings.KeeperCredentials)
            {
                var copy = credential.Clone();
                copy.DatabaseId = vault.Id;
                vault.Credentials.Add(new KeePassCredentialItem(this, copy, vault));
            }
        }

        foreach (var database in keeper ? Enumerable.Empty<KeePassDatabase>() : settings.KeePassDatabases)
        {
            var item = new KeePassBaseItem(this, database.Clone());
            _bases.Add(item);
            foreach (var credential in settings.KeePassCredentials.Where(c => c.DatabaseId == database.Id))
            {
                item.Credentials.Add(new KeePassCredentialItem(this, credential.Clone(), item));
            }
        }

        AddBaseCommand = new RelayCommand(_ => AddBase());
        AddCredentialCommand = new RelayCommand(p => AddCredential(p as KeePassBaseItem ?? SelectedBase ?? SelectedCredential?.Base ?? (keeper ? _bases[0] : null)), _ => _bases.Count > 0);
        DeleteCommand = new RelayCommand(_ => DeleteSelected(), _ => Selected is not null);
        BrowsePathCommand = new RelayCommand(_ => BrowsePath(), _ => SelectedBase is not null);
        PickEntryCommand = new RelayCommand(async _ => await PickEntryAsync(add: false), _ => !_busy && SelectedCredential is not null);
        AddEntriesCommand = new RelayCommand(async _ => await PickEntryAsync(add: true), _ => !_busy && SelectedCredential is not null);
        RemoveEntryCommand = new RelayCommand(p => RemoveEntry(p as KeePassEntryRef));
        LoadGroupsCommand = new RelayCommand(async _ => await LoadGroupsAsync(), _ => !_busy && SelectedCredential is not null);
        ToggleBaseCommand = new RelayCommand(p =>
        {
            if (p is KeePassBaseItem database)
            {
                database.IsExpanded = !database.IsExpanded;
                Rebuild();
            }
        });
        Filters = new[]
        {
            new Choice<string>(FilterAll, Loc.T("KpSet_FilterAll")),
            new Choice<string>(FilterUnused, Loc.T("KpSet_FilterUnused")),
            new Choice<string>(nameof(KeePassCredentialMode.Entry), Loc.T("KpMode_Entry")),
            new Choice<string>(nameof(KeePassCredentialMode.Selection), Loc.T("KpMode_Selection")),
            new Choice<string>(nameof(KeePassCredentialMode.List), Loc.T("KpMode_List")),
        };
        _filter = Filters[0];
        Rebuild();
        Selected = Items.FirstOrDefault();
    }

    private const string FilterAll = "all";
    private const string FilterUnused = "unused";
    private string _search = string.Empty;
    private Choice<string> _filter;

    /// <summary>Text typed in "Rechercher…": name, base, KeePass entry path, login, group.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value ?? string.Empty))
            {
                Rebuild();
            }
        }
    }

    /// <summary>Tous, Non utilisés, or one mode.</summary>
    public IReadOnlyList<Choice<string>> Filters { get; }

    public Choice<string> Filter
    {
        get => _filter;
        set
        {
            if (Set(ref _filter, value ?? Filters[0]))
            {
                Rebuild();
            }
        }
    }

    public bool IsFiltered => _search.Trim().Length > 0 || _filter.Value != FilterAll;

    /// <summary>Search or filter leaves nothing to show.</summary>
    public bool HasNoMatch => IsFiltered && !Items.OfType<KeePassCredentialItem>().Any();

    /// <summary>"183 identifiants", or "12 sur 183 identifiants" while searching.</summary>
    public string TotalLabel
    {
        get
        {
            var total = _bases.Sum(b => b.Credentials.Count);
            return IsFiltered
                ? Loc.F("KpSet_TotalFiltered", _bases.Sum(b => b.Credentials.Count(Matches)), total)
                : Loc.F("KpSet_Total", total);
        }
    }

    /// <summary>Visible lines of the list (bases and Identifiants), for the height of Settings.</summary>
    public int LineCount => Items.Count;

    public RelayCommand ToggleBaseCommand { get; }

    /// <summary>Shows everything again (a new or selected item must be visible in the list).</summary>
    private void ClearFilter()
    {
        _search = string.Empty;
        _filter = Filters[0];
        OnPropertyChanged(nameof(Search));
        OnPropertyChanged(nameof(Filter));
    }

    internal bool Matches(KeePassCredentialItem credential)
    {
        var model = credential.Model;
        var keep = _filter.Value switch
        {
            FilterAll => true,
            FilterUnused => UseCount(credential) == 0 && PlatformsOf(credential).Count == 0,
            var mode => string.Equals(model.Mode.ToString(), mode, StringComparison.Ordinal),
        };
        if (!keep)
        {
            return false;
        }

        var words = _search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
        {
            return true;
        }

        var text = string.Join("\n", new[] { model.Name, credential.Base.Name, model.GroupPath }
            .Concat(model.Entries.SelectMany(e => new[] { e.Path, e.UserName })));
        return words.All(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Bases and their Identifiants, flattened for the list (Identifiants indented).</summary>
    public ObservableCollection<KeePassItem> Items { get; } = new();

    public IReadOnlyList<KeePassBaseItem> Bases => _bases;

    public bool IsEmpty => IsKeeper ? _bases[0].Credentials.Count == 0 : _bases.Count == 0;

    public KeePassItem? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                OnPropertyChanged(nameof(SelectedBase));
                OnPropertyChanged(nameof(SelectedCredential));
                OnPropertyChanged(nameof(HasBaseSelected));
                OnPropertyChanged(nameof(HasCredentialSelected));
                OnPropertyChanged(nameof(HasNothingSelected));
                RaiseCommands();
            }
        }
    }

    public KeePassBaseItem? SelectedBase => _selected as KeePassBaseItem;

    public KeePassCredentialItem? SelectedCredential => _selected as KeePassCredentialItem;

    public bool HasBaseSelected => SelectedBase is not null;

    public bool HasCredentialSelected => SelectedCredential is not null;

    public bool HasNothingSelected => _selected is null;

    public RelayCommand AddBaseCommand { get; }

    public RelayCommand AddCredentialCommand { get; }

    public RelayCommand DeleteCommand { get; }

    public RelayCommand BrowsePathCommand { get; }

    public RelayCommand PickEntryCommand { get; }

    public RelayCommand AddEntriesCommand { get; }

    public RelayCommand RemoveEntryCommand { get; }

    public RelayCommand LoadGroupsCommand { get; }

    /// <summary>Selects Identifiants or a base by id ("Gérer…" from an entry).</summary>
    public void Select(string id)
    {
        if (IsFiltered && !Items.Any(i => i.Id == id))
        {
            ClearFilter();
            Rebuild();
        }

        Selected = Items.FirstOrDefault(i => i.Id == id) ?? Selected;
    }

    /// <summary>Identifiants as they are being edited, for the platforms page.</summary>
    public IReadOnlyList<KeePassCredentialChoice> Choices() =>
        _bases.SelectMany(b => b.Credentials.Select(c => new KeePassCredentialChoice(c.Id, c.Name, b.Name, KeePassCredentialChoice.LabelOf(c.Model), IsKeeper))).ToList();

    public string? NameOf(string? credentialId) =>
        credentialId is null ? null : _bases.SelectMany(b => b.Credentials).FirstOrDefault(c => c.Id == credentialId)?.Name;

    /// <summary>First problem, with the item to show; null when everything can be saved.</summary>
    public (string Message, KeePassItem Item)? Validate()
    {
        foreach (var database in _bases)
        {
            if (database.Name.Trim().Length == 0)
            {
                return (Loc.T("KpBase_NameRequired"), database);
            }

            if (_bases.Any(b => b != database && string.Equals(b.Name.Trim(), database.Name.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            {
                return (Loc.F("KpBase_NameTaken", database.Name.Trim()), database);
            }

            foreach (var credential in database.Credentials)
            {
                if (credential.Name.Trim().Length == 0)
                {
                    return (Loc.T("KpCred_NameRequired"), credential);
                }

                if (!credential.Model.IsComplete)
                {
                    return (Loc.F(IsKeeper ? "Keeper_CredIncomplete" : "KpCred_Incomplete", credential.Name.Trim()), credential);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Writes the bases and Identifiants back (Keeper: the Keeper Identifiants). Platforms of deleted
    /// Identifiants are unlinked afterwards (<see cref="UserSettings.UnlinkMissingCredentials"/>).
    /// </summary>
    public void Apply(UserSettings target)
    {
        if (IsKeeper)
        {
            target.KeeperCredentials = _bases[0].Credentials.Select(c => Trimmed(c, _bases[0])).ToList();
            return;
        }

        target.KeePassDatabases = _bases.Select(b =>
        {
            b.Model.Name = b.Model.Name.Trim();
            b.Model.Path = b.Model.Path.Trim();
            return b.Model;
        }).ToList();
        target.KeePassCredentials = _bases.SelectMany(b => b.Credentials.Select(c => Trimmed(c, b))).ToList();
    }

    private static KeePassCredential Trimmed(KeePassCredentialItem c, KeePassBaseItem b)
    {
        c.Model.DatabaseId = b.Id;
        c.Model.Name = c.Model.Name.Trim();
        c.Model.GroupPath = c.Model.GroupPath.Trim();
        if (c.Model.Mode == KeePassCredentialMode.Entry && c.Model.Entries.Count > 1)
        {
            c.Model.Entries = c.Model.Entries.Take(1).ToList();
        }

        return c.Model;
    }

    internal int UseCount(KeePassCredentialItem item) => KeePassMigration.UseCount(item.Model, _settings, _data);

    /// <summary>Names of the platforms whose PSM login comes from these Identifiants (as edited on the PSM page).</summary>
    internal IReadOnlyList<string> PlatformsOf(KeePassCredentialItem item) => _platformsUsing(item.Id);

    internal void Rebuild()
    {
        var selected = _selected;
        var filtered = IsFiltered;
        Items.Clear();
        foreach (var database in _bases)
        {
            var shown = database.Credentials.Where(c => !filtered || Matches(c)).ToList();
            if (filtered && shown.Count == 0)
            {
                continue;
            }

            if (!IsKeeper)
            {
                // Keeper: one vault, its Identifiants only.
                Items.Add(database);
            }

            database.Refresh();
            if (!database.IsExpanded && !filtered && !IsKeeper)
            {
                continue;
            }

            // Search: the groups open on what was found.
            foreach (var credential in shown)
            {
                Items.Add(credential);
                credential.Refresh();
            }
        }

        // Selection kept while it is shown; the editor on the right keeps it anyway while searching.
        _selected = selected is not null && (Items.Contains(selected) || filtered) ? selected : null;
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsFiltered));
        OnPropertyChanged(nameof(HasNoMatch));
        OnPropertyChanged(nameof(TotalLabel));
        OnPropertyChanged(nameof(LineCount));
        RaiseCommands();
    }

    /// <summary>A credential moved to another base (Base dropdown).</summary>
    internal void Move(KeePassCredentialItem credential, KeePassBaseItem to)
    {
        credential.Base.Credentials.Remove(credential);
        to.Credentials.Add(credential);
        credential.Base = to;
        credential.Model.DatabaseId = to.Id;
        ClearFilter();
        to.IsExpanded = true;
        Rebuild();
        Selected = credential;
    }

    private void RaiseCommands()
    {
        AddCredentialCommand.RaiseCanExecuteChanged();
        DeleteCommand.RaiseCanExecuteChanged();
        BrowsePathCommand.RaiseCanExecuteChanged();
        PickEntryCommand.RaiseCanExecuteChanged();
        AddEntriesCommand.RaiseCanExecuteChanged();
        LoadGroupsCommand.RaiseCanExecuteChanged();
    }

    private void AddBase()
    {
        if (_browseKdbx(string.Empty) is not { } path)
        {
            return;
        }

        var existing = _bases.FirstOrDefault(b => KeePassDatabase.SamePath(b.Path, path));
        if (existing is not null)
        {
            Select(existing.Id);
            return;
        }

        var name = KeePassDatabase.NameFromPath(path);
        var unique = name;
        for (var i = 2; _bases.Any(b => string.Equals(b.Name, unique, StringComparison.CurrentCultureIgnoreCase)); i++)
        {
            unique = $"{name} ({i})";
        }

        var item = new KeePassBaseItem(this, new KeePassDatabase { Name = unique, Path = path });
        _bases.Add(item);
        ClearFilter();
        Rebuild();
        Selected = item;
    }

    private void AddCredential(KeePassBaseItem? database)
    {
        if (database is null)
        {
            return;
        }

        var mode = ChooseMode is null ? KeePassCredentialMode.Entry : ChooseMode();
        if (mode is null)
        {
            return;
        }

        var name = Loc.F("KpCred_NewName", database.Name);
        var unique = name;
        for (var i = 2; database.Credentials.Any(c => string.Equals(c.Name, unique, StringComparison.CurrentCultureIgnoreCase)); i++)
        {
            unique = $"{name} ({i})";
        }

        var item = new KeePassCredentialItem(this, new KeePassCredential { DatabaseId = database.Id, Name = unique, Mode = mode.Value }, database);
        database.Credentials.Add(item);
        database.IsExpanded = true;
        ClearFilter();
        Rebuild();
        Selected = item;
    }

    private void DeleteSelected()
    {
        switch (_selected)
        {
            case KeePassBaseItem database:
                var uses = database.Credentials.Sum(UseCount) + database.Credentials.Sum(c => PlatformsOf(c).Count);
                var message = database.Credentials.Count == 0 ? Loc.F("KpBase_DeleteConfirm", database.Name)
                    : Loc.F("KpBase_DeleteWithCredentials", database.Name, database.Credentials.Count, uses);
                if (!_confirm(message))
                {
                    return;
                }

                _bases.Remove(database);
                break;
            case KeePassCredentialItem credential:
                var count = UseCount(credential) + PlatformsOf(credential).Count;
                if (!_confirm(count == 0 ? Loc.F("KpCred_DeleteConfirm", credential.Name) : Loc.F("KpCred_DeleteUsed", credential.Name, count)))
                {
                    return;
                }

                credential.Base.Credentials.Remove(credential);
                break;
            default:
                return;
        }

        Rebuild();
        Selected = Items.FirstOrDefault();
    }

    private void BrowsePath()
    {
        if (SelectedBase is { } database && _browseKdbx(database.Path) is { } path)
        {
            database.Path = path;
        }
    }

    private async Task PickEntryAsync(bool add)
    {
        if (SelectedCredential is not { } credential)
        {
            return;
        }

        _busy = true;
        RaiseCommands();
        try
        {
            var current = add ? null : credential.Model.Entries.FirstOrDefault()?.Uuid;
            if (await _pickEntry(credential.Base.Model, current) is not { } picked)
            {
                return;
            }

            if (add)
            {
                credential.AddEntry(picked);
            }
            else
            {
                credential.SetEntry(picked);
            }
        }
        finally
        {
            _busy = false;
            RaiseCommands();
        }
    }

    private void RemoveEntry(KeePassEntryRef? entry)
    {
        if (entry is not null)
        {
            SelectedCredential?.RemoveEntry(entry);
        }
    }

    private async Task LoadGroupsAsync()
    {
        if (SelectedCredential is not { } credential)
        {
            return;
        }

        _busy = true;
        RaiseCommands();
        try
        {
            if (await _listTree(credential.Base.Model) is { } tree)
            {
                credential.GroupChoices = tree.GroupPaths();
            }
        }
        finally
        {
            _busy = false;
            RaiseCommands();
        }
    }
}

/// <summary>A line of the list in Paramètres &gt; KeePass: a base or Identifiants.</summary>
public abstract class KeePassItem : ObservableObject
{
    public abstract string Id { get; }

    public abstract bool IsBase { get; }

    public void Refresh() => OnPropertyChanged(string.Empty);
}

public sealed class KeePassBaseItem : KeePassItem
{
    private readonly KeePassSettingsViewModel _owner;

    public KeePassBaseItem(KeePassSettingsViewModel owner, KeePassDatabase model)
    {
        _owner = owner;
        Model = model;
    }

    public KeePassDatabase Model { get; }

    public List<KeePassCredentialItem> Credentials { get; } = new();

    public override string Id => Model.Id;

    public override bool IsBase => true;

    /// <summary>Its Identifiants are shown under it (chevron on the base row).</summary>
    public bool IsExpanded { get; set; } = true;

    public string Name
    {
        get => Model.Name;
        set
        {
            Model.Name = value;
            OnPropertyChanged();
            foreach (var credential in Credentials)
            {
                credential.Refresh();
            }
        }
    }

    public string Path
    {
        get => Model.Path;
        set
        {
            Model.Path = value.Trim();
            OnPropertyChanged(string.Empty);
        }
    }

    /// <summary>The .kdbx is reachable from this computer.</summary>
    public bool FileFound => Model.Path.Length > 0 && File.Exists(Model.Path);

    public string FileState => Model.Path.Length == 0 ? Loc.T("KpBase_NoPath")
        : FileFound ? Loc.T("KpBase_Found") : Loc.T("KpBase_NotFound");

    public string CountLabel => Credentials.Count switch
    {
        0 => Loc.T("KpBase_NoCredential"),
        1 => Loc.T("KpBase_OneCredential"),
        var n => Loc.F("KpBase_Credentials", n),
    };

    public override string ToString() => Name;
}

public sealed class KeePassCredentialItem : KeePassItem
{
    private readonly KeePassSettingsViewModel _owner;
    private IReadOnlyList<string> _groupChoices = Array.Empty<string>();

    public KeePassCredentialItem(KeePassSettingsViewModel owner, KeePassCredential model, KeePassBaseItem database)
    {
        _owner = owner;
        Model = model;
        Base = database;
        if (model.GroupPath.Length > 0)
        {
            _groupChoices = new[] { model.GroupPath };
        }
    }

    public KeePassCredential Model { get; }

    public KeePassBaseItem Base { get; set; }

    public override string Id => Model.Id;

    public override bool IsBase => false;

    public string Name
    {
        get => Model.Name;
        set
        {
            Model.Name = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Base dropdown: moving Identifiants to another base keeps them, entries must be chosen again.</summary>
    public KeePassBaseItem SelectedBase
    {
        get => Base;
        set
        {
            if (value is null || value == Base)
            {
                return;
            }

            Model.Entries.Clear();
            Model.LastUsedUuid = null;
            _owner.Move(this, value);
            Refresh();
        }
    }

    public IReadOnlyList<KeePassBaseItem> BaseChoices => _owner.Bases;

    // The mode is chosen at "Nouvel identifiant" and then only shown (nobody switches modes).
    public bool IsEntry => Model.Mode == KeePassCredentialMode.Entry;

    public bool IsSelection => Model.Mode == KeePassCredentialMode.Selection;

    public bool IsList => Model.Mode == KeePassCredentialMode.List;

    /// <summary>Mode shown read-only: "Entrée précise" (Keeper: "Enregistrement précis"), "Sélection", "Toute la liste".</summary>
    public string ModeLabel => Model.Mode switch
    {
        KeePassCredentialMode.Selection => Loc.T("KpMode_Selection"),
        KeePassCredentialMode.List => Loc.T("KpMode_List"),
        _ => Loc.T(_owner.IsKeeper ? "Keeper_ModeRecord" : "KpMode_Entry"),
    };

    /// <summary>Mode Entry: the entry, else "Aucune entrée choisie".</summary>
    public string EntryPath => Model.Entries.FirstOrDefault() is { } e ? e.Path.Replace("\\", " \\ ", StringComparison.Ordinal) : Loc.T("KpCfg_NoEntry");

    public string EntryLogin => Model.Entries.FirstOrDefault() is { UserName.Length: > 0 } e ? Loc.F("KpAcc_Login", e.UserName) : string.Empty;

    public bool HasEntry => Model.Entries.Count > 0;

    /// <summary>Mode Selection: the ticked entries.</summary>
    public IReadOnlyList<KeePassEntryRef> Entries => Model.Entries.ToList();

    public string GroupPath
    {
        get => Model.GroupPath;
        set
        {
            Model.GroupPath = value ?? string.Empty;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Summary));
        }
    }

    public IReadOnlyList<string> GroupChoices
    {
        get => _groupChoices;
        set => Set(ref _groupChoices, value);
    }

    /// <summary>Second line in the list: "Entrée précise · Domaines \ AD – admin".</summary>
    public string Summary => Model.Mode switch
    {
        KeePassCredentialMode.Selection => Loc.F("KpMode_SelectionSummary", Model.Entries.Count,
            string.Join(", ", Model.Entries.Select(e => e.UserName.Length > 0 ? e.UserName : e.Title).Take(3))),
        KeePassCredentialMode.List => Model.GroupPath.Length > 0 ? Loc.F("KpMode_ListGroupSummary", Model.GroupPath) : Loc.T("KpMode_ListSummary"),
        _ => Model.Entries.FirstOrDefault() is { } e ? Loc.F("KpMode_EntrySummary", e.Path.Replace("\\", " \\ ", StringComparison.Ordinal)) : Loc.T("KpMode_EntryNone"),
    };

    public string ModeLabel => KeePassCredentialChoice.LabelOf(Model);

    public bool IsIncomplete => !Model.IsComplete;

    /// <summary>Compact row: "24 connexions", "PSM" (used by a platform) or "Non utilisés".</summary>
    public string UseShort
    {
        get
        {
            var count = _owner.UseCount(this);
            var platforms = _owner.PlatformsOf(this).Count;
            return count switch
            {
                0 when platforms == 0 => Loc.T("KpCred_Unused"),
                0 => "PSM",
                1 => Loc.T("KpCred_OneUse") + (platforms > 0 ? " · PSM" : string.Empty),
                _ => Loc.F("KpCred_Uses", count) + (platforms > 0 ? " · PSM" : string.Empty),
            };
        }
    }

    public bool IsUnused => _owner.UseCount(this) == 0 && _owner.PlatformsOf(this).Count == 0;

    /// <summary>"24 connexions", "plateforme PSM Windows", or "Non utilisés".</summary>
    public string UseLabel
    {
        get
        {
            var count = _owner.UseCount(this);
            var platforms = _owner.PlatformsOf(this);
            var parts = new List<string>();
            if (count > 0)
            {
                parts.Add(count == 1 ? Loc.T("KpCred_OneUse") : Loc.F("KpCred_Uses", count));
            }

            if (platforms.Count > 0)
            {
                parts.Add(Loc.F("KpCred_Platforms", string.Join(", ", platforms)));
            }

            return parts.Count == 0 ? Loc.T("KpCred_Unused") : string.Join(" · ", parts);
        }
    }

    public void SetEntry(KeePassEntryRef entry)
    {
        Model.Entries.Clear();
        Model.Entries.Add(entry);
        if (Name.StartsWith(Loc.F("KpCred_NewName", Base.Name), StringComparison.CurrentCulture))
        {
            // A new, unnamed Identifiants takes the entry's title.
            Model.Name = entry.Title;
        }

        Changed();
    }

    public void AddEntry(KeePassEntryRef entry)
    {
        if (!Model.Entries.Any(e => string.Equals(e.Uuid, entry.Uuid, StringComparison.OrdinalIgnoreCase)))
        {
            Model.Entries.Add(entry);
        }

        Changed();
    }

    public void RemoveEntry(KeePassEntryRef entry)
    {
        Model.Entries.RemoveAll(e => string.Equals(e.Uuid, entry.Uuid, StringComparison.OrdinalIgnoreCase));
        Changed();
    }

    private void Changed() => OnPropertyChanged(string.Empty);

    public override string ToString() => Name;
}
