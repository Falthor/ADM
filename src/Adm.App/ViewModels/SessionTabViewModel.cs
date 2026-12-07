using Adm.Core.Models;
using Adm.Core.Psm;

namespace Adm.App.ViewModels;

/// <summary>One open PSM session (PSM-RDP or PSM-SSH, both are RDP to the PSM).</summary>
public sealed class SessionTabViewModel : ObservableObject
{
    private bool _isSelected;
    private string _status = "Connexion au PSM…";
    private bool _canReconnect;

    public SessionTabViewModel(PsmConnectionEntry connection, PsmServerEntry psm, RdpSessionSettings settings)
    {
        Connection = connection;
        Psm = psm;
        Settings = settings;
        ReconnectCommand = new RelayCommand(_ => ReconnectRequested?.Invoke(this, EventArgs.Empty), _ => CanReconnect);
        FullScreenCommand = new RelayCommand(_ => FullScreenRequested?.Invoke(this, EventArgs.Empty), _ => !CanReconnect);
    }

    /// <summary>Asked by the view: the user closed the session from the remote side.</summary>
    public event EventHandler? CloseRequested;

    public event EventHandler? ReconnectRequested;

    public event EventHandler? FullScreenRequested;

    public PsmConnectionEntry Connection { get; }

    public PsmServerEntry Psm { get; }

    public RdpSessionSettings Settings { get; }

    public string Title => Connection.Name;

    public string ToolTip => $"{Connection.TargetAccount} @ {Connection.TargetAddress} via {Psm.Name} ({Connection.EffectiveConnectionComponent})";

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
