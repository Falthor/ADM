using System.Windows;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;
using Adm.Core.KeePass;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>
/// "Mot de passe PSM": login already filled, password typed by the user. With "Garder jusqu'à la
/// fermeture d'ADM" ticked, ADM keeps it in memory (encrypted) until it closes; never on disk.
/// </summary>
public partial class PsmPasswordDialog : Window
{
    public PsmPasswordDialog(string platformName, string target, string psmHost, string userName)
    {
        InitializeComponent();
        HeaderIcon.Color = ThemeManager.Brush(ThemeManager.Adapt(EntryIcons.DefaultColor(EntryIcons.Psm)));
        PlatformText.Text = platformName;
        TargetText.Text = Loc.F("PsmPwd_For", target, psmHost);
        UserBox.Text = userName;
        PasswordBox.CanCopy = false;
        Loaded += (_, _) =>
        {
            if (UserBox.Text.Length == 0)
            {
                UserBox.Focus();
            }
            else
            {
                PasswordBox.FocusPassword();
            }
        };
    }

    public PsmPasswordAnswer? Answer { get; private set; }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var user = UserBox.Text.Trim();
        if (user.Length == 0 || PasswordBox.Password.Length == 0)
        {
            MessageBox.Show(this, Loc.T("PsmPwd_Required"), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Answer = new PsmPasswordAnswer(new PsmCredential(user, PasswordBox.Password), KeepBox.IsChecked == true);
        PasswordBox.Password = string.Empty;
        DialogResult = true;
    }
}
