using System.Collections.ObjectModel;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Psm;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>Where a session stands, shown by the steps card and the tab's dot.</summary>
public enum SessionState
{
    ReadingKeePass,
    ConnectingPsm,
    OpeningSession,
    Connected,
    Failed,
}

/// <summary>One open PSM session (PSM-RDP or PSM-SSH, both are RDP to the PSM).</summary>
public sealed class SessionTabViewModel : TabViewModel
{
    private SessionState _state = SessionState.ReadingKeePass;
    private RdpSessionSettings? _settings;
    private string _error = string.Empty;

    public SessionTabViewModel(ResolvedConnection connection, string path, string? stripeColor)
    {
        Connection = connection;
        Path = path;
        _stripe = stripeColor;
        var platform = connection.Platform;
        KeePassStep = new SessionStep(Loc.T("Session_StepKeePass"), platform?.Name ?? string.Empty);
        PsmStep = new SessionStep(Loc.T("Session_StepPsm"), platform is null ? string.Empty : $"{platform.PsmHost}:{platform.RdpPort}");
        OpenStep = new SessionStep(
            Loc.T("Session_StepOpen"),
            PsmCommandBuilder.BuildStartProgram(connection.Account, connection.TargetAddress, connection.Entry.ConnectionComponent));
        Steps = new ObservableCollection<SessionStep> { KeePassStep, PsmStep, OpenStep };
        KeePassStep.State = StepState.Active;

        ReconnectCommand = new RelayCommand(_ => ReconnectRequested?.Invoke(this, EventArgs.Empty), _ => CanReconnect);
        FullScreenCommand = new RelayCommand(_ => FullScreenRequested?.Invoke(this, EventArgs.Empty), _ => State == SessionState.Connected);
        DisconnectCommand = new RelayCommand(_ => RequestClose());
    }

    private readonly string? _stripe;

    /// <summary>Asked by the view: the user closed the session from the remote side, or clicked Disconnect.</summary>
    public event EventHandler? CloseRequested;

    public event EventHandler? ReconnectRequested;

    public event EventHandler? FullScreenRequested;

    /// <summary>Raised when <see cref="Settings"/> is set: the view starts the RDP client.</summary>
    public event EventHandler? StartRequested;

    public ResolvedConnection Connection { get; }

    /// <summary>Folders of the entry, "Production › Windows".</summary>
    public string Path { get; }

    /// <summary>History line of this session, closed when the tab closes.</summary>
    public HistoryItem? History { get; set; }

    public RdpSessionSettings? Settings => _settings;

    public override string Title => Connection.Entry.Name;

    public override string Glyph => IconGlyphs.Glyph(EntryIcons.Effective(Connection.Entry));

    public override string GlyphColor => ThemeManager.Adapt(Connection.Entry.Protocol == ConnectionProtocol.Ssh ? "#107C10" : null);

    public override string? StripeColor => _stripe is null ? null : ThemeManager.Adapt(_stripe);

    public override string? StatusColor => State switch
    {
        SessionState.Connected => "#13A10E",
        SessionState.Failed => "#C42B1C",
        _ => "#F7A600",
    };

    public override string ToolTip =>
        $"{Connection.Account} @ {Connection.TargetAddress} via {Connection.Platform?.Name} ({Connection.Entry.ConnectionComponent})";

    /// <summary>"account @ fqdn · platform · component", for the session bar.</summary>
    public string Details =>
        $"{Connection.Account} @ {Connection.TargetAddress} · {Connection.Platform?.Name} · {Connection.Entry.ConnectionComponent}";

    public string ConnectingTitle => Loc.F("Session_ConnectingTo", Title);

    public ObservableCollection<SessionStep> Steps { get; }

    public SessionStep KeePassStep { get; }

    public SessionStep PsmStep { get; }

    public SessionStep OpenStep { get; }

    public RelayCommand ReconnectCommand { get; }

    public RelayCommand FullScreenCommand { get; }

    public RelayCommand DisconnectCommand { get; }

    public SessionState State
    {
        get => _state;
        private set
        {
            if (Set(ref _state, value))
            {
                OnPropertyChanged(nameof(StatusColor));
                OnPropertyChanged(nameof(ShowSession));
                OnPropertyChanged(nameof(ShowSteps));
                OnPropertyChanged(nameof(CanReconnect));
                OnPropertyChanged(nameof(Progress));
                OnPropertyChanged(nameof(IsFailed));
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>The RDP control is shown only once the session is open; before, the steps card is.</summary>
    public bool ShowSession => State == SessionState.Connected;

    public bool ShowSteps => State != SessionState.Connected;

    public bool IsFailed => State == SessionState.Failed;

    public bool CanReconnect => State == SessionState.Failed && _settings is not null;

    public string Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    /// <summary>Progress bar of the steps card, 0..100.</summary>
    public double Progress => State switch
    {
        SessionState.ReadingKeePass => 12,
        SessionState.ConnectingPsm => 40,
        SessionState.OpeningSession => 68,
        SessionState.Connected => 100,
        _ => 100,
    };

    /// <summary>Credentials read: the session can start.</summary>
    public void Start(RdpSessionSettings settings, string keePassDetail)
    {
        _settings = settings;
        KeePassStep.Detail = keePassDetail;
        KeePassStep.State = StepState.Done;
        OnConnecting();
        StartRequested?.Invoke(this, EventArgs.Empty);
    }

    public void OnConnecting()
    {
        Error = string.Empty;
        PsmStep.State = StepState.Active;
        OpenStep.State = StepState.Pending;
        State = SessionState.ConnectingPsm;
    }

    public void OnPsmConnected()
    {
        PsmStep.State = StepState.Done;
        OpenStep.State = StepState.Active;
        State = SessionState.OpeningSession;
    }

    public void OnSessionOpen()
    {
        PsmStep.State = StepState.Done;
        OpenStep.State = StepState.Done;
        State = SessionState.Connected;
    }

    public void OnFailed(string message)
    {
        foreach (var step in Steps.Where(s => s.State == StepState.Active))
        {
            step.State = StepState.Failed;
        }

        Error = message;
        State = SessionState.Failed;
    }

    public void RequestClose() => CloseRequested?.Invoke(this, EventArgs.Empty);
}

public enum StepState
{
    Pending,
    Active,
    Done,
    Failed,
}

/// <summary>One line of the connection steps card.</summary>
public sealed class SessionStep : ObservableObject
{
    private StepState _state;
    private string _detail;

    public SessionStep(string title, string detail)
    {
        Title = title;
        _detail = detail;
    }

    public string Title { get; }

    public string Detail
    {
        get => _detail;
        set => Set(ref _detail, value);
    }

    public StepState State
    {
        get => _state;
        set => Set(ref _state, value);
    }
}
