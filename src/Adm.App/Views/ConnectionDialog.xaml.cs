using System.Windows;
using Adm.Core.Models;

namespace Adm.App.Views;

public partial class ConnectionDialog : Window
{
    public ConnectionDialog(PsmConnectionEntry entry, IReadOnlyList<PsmServerEntry> psmServers)
    {
        InitializeComponent();
        Entry = entry;
        PsmServers = psmServers;
        DataContext = this;
    }

    public PsmConnectionEntry Entry { get; }

    public IReadOnlyList<PsmServerEntry> PsmServers { get; }

    public IReadOnlyList<ConnectionProtocol> Protocols { get; } = Enum.GetValues<ConnectionProtocol>();

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Entry.Name)
            || string.IsNullOrWhiteSpace(Entry.TargetAccount)
            || string.IsNullOrWhiteSpace(Entry.TargetAddress)
            || PsmServers.All(p => p.Id != Entry.PsmServerId))
        {
            MessageBox.Show(this, "Nom, serveur PSM, compte et FQDN sont obligatoires.", "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }
}
