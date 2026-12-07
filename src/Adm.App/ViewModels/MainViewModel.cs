using System.IO;
using System.Collections.ObjectModel;
using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Models;
using Adm.Core.Psm;
using Adm.Core.Storage;

namespace Adm.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly IDialogService _dialogs;
    private readonly SettingsStore _settingsStore;
    private readonly HashSet<Guid> _expanded = new();
    private UserSettings _settings;
    private EntryStore _entryStore;
    private Workspace _workspace;
    private string _filter = string.Empty;
    private TreeItemViewModel? _selectedItem;
    private SessionTabViewModel? _selectedTab;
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

        ConnectCommand = new RelayCommand(async _ => await ConnectAsync(), _ => !IsBusy && SelectedEntry is ConnectionEntry);
        NewConnectionCommand = new RelayCommand(_ => NewConnection());
        NewFolderCommand = new RelayCommand(_ => NewFolder());
        EditCommand = new RelayCommand(_ => Edit(), _ => SelectedEntry is not null);
        DuplicateCommand = new RelayCommand(_ => Duplicate(), _ => SelectedEntry is ConnectionEntry);
        DeleteCommand = new RelayCommand(_ => Delete(), _ => SelectedEntry is not null);
        SaveAsTemplateCommand = new RelayCommand(_ => SaveAsTemplate(), _ => SelectedEntry is ConnectionEntry);
        TemplatesCommand = new RelayCommand(_ => ManageTemplates());
        SettingsCommand = new RelayCommand(_ => EditSettings());
        EmergencyCommand = new RelayCommand(_ => { }, _ => false);
        CloseTabCommand = new RelayCommand(p => CloseTab(p as SessionTabViewModel));

        RebuildTree();
        if (_workspace.Platforms.Count == 0)
        {
            Status = $"Aucune plateforme CyberArk configurée : fichier {AppPaths.ItConfigFile} absent ou vide. Contacte l'équipe IT.";
        }
    }

    public ObservableCollection<TreeItemViewModel> Tree { get; } = new();

    public ObservableCollection<SessionTabViewModel> Tabs { get; } = new();

    public RelayCommand ConnectCommand { get; }

    public RelayCommand NewConnectionCommand { get; }

    public RelayCommand NewFolderCommand { get; }

    public RelayCommand EditCommand { get; }

    public RelayCommand DuplicateCommand { get; }

    public RelayCommand DeleteCommand { get; }

    public RelayCommand SaveAsTemplateCommand { get; }

    public RelayCommand TemplatesCommand { get; }

    public RelayCommand SettingsCommand { get; }

    /// <summary>Emergency accounts through the PVWA API: next step, disabled for now.</summary>
    public RelayCommand EmergencyCommand { get; }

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

    private Entry? SelectedEntry => SelectedItem?.Entry;

    /// <summary>Folder for new items: the selected folder, or the folder of the selected connection.</summary>
    private Guid? CurrentFolderId => SelectedEntry switch
    {
        FolderEntry f => f.Id,
        { } e => e.ParentId,
        _ => null,
    };

    public void OnFolderExpanded(TreeItemViewModel item, bool expanded)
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

    private void NewFolder()
    {
        var folder = _dialogs.EditFolder(new FolderEntry { ParentId = CurrentFolderId }, _workspace);
        if (folder is not null)
        {
            if (folder.ParentId is { } parent)
            {
                _expanded.Add(parent);
            }

            Upsert(folder);
        }
    }

    private void NewConnection()
    {
        var entry = _dialogs.CreateConnection(_workspace, CurrentFolderId);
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
            FolderEntry f => _dialogs.EditFolder(EntryCloner.Clone(f), _workspace),
            ConnectionEntry c => _dialogs.EditConnection(EntryCloner.Clone(c), _workspace, TemplateName(c)),
            _ => null,
        };

        if (edited is not null)
        {
            Upsert(edited);
        }
    }

    private void Duplicate()
    {
        if (SelectedEntry is not ConnectionEntry source)
        {
            return;
        }

        var copy = EntryCloner.Clone(source);
        copy.Id = Guid.NewGuid();
        copy.Name = source.Name + " (copie)";
        var edited = _dialogs.EditConnection(copy, _workspace, TemplateName(source));
        if (edited is not null)
        {
            Upsert(edited);
        }
    }

    private void Delete()
    {
        if (SelectedEntry is not { } entry)
        {
            return;
        }

        var message = entry is FolderEntry && _workspace.Children(entry.Id).Any()
            ? $"Supprimer le dossier « {entry.Name} » et tout son contenu ?"
            : $"Supprimer « {entry.Name} » ?";
        if (_dialogs.Confirm(message))
        {
            _workspace.Remove(entry);
            SaveAndRefresh();
        }
    }

    private void SaveAsTemplate()
    {
        if (SelectedEntry is not ConnectionEntry entry)
        {
            return;
        }

        var name = _dialogs.AskText("Enregistrer comme modèle", "Nom du modèle", entry.Name);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        _workspace.Data.Templates.Add(EntryTemplate.FromEntry(entry, name.Trim()));
        SaveAndRefresh();
        Status = $"Modèle « {name.Trim()} » enregistré.";
    }

    private void ManageTemplates()
    {
        if (_dialogs.ManageTemplates(_workspace))
        {
            SaveAndRefresh();
        }
    }

    private string? TemplateName(ConnectionEntry entry) =>
        entry.TemplateId is { } id ? _workspace.Data.Templates.FirstOrDefault(t => t.Id == id)?.Name : null;

    private async Task ConnectAsync()
    {
        if (SelectedEntry is not ConnectionEntry entry)
        {
            return;
        }

        var resolved = _workspace.Resolve(entry);
        if (!resolved.IsValid)
        {
            _dialogs.ShowError($"Impossible d'ouvrir « {entry.Name} » :{Environment.NewLine}{string.Join(Environment.NewLine, resolved.Problems)}");
            return;
        }

        var platform = resolved.Platform!;
        if (!_settings.PlatformCredentials.TryGetValue(platform.Id, out var keePassEntry))
        {
            _dialogs.ShowError($"Choisis d'abord, dans les paramètres, l'entrée KeePass qui contient ton login pour « {platform.Name} ».");
            return;
        }

        var credential = await RunKeePassAsync(
            _settings,
            "En attente de KeePass (déverrouille ta base si KeePass le demande)…",
            bridge => bridge.GetAsync(keePassEntry.Uuid));
        if (credential is null)
        {
            return;
        }

        _workspace.UserName = credential.Credential.UserName;
        var tab = new SessionTabViewModel(resolved, RdpSessionSettings.ForPsm(resolved, credential.Credential));
        tab.CloseRequested += (_, _) => CloseTab(tab);
        Tabs.Add(tab);
        SelectedTab = tab;
    }

    /// <summary>Used by the settings dialog, with the settings being edited.</summary>
    private Task<BridgeEntry?> PickKeePassEntryAsync(UserSettings settings) =>
        RunKeePassAsync(settings, "Choisis l'entrée dans la fenêtre de KeePass…", bridge => bridge.SelectAsync());

    private async Task<BridgeEntry?> RunKeePassAsync(UserSettings settings, string status, Func<KeePassBridgeClient, Task<BridgeEntry>> action)
    {
        if (string.IsNullOrWhiteSpace(settings.KeePassPath))
        {
            _dialogs.ShowError("Indique d'abord ton fichier KeePass (.kdbx) dans les paramètres.");
            return null;
        }

        var exe = string.IsNullOrWhiteSpace(settings.KeePassExePath) ? KeePassBridgeClient.FindKeePassExe() : settings.KeePassExePath;
        IsBusy = true;
        Status = status;
        try
        {
            return await action(new KeePassBridgeClient(exe, settings.KeePassPath));
        }
        catch (KeePassException ex)
        {
            _dialogs.ShowError(ex.Message);
            return null;
        }
        finally
        {
            IsBusy = false;
            Status = string.Empty;
        }
    }

    private void CloseTab(SessionTabViewModel? tab)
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

        Tabs.RemoveAt(index);
        if (ReferenceEquals(SelectedTab, tab) || SelectedTab is null)
        {
            SelectedTab = Tabs.Count == 0 ? null : Tabs[Math.Min(index, Tabs.Count - 1)];
        }
    }

    private void EditSettings()
    {
        var variables = _workspace.Data.Variables.Select(v => v.Clone()).ToList();
        var edited = _dialogs.EditSettings(_settings.Clone(), variables, _workspace, PickKeePassEntryAsync);
        if (edited is null)
        {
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
            OnPropertyChanged(nameof(EntriesPath));
            RebuildTree();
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
            _dialogs.ShowError($"Le fichier {_entryStore.Path} n'a pas pu être lu : rien n'est enregistré pour ne pas l'écraser. Choisis un autre fichier dans les paramètres.");
            RebuildTree(select);
            return;
        }

        _entryStore.Save(_workspace.Data);
        RebuildTree(select ?? SelectedEntry?.Id);
    }

    private void RebuildTree(Guid? select = null)
    {
        Tree.Clear();
        foreach (var item in TreeItemViewModel.Build(_workspace, Filter, _expanded))
        {
            Tree.Add(item);
        }

        if (select is { } id && Find(Tree, id) is { } selected)
        {
            selected.IsSelected = true;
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
            _dialogs.ShowError(ex.Message);
            _saveBlocked = true;
            data = new DataFile();
        }

        return new Workspace(data, ItConfigStore.Load(AppPaths.ItConfigFile), Environment.UserName);
    }

    private static EntryStore CreateEntryStore(UserSettings settings) =>
        new(string.IsNullOrWhiteSpace(settings.EntriesPath) ? AppPaths.DefaultEntriesFile : settings.EntriesPath);
}
