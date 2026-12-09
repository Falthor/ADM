using System.Collections.ObjectModel;
using System.Windows.Threading;
using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Models;
using Adm.Core.Pvwa;

namespace Adm.App.ViewModels;

/// <summary>
/// PVWA API session of the emergency accounts: token in memory only, ended with "Se déconnecter",
/// when ADM closes, or when the PVWA refuses it (idle timeout, 20 min by default).
/// </summary>
public sealed class PvwaSession : IDisposable
{
    /// <summary>Default idle timeout of a PVWA session; only used for the "expire dans" hint.</summary>
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(20);

    public PvwaSession(PvwaClient client, string userName, string baseUrl = "")
    {
        BaseUrl = PvwaClient.Normalize(baseUrl.Length > 0 ? baseUrl : "https://-");
        Client = client;
        UserName = userName;
        Touch();
    }

    public PvwaClient Client { get; }

    /// <summary>PVWA this session belongs to ("https://pvwa/PasswordVault").</summary>
    public string BaseUrl { get; }

    public string UserName { get; }

    public DateTime LastUse { get; private set; }

    public TimeSpan Remaining => LastUse + IdleTimeout - DateTime.Now;

    public void Touch() => LastUse = DateTime.Now;

    public void Dispose() => Client.Dispose();
}

/// <summary>One emergency account of the results.</summary>
public sealed class EmergencyRow
{
    public EmergencyRow(PvwaAccount account) => Account = account;

    public PvwaAccount Account { get; }

    public string UserName => Account.UserName;

    public string Address => Account.Address;

    public string Platform => Account.PlatformId;

    public string Safe => Account.SafeName;
}

/// <summary>
/// "Emergency" tab: search the PVWA by server name or FQDN, then connect through the PSM
/// (PSM-RDP) or show the password. Both ask a reason first, sent to the PVWA.
/// </summary>
public sealed class EmergencyTabViewModel : TabViewModel
{
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(30) };
    private string _search;
    private string? _source;
    private bool _busy;
    private string _resultText = string.Empty;
    private bool _isError;
    private string _lastReason = string.Empty;

    public EmergencyTabViewModel(MainViewModel main, string search, string? sourceName)
    {
        _main = main;
        _search = search;
        _source = sourceName;
        SearchCommand = new RelayCommand(async _ => await SearchAsync(), _ => !IsBusy && Search.Trim().Length > 0);
        ConnectCommand = new RelayCommand(async p => await ConnectAsync(p as EmergencyRow), p => !IsBusy && p is EmergencyRow);
        PasswordCommand = new RelayCommand(async p => await ShowPasswordAsync(p as EmergencyRow), p => !IsBusy && p is EmergencyRow);
        SignInCommand = new RelayCommand(async _ => await SignInAsync(), _ => !IsBusy && !IsSignedIn);
        SignOutCommand = new RelayCommand(async _ => await _main.SignOutPvwaAsync(), _ => !IsBusy && IsSignedIn);
        _clock.Tick += (_, _) => RefreshSession();
        _clock.Start();
    }

    public override string Title => Loc.T("Emergency");

    public override string Glyph => EntryIcons.Emergency;

    public override string GlyphColor => ThemeManager.Adapt(EntryIcons.DefaultColor(EntryIcons.Emergency));

    public override string? StripeColor => ThemeManager.Adapt("#F0A35E");

    public RelayCommand SearchCommand { get; }

    public RelayCommand ConnectCommand { get; }

    public RelayCommand PasswordCommand { get; }

    public RelayCommand SignInCommand { get; }

    public RelayCommand SignOutCommand { get; }

    public ObservableCollection<EmergencyRow> Results { get; } = new();

    public string Search
    {
        get => _search;
        set => Set(ref _search, value);
    }

    /// <summary>"Nom ou FQDN du serveur. Pré-rempli depuis l'entrée X."</summary>
    public string SearchHint => _source is null ? Loc.T("Emergency_SearchHint") : Loc.F("Emergency_SearchHintFrom", _source);

    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (Set(ref _busy, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string ResultText
    {
        get => _resultText;
        private set => Set(ref _resultText, value);
    }

    public bool IsError
    {
        get => _isError;
        private set => Set(ref _isError, value);
    }

    public bool HasResults => Results.Count > 0;

    public bool IsSignedIn => _main.Pvwa is not null;

    public string SessionLabel => _main.Pvwa is { } s ? Loc.F("Emergency_SignedIn", s.UserName) : Loc.T("Emergency_SignedOut");

    public string ExpiryLabel => _main.Pvwa is { } s
        ? Loc.F("Emergency_Expires", Math.Max(1, (int)Math.Ceiling(s.Remaining.TotalMinutes)))
        : string.Empty;

    /// <summary>Right-click "Connexion emergency…" on another entry: new search text, searched at once.</summary>
    public async Task UseAsync(string search, string? sourceName)
    {
        Search = search;
        _source = sourceName;
        OnPropertyChanged(nameof(SearchHint));
        if (search.Trim().Length > 0)
        {
            await SearchAsync();
        }
    }

    /// <summary>Called by the main view model when the PVWA session starts or ends.</summary>
    public void RefreshSession()
    {
        if (_main.Pvwa is { Remaining.TotalSeconds: <= 0 })
        {
            _main.ForgetPvwa();
        }

        OnPropertyChanged(nameof(IsSignedIn));
        OnPropertyChanged(nameof(SessionLabel));
        OnPropertyChanged(nameof(ExpiryLabel));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    public void StopClock() => _clock.Stop();

    private async Task SignInAsync()
    {
        IsBusy = true;
        try
        {
            await _main.EnsurePvwaAsync();
        }
        finally
        {
            IsBusy = false;
            RefreshSession();
        }
    }

    private async Task SearchAsync()
    {
        var text = Search.Trim();
        if (text.Length == 0)
        {
            return;
        }

        IsBusy = true;
        IsError = false;
        ResultText = Loc.T("Emergency_Searching");
        try
        {
            var suffixes = _main.CurrentWorkspace.ItConfig.EmergencySafeSuffixes();
            var found = await _main.CallPvwaAsync(c => c.SearchEmergencyAsync(text, suffixes));
            if (found is null)
            {
                ResultText = string.Empty;
                return;
            }

            Results.Clear();
            foreach (var account in found.Accounts)
            {
                Results.Add(new EmergencyRow(account));
            }

            var suffixText = string.Join(", ", suffixes.Select(x => "…" + x));
            if (found.Safes.Count == 0)
            {
                IsError = true;
                ResultText = Loc.F("Emergency_NoSafe", suffixText);
            }
            else
            {
                ResultText = found.Accounts.Count switch
                {
                    0 => Loc.F("Emergency_NoResult", text),
                    1 => Loc.T("Emergency_OneResult"),
                    _ => Loc.F("Emergency_Results", found.Accounts.Count),
                };
            }
        }
        catch (PvwaException ex)
        {
            IsError = true;
            ResultText = ex.Message;
        }
        finally
        {
            OnPropertyChanged(nameof(HasResults));
            IsBusy = false;
            RefreshSession();
        }
    }

    private async Task ConnectAsync(EmergencyRow? row)
    {
        if (row is null || AskReason(row, connect: true) is not { } reason)
        {
            return;
        }

        IsBusy = true;
        IsError = false;
        ResultText = Loc.F("Emergency_Connecting", row.UserName, row.Address);
        try
        {
            var connection = await _main.CallPvwaAsync(c => c.PsmConnectAsync(row.Account.Id, reason, ConnectionComponents.Rdp));
            if (connection?.Rdp is { } settings)
            {
                _main.OpenEmergencySession(row.Account, settings);
                ResultText = string.Empty;
            }
            else if (connection?.Gateway is { } gateway)
            {
                // PVWA set to HTML5 only: the session opens in a built-in browser tab.
                _main.OpenGatewaySession(row.Account, gateway);
                ResultText = string.Empty;
            }
        }
        catch (PvwaException ex)
        {
            IsError = true;
            ResultText = ex.Message;
        }
        finally
        {
            IsBusy = false;
            RefreshSession();
        }
    }

    private async Task ShowPasswordAsync(EmergencyRow? row)
    {
        if (row is null || AskReason(row, connect: false) is not { } reason)
        {
            return;
        }

        IsBusy = true;
        IsError = false;
        string? password = null;
        try
        {
            password = await _main.CallPvwaAsync(c => c.RetrievePasswordAsync(row.Account.Id, reason));
        }
        catch (PvwaException ex)
        {
            IsError = true;
            ResultText = ex.Message;
        }
        finally
        {
            IsBusy = false;
            RefreshSession();
        }

        if (password is not null)
        {
            _main.Dialogs.ShowEmergencyPassword(row.UserName, row.Address, password, reason);
        }
    }

    /// <summary>The reason, prefilled with the last one typed in this tab (same INC for several actions).</summary>
    private string? AskReason(EmergencyRow row, bool connect)
    {
        var subtitle = connect
            ? Loc.F("Emergency_ConnectSub", row.UserName, row.Address, ConnectionComponents.Rdp)
            : Loc.F("Emergency_PasswordSub", row.UserName, row.Address);
        var reason = _main.Dialogs.AskEmergencyReason(connect, subtitle, _lastReason);
        if (reason is not null)
        {
            _lastReason = reason;
        }

        return reason;
    }
}
