using System.Windows;

namespace Adm.App.Views;

public partial class MasterPasswordDialog : Window
{
    public MasterPasswordDialog(string kdbxPath, string? error)
    {
        InitializeComponent();
        PathText.Text = $"Fichier : {kdbxPath}";
        if (!string.IsNullOrEmpty(error))
        {
            ErrorText.Text = error;
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    public string Password => PasswordInput.Password;

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
