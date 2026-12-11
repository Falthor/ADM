using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Pvwa;

namespace Adm.App.Views;

/// <summary>
/// "Rechercher un compte de support" in CyberArk: search as you type (3 characters), limited to the
/// domain of the folder above (chip ✕ = all domains). Free accounts first, locked ones below; the locks
/// are asked a few at a time and the list is reordered as they arrive.
/// </summary>
public partial class SupportSearchDialog : Window
{
    private const int MinLength = 3;

    private readonly string _folderDomain;
    private readonly string? _pvwaUrl;
    private bool _expired;
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly DispatcherTimer _redraw = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private List<PvwaSupportAccount> _accounts = new();
    private string _domain;
    private CancellationTokenSource? _cancel;
    private bool _searching;
    private int _pendingLocks;

    public SupportSearchDialog(string folderDomain, string initialText, string? pvwaUrl)
    {
        InitializeComponent();
        _pvwaUrl = pvwaUrl;
        Title = Loc.T("SupSearch_Title");
        _folderDomain = folderDomain.Trim();
        _domain = _folderDomain;
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            _ = SearchAsync();
        };
        _redraw.Tick += (_, _) =>
        {
            _redraw.Stop();
            Redraw();
        };
        FillVariable.IsChecked = true;
        ShowScope();
        SearchBox.Text = initialText;
        Loaded += (_, _) =>
        {
            SearchBox.Focus();
            SearchBox.CaretIndex = SearchBox.Text.Length;
            if (SearchBox.Text.Trim().Length >= MinLength)
            {
                _ = SearchAsync();
            }
            else
            {
                Redraw();
            }
        };
        Closed += (_, _) =>
        {
            _debounce.Stop();
            _redraw.Stop();
            _cancel?.Cancel();
        };
    }

    /// <summary>The chosen account and the text for the field.</summary>
    public SupportPick? Picked { get; private set; }

    private bool AllDomains => _domain.Length == 0;

    private void ShowScope()
    {
        DomainChip.Visibility = AllDomains ? Visibility.Collapsed : Visibility.Visible;
        DomainText.Text = Loc.F("SupSearch_DomainChip", _domain);
        AllText.Visibility = AllDomains ? Visibility.Visible : Visibility.Collapsed;
        TipText.Visibility = AllDomains ? Visibility.Visible : Visibility.Collapsed;
        AddressHeader.FontWeight = AllDomains ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private void OnWiden(object sender, RoutedEventArgs e)
    {
        _domain = string.Empty;
        ShowScope();
        _ = SearchAsync();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        _debounce.Stop();
        _debounce.Start();
    }

    private async Task SearchAsync()
    {
        _cancel?.Cancel();
        var cancel = new CancellationTokenSource();
        _cancel = cancel;
        var text = SearchBox.Text.Trim();
        if (PvwaSupport.ParseQuery(text).Name.Length < MinLength)
        {
            _accounts = new List<PvwaSupportAccount>();
            _searching = false;
            _pendingLocks = 0;
            Redraw();
            return;
        }

        if (!SupportAccountSearch.IsConnected())
        {
            ShowExpired();
            return;
        }

        _expired = false;
        _searching = true;
        Redraw();
        IReadOnlyList<PvwaSupportAccount> found;
        try
        {
            found = await SupportAccountSearch.Search(text, _domain, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (PvwaException ex) when (ex.IsUnauthorized)
        {
            ShowExpired();
            return;
        }
        catch (Exception ex) when (ex is PvwaException or System.Net.Http.HttpRequestException)
        {
            _searching = false;
            _accounts = new List<PvwaSupportAccount>();
            Redraw();
            EmptyText.Text = ex.Message;
            EmptyText.Visibility = Visibility.Visible;
            return;
        }

        if (cancel.IsCancellationRequested)
        {
            return;
        }

        _searching = false;
        _accounts = found.ToList();
        var unknown = _accounts.Where(a => !a.Lock.Known).Select(a => a.Account.Id).ToList();
        _pendingLocks = unknown.Count;
        Redraw();
        await LoadLocksAsync(unknown, cancel.Token);
    }

    /// <summary>Asks the locks a few at a time; each answer updates the list.</summary>
    private async Task LoadLocksAsync(IReadOnlyList<string> ids, CancellationToken cancel)
    {
        using var gate = new SemaphoreSlim(PvwaClient.LockParallelism);
        try
        {
            await Task.WhenAll(ids.Select(async id =>
            {
                await gate.WaitAsync(cancel).ConfigureAwait(true);
                try
                {
                    var lockInfo = await SupportAccountSearch.LockOf(id, cancel).ConfigureAwait(true);
                    var index = _accounts.FindIndex(a => a.Account.Id == id);
                    if (!cancel.IsCancellationRequested && index >= 0)
                    {
                        _accounts[index] = _accounts[index] with { Lock = lockInfo };
                    }
                }
                catch (Exception ex) when (ex is PvwaException or System.Net.Http.HttpRequestException)
                {
                    // Lock stays unknown.
                }
                finally
                {
                    gate.Release();
                    if (!cancel.IsCancellationRequested)
                    {
                        _pendingLocks--;
                        _redraw.Start();
                    }
                }
            })).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // New search typed or window closed: these locks are not needed anymore.
        }
    }

    /// <summary>The PVWA session ended: message and "Se reconnecter" in place of the list.</summary>
    private void ShowExpired()
    {
        _expired = true;
        _searching = false;
        _pendingLocks = 0;
        _accounts = new List<PvwaSupportAccount>();
        Redraw();
    }

    private async void OnReconnect(object sender, RoutedEventArgs e)
    {
        ReconnectButton.IsEnabled = false;
        try
        {
            if (await SupportAccountSearch.SignIn(_pvwaUrl) && SupportAccountSearch.IsConnected())
            {
                _expired = false;
                await SearchAsync();
            }
        }
        finally
        {
            ReconnectButton.IsEnabled = true;
        }
    }

    private void Redraw()
    {
        var selectedId = (AccountList.SelectedItem as Row)?.Account?.Account.Id;
        var ordered = PvwaSupport.Ordered(_accounts, Environment.UserName);
        var rows = new List<Row>();
        var lockedHeaderShown = false;
        var lockedCount = ordered.Count(a => a.Lock.IsLocked);
        var words = PvwaSupport.ParseQuery(SearchBox.Text).AddressWords;
        foreach (var account in ordered)
        {
            if (account.Lock.IsLocked && !lockedHeaderShown)
            {
                rows.Add(Row.Header(Loc.F("SupSearch_LockedHeader", lockedCount)));
                lockedHeaderShown = true;
            }

            rows.Add(new Row(account, this, _pendingLocks > 0, AllDomains, words));
        }

        AccountList.ItemsSource = rows;
        AccountList.SelectedItem = rows.FirstOrDefault(r => r.Account?.Account.Id == selectedId && selectedId is not null)
            ?? rows.FirstOrDefault(r => r.Account is { Lock.IsLocked: false })
            ?? rows.FirstOrDefault(r => r.IsAccount);

        var text = SearchBox.Text.Trim();
        EmptyText.Text = _expired ? Loc.T("SupSearch_Expired")
            : PvwaSupport.ParseQuery(text).Name.Length < MinLength ? Loc.F("SupSearch_TypeMore", MinLength)
            : _searching ? Loc.T("SupSearch_Searching")
            : _accounts.Count == 0 ? (AllDomains ? Loc.F("SupSearch_NoneAll", text) : Loc.F("SupSearch_NoneDomain", text, _domain))
            : string.Empty;
        EmptyText.Visibility = EmptyText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ReconnectButton.Visibility = _expired ? Visibility.Visible : Visibility.Collapsed;

        var free = _accounts.Count(a => a.Lock.Known && !a.Lock.IsLocked);
        CountText.Text = _accounts.Count == 0 ? string.Empty
            : _pendingLocks > 0 ? Loc.F("SupSearch_CountLoading", _accounts.Count, free)
            : Loc.F("PvwaAcc_CountFree", _accounts.Count, free);
        ShowFill();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => ShowFill();

    private void OnFillChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            ShowFill();
        }
    }

    /// <summary>What will be written in the field for the selected account.</summary>
    private void ShowFill()
    {
        var account = (AccountList.SelectedItem as Row)?.Account?.Account;
        ChooseButton.IsEnabled = account is not null;
        if (account is null)
        {
            FillPanel.Visibility = Visibility.Collapsed;
            FillText.Visibility = Visibility.Collapsed;
            return;
        }

        var choice = PvwaSupport.CanUseDomainVariable(account, _folderDomain);
        FillPanel.Visibility = choice ? Visibility.Visible : Visibility.Collapsed;
        FillText.Visibility = choice ? Visibility.Collapsed : Visibility.Visible;
        FillVariable.Content = Loc.F("SupSearch_FillVariable", PvwaSupport.FillValue(account, _folderDomain, true));
        FillLiteral.Content = PvwaSupport.FillValue(account, _folderDomain, false);
        FillText.Text = Loc.F("SupSearch_FillInfo", PvwaSupport.FillValue(account, _folderDomain, false));
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (AccountList.SelectedItem is Row { IsAccount: true })
        {
            OnChoose(sender, e);
        }
    }

    private void OnChoose(object sender, RoutedEventArgs e)
    {
        if (AccountList.SelectedItem is not Row { Account: { } chosen })
        {
            return;
        }

        if (chosen.Lock.IsLocked && !Row.IsMine(chosen.Lock)
            && !SupportAccountSearch.Confirm(Loc.F("SupSearch_LockedWarn", chosen.Account.UserName, chosen.Lock.LockedBy)))
        {
            return;
        }

        Picked = new SupportPick(chosen, PvwaSupport.FillValue(chosen.Account, _folderDomain, FillVariable.IsChecked == true));
        DialogResult = true;
    }

    private Brush Res(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    private sealed class Row
    {
        private Row(string header)
        {
            HeaderText = header;
            LockText = string.Empty;
            LockBrush = Brushes.Transparent;
        }

        public Row(PvwaSupportAccount account, SupportSearchDialog owner, bool loading, bool allDomains, IReadOnlyList<string> words)
        {
            Account = account;
            (AddressBefore, AddressMatch, AddressAfter) = PvwaSupport.Highlight(account.Account.Address, words);
            var mine = IsMine(account.Lock);
            LockText = TextOf(account.Lock, mine, loading);
            LockBrush = owner.Res(BrushKey(account.Lock, mine));
            RowOpacity = account.Lock.IsLocked && !mine ? 0.55 : 1;
            AddressWeight = allDomains ? FontWeights.SemiBold : FontWeights.Normal;
        }

        public static Row Header(string text) => new(text);

        public PvwaSupportAccount? Account { get; }

        public bool IsHeader => Account is null;

        public bool IsAccount => Account is not null;

        public string HeaderText { get; } = string.Empty;

        public string UserName => Account?.Account.UserName ?? string.Empty;

        public string Address => Account?.Account.Address ?? string.Empty;

        public string AddressBefore { get; } = string.Empty;

        public string AddressMatch { get; } = string.Empty;

        public string AddressAfter { get; } = string.Empty;

        public string Safe => Account?.Account.SafeName ?? string.Empty;

        public bool IsLocked => Account?.Lock.IsLocked == true;

        public string LockText { get; }

        public Brush LockBrush { get; }

        public double RowOpacity { get; } = 1;

        public FontWeight AddressWeight { get; } = FontWeights.Normal;

        /// <summary>Theme resource name (not a localized text): unknown, free, own lock, someone else's lock.</summary>
        private static string BrushKey(PvwaLock lockInfo, bool mine)
        {
            string[] keys = ["TextMuted", "Success", "Accent", "Warning"];
            return keys[!lockInfo.Known ? 0 : !lockInfo.IsLocked ? 1 : mine ? 2 : 3];
        }

        public static bool IsMine(PvwaLock lockInfo) =>
            lockInfo.IsLocked && string.Equals(lockInfo.LockedBy, Environment.UserName, StringComparison.OrdinalIgnoreCase);

        private static string TextOf(PvwaLock lockInfo, bool mine, bool loading)
        {
            if (!lockInfo.Known)
            {
                return loading ? "…" : "—";
            }

            if (!lockInfo.IsLocked)
            {
                return Loc.T("PvwaAcc_Free");
            }

            var since = lockInfo.Since is { } date ? " · " + Loc.F("PvwaAcc_Since", date.ToLocalTime().ToString("HH:mm")) : string.Empty;
            return (mine ? Loc.F("PvwaAcc_LockedByMe", lockInfo.LockedBy) : Loc.F("SupSearch_LockedBy", lockInfo.LockedBy)) + since;
        }
    }
}
