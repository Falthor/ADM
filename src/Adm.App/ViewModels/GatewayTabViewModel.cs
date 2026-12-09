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

    public GatewayTabViewModel(PvwaAccount account, PsmGateway gateway, string stripeColor)
    {
        Account = account;
        Gateway = gateway;
        _stripe = stripeColor;
        _entry = new ConnectionEntry
        {
            Name = account.Address.Length > 0 ? $"{account.UserName} @ {account.Address}" : account.UserName,
            Account = account.UserName,
            TargetAddress = account.Address,
            IconColor = EntryIcons.DefaultColor(EntryIcons.Emergency),
        };
        _status = Loc.T("Gateway_Opening");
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

    /// <summary>Single-use request of the gateway: posted once by the view.</summary>
    public PsmGateway Gateway { get; }

    public event EventHandler? CloseRequested;

    /// <summary>True once the tab is closed: the view then frees its browser.</summary>
    public bool IsClosed { get; set; }

    public RelayCommand CloseCommand { get; }

    public override string Title => _entry.Name;

    public override string Glyph => EntryIcons.Emergency;

    public override string GlyphColor => EntryVisuals.ConnectionColor(_entry, true);

    public override string? StripeColor => ThemeManager.Adapt(_stripe);

    public override string ToolTip => Details;

    public string Details => $"{Account.UserName} @ {Account.Address} · {Loc.T("Emergency")} · HTML5";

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
