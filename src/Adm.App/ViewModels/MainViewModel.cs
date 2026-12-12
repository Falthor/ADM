using System.IO;
using System.Collections.ObjectModel;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Logging;
using Adm.Core.Models;
using Adm.Core.Psm;
using Adm.Core.Storage;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IDialogService _dialogs;
    private readonly SettingsStore _settingsStore;
    private readonly HashSet<Guid> _expanded = new();
    private UserSettings _settings;
    private EntryStore _entryStore;
    private Workspace _workspace;
    private string _filter = string.Empty;
    private TreeItemViewModel? _selectedItem;
    private TabViewModel? _selectedTab;
    private string _status = string.Empty;
    private bool _isBusy;
    private bool _saveBlocked;

    public MainViewModel(IDialogService dialogs)
    {
        _dialogs = dialogs;
        _settingsStore = new SettingsStore(AppPaths.SettingsFile);
        _settings = _settingsStore.Load();
        _entryStore = CreateEntryStore(_settings);
        _workspace = LoadWorkspace();
        var migrated = MigrateKeePass(save: false);
        if (_settings.ApplyDefaultMethods(_workspace.ItConfig.Platforms) | migrated)
        {
            try
            {
                _settingsStore.Save(_settings);
            }
            catch (IOException)
            {
                // Applied again at the next start.
            }
        }

        // A damaged entries/settings file was replaced by its previous save: say so once the window is up.
        if (StorageRecovery.Take() is { Count: > 0 } recovered)
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                () => _dialogs.ShowInfo(string.Join(Environment.NewLine + Environment.NewLine, recovered.Select(r =>
                    Loc.F("Store_Recovered", r.Path, r.BackupTime.ToString("g", System.Globalization.CultureInfo.CurrentCulture), r.DamagedCopy)))));
        }

        // Paramètres > Accessibilité: sizes changed with Ctrl + wheel / Ctrl + "+" are saved at once
        // (not while Settings is open on a copy: OK saves it there).
        _settings.Accessibility ??= new AccessibilitySettings();
        Zoom.Apply(_settings.Accessibility);
        Zoom.Save = () =>
        {
            if (ReferenceEquals(Zoom.Current, _settings.Accessibility))
            {
                SaveSettingsQuietly();
            }
        };

        // "Automatique" icon colors follow the connection method of each entry (Settings > Appearance).
        EntryIcons.AutoKeyResolver = entry => AutoColors.KeyOf(entry, _workspace, _settings);
        Controls.AccountSearchBox.Recents = RecentSshAccounts;
        Controls.AccountSearchBox.Variables = () => _workspace.AccountVariables(VariableSystem.Linux);
        Controls.AccountSearchBox.Search = SearchSshAccountsAsync;
        Controls.AccountSearchBox.CanSearch = () => IsPvwaConnected;
        Controls.AccountSearchBox.PvwaHost = () => _workspace.ItConfig.ResolveEmergencyPvwaUrl() is { Length: > 0 } url && Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : string.Empty;
        Controls.AccountSearchBox.SignIn = async () => await EnsurePvwaAsync() is not null;
        SupportAccountSearch.IsConnected = () => IsPvwaConnected;
        SupportAccountSearch.SignIn = async url => await EnsurePvwaAsync(url) is not null;
        SupportAccountSearch.Search = SearchSupportAccountsAsync;
        SupportAccountSearch.LockOf = SupportAccountLockAsync;
        SupportAccountSearch.Confirm = message => _dialogs.Confirm(message);
        SupportAccountSearch.IsPvwaPlatform = id => id.Length > 0 && _settings.LoginModeOf(id) == PsmLoginMode.Pvwa;

        ConnectCommand = new RelayCommand(async _ => await ConnectSelectionAsync(), _ => CanConnectSelection());
        NewConnectionCommand = new RelayCommand(_ => NewConnection());
        NewFolderCommand = new RelayCommand(_ => NewFolder());
        EditCommand = new RelayCommand(_ => Edit(), _ => SelectedEntry is not null);
        DuplicateCommand = new RelayCommand(_ => Duplicate(), _ => SelectedEntry is not null);
        DeleteCommand = new RelayCommand(_ => DeleteSelection(), _ => SelectedEntries.Count > 0);
        SaveAsTemplateCommand = new RelayCommand(_ => SaveAsTemplate(), _ => SelectedEntry is ConnectionEntry);
        TemplatesCommand = new RelayCommand(_ => ManageTemplates());
        SettingsCommand = new RelayCommand(p => EditSettings(p as string));
        EmergencyCommand = new RelayCommand(_ => OpenEmergency());
        EmergencyEntryCommand = new RelayCommand(_ => OpenEmergencyForSelection(), _ => SelectedEntry is SessionEntry);
        CloseTabCommand = new RelayCommand(p => CloseTab(p as TabViewModel));
        ConnectEntryCommand = new RelayCommand(async p => await ConnectEntryAsync(p), _ => !IsBusy);
        EditEntryCommand = new RelayCommand(p => EditEntry(p));
        ToggleFavoriteCommand = new RelayCommand(_ => ToggleFavorite(), _ => SelectedEntry is not null);
        ShowHomeCommand = new RelayCommand(_ => ShowHome());
        QuickConnectCommand = new RelayCommand(async _ => await QuickConnectAsync(), _ => !IsBusy);
        ShowPaneCommand = new RelayCommand(p => Pane = p as string ?? PaneConnections);
        AddEntryCommand = new RelayCommand(_ => NewConnection());
        NewSessionCommand = new RelayCommand(_ => NewConnection("session"));
        QuickServerCommand = new RelayCommand(async p => await QuickServerAsync(p as string), _ => !IsBusy);
        RenameCommand = new RelayCommand(_ => BeginRename(), _ => SelectedEntry is not null);
        MoveCommand = new RelayCommand(_ => MoveSelection(), _ => SelectedEntries.Count > 0);
        PropertiesCommand = new RelayCommand(_ => Edit(), _ => SelectedEntry is not null);
        CopyEntryCommand = new RelayCommand(_ => CopySelection(), _ => SelectedEntries.Count > 0);
        PasteEntryCommand = new RelayCommand(_ => PasteSelection(), _ => CanPaste());
        CopyNameCommand = new RelayCommand(_ => CopyText(SelectedEntry?.Name), _ => SelectedEntry is not null);
        CopyHostCommand = new RelayCommand(_ => CopyText(SelectedEntry is SessionEntry s ? _workspace.AddressOf(s) : null), _ => SelectedEntry is SessionEntry);
        CopyCredentialsCommand = new RelayCommand(async _ => await CopyCredentialsAsync(CredentialPart.Both), _ => !IsBusy && SelectedEntry is RdpEntry);
        CopyUserNameCommand = new RelayCommand(async _ => await CopyCredentialsAsync(CredentialPart.UserName), _ => !IsBusy && SelectedEntry is RdpEntry);
        CopyPasswordCommand = new RelayCommand(async _ => await CopyCredentialsAsync(CredentialPart.Password), _ => !IsBusy && SelectedEntry is RdpEntry);
        ShowPasswordCommand = new RelayCommand(async _ => await ShowPasswordAsync(), _ => !IsBusy && SelectedEntry is RdpEntry);
        _keePassAccess = new KeePassAccess(this);
        _psmPasswords.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(HasPsmPasswords));
            OnPropertyChanged(nameof(PsmPasswordsLabel));
            OnPropertyChanged(nameof(PsmPasswordLabels));
        };
        ForgetPsmPasswordsCommand = new RelayCommand(_ => _psmPasswords.Clear(), _ => _psmPasswords.Count > 0);
        Home = new HomeTabViewModel(this);
        Tabs.Add(Home);
        SelectedTab = Home;
        Tabs.CollectionChanged += (_, _) =>
        {
            RefreshTabColors();
            RefreshHome();
            RefreshActiveSessions();
        };
        CloseCurrentTabCommand = new RelayCommand(_ => CloseTab(SelectedTab), _ => SelectedTab is not null);
        NextTabCommand = new RelayCommand(_ => MoveTab(1), _ => Tabs.Count > 1);
        PreviousTabCommand = new RelayCommand(_ => MoveTab(-1), _ => Tabs.Count > 1);
        ReconnectCommand = new RelayCommand(
            p => { if (SshFor(p) is { } ssh) { ssh.Reconnect(); } else { SessionFor(p)?.Reconnect(); } },
            p => SshFor(p)?.CanReconnect ?? SessionFor(p)?.CanReconnect == true);
        DisconnectCommand = new RelayCommand(p => CloseTab(TabFor(p)), p => TabFor(p) is not null);
        GoToSessionCommand = new RelayCommand(p => SelectedTab = TabFor(p), p => TabFor(p) is not null);
        UndockTabCommand = new RelayCommand(p => UndockOf(p)?.Execute(null), p => UndockOf(p)?.CanExecute(null) == true);
        FullScreenTabCommand = new RelayCommand(p => SessionFor(p)?.FullScreenCommand.Execute(null), p => SessionFor(p)?.FullScreenCommand.CanExecute(null) == true);
        ShowInTreeCommand = new RelayCommand(
            p => { if ((SessionFor(p)?.Entry.Id ?? GatewayFor(p)?.Entry.Id ?? SshFor(p)?.Entry.Id) is { } id) { SelectInTree(id); } },
            p => SessionFor(p) is not null || GatewayFor(p) is { IsEmergency: false } || SshFor(p) is not null);
        CloseOtherTabsCommand = new RelayCommand(p => CloseOtherTabs(p as TabViewModel), p => p is TabViewModel && Tabs.Count > 1);
        ImportCommand = new RelayCommand(_ => OpenImport(null));
        HistoryCommand = new RelayCommand(_ => OpenHistory());
        ExportCommand = new RelayCommand(_ => OpenExport(null));
        ImportHereCommand = new RelayCommand(_ => OpenImport(SelectedEntry as FolderEntry), _ => SelectedEntry is FolderEntry);
        ExportSelectedCommand = new RelayCommand(_ => OpenExport(SelectedEntry), _ => SelectedEntry is not null);
        JournalCommand = new RelayCommand(_ => OpenJournal());
        ExpandAllCommand = new RelayCommand(_ => SetAllExpanded(true));
        CollapseAllCommand = new RelayCommand(_ => SetAllExpanded(false));
        JournalSelectedCommand = new RelayCommand(_ => OpenJournal(SelectedEntry?.Id), _ => SelectedEntry is SessionEntry);

        RebuildTree();
        CloseStaleHistory();

        // SSO state of the top bar follows the PVWA idle timeout.
        var ssoTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        ssoTimer.Tick += (_, _) =>
        {
            RaisePvwaState();
            RaiseSshKeyState();
        };
        ssoTimer.Start();
        if (_workspace.Platforms.Count == 0)
        {
            Status = Loc.F("Main_NoPlatform", AppPaths.ItConfigFile);
        }
    }

    /// <summary>Raised when the user's shortcuts may have changed (after the settings dialog).</summary>
    public event EventHandler? ShortcutsChanged;

    /// <summary>The current user settings (read-only use).</summary>
    public UserSettings Settings => _settings;

    public RelayCommand CloseCurrentTabCommand { get; }

    public RelayCommand NextTabCommand { get; }

    public RelayCommand PreviousTabCommand { get; }

    public const string PaneConnections = "Connections";
    public const string PaneFavorites = "Favorites";
    public const string PaneRecent = "Recent";

    private readonly IKeePassAccess _keePassAccess;

    /// <summary>PSM passwords typed by hand and kept until ADM closes (memory only, DPAPI-encrypted).</summary>
    private readonly SessionPasswordCache _psmPasswords = new(Secrets.Protect, Secrets.Unprotect);

    public bool HasPsmPasswords => _psmPasswords.Count > 0;

    public string PsmPasswordsLabel => _psmPasswords.Count == 1 ? Loc.T("PsmPwd_KeptOne") : Loc.F("PsmPwd_KeptMany", _psmPasswords.Count);

    public IReadOnlyList<string> PsmPasswordLabels => _psmPasswords.Labels;

    public RelayCommand ForgetPsmPasswordsCommand { get; }

    /// <summary>Called when the main window closes.</summary>
    public void ForgetPsmPasswords() => _psmPasswords.Clear();
    private string _pane = PaneConnections;
    private string _quickText = string.Empty;
    private IReadOnlyList<EntryRow> _quickMatches = Array.Empty<EntryRow>();
    private EntryRow? _quickSelected;
    private IReadOnlyList<EntryRow> _favorites = Array.Empty<EntryRow>();
    private KeePassState _keePassState;
    private DateTime _keePassReadAt;

    public HomeTabViewModel Home { get; }

    public RelayCommand ConnectEntryCommand { get; }

    public RelayCommand EditEntryCommand { get; }

    public RelayCommand ToggleFavoriteCommand { get; }

    public RelayCommand ShowHomeCommand { get; }

    public RelayCommand QuickConnectCommand { get; }

    /// <summary>"Connexion rapide à un serveur…": parameter = server already typed (quick search text).</summary>
    public RelayCommand QuickServerCommand { get; }

    public RelayCommand ShowPaneCommand { get; }

    /// <summary>Left pane chosen in the rail: connections tree, favorites or recent connections.</summary>
    public string Pane
    {
        get => _pane;
        set
        {
            if (Set(ref _pane, value))
            {
                OnPropertyChanged(nameof(PaneTitle));
            }
        }
    }

    public string PaneTitle => Pane switch
    {
        PaneFavorites => Loc.T("Rail_Favorites"),
        PaneRecent => Loc.T("Rail_Recent"),
        _ => Loc.T("Rail_Connections"),
    };

    public IReadOnlyList<EntryRow> FavoriteRows
    {
        get => _favorites;
        private set => Set(ref _favorites, value);
    }

    public string UserInitials => UserIdentity.Initials;

    public string UserName => UserIdentity.DisplayName;

    public KeePassState KeePassState
    {
        get => _keePassState;
        private set
        {
            Set(ref _keePassState, value);
            OnPropertyChanged(nameof(KeePassLabel));
            OnPropertyChanged(nameof(KeePassToolTip));
        }
    }

    public string KeePassLabel => KeePassState switch
    {
        KeePassState.Unlocked => Loc.T("KeePass_Unlocked"),
        KeePassState.Unavailable => Loc.T("KeePass_Unavailable"),
        _ => Loc.T("KeePass_NotUsed"),
    };

    public string KeePassToolTip => KeePassState == KeePassState.Unlocked
        ? Loc.F("KeePass_LastRead", _keePassReadAt.ToString("t", Loc.Culture))
        : string.Join(", ", _settings.KeePassDatabases.Select(d => d.Name));

    public string NewEntryGesture => Shortcuts.Effective(_settings, ShortcutAction.NewEntry);

    public string NewFolderGesture => Shortcuts.Effective(_settings, ShortcutAction.NewFolder);

    /// <summary>Gesture shown in the quick connect box.</summary>
    public string QuickConnectGesture => Shortcuts.Effective(_settings, ShortcutAction.QuickConnect);

    /// <summary>Text of the quick connect box: matching connections are listed below it.</summary>
    public string QuickText
    {
        get => _quickText;
        set
        {
            if (Set(ref _quickText, value))
            {
                QuickMatches = FindQuickMatches(value);
                QuickSelected = QuickMatches.FirstOrDefault();
            }
        }
    }

    public IReadOnlyList<EntryRow> QuickMatches
    {
        get => _quickMatches;
        private set
        {
            Set(ref _quickMatches, value);
            OnPropertyChanged(nameof(HasQuickMatches));
            OnPropertyChanged(nameof(QuickNoMatch));
        }
    }

    public bool HasQuickMatches => QuickMatches.Count > 0;

    public bool QuickNoMatch => QuickMatches.Count == 0 && QuickText.Trim().Length > 0;

    public EntryRow? QuickSelected
    {
        get => _quickSelected;
        set => Set(ref _quickSelected, value);
    }

    private IReadOnlyList<EntryRow> FindQuickMatches(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            return Array.Empty<EntryRow>();
        }

        return _workspace.Data.Entries.OfType<SessionEntry>()
            .Select(c => (Entry: c, Address: _workspace.AddressOf(c)))
            .Select(x => (x.Entry, Rank: x.Entry.HasIdPrefix(text) ? 0 : Rank(x.Entry.Name, text) is var r && r < 9 ? r : Rank(x.Address, text) + 1))
            .Where(x => x.Rank < 9)
            .OrderBy(x => x.Rank)
            .ThenBy(x => x.Entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(8)
            .Select(x => EntryRow.From(_workspace, x.Entry))
            .ToList();

        static int Rank(string? value, string text) =>
            value is null ? 9
            : value.Equals(text, StringComparison.CurrentCultureIgnoreCase) ? 0
            : value.StartsWith(text, StringComparison.CurrentCultureIgnoreCase) ? 1
            : value.Contains(text, StringComparison.CurrentCultureIgnoreCase) ? 3
            : 9;
    }

    private async Task QuickConnectAsync()
    {
        if ((QuickSelected ?? QuickMatches.FirstOrDefault()) is { } row)
        {
            QuickText = string.Empty;
            await ConnectEntryAsync(row);
        }
    }

    private async Task QuickServerAsync(string? typed)
    {
        var server = (typed ?? string.Empty).Trim();
        var linux = TreeSystemFilter == TreeSystem.Linux;
        if (_dialogs.QuickServer(_workspace, CurrentFolderId, server, linux) is not { } answer)
        {
            return;
        }

        QuickText = string.Empty;
        if (answer.Save)
        {
            if (answer.Entry.ParentId is { } parent)
            {
                _expanded.Add(parent);
            }

            Upsert(answer.Entry);
        }

        await ConnectPsmAsync(answer.Entry);
    }

    private async Task ConnectEntryAsync(object? parameter)
    {
        if (parameter is EntryRow { Entry: FolderEntry folder })
        {
            SelectInTree(folder.Id);
            return;
        }

        var entry = parameter switch
        {
            SessionEntry c => c,
            EntryRow { Entry: SessionEntry s } => s,
            RecentRow r => r.Entry,
            _ => null,
        };
        if (entry is not null)
        {
            await ConnectAsync(entry);
        }
    }

    private void EditEntry(object? parameter)
    {
        if (parameter is EntryRow { Entry: FolderEntry folder })
        {
            SelectInTree(folder.Id);
            Edit();
            return;
        }

        var entry = parameter switch
        {
            SessionEntry c => c,
            EntryRow { Entry: SessionEntry s } => s,
            _ => null,
        };
        if (entry is not null)
        {
            SelectInTree(entry.Id);
            if (EditCopy(entry) is { } edited)
            {
                Upsert(edited);
            }
        }
    }

    private void ToggleFavorite()
    {
        if (SelectedEntry is { } entry)
        {
            entry.IsFavorite = !entry.IsFavorite;
            SaveAndRefresh(entry.Id);
        }
    }

    /// <summary>Workspace in use (it changes when the user picks another data file).</summary>
    internal Workspace CurrentWorkspace => _workspace;

    internal IDialogService Dialogs => _dialogs;

    /// <summary>Rail "Historique": the History tab.</summary>
    public RelayCommand HistoryCommand { get; }

    /// <summary>Rail "Importer" / "Exporter", and the folder or entry right-click items.</summary>
    public RelayCommand ImportCommand { get; }

    public RelayCommand ExportCommand { get; }

    public RelayCommand ImportHereCommand { get; }

    public RelayCommand ExportSelectedCommand { get; }

    /// <summary>Right-click on a folder "Tout développer": the folder and all its subfolders (no folder selected: the whole tree).</summary>
    public RelayCommand ExpandAllCommand { get; }

    /// <summary>Right-click on a folder "Tout réduire": the folder and all its subfolders (no folder selected: the whole tree).</summary>
    public RelayCommand CollapseAllCommand { get; }

    private void SetAllExpanded(bool expanded)
    {
        var start = SelectedEntry is FolderEntry folder ? Find(Tree, folder.Id) : null;
        IEnumerable<TreeItemViewModel> roots = start is null ? Tree : new[] { start };
        void Walk(TreeItemViewModel item)
        {
            if (item.Entry is not FolderEntry)
            {
                return;
            }

            item.IsExpanded = expanded;
            if (!IsFiltering)
            {
                if (expanded)
                {
                    _expanded.Add(item.Entry.Id);
                }
                else
                {
                    _expanded.Remove(item.Entry.Id);
                }
            }

            foreach (var child in item.Children)
            {
                Walk(child);
            }
        }

        foreach (var root in roots.ToList())
        {
            Walk(root);
        }
    }

    /// <summary>Opens the Journal tab (Paramètres › Journal › "Voir le journal").</summary>
    public RelayCommand JournalCommand { get; }

    /// <summary>Right-click "Voir dans le journal": the Journal tab filtered on the selected entry.</summary>
    public RelayCommand JournalSelectedCommand { get; }

    /// <summary>Opens the Import tab (one only), on <paramref name="folder"/> as destination when given.</summary>
    private void OpenImport(FolderEntry? folder)
    {
        if (Tabs.OfType<ImportTabViewModel>().FirstOrDefault() is { } tab)
        {
            if (folder is not null)
            {
                tab.UseDestination(folder.Id);
            }
            else
            {
                tab.StartOverIfDone();
            }
        }
        else
        {
            tab = new ImportTabViewModel(this, folder?.Id);
            Tabs.Add(tab);
        }

        SelectedTab = tab;
    }

    /// <summary>Opens the Export tab (one only), set on <paramref name="selection"/> when given.</summary>
    private void OpenExport(Entry? selection)
    {
        if (Tabs.OfType<ExportTabViewModel>().FirstOrDefault() is { } tab)
        {
            tab.Use(selection);
        }
        else
        {
            tab = new ExportTabViewModel(this, selection);
            Tabs.Add(tab);
        }

        SelectedTab = tab;
    }

    /// <summary>Adds the import to the user's file and saves.</summary>
    /// <summary>The user's settings, read only (import preview: KeePass bases already known).</summary>
    internal UserSettings CurrentSettings => _settings;

    internal Adm.Core.Transfer.ImportResult ApplyImport(Adm.Core.Transfer.ImportPackage package, Adm.Core.Transfer.ImportOptions options)
    {
        options.Settings = _settings;
        var result = Adm.Core.Transfer.ImportPlanner.Apply(_workspace.Data, package, options, _workspace.Platforms);
        if (result.CredentialsAdded > 0 || result.DatabasesAdded > 0 || result.PlatformLoginsSet > 0)
        {
            // KeePass bases and Identifiants of the file: Paramètres > KeePass; PSM login of a
            // platform that had none: Paramètres > Connexion PSM.
            SaveSettingsQuietly();
            OnPropertyChanged(nameof(KeePassToolTip));
            RefreshHome();
        }
        if (options.DestinationId is { } destination)
        {
            _expanded.Add(destination);
        }

        SaveAndRefresh(result.FirstId);
        return result;
    }

    /// <summary>"Voir dans l'arbre" after an import.</summary>
    internal void ShowImported(Guid? id)
    {
        if (id is { } entryId)
        {
            SelectInTree(entryId);
        }
    }

    private void ShowHome()
    {
        if (!Tabs.Contains(Home))
        {
            Tabs.Insert(0, Home);
        }

        SelectedTab = Home;
    }

    /// <summary>Selects an entry in the tree, opening its folders.</summary>
    private void SelectInTree(Guid id)
    {
        if (_workspace.Find(id) is { } entry)
        {
            foreach (var folder in _workspace.Ancestors(entry.ParentId))
            {
                _expanded.Add(folder.Id);
            }

            Pane = PaneConnections;
            RebuildTree(id);
        }
    }

    private void RefreshHome()
    {
        var sessions = Tabs.OfType<SessionTabViewModel>().ToList();
        Home.Refresh(_workspace, _settings, sessions);
        FavoriteRows = Home.Favorites;
        Tabs.OfType<HistoryTabViewModel>().FirstOrDefault()?.Refresh(_workspace, sessions);
    }

    /// <summary>History lines left open by a previous run that did not close normally.</summary>
    private void CloseStaleHistory()
    {
        var stale = _workspace.Data.History.Where(h => h.Ended is null).ToList();
        if (stale.Count > 0)
        {
            stale.ForEach(h => h.Ended = h.Started);
            SaveQuietly();
        }
    }

    private void SaveQuietly()
    {
        if (!_saveBlocked)
        {
            try
            {
                _entryStore.Save(_workspace.Data);
            }
            catch (IOException ex)
            {
                // History only: the next save will retry.
                AdmLog.Warn(LogCategory.Storage, "Fichier des entrées non enregistré (historique) : nouvel essai au prochain enregistrement.", ex);
            }
        }
    }

    /// <summary>Command run by a shortcut; null for actions the window handles itself.</summary>
    public RelayCommand? CommandFor(ShortcutAction action) => action switch
    {
        ShortcutAction.Connect => ConnectCommand,
        ShortcutAction.Home => ShowHomeCommand,
        ShortcutAction.AddEntry => AddEntryCommand,
        ShortcutAction.NewEntry => NewSessionCommand,
        ShortcutAction.NewFolder => NewFolderCommand,
        ShortcutAction.Edit => EditCommand,
        ShortcutAction.Rename => RenameCommand,
        ShortcutAction.Move => MoveCommand,
        ShortcutAction.Duplicate => DuplicateCommand,
        ShortcutAction.Delete => DeleteCommand,
        ShortcutAction.Properties => PropertiesCommand,
        ShortcutAction.ExpandAll => ExpandAllCommand,
        ShortcutAction.CollapseAll => CollapseAllCommand,
        ShortcutAction.CopyEntry => CopyEntryCommand,
        ShortcutAction.PasteEntry => PasteEntryCommand,
        ShortcutAction.CopyHost => CopyHostCommand,
        ShortcutAction.CopyUserName => CopyUserNameCommand,
        ShortcutAction.CopyPassword => CopyPasswordCommand,
        ShortcutAction.Templates => TemplatesCommand,
        ShortcutAction.Settings => SettingsCommand,
        ShortcutAction.CloseTab => CloseCurrentTabCommand,
        ShortcutAction.NextTab => NextTabCommand,
        ShortcutAction.PreviousTab => PreviousTabCommand,
        ShortcutAction.Reconnect => ReconnectCommand,
        ShortcutAction.EmergencyConnect => EmergencyEntryCommand,
        _ => null,
    };

    /// <summary>Reconnect, Disconnect… (tab menu, tree menu, shortcut).</summary>
    public RelayCommand ReconnectCommand { get; }

    public RelayCommand DisconnectCommand { get; }

    public RelayCommand GoToSessionCommand { get; }

    public RelayCommand FullScreenTabCommand { get; }

    public RelayCommand UndockTabCommand { get; }

    public RelayCommand ShowInTreeCommand { get; }

    public RelayCommand CloseOtherTabsCommand { get; }

    /// <summary>
    /// The session a command acts on: the tab given (tab menu), else the open session of the
    /// selected tree entry (tree menu), else the current tab (shortcut).
    /// </summary>
    private SessionTabViewModel? SessionFor(object? parameter) => parameter switch
    {
        SessionTabViewModel tab => tab,
        "tree" => SelectedEntry is SessionEntry entry ? OpenSessionOf(entry.Id) : null,
        _ => SelectedTab as SessionTabViewModel,
    };

    /// <summary>HTML5 gateway tab targeted by a menu: the tab itself, the tree selection ("tree"), or the current tab.</summary>
    private GatewayTabViewModel? GatewayFor(object? parameter) => parameter switch
    {
        GatewayTabViewModel tab => tab,
        "tree" => SelectedEntry is { } entry ? ActiveTabOf(entry.Id) as GatewayTabViewModel : null,
        TabViewModel => null,
        _ => SelectedTab as GatewayTabViewModel,
    };

    /// <summary>SSH tab targeted by a menu: the tab itself, the tree selection ("tree"), or the current tab.</summary>
    private SshTabViewModel? SshFor(object? parameter) => parameter switch
    {
        SshTabViewModel tab => tab,
        "tree" => SelectedEntry is { } entry ? ActiveTabOf(entry.Id) as SshTabViewModel : null,
        TabViewModel => null,
        _ => SelectedTab as SshTabViewModel,
    };

    /// <summary>RDP session, HTML5 gateway session or SSH session targeted by a menu.</summary>
    private TabViewModel? TabFor(object? parameter) => parameter switch
    {
        GatewayTabViewModel gateway => gateway,
        SshTabViewModel ssh => ssh,
        _ => (TabViewModel?)SessionFor(parameter) ?? (TabViewModel?)GatewayFor(parameter) ?? SshFor(parameter),
    };

    /// <summary>Détacher / Rattacher of an RDP session or of an HTML5 gateway session.</summary>
    private RelayCommand? UndockOf(object? parameter) => parameter is GatewayTabViewModel gateway
        ? gateway.UndockCommand
        : SessionFor(parameter)?.UndockCommand ?? GatewayFor(parameter)?.UndockCommand;

    /// <summary>Open tab of an entry: RDP/PSM session, or HTML5 gateway session ("PVWA (SSO)").</summary>
    private TabViewModel? ActiveTabOf(Guid entryId) =>
        (TabViewModel?)OpenSessionOf(entryId)
        ?? (TabViewModel?)Tabs.OfType<GatewayTabViewModel>().FirstOrDefault(t => !t.IsEmergency && !t.IsClosed && t.Entry.Id == entryId)
        ?? Tabs.OfType<SshTabViewModel>().FirstOrDefault(t => t.Entry.Id == entryId);

    /// <summary>Tree click on an entry with an open session: shows that session's tab. False when it has none.</summary>
    public bool ShowSessionOf(Entry entry)
    {
        if (ActiveTabOf(entry.Id) is not { } tab)
        {
            return false;
        }

        SelectedTab = tab;
        return true;
    }

    /// <summary>Entries with an open session are bold in the tree.</summary>
    private void RefreshActiveSessions()
    {
        var open = new HashSet<Guid>(Tabs.OfType<SessionTabViewModel>().Select(t => t.Entry.Id)
            .Concat(Tabs.OfType<GatewayTabViewModel>().Where(t => !t.IsEmergency && !t.IsClosed).Select(t => t.Entry.Id))
            .Concat(Tabs.OfType<SshTabViewModel>().Select(t => t.Entry.Id)));
        void Walk(IEnumerable<TreeItemViewModel> items)
        {
            foreach (var item in items)
            {
                item.HasSession = !item.IsFolder && open.Contains(item.Entry.Id);
                Walk(item.Children);
            }
        }

        Walk(Tree);
    }

    private SessionTabViewModel? OpenSessionOf(Guid entryId) =>
        Tabs.OfType<SessionTabViewModel>().FirstOrDefault(t => t.Entry.Id == entryId);

    /// <summary>True when the selected tree entry has an open session tab (menu: Go to session, Reconnect, Disconnect).</summary>
    public bool IsSelectedSessionOpen => SelectedEntry is SessionEntry entry && ActiveTabOf(entry.Id) is not null;

    /// <summary>"Se connecter" is shown for a session entry that has no open tab.</summary>
    public bool ShowConnectItem => IsMultiSelection ? SelectedEntries.Any(e => e is SessionEntry) : IsSessionSelected && !IsSelectedSessionOpen;

    private void CloseOtherTabs(TabViewModel? keep)
    {
        foreach (var tab in Tabs.Where(t => !ReferenceEquals(t, keep)).ToList())
        {
            CloseTab(tab);
        }

        if (keep is not null && Tabs.Contains(keep))
        {
            SelectedTab = keep;
        }
    }

    private void MoveTab(int step)
    {
        if (Tabs.Count == 0)
        {
            return;
        }

        var index = SelectedTab is null ? 0 : Tabs.IndexOf(SelectedTab);
        SelectedTab = Tabs[(index + step + Tabs.Count) % Tabs.Count];
    }

    public ObservableCollection<TreeItemViewModel> Tree { get; } = new();

    public ObservableCollection<TabViewModel> Tabs { get; } = new();

    public RelayCommand ConnectCommand { get; }

    public RelayCommand NewConnectionCommand { get; }

    public RelayCommand NewFolderCommand { get; }

    public RelayCommand EditCommand { get; }

    public RelayCommand DuplicateCommand { get; }

    public RelayCommand DeleteCommand { get; }

    public RelayCommand SaveAsTemplateCommand { get; }

    public RelayCommand TemplatesCommand { get; }

    public RelayCommand SettingsCommand { get; }

    /// <summary>Rail "Emergency": emergency accounts through the PVWA API.</summary>
    public RelayCommand EmergencyCommand { get; }

    /// <summary>Right-click "Connexion emergency…" (Ctrl+Shift+E): searched with the entry's address.</summary>
    public RelayCommand EmergencyEntryCommand { get; }

    public RelayCommand CloseTabCommand { get; }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => Set(ref _isBusy, value);
    }

    public string EntriesPath => _entryStore.Path;

    public string EntriesPathLabel => Loc.F("Main_FileLabel", _entryStore.Path);

    public string Filter
    {
        get => _filter;
        set
        {
            if (Set(ref _filter, value))
            {
                RebuildTree(SelectedItem?.Entry.Id);
                OnPropertyChanged(nameof(IsFiltering));
            }
        }
    }

    private TreeSystem _treeSystem = TreeSystem.All;

    /// <summary>Tree filter "Tous / Windows / Linux" (shown when there are Linux servers).</summary>
    public TreeSystem TreeSystemFilter
    {
        get => _treeSystem;
        set
        {
            if (Set(ref _treeSystem, value))
            {
                RebuildTree(SelectedItem?.Entry.Id);
            }
        }
    }

    /// <summary>"Tous / Windows / Linux" bound to the segmented choice: "All", "Windows", "Linux".</summary>
    public RelayCommand TreeSystemCommand => _treeSystemCommand ??= new RelayCommand(p =>
    {
        if (Enum.TryParse<TreeSystem>(p as string, out var system))
        {
            TreeSystemFilter = system;
        }
    });

    private RelayCommand? _treeSystemCommand;

    /// <summary>The filter is shown once a Linux server (PSM-SSH) exists.</summary>
    public bool HasLinuxEntries => _workspace.Data.Entries.Any(e => TreeItemViewModel.SystemOf(e) == TreeSystem.Linux);

    public TreeItemViewModel? SelectedItem
    {
        get => _selectedItem;
        set
        {
            Set(ref _selectedItem, value);
            OnAnchorChanged(value);
        }
    }

    public TabViewModel? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (Set(ref _selectedTab, value))
            {
                foreach (var tab in Tabs)
                {
                    tab.IsSelected = ReferenceEquals(tab, value);
                }
            }
        }
    }

    /// <summary>The selected entry for one-entry actions; null when several rows are selected.</summary>
    private Entry? SelectedEntry => IsMultiSelection ? null : SelectedItem?.Entry;

    /// <summary>Folder for new items: the selected folder, or the folder of the selected connection.</summary>
    private Guid? CurrentFolderId => SelectedItem?.Entry switch
    {
        FolderEntry f => f.Id,
        { } e => e.ParentId,
        _ => null,
    };

    /// <summary>True while the tree shows search results only.</summary>
    public bool IsFiltering => Filter.Trim().Length > 0;

    /// <summary>Search result clicked: clears the search and shows the entry in place in the full tree, selected.</summary>
    public void RevealEntry(Guid id)
    {
        _filter = string.Empty;
        OnPropertyChanged(nameof(Filter));
        OnPropertyChanged(nameof(IsFiltering));
        SelectInTree(id);
    }

    public void OnFolderExpanded(TreeItemViewModel item, bool expanded)
    {
        if (IsFiltering)
        {
            return;
        }

        if (expanded)
        {
            _expanded.Add(item.Entry.Id);
        }
        else
        {
            _expanded.Remove(item.Entry.Id);
        }
    }

    private void NewFolder() => NewFolder(FolderType.Folder);

    private void NewFolder(FolderType type)
    {
        var folder = _dialogs.EditFolder(new FolderEntry { ParentId = CurrentFolderId, FolderType = type }, _workspace, _settings.PersonalCredentials, _keePassAccess);
        if (folder is not null)
        {
            if (folder.ParentId is { } parent)
            {
                _expanded.Add(parent);
            }

            Upsert(folder);
        }
    }

    /// <summary>Import "Nouveau dossier…": asks a name and creates the folder in <paramref name="parentId"/>. Null when cancelled.</summary>
    internal Guid? CreateFolderNamed(Guid? parentId)
    {
        var name = _dialogs.AskText(Loc.T("Import_NewFolderTitle"), Loc.T("Nom"), Loc.T("Import_NewFolderDefault"))?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var folder = new FolderEntry { ParentId = parentId, Name = name };
        if (parentId is { } parent)
        {
            _expanded.Add(parent);
        }

        Upsert(folder);
        return folder.Id;
    }

    /// <summary>"Ajouter une entrée": type chooser (RDP, CyberArk PSM, folders) or a template, then its form.</summary>
    private void NewConnection(string? category = null)
    {
        var choice = _dialogs.ChooseNewEntry(_workspace, _settings.RecentEntryTypes, category);
        if (choice is null)
        {
            // Templates may have been edited from the dialog.
            SaveAndRefresh();
            return;
        }

        RememberEntryType(choice.Key);
        if (choice.FolderType is { } folderType)
        {
            NewFolder(folderType);
            return;
        }

        Entry? entry = choice.Key switch
        {
            NewEntryChoice.Rdp => _dialogs.EditRdp(new RdpEntry { ParentId = CurrentFolderId }, _workspace, _settings.PersonalCredentials, _keePassAccess),
            NewEntryChoice.VSphere when choice.Template is null =>
                _dialogs.EditConnection(new ConnectionEntry { ParentId = CurrentFolderId, Protocol = ConnectionProtocol.VSphere }, _workspace, _keePassAccess),
            NewEntryChoice.Linux when choice.Template is null =>
                _dialogs.EditConnection(new ConnectionEntry { ParentId = CurrentFolderId, Protocol = ConnectionProtocol.Ssh }, _workspace, _keePassAccess),
            _ => _dialogs.CreateConnection(_workspace, _keePassAccess, CurrentFolderId, choice.Template),
        };
        if (entry is null)
        {
            // Templates may have been edited from the dialog.
            SaveAndRefresh();
            return;
        }

        if (entry.ParentId is { } parent)
        {
            _expanded.Add(parent);
        }

        Upsert(entry);
    }

    private void Edit()
    {
        Entry? edited = SelectedEntry switch
        {
            FolderEntry f => _dialogs.EditFolder(EntryCloner.Clone(f), _workspace, _settings.PersonalCredentials, _keePassAccess),
            SessionEntry c => EditCopy(c),
            _ => null,
        };

        if (edited is not null)
        {
            Upsert(edited);
        }
    }

    private void Duplicate()
    {
        if (SelectedEntry is FolderEntry folder)
        {
            DuplicateFolder(folder);
            return;
        }

        if (SelectedEntry is not SessionEntry source)
        {
            return;
        }

        var copy = EntryCloner.Clone(source);
        copy.Id = Guid.NewGuid();
        copy.Name = Loc.F("Common_CopyName", source.Name);
        var edited = Edit(copy);
        if (edited is not null)
        {
            Upsert(edited);
        }
    }

    private void SaveAsTemplate()
    {
        if (SelectedEntry is not ConnectionEntry entry)
        {
            return;
        }

        var name = _dialogs.AskText(Loc.T("Enregistrer_Comme_Modele"), Loc.T("Nom_Du_Modele"), entry.Name);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        _workspace.Data.Templates.Add(EntryTemplate.FromEntry(entry, name.Trim()));
        SaveAndRefresh();
        Status = Loc.F("Main_TemplateSaved", name.Trim());
    }

    private void ManageTemplates()
    {
        if (_dialogs.ManageTemplates(_workspace))
        {
            SaveAndRefresh();
        }
    }

    /// <summary>Opens the form of a copy of the entry; the copy comes back on OK.</summary>
    private SessionEntry? EditCopy(SessionEntry entry) => Edit(EntryCloner.Clone(entry));

    private SessionEntry? Edit(SessionEntry entry) => entry switch
    {
        ConnectionEntry c => _dialogs.EditConnection(c, _workspace, _keePassAccess),
        RdpEntry r => _dialogs.EditRdp(r, _workspace, _settings.PersonalCredentials, _keePassAccess),
        _ => null,
    };

    private void RememberEntryType(string key)
    {
        var recent = _settings.RecentEntryTypes;
        recent.RemoveAll(k => k == key);
        recent.Insert(0, key);
        if (recent.Count > 8)
        {
            recent.RemoveRange(8, recent.Count - 8);
        }

        try
        {
            _settingsStore.Save(_settings);
        }
        catch (IOException)
        {
            // Only the "Recent" list of the chooser is lost.
        }
    }

    private async Task ConnectAsync()
    {
        if (SelectedEntry is SessionEntry entry)
        {
            await ConnectAsync(entry);
        }
    }

    private Task ConnectAsync(SessionEntry entry) => entry switch
    {
        ConnectionEntry c => ConnectPsmAsync(c),
        RdpEntry r => ConnectRdpAsync(r),
        _ => Task.CompletedTask,
    };

    /// <summary>
    /// Direct RDP: the tab opens at once, the credentials come from the entry, a folder,
    /// the personal credentials or KeePass, then the view starts the RDP client.
    /// </summary>
    private async Task ConnectRdpAsync(RdpEntry entry)
    {
        if (IsBusy)
        {
            return;
        }

        var resolved = _workspace.Resolve(entry);
        if (!resolved.IsValid)
        {
            AdmLog.Warn(LogCategory.Connection, "Entrée impossible à ouvrir : " + string.Join(", ", resolved.ProblemCodes), null, entry.Id);
            _dialogs.ShowError(Loc.F("Main_CannotOpen", entry.Name) + Environment.NewLine + string.Join(Environment.NewLine, resolved.Problems));
            return;
        }

        var credentials = resolved.Credentials!;
        string? userName = null;
        string? password = null;
        string source;
        switch (credentials.Mode)
        {
            case CredentialMode.LoginPassword:
                userName = resolved.UserName;
                password = Secrets.Unprotect(credentials.ProtectedPassword);
                source = resolved.CredentialsFrom is { } from ? Loc.F("Session_CredFolder", from.Name) : Loc.T("Session_CredEntry");
                break;
            case CredentialMode.Personal:
                userName = _settings.PersonalCredentials.UserName;
                password = Secrets.Unprotect(_settings.PersonalCredentials.ProtectedPassword);
                source = Loc.T("Cred_Personal");
                if (string.IsNullOrWhiteSpace(userName))
                {
                    AdmLog.Warn(LogCategory.Connection, "Identifiant personnel non renseigné (Paramètres › Mes identifiants).", null, entry.Id);
                    _dialogs.ShowError(Loc.T("Cred_PersonalNotSet"));
                    return;
                }

                break;
            default:
                source = _settings.FindCredential(credentials.KeePassCredentialId)?.Name ?? Loc.T("Cred_KeePass");
                break;
        }

        if (credentials.Mode != CredentialMode.KeePass && password is null)
        {
            AdmLog.Error(LogCategory.Security, "Mot de passe enregistré illisible (protection Windows DPAPI : autre utilisateur ou profil recréé).", null, entry.Id);
            _dialogs.ShowError(Loc.F("Main_PasswordUnreadable", entry.Name));
            return;
        }

        var tab = SessionTabViewModel.ForRdp(resolved, userName ?? string.Empty, source, EntryVisuals.Path(_workspace, entry.ParentId), EntryVisuals.FolderColor(_workspace, entry.ParentId));
        tab.CloseRequested += (_, _) => CloseTab(tab);
        Tabs.Add(tab);
        SelectedTab = tab;

        if (credentials.Mode == CredentialMode.KeePass)
        {
            var read = await ReadCredentialAsync(credentials.KeePassCredentialId, entry.Name);
            if (read is null)
            {
                CloseTab(tab);
                return;
            }

            if (!Tabs.Contains(tab))
            {
                return;
            }

            userName = read.Credential.UserName;
            password = read.Credential.Password;
        }

        tab.History = _workspace.Data.AddHistory(entry, userName ?? string.Empty, DateTimeOffset.Now);
        SaveQuietly();
        tab.Start(RdpSessionSettings.ForDirect(resolved, userName ?? string.Empty, password ?? string.Empty), $"{source} ({userName})");
        RefreshHome();
    }

    /// <summary>
    /// Opens a tab at once with the steps card, reads the PSM login in KeePass, then lets
    /// the tab's view start the RDP client.
    /// </summary>
    private async Task ConnectPsmAsync(ConnectionEntry entry)
    {
        if (IsBusy)
        {
            return;
        }

        var resolved = _workspace.Resolve(entry);
        if (!resolved.IsValid)
        {
            AdmLog.Warn(LogCategory.Connection, "Entrée impossible à ouvrir : " + string.Join(", ", resolved.ProblemCodes), null, entry.Id);
            _dialogs.ShowError(Loc.F("Main_CannotOpen", entry.Name) + Environment.NewLine + string.Join(Environment.NewLine, resolved.Problems));
            return;
        }

        var platform = resolved.Platform!;
        // The PSM login always comes from the platform (Paramètres > Connexion PSM): one CyberArk
        // account per user. A login once saved on an entry (earlier builds) is no longer used.
        string? credentialId = null;
        if (resolved.UsesPsmp)
        {
            // Linux server: SSH through the PSMP, MFA caching key, terminal in the tab.
            ConnectPsmp(entry, resolved, platform);
            return;
        }

        if (credentialId is null && _settings.LoginModeOf(platform.Id) == PsmLoginMode.Pvwa)
        {
            await ConnectPvwaAsync(entry, resolved, platform);
            return;
        }

        if (credentialId is null && _settings.LoginModeOf(platform.Id) == PsmLoginMode.Manual)
        {
            ConnectPsmManual(entry, resolved, platform, _settings.PlatformManualLogins[platform.Id]);
            return;
        }

        if (credentialId is null && !_settings.PlatformKeePassCredentials.TryGetValue(platform.Id, out credentialId))
        {
            AdmLog.Warn(LogCategory.Config, $"Plateforme {platform.Id} : aucun identifiant PSM choisi (Paramètres › Connexion PSM).", null, entry.Id);
            _dialogs.ShowError(Loc.F("Main_NoKeePassEntry", platform.Name));
            return;
        }

        var fromKeeper = _settings.IsKeeperCredential(credentialId);
        var credentialName = _settings.FindAnyCredential(credentialId)?.Name ?? Loc.T(fromKeeper ? "Cred_Keeper" : "Cred_KeePass");
        var tab = SessionTabViewModel.ForPsm(resolved, EntryVisuals.Path(_workspace, entry.ParentId), EntryVisuals.FolderColor(_workspace, entry.ParentId),
            firstStep: fromKeeper ? "Session_StepKeeper" : null);
        tab.CloseRequested += (_, _) => CloseTab(tab);
        Tabs.Add(tab);
        SelectedTab = tab;

        var credential = await ReadCredentialAsync(credentialId, entry.Name);
        if (credential is null)
        {
            CloseTab(tab);
            return;
        }

        if (!Tabs.Contains(tab))
        {
            // Closed by the user while KeePass was asking for the master password.
            return;
        }

        _workspace.UserName = credential.Credential.UserName;
        tab.History = _workspace.Data.AddHistory(entry, resolved.Account, DateTimeOffset.Now);
        SaveQuietly();
        tab.Start(
            RdpSessionSettings.ForPsm(resolved, credential.Credential),
            $"{credentialName} ({credential.Credential.UserName})");
        RefreshHome();
    }

    /// <summary>
    /// PSM login typed by hand: the password kept in memory, else asked now. Never saved.
    /// A password refused by the server is forgotten, so the next attempt asks again.
    /// </summary>
    private void ConnectPsmManual(ConnectionEntry entry, ResolvedConnection resolved, Platform platform, string userName)
    {
        var credential = _psmPasswords.Get(platform.Id, userName) ?? AskPsmPassword(entry, platform, userName);
        if (credential is null)
        {
            return;
        }

        var tab = SessionTabViewModel.ForPsm(resolved, EntryVisuals.Path(_workspace, entry.ParentId), EntryVisuals.FolderColor(_workspace, entry.ParentId), manualPassword: true);
        tab.CloseRequested += (_, _) => CloseTab(tab);
        tab.CredentialsRejected += (_, _) => _psmPasswords.Forget(platform.Id);
        tab.AskNewCredentials = () => AskPsmPassword(entry, platform, userName) is { } fresh
            ? (RdpSessionSettings.ForPsm(resolved, fresh), PsmCredentialsDetail(fresh))
            : null;
        Tabs.Add(tab);
        SelectedTab = tab;

        _workspace.UserName = credential.UserName;
        tab.History = _workspace.Data.AddHistory(entry, resolved.Account, DateTimeOffset.Now);
        SaveQuietly();
        tab.Start(RdpSessionSettings.ForPsm(resolved, credential), PsmCredentialsDetail(credential));
        RefreshHome();
    }

    private static string PsmCredentialsDetail(PsmCredential credential) => $"{Loc.T("PsmPwd_Source")} ({credential.UserName})";

    /// <summary>"Mot de passe PSM" window; keeps the password in memory when the box is ticked.</summary>
    private PsmCredential? AskPsmPassword(ConnectionEntry entry, Platform platform, string userName)
    {
        var answer = _dialogs.AskPsmPassword(platform.Name, entry.Name, platform.PsmHost, userName);
        if (answer is null)
        {
            return null;
        }

        if (answer.Keep)
        {
            _psmPasswords.Keep(platform.Id, platform.Name, answer.Credential);
        }
        else
        {
            _psmPasswords.Forget(platform.Id);
        }

        return answer.Credential;
    }

    private void CloseTab(TabViewModel? tab)
    {
        if (tab is null)
        {
            return;
        }

        var index = Tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        (tab as EmergencyTabViewModel)?.StopClock();
        if (tab is JournalTabViewModel journal)
        {
            journal.IsClosed = true;
            journal.Stop();
        }

        if (tab is GatewayTabViewModel gateway)
        {
            gateway.IsClosed = true;
        }

        if (tab is SessionTabViewModel { History: { Ended: null } history })
        {
            history.Ended = DateTimeOffset.Now;
            SaveQuietly();
        }

        if (tab is SshTabViewModel ssh)
        {
            ssh.Stop();
            if (ssh.History is { Ended: null } sshHistory)
            {
                sshHistory.Ended = DateTimeOffset.Now;
                SaveQuietly();
            }
        }

        Tabs.RemoveAt(index);
        if (Tabs.Count == 0)
        {
            // Never an empty window: the home page comes back.
            Tabs.Add(Home);
        }

        if (ReferenceEquals(SelectedTab, tab) || SelectedTab is null || !Tabs.Contains(SelectedTab))
        {
            SelectedTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        }
    }

    /// <summary>Journal tab (one only), filtered on <paramref name="entry"/> when given.</summary>
    public void OpenJournal(Guid? entry = null)
    {
        if (Tabs.OfType<JournalTabViewModel>().FirstOrDefault() is not { } tab)
        {
            tab = new JournalTabViewModel(this);
            Tabs.Add(tab);
        }

        if (entry is not null)
        {
            tab.FilterEntry(entry);
        }

        SelectedTab = tab;
    }

    /// <summary>Text of "Copier les infos de diagnostic" and of the support export (without names nor paths).</summary>
    public string DiagnosticsText(bool forSupport) =>
        Diagnostics.Build(_workspace, _settings, _keeper?.IsOpen, forSupport);

    /// <summary>Applies the journal level of the settings (and IT's retention).</summary>
    private void ApplyJournalLevel()
    {
        var level = _settings.EffectiveLogLevel(_workspace.ItConfig);
        if (level != AdmLog.MinLevel)
        {
            AdmLog.Info(LogCategory.App, "Niveau du journal : " + AdmLog.LevelText(level) + ".");
        }

        AdmLog.Configure(level, _workspace.ItConfig.LogRetentionDays);
    }

    /// <summary>Opens the settings, on <paramref name="page"/> when given (see SettingsDialog.ShowPage).</summary>
    private void EditSettings(string? page = null)
    {
        var variables = _workspace.Data.Variables.Select(v => v.Clone()).ToList();
        var edited = _dialogs.EditSettings(_settings.Clone(), variables, _workspace, ListBaseAsync, new KeeperSession(this), page);
        if (edited is null)
        {
            // Accessibilité is previewed live: back to the saved sizes.
            Zoom.Apply(_settings.Accessibility);
            if (_dialogs.SettingsAskedJournal)
            {
                OpenJournal();
            }

            return;
        }

        // Variables belong to the current data file: save them there before any switch of file.
        _workspace.Data.Variables = variables;
        SaveAndRefresh();

        _settingsStore.Save(edited);
        var entriesChanged = !string.Equals(edited.EntriesPath, _settings.EntriesPath, StringComparison.OrdinalIgnoreCase);
        _settings = edited;
        if (entriesChanged)
        {
            _entryStore = CreateEntryStore(_settings);
            _workspace = LoadWorkspace();
            MigrateKeePass(save: true);
            OnPropertyChanged(nameof(EntriesPath));
            OnPropertyChanged(nameof(EntriesPathLabel));
            RebuildTree();
        }

        ThemeManager.Apply(_settings);
        _settings.Accessibility ??= new AccessibilitySettings();
        Zoom.Apply(_settings.Accessibility);
        ApplyJournalLevel();
        OnThemeChanged();
        RefreshHome();
        OnPropertyChanged(nameof(QuickConnectGesture));
        OnPropertyChanged(nameof(NewEntryGesture));
        OnPropertyChanged(nameof(Gestures));
        OnPropertyChanged(nameof(NewFolderGesture));
        OnPropertyChanged(nameof(KeePassToolTip));
        ShortcutsChanged?.Invoke(this, EventArgs.Empty);
        if (_dialogs.SettingsAskedJournal)
        {
            OpenJournal();
        }
    }

    private void Upsert(Entry entry)
    {
        var entries = _workspace.Data.Entries;
        var index = entries.FindIndex(e => e.Id == entry.Id);
        if (index >= 0)
        {
            entries[index] = entry;
        }
        else
        {
            entries.Add(entry);
        }

        SaveAndRefresh(entry.Id);
    }

    private void SaveAndRefresh(Guid? select = null)
    {
        if (_saveBlocked)
        {
            AdmLog.Error(LogCategory.Storage, "Enregistrement bloqué : le fichier des entrées n'a pas pu être lu au démarrage.");
            _dialogs.ShowError(Loc.F("Main_SaveBlocked", _entryStore.Path));
            RebuildTree(select);
            return;
        }

        _entryStore.Save(_workspace.Data);
        RebuildTree(select ?? SelectedItem?.Entry.Id);
    }

    /// <summary>Theme changed: colors computed in view models are rebuilt.</summary>
    public void OnThemeChanged()
    {
        RebuildTree(SelectedEntry?.Id);
    }

    private void RebuildTree(Guid? select = null)
    {
        Tree.Clear();
        foreach (var item in TreeItemViewModel.Build(_workspace, Filter, _expanded, TreeSystemFilter))
        {
            Tree.Add(item);
        }

        if (select is { } id && Find(Tree, id) is { } selected)
        {
            selected.IsSelected = true;
        }

        ApplySelectionMarks();
        RefreshActiveSessions();
        RefreshTabColors();
        OnPropertyChanged(nameof(HasLinuxEntries));

        RefreshHome();
        QuickMatches = FindQuickMatches(QuickText);
    }

    /// <summary>Tab color (Appearance › Tab) of each session tab, from its entry as saved now.</summary>
    private void RefreshTabColors()
    {
        foreach (var tab in Tabs)
        {
            Entry? entry = tab switch
            {
                SessionTabViewModel session => session.Entry,
                GatewayTabViewModel gateway => gateway.Entry,
                SshTabViewModel ssh => ssh.Entry,
                _ => null,
            };
            tab.TabColor = entry is null || _workspace.EffectiveTabColor(_workspace.Find(entry.Id) ?? entry) is not { } color ? null : ThemeManager.Adapt(color);
        }
    }

    private static TreeItemViewModel? Find(IEnumerable<TreeItemViewModel> items, Guid id)
    {
        foreach (var item in items)
        {
            if (item.Entry.Id == id)
            {
                return item;
            }

            if (Find(item.Children, id) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private Workspace LoadWorkspace()
    {
        DataFile data;
        _saveBlocked = false;
        try
        {
            data = _entryStore.Load();
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or IOException)
        {
            AdmLog.Error(LogCategory.Storage, "Fichier des entrées illisible : enregistrement bloqué jusqu'au prochain démarrage.", ex);
            _dialogs.ShowError(ex.Message);
            _saveBlocked = true;
            data = new DataFile();
        }

        AdmLog.BaseId = data.Id == Guid.Empty ? null : data.Id;
        if (!_saveBlocked)
        {
            AdmLog.Info(LogCategory.Storage, $"Fichier des entrées chargé : {data.Entries.Count(e => e is SessionEntry)} entrée(s), {data.Entries.Count(e => e is FolderEntry)} dossier(s){(string.IsNullOrWhiteSpace(_settings.EntriesPath) ? string.Empty : ", emplacement personnalisé")}.");
        }

        return new Workspace(data, ItConfigStore.Load(AppPaths.ItConfigFile), Environment.UserName);
    }

    private static EntryStore CreateEntryStore(UserSettings settings) =>
        new(string.IsNullOrWhiteSpace(settings.EntriesPath) ? AppPaths.DefaultEntriesFile : settings.EntriesPath);
}

public enum KeePassState
{
    NotUsed,
    Unlocked,
    Unavailable,
}
