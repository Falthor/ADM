using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Adm.Core.Localization;
using Adm.Core.Pvwa;

namespace Adm.App.Views;

/// <summary>
/// "Choisir le compte de support" (PVWA (SSO) method): the accounts found for "compte + machine"
/// when there is not exactly one, with who locked each of them. Filter by name and "Libres seulement".
/// </summary>
public partial class PvwaAccountDialog : Window
{
    private readonly IReadOnlyList<PvwaSupportAccount> _accounts;

    public PvwaAccountDialog(string entryName, string info, string search, IReadOnlyList<PvwaSupportAccount> accounts, bool remember)
    {
        InitializeComponent();
        Title = Loc.T("PvwaAcc_Title");
        _accounts = accounts;
        InfoText.Text = info;
        SearchBox.Text = search;
        RememberBox.Content = Loc.F("PvwaAcc_Remember", entryName);
        RememberBox.IsChecked = remember;
        FilterBox.Items.Add(Loc.T("PvwaAcc_FilterAll"));
        FilterBox.Items.Add(Loc.T("PvwaAcc_FilterFree"));
        FilterBox.SelectedIndex = 0;
        Refresh();
        Loaded += (_, _) =>
        {
            AccountList.Focus();
            if (AccountList.SelectedItem is not null)
            {
                AccountList.ScrollIntoView(AccountList.SelectedItem);
            }
        };
    }

    public PvwaSupportAccount? Selected { get; private set; }

    public bool Remember => RememberBox.IsChecked == true;

    private void Refresh()
    {
        var text = SearchBox.Text.Trim();
        var freeOnly = FilterBox.SelectedIndex == 1;
        var rows = _accounts
            .Where(a => text.Length == 0 || a.Account.UserName.StartsWith(text, StringComparison.OrdinalIgnoreCase))
            .Where(a => !freeOnly || !a.Lock.IsLocked)
            .Select(a => new Row(a, this))
            .ToList();
        AccountList.ItemsSource = rows;
        AccountList.SelectedItem = rows.FirstOrDefault(r => !r.Account.Lock.IsLocked) ?? rows.FirstOrDefault();
        var free = _accounts.Count(a => !a.Lock.IsLocked);
        CountText.Text = _accounts.Any(a => a.Lock.Known)
            ? Loc.F("PvwaAcc_CountFree", _accounts.Count, free)
            : Loc.F("PvwaAcc_Count", _accounts.Count);
        ConnectButton.IsEnabled = AccountList.SelectedItem is not null;
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded)
        {
            Refresh();
        }
    }

    private void OnFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded)
        {
            Refresh();
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => ConnectButton.IsEnabled = AccountList.SelectedItem is not null;

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (AccountList.SelectedItem is not null)
        {
            OnConnect(sender, e);
        }
    }

    private void OnConnect(object sender, RoutedEventArgs e)
    {
        if (AccountList.SelectedItem is Row row)
        {
            Selected = row.Account;
            DialogResult = true;
        }
    }

    private Brush Res(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    private sealed class Row
    {
        public Row(PvwaSupportAccount account, PvwaAccountDialog owner)
        {
            Account = account;
            var mine = account.Lock.IsLocked && string.Equals(account.Lock.LockedBy, Environment.UserName, StringComparison.OrdinalIgnoreCase);
            var since = string.Empty;
            if (account.Lock.Since is { } date)
            {
                since = " · " + Loc.F("PvwaAcc_Since", date.ToLocalTime().ToString("HH:mm"));
            }

            LockText = TextOf(account.Lock, mine, since);
            LockBrush = owner.Res(LockKey(account.Lock));
            RowOpacity = account.Lock.IsLocked && !mine ? 0.6 : 1;
        }

        public PvwaSupportAccount Account { get; }

        public string UserName => Account.Account.UserName;

        public string Domain => Account.Account.Address;

        public string Safe => Account.Account.SafeName;

        public bool IsLocked => Account.Lock.IsLocked;

        public string LockText { get; }

        public Brush LockBrush { get; }

        public double RowOpacity { get; }

        private static string TextOf(PvwaLock lockInfo, bool mine, string since)
        {
            if (!lockInfo.Known)
            {
                return "\u2014";
            }

            if (!lockInfo.IsLocked)
            {
                return Loc.T("PvwaAcc_Free");
            }

            return (mine ? Loc.F("PvwaAcc_LockedByMe", lockInfo.LockedBy) : lockInfo.LockedBy) + since;
        }

        /// <summary>Theme resource name (not a localized text).</summary>
        private static string LockKey(PvwaLock lockInfo)
        {
            if (!lockInfo.Known)
            {
                return "TextMuted";
            }

            return lockInfo.IsLocked ? Theme("Warning") : Theme("Success");
        }

        private static string Theme(string key) => key;
    }
}
