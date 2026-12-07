using System.Windows;
using Adm.App.ViewModels;
using Adm.Core.Models;

namespace Adm.App.Views;

public sealed class DialogService : IDialogService
{
    private readonly Window _owner;

    public DialogService(Window owner)
    {
        _owner = owner;
    }

    public PsmServerEntry? EditPsmServer(PsmServerEntry entry) =>
        new PsmServerDialog(entry) { Owner = _owner }.ShowDialog() == true ? entry : null;

    public PsmConnectionEntry? EditConnection(PsmConnectionEntry entry, IReadOnlyList<PsmServerEntry> psmServers) =>
        new ConnectionDialog(entry, psmServers) { Owner = _owner }.ShowDialog() == true ? entry : null;

    public UserSettings? EditSettings(UserSettings settings) =>
        new SettingsDialog(settings) { Owner = _owner }.ShowDialog() == true ? settings : null;

    public string? AskMasterPassword(string kdbxPath, string? error)
    {
        var dialog = new MasterPasswordDialog(kdbxPath, error) { Owner = _owner };
        return dialog.ShowDialog() == true ? dialog.Password : null;
    }

    public bool Confirm(string message) =>
        MessageBox.Show(_owner, message, "ADM", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void ShowError(string message) =>
        MessageBox.Show(_owner, message, "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
}
