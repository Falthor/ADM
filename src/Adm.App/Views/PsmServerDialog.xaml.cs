using System.Windows;
using Adm.Core.Models;

namespace Adm.App.Views;

public partial class PsmServerDialog : Window
{
    private readonly PsmServerEntry _entry;

    public PsmServerDialog(PsmServerEntry entry)
    {
        InitializeComponent();
        _entry = entry;
        DataContext = entry;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_entry.Name) || string.IsNullOrWhiteSpace(_entry.Host))
        {
            MessageBox.Show(this, "Le nom et l'hôte PSM sont obligatoires.", "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }
}
