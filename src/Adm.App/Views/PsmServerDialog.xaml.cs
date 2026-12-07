using System.Windows;
using Adm.Core.KeePass;
using Adm.Core.Models;

namespace Adm.App.Views;

public partial class PsmServerDialog : Window
{
    private readonly PsmServerEntry _entry;
    private readonly Func<Task<BridgeEntry?>> _selectKeePassEntry;

    public PsmServerDialog(PsmServerEntry entry, Func<Task<BridgeEntry?>> selectKeePassEntry)
    {
        InitializeComponent();
        _entry = entry;
        _selectKeePassEntry = selectKeePassEntry;
        DataContext = entry;
    }

    private async void OnPickKeePassEntry(object sender, RoutedEventArgs e)
    {
        PickButton.IsEnabled = false;
        try
        {
            var picked = await _selectKeePassEntry();
            if (picked is not null)
            {
                _entry.KeePassEntryUuid = picked.UuidHex;
                _entry.KeePassEntryPath = picked.Path;
                KeePassEntryText.Text = picked.Path;
            }
        }
        finally
        {
            PickButton.IsEnabled = true;
            Activate();
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_entry.Name) || string.IsNullOrWhiteSpace(_entry.Host) || string.IsNullOrWhiteSpace(_entry.KeePassEntryUuid))
        {
            MessageBox.Show(this, "Le nom, l'hôte PSM et l'entrée KeePass sont obligatoires.", "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }
}
