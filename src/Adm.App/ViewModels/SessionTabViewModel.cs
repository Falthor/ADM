using Adm.Core;
using Adm.Core.Psm;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>One open PSM session (PSM-RDP or PSM-SSH, both are RDP to the PSM).</summary>
public sealed class SessionTabViewModel : ObservableObject
{
    private bool _isSelected;
    private string _status = Loc.T("Session_ConnectingPsm");
    private bool _canReconnect;

    public SessionTabViewModel(ResolvedConnection connection, RdpSessionSettings settings)
    {
        Connection = connection;
        Settings = settings;
        ReconnectCommand = new RelayCommand(_ => ReconnectRequested?.Invoke(this, EventArgs.Empty), _ => CanReconnect);
        FullScreenCommand = new RelayCommand(_ => FullScreenRequested?.Invoke(this, EventArgs.Empty), _ => !CanReconnect);
    }

    /// <summary>Asked by the view: the user closed the session from the remote side.</summary>
    public event EventHandler? CloseRequested;

    public event EventHandler? ReconnectRequested;

    public event EventHandler? FullScreenRequested;

    public ResolvedConnection Connection { get; }

    public RdpSessionSettings Settings { get; }

    public string Title => Connection.Entry.Name;

    public string ToolTip =>
        $"{Connection.Account} @ {Connection.TargetAddress} via {Connection.Platform?.Name} ({Connection.Entry.ConnectionComponent})";

    public RelayCommand ReconnectCommand { get; }

    public RelayCommand FullScreenCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    public bool CanReconnect
    {
        get => _canReconnect;
        set => Set(ref _canReconnect, value);
    }

    public void RequestClose() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
