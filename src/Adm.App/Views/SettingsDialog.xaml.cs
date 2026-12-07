using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Models;
using Adm.Core.Storage;
using Microsoft.Win32;

namespace Adm.App.Views;

public partial class SettingsDialog : Window
{
    private readonly UserSettings _settings;
    private readonly List<UserVariable> _variablesResult;
    private readonly ObservableCollection<UserVariable> _variables;
    private readonly Func<UserSettings, Task<BridgeEntry?>> _pickKeePassEntry;
    private readonly Workspace _workspace;

    /// <param name="variables">Copy of the user's variables, replaced in place on OK.</param>
    public SettingsDialog(UserSettings settings, List<UserVariable> variables, Workspace workspace, Func<UserSettings, Task<BridgeEntry?>> pickKeePassEntry)
    {
        InitializeComponent();
        _settings = settings;
        _variablesResult = variables;
        _variables = new ObservableCollection<UserVariable>(variables.Select(v => v.Clone()).OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase));
        VariablesGrid.ItemsSource = _variables;
        _pickKeePassEntry = pickKeePassEntry;
        _workspace = workspace;

        KeePassPathBox.Text = settings.KeePassPath;
        KeePassExeBox.Text = settings.KeePassExePath;
        EntriesPathBox.Text = string.IsNullOrWhiteSpace(settings.EntriesPath) ? AppPaths.DefaultEntriesFile : settings.EntriesPath;
        ConfigPathText.Text = $"Liste des plateformes PSM fournie par l'équipe IT : {AppPaths.ItConfigFile}";

        PlatformList.ItemsSource = workspace.Platforms
            .Select(p => new PlatformRow(p, settings.PlatformCredentials.GetValueOrDefault(p.Id)))
            .ToList();
        if (workspace.Platforms.Count == 0)
        {
            NoPlatformText.Text = $"Aucune plateforme : le fichier {AppPaths.ItConfigFile} est absent ou vide. Contacte l'équipe IT.";
            NoPlatformText.Visibility = Visibility.Visible;
        }

        MenuList.SelectedIndex = 0;
    }

    /// <summary>Opens a page: "KeePass", "Psm", "Variables" or "Storage".</summary>
    public void ShowPage(string name)
    {
        foreach (var item in MenuList.Items.OfType<ListBoxItem>())
        {
            if (string.Equals(item.Tag as string, name + "Page", StringComparison.Ordinal))
            {
                MenuList.SelectedItem = item;
            }
        }
    }

    private void OnMenuChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = (MenuList.SelectedItem as ListBoxItem)?.Tag as string;
        foreach (var item in MenuList.Items.OfType<ListBoxItem>())
        {
            if (item.Tag is string pageName && FindName(pageName) is FrameworkElement page)
            {
                page.Visibility = pageName == selected ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }

    private void OnAddVariable(object sender, RoutedEventArgs e)
    {
        var dialog = new VariableDialog(new UserVariable(), _variables.Select(v => v.Name)) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            InsertSorted(dialog.Variable);
        }
    }

    private void OnEditVariable(object sender, RoutedEventArgs e)
    {
        if (VariablesGrid.SelectedItem is not UserVariable selected)
        {
            return;
        }

        var dialog = new VariableDialog(selected.Clone(), _variables.Where(v => !ReferenceEquals(v, selected)).Select(v => v.Name)) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _variables.Remove(selected);
            InsertSorted(dialog.Variable);
        }
    }

    private void InsertSorted(UserVariable variable)
    {
        var index = 0;
        while (index < _variables.Count && string.Compare(_variables[index].Name, variable.Name, StringComparison.OrdinalIgnoreCase) < 0)
        {
            index++;
        }

        _variables.Insert(index, variable);
        VariablesGrid.SelectedItem = variable;
        VariablesGrid.ScrollIntoView(variable);
    }

    private void OnShowAllVariables(object sender, RoutedEventArgs e) =>
        new VariablesBrowserDialog(_workspace, null, withFolderContext: false) { Owner = this }.ShowDialog();

    private void OnRemoveVariable(object sender, RoutedEventArgs e)
    {
        if (VariablesGrid.SelectedItem is UserVariable variable
            && MessageBox.Show(this, $"Supprimer la variable {variable.Token} ? Les entrées qui l'utilisent ne pourront plus se connecter tant qu'elle n'est pas redéfinie.",
                "ADM", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _variables.Remove(variable);
        }
    }

    private void ApplyFields()
    {
        _settings.KeePassPath = KeePassPathBox.Text.Trim();
        _settings.KeePassExePath = KeePassExeBox.Text.Trim();
        // The default location is stored as empty, so it follows the user's AppData.
        var entriesPath = EntriesPathBox.Text.Trim();
        _settings.EntriesPath = string.Equals(entriesPath, AppPaths.DefaultEntriesFile, StringComparison.OrdinalIgnoreCase) ? string.Empty : entriesPath;
    }

    private async void OnPickEntry(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PlatformRow row } button)
        {
            return;
        }

        ApplyFields();
        button.IsEnabled = false;
        try
        {
            var picked = await _pickKeePassEntry(_settings);
            if (picked is not null)
            {
                row.Entry = new KeePassEntryRef(picked.UuidHex, picked.Path);
            }
        }
        finally
        {
            button.IsEnabled = true;
            Activate();
        }
    }

    private void OnBrowseKeePass(object sender, RoutedEventArgs e) =>
        Browse("Base KeePass (*.kdbx)|*.kdbx", KeePassPathBox, save: false);

    private void OnBrowseKeePassExe(object sender, RoutedEventArgs e) =>
        Browse("KeePass.exe|KeePass.exe", KeePassExeBox, save: false);

    private void OnBrowseEntries(object sender, RoutedEventArgs e) =>
        Browse("Entrées ADM (*.json)|*.json", EntriesPathBox, save: true);

    private void OnDefaultEntries(object sender, RoutedEventArgs e) => EntriesPathBox.Text = AppPaths.DefaultEntriesFile;

    private void Browse(string filter, TextBox target, bool save)
    {
        FileDialog dialog = save ? new SaveFileDialog { OverwritePrompt = false } : new OpenFileDialog();
        dialog.Filter = filter;
        if (dialog.ShowDialog(this) == true)
        {
            target.Text = dialog.FileName;
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        _variablesResult.Clear();
        _variablesResult.AddRange(_variables);
        ApplyFields();
        foreach (var row in PlatformList.Items.OfType<PlatformRow>())
        {
            if (row.Entry is null)
            {
                _settings.PlatformCredentials.Remove(row.Platform.Id);
            }
            else
            {
                _settings.PlatformCredentials[row.Platform.Id] = row.Entry;
            }
        }

        DialogResult = true;
    }

    private sealed class PlatformRow : INotifyPropertyChanged
    {
        private KeePassEntryRef? _entry;

        public PlatformRow(Platform platform, KeePassEntryRef? entry)
        {
            Platform = platform;
            _entry = entry;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public Platform Platform { get; }

        public KeePassEntryRef? Entry
        {
            get => _entry;
            set
            {
                _entry = value;
                Changed();
                Changed(nameof(EntryLabel));
            }
        }

        public string EntryLabel => _entry is null ? "Aucune entrée KeePass choisie" : $"Entrée KeePass : {_entry.Path}";

        private void Changed([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
