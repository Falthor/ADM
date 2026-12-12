using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Models;
using Adm.Core.Pvwa;

namespace Adm.App.ViewModels;

/// <summary>
/// Emergency session opened by the PVWA through its HTML5 gateway (PSMGWURL + PSMGWRequest): the
/// PVWA gives no RDP file when it is set to open PSM sessions in the browser, so the session is shown
/// in a built-in browser inside the tab. Orange like the other emergency sessions, no history.
/// </summary>
public sealed class GatewayTabViewModel : TabViewModel
{
    private readonly ConnectionEntry _entry;
    private readonly string _stripe;
    private string _status;
    private bool _isError;
    private readonly string? _details;

    public GatewayTabViewModel(PvwaAccount account, PsmGateway gateway, string stripeColor, ConnectionEntry? entry = null, string? details = null)
    {
        IsEmergency = entry is null;
        _details = details;
        Account = account;
        Gateway = gateway;
        _stripe = stripeColor;
        _entry = entry ?? new ConnectionEntry
        {
            Name = account.Address.Length > 0 ? $"{account.UserName} @ {account.Address}" : account.UserName,
            Account = account.UserName,
            TargetAddress = account.Address,
            IconColor = EntryIcons.MethodColor(AutoColors.Emergency),
        };
        _status = Loc.T("Gateway_Opening");
        UndockCommand = new RelayCommand(_ => (IsUndocked ? DockRequested : UndockRequested)?.Invoke(this, EventArgs.Empty), _ => !IsClosed);
        ShowWindowCommand = new RelayCommand(_ => ShowWindowRequested?.Invoke(this, EventArgs.Empty), _ => IsUndocked);
        CloseCommand = new RelayCommand(_ =>
        {
            if (!IsClosed)
            {
                IsClosed = true;
                CloseRequested?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    public PvwaAccount Account { get; }

    private bool _isUndocked;

    /// <summary>The tab is in its own window ("Détacher"): dashed tab, card with Rattacher in the tab.</summary>
    public bool IsUndocked
    {
        get => _isUndocked;
        set
        {
            if (Set(ref _isUndocked, value))
            {
                UndockCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Détacher / Rattacher.</summary>
    public RelayCommand UndockCommand { get; private set; } = null!;

    /// <summary>Brings the window of the detached tab to the front.</summary>
    public RelayCommand ShowWindowCommand { get; private set; } = null!;

    public event EventHandler? UndockRequested;

    public event EventHandler? DockRequested;

    public event EventHandler? ShowWindowRequested;

    /// <summary>Entry of the session (a transient one for an emergency account).</summary>
    public ConnectionEntry Entry => _entry;

    public override Guid? LogEntryId => IsEmergency ? null : _entry.Id;

    /// <summary>The remote session ended (Windows logoff): the page is left as is, the tab says so.</summary>
    public void MarkEnded()
    {
        if (!IsClosed)
        {
            IsError = false;
            Status = Loc.T("Gateway_Ended");
        }
    }

    /// <summary>Single-use request of the gateway: posted once by the view.</summary>
    public PsmGateway Gateway { get; }

    public event EventHandler? CloseRequested;

    /// <summary>True once the tab is closed: the view then frees its browser.</summary>
    public bool IsClosed { get; set; }

    public RelayCommand CloseCommand { get; }

    public override string Title => _entry.Name;

    /// <summary>Emergency account (orange badge) or a "PVWA (SSO)" entry.</summary>
    public bool IsEmergency { get; }

    public override string Glyph => IsEmergency ? EntryIcons.Emergency : EntryVisuals.Glyph(_entry);

    public override string GlyphColor => EntryVisuals.ConnectionColor(_entry, true);

    public override string? StripeColor => _stripe.Length == 0 ? null : ThemeManager.Adapt(_stripe);

    public override string ToolTip => Details;

    public string Details => _details ?? $"{Account.UserName} @ {Account.Address} · {Loc.T("Emergency")} · HTML5";

    /// <summary>Line under the bar while the gateway page loads, or the error.</summary>
    public string Status
    {
        get => _status;
        set
        {
            if (Set(ref _status, value))
            {
                OnPropertyChanged(nameof(HasStatus));
            }
        }
    }

    public bool HasStatus => Status.Length > 0;

    public bool IsError
    {
        get => _isError;
        set => Set(ref _isError, value);
    }
}
