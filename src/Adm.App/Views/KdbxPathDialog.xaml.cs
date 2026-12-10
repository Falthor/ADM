using System.IO;
using System.Windows;
using System.Windows.Controls;
using Adm.Core.Localization;
using Microsoft.Win32;

namespace Adm.App.Views;

/// <summary>
/// Asked when a KeePass action needs the database and none is set yet: the chosen .kdbx is
/// saved in Settings &gt; KeePass.
/// </summary>
public partial class KdbxPathDialog : Window
{
    public KdbxPathDialog()
    {
        InitializeComponent();
        Loaded += (_, _) => PathBox.Focus();
    }

    public string Path => PathBox.Text.Trim().Trim('"');

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = Loc.T("Settings_KdbxFilter") };
        if (dialog.ShowDialog(this) == true)
        {
            PathBox.Text = dialog.FileName;
        }
    }

    private void OnPathChanged(object sender, TextChangedEventArgs e)
    {
        OkButton.IsEnabled = Path.Length > 0;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(Path))
        {
            ErrorText.Text = Loc.T("Kdbx_NotFound");
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        DialogResult = true;
    }
}
