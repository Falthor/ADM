using System.Windows;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>"Nouvel identifiant": Entrée précise, Sélection or Toute la liste, chosen once.</summary>
public partial class CredentialModeDialog : Window
{
    public CredentialModeDialog(bool keeper)
    {
        InitializeComponent();
        EntryTitle.Text = Loc.T(keeper ? "Keeper_ModeRecord" : "KpMode_Entry");
        Loaded += (_, _) => EntryTile.Focus();
    }

    public KeePassCredentialMode Mode { get; private set; } = KeePassCredentialMode.Entry;

    /// <summary>The mode picked, or null when cancelled.</summary>
    public static KeePassCredentialMode? Ask(Window? owner, bool keeper)
    {
        var dialog = new CredentialModeDialog(keeper) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Mode : null;
    }

    private void Pick(KeePassCredentialMode mode)
    {
        Mode = mode;
        DialogResult = true;
    }

    private void OnEntry(object sender, RoutedEventArgs e) => Pick(KeePassCredentialMode.Entry);

    private void OnSelection(object sender, RoutedEventArgs e) => Pick(KeePassCredentialMode.Selection);

    private void OnList(object sender, RoutedEventArgs e) => Pick(KeePassCredentialMode.List);
}
