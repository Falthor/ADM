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
    private readonly Func<UserSettings, Task<BridgeEntry?>> _pickKeePassEntry;

    public SettingsDialog(UserSettings settings, Workspace workspace, Func<UserSettings, Task<BridgeEntry?>> pickKeePassEntry)
    {
        InitializeComponent();
        _settings = settings;
        _pickKeePassEntry = pickKeePassEntry;

        KeePassPathBox.Text = settings.KeePassPath;
        KeePassExeBox.Text = settings.KeePassExePath;
        EntriesPathBox.Text = settings.EntriesPath;
        ConfigPathText.Text = $"Configuration IT (plateformes, modèles d'équipe) : {AppPaths.ItConfigFile}";

        PlatformList.ItemsSource = workspace.Platforms
            .Select(p => new PlatformRow(p, settings.PlatformCredentials.GetValueOrDefault(p.Id)))
            .ToList();
        if (workspace.Platforms.Count == 0)
        {
            NoPlatformText.Text = "Aucune plateforme : la configuration IT est absente. Contacte l'équipe IT.";
            NoPlatformText.Visibility = Visibility.Visible;
        }
    }

    private void ApplyFields()
    {
        _settings.KeePassPath = KeePassPathBox.Text.Trim();
        _settings.KeePassExePath = KeePassExeBox.Text.Trim();
        _settings.EntriesPath = EntriesPathBox.Text.Trim();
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
