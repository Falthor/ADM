using System.Windows;
using Adm.Core.Models;
using Microsoft.Win32;

namespace Adm.App.Views;

public partial class SettingsDialog : Window
{
    private readonly UserSettings _settings;

    public SettingsDialog(UserSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        DataContext = settings;
    }

    private void OnBrowseKeePass(object sender, RoutedEventArgs e) =>
        Browse("Base KeePass (*.kdbx)|*.kdbx", p => _settings.KeePassPath = p, save: false);

    private void OnBrowseKeePassExe(object sender, RoutedEventArgs e) =>
        Browse("KeePass.exe|KeePass.exe", p => _settings.KeePassExePath = p, save: false);

    private void OnBrowseEntries(object sender, RoutedEventArgs e) =>
        Browse("Entrées ADM (*.json)|*.json", p => _settings.EntriesPath = p, save: true);

    private void Browse(string filter, Action<string> apply, bool save)
    {
        FileDialog dialog = save ? new SaveFileDialog { OverwritePrompt = false } : new OpenFileDialog();
        dialog.Filter = filter;
        if (dialog.ShowDialog(this) == true)
        {
            apply(dialog.FileName);
            DataContext = null;
            DataContext = _settings;
        }
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
