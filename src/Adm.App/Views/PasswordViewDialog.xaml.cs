using System.Windows;
using Adm.Core.Localization;

namespace Adm.App.Views;

/// <summary>"Afficher le mot de passe" on an RDP entry: login, password hidden until the eye is pressed, Copy.</summary>
public partial class PasswordViewDialog : Window
{
    public PasswordViewDialog(string entryName, string userName, string password)
    {
        InitializeComponent();
        Title = Loc.T("Menu_ShowPassword");
        HeaderText.Text = entryName;
        UserBox.Text = userName;
        PasswordBox.Password = password;
    }
}
