using System.Windows;
using System.Windows.Input;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>"Choisir le compte": the entries of Identifiants in mode Sélection, the last used first.</summary>
public partial class KeePassAccountDialog : Window
{
    public KeePassAccountDialog(KeePassCredential credential, string databaseName, string forName)
    {
        InitializeComponent();
        Title = string.IsNullOrWhiteSpace(forName) ? Loc.T("KpAcc_Title") : Loc.F("KpAcc_TitleFor", forName);
        SubtitleText.Text = Loc.F("KpAcc_Subtitle", credential.Name, databaseName);
        var rows = credential.OrderedEntries()
            .Select(e => new Row(e, string.Equals(e.Uuid, credential.LastUsedUuid, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        AccountList.ItemsSource = rows;
        AccountList.SelectedIndex = 0;
        Loaded += (_, _) => AccountList.Focus();
    }

    public KeePassEntryRef? Selected { get; private set; }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (AccountList.SelectedItem is Row row)
        {
            Selected = row.Entry;
            DialogResult = true;
        }
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e) => OnOk(sender, e);

    private sealed class Row
    {
        public Row(KeePassEntryRef entry, bool lastUsed)
        {
            Entry = entry;
            LastUsedVisibility = lastUsed ? Visibility.Visible : Visibility.Collapsed;
        }

        public KeePassEntryRef Entry { get; }

        public string Path => Entry.Path.Replace("\\", " \\ ", StringComparison.Ordinal);

        public string Login => Loc.F("KpAcc_Login", Entry.UserName);

        public Visibility LoginVisibility => Entry.UserName.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        public Visibility LastUsedVisibility { get; }
    }
}
