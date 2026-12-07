using System.Collections.ObjectModel;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Storage;

namespace Adm.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly IDialogService _dialogs;
    private readonly SettingsStore _settingsStore;
    private UserSettings _settings;
    private EntryStore _entryStore;
    private DataFile _data;
    private string _filter = string.Empty;
    private TreeItemViewModel? _selectedItem;
    private SessionTabViewModel? _selectedTab;

    public MainViewModel(IDialogService dialogs)
    {
        _dialogs = dialogs;
        _settingsStore = new SettingsStore(AppPaths.SettingsFile);
        _settings = _settingsStore.Load();
        _entryStore = CreateEntryStore(_settings);
        _data = _entryStore.Load();

        NewPsmServerCommand = new RelayCommand(_ => NewPsmServer());
        NewConnectionCommand = new RelayCommand(_ => NewConnection());
        EditCommand = new RelayCommand(_ => Edit(), _ => SelectedItem?.Entry is not null);
        DeleteCommand = new RelayCommand(_ => Delete(), _ => SelectedItem?.Entry is not null);
        ConnectCommand = new RelayCommand(_ => Connect(), _ => SelectedItem?.Entry is PsmConnectionEntry);
        SettingsCommand = new RelayCommand(_ => EditSettings());
        CloseTabCommand = new RelayCommand(p => CloseTab(p as SessionTabViewModel));

        RebuildTree();
    }

    public ObservableCollection<TreeItemViewModel> Tree { get; } = new();

    public ObservableCollection<SessionTabViewModel> Tabs { get; } = new();

    public RelayCommand NewPsmServerCommand { get; }

    public RelayCommand NewConnectionCommand { get; }

    public RelayCommand EditCommand { get; }

    public RelayCommand DeleteCommand { get; }

    public RelayCommand ConnectCommand { get; }

    public RelayCommand SettingsCommand { get; }

    public RelayCommand CloseTabCommand { get; }

    public string EntriesPath => _entryStore.Path;

    public string Filter
    {
        get => _filter;
        set
        {
            if (Set(ref _filter, value))
            {
                RebuildTree();
            }
        }
    }

    public TreeItemViewModel? SelectedItem
    {
        get => _selectedItem;
        set => Set(ref _selectedItem, value);
    }

    public SessionTabViewModel? SelectedTab
    {
        get => _selectedTab;
        set => Set(ref _selectedTab, value);
    }

    private IReadOnlyList<PsmServerEntry> PsmServers =>
        _data.Entries.OfType<PsmServerEntry>().OrderBy(p => p.Name).ToList();

    private string CurrentFolder => SelectedItem?.FolderPath ?? string.Empty;

    private void NewPsmServer()
    {
        var edited = _dialogs.EditPsmServer(new PsmServerEntry { Folder = CurrentFolder });
        if (edited is not null)
        {
            Upsert(edited);
        }
    }

    private void NewConnection()
    {
        var servers = PsmServers;
        if (servers.Count == 0)
        {
            _dialogs.ShowError("Crée d'abord une entrée « Serveur CyberArk PSM ».");
            return;
        }

        var edited = _dialogs.EditConnection(new PsmConnectionEntry { Folder = CurrentFolder, PsmServerId = servers[0].Id }, servers);
        if (edited is not null)
        {
            Upsert(edited);
        }
    }

    private void Edit()
    {
        Entry? edited = SelectedItem?.Entry switch
        {
            PsmServerEntry s => _dialogs.EditPsmServer(EntryCloner.Clone(s)),
            PsmConnectionEntry c => _dialogs.EditConnection(EntryCloner.Clone(c), PsmServers),
            _ => null,
        };

        if (edited is not null)
        {
            Upsert(edited);
        }
    }

    private void Delete()
    {
        if (SelectedItem?.Entry is not { } entry)
        {
            return;
        }

        if (entry is PsmServerEntry psm && _data.Entries.OfType<PsmConnectionEntry>().Any(c => c.PsmServerId == psm.Id))
        {
            _dialogs.ShowError($"« {psm.Name} » est utilisé par des connexions. Modifie ou supprime-les d'abord.");
            return;
        }

        if (_dialogs.Confirm($"Supprimer « {entry.Name} » ?"))
        {
            _data.Entries.RemoveAll(e => e.Id == entry.Id);
            SaveAndRefresh();
        }
    }

    private void Connect()
    {
        if (SelectedItem?.Entry is not PsmConnectionEntry connection)
        {
            return;
        }

        var psm = _data.Entries.OfType<PsmServerEntry>().FirstOrDefault(p => p.Id == connection.PsmServerId);
        if (psm is null)
        {
            _dialogs.ShowError($"Le serveur PSM de « {connection.Name} » est introuvable.");
            return;
        }

        var tab = new SessionTabViewModel(connection, psm);
        Tabs.Add(tab);
        SelectedTab = tab;
    }

    private void CloseTab(SessionTabViewModel? tab)
    {
        if (tab is not null)
        {
            Tabs.Remove(tab);
        }
    }

    private void EditSettings()
    {
        var edited = _dialogs.EditSettings(new UserSettings
        {
            KeePassPath = _settings.KeePassPath,
            EntriesPath = _settings.EntriesPath,
        });

        if (edited is null)
        {
            return;
        }

        _settingsStore.Save(edited);
        var entriesChanged = !string.Equals(edited.EntriesPath, _settings.EntriesPath, StringComparison.OrdinalIgnoreCase);
        _settings = edited;
        if (entriesChanged)
        {
            _entryStore = CreateEntryStore(_settings);
            _data = _entryStore.Load();
            OnPropertyChanged(nameof(EntriesPath));
            RebuildTree();
        }
    }

    private void Upsert(Entry entry)
    {
        var index = _data.Entries.FindIndex(e => e.Id == entry.Id);
        if (index >= 0)
        {
            _data.Entries[index] = entry;
        }
        else
        {
            _data.Entries.Add(entry);
        }

        SaveAndRefresh();
    }

    private void SaveAndRefresh()
    {
        _entryStore.Save(_data);
        RebuildTree();
    }

    private void RebuildTree()
    {
        Tree.Clear();
        foreach (var item in TreeItemViewModel.FromFolder(FolderNode.Build(_data.Entries, Filter)))
        {
            Tree.Add(item);
        }
    }

    private static EntryStore CreateEntryStore(UserSettings settings) =>
        new(string.IsNullOrWhiteSpace(settings.EntriesPath) ? AppPaths.DefaultEntriesFile : settings.EntriesPath);
}
