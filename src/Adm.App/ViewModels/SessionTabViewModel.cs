using System.Collections.ObjectModel;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Logging;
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

    private SessionTabViewModel(SessionEntry entry, string details, string path, string? stripeColor, SessionStep credentials, SessionStep server, SessionStep open)
    {
        Entry = entry;
        Details = details;
        Path = path;
        _stripe = stripeColor;
        KeePassStep = credentials;
        PsmStep = server;
        OpenStep = open;
        Steps = new ObservableCollection<SessionStep> { KeePassStep, PsmStep, OpenStep };
        KeePassStep.State = StepState.Active;

        ReconnectCommand = new RelayCommand(_ => Reconnect(), _ => CanReconnect);
        FullScreenCommand = new RelayCommand(_ => FullScreenRequested?.Invoke(this, EventArgs.Empty), _ => IsUndocked || State == SessionState.Connected);
        DisconnectCommand = new RelayCommand(_ => RequestClose());
        ShowWindowCommand = new RelayCommand(_ => ShowWindowRequested?.Invoke(this, EventArgs.Empty), _ => IsUndocked);
        UndockCommand = new RelayCommand(_ => (IsUndocked ? DockRequested : UndockRequested)?.Invoke(this, EventArgs.Empty), _ => State == SessionState.Connected);
    }

    /// <summary>CyberArk PSM session: KeePass, then the PSM, then the session on the target.</summary>
    /// <param name="manualPassword">True when the PSM password is typed by hand (first step "Mot de passe PSM").</param>
    /// <param name="firstStep">Text key of the first step when not KeePass ("Session_StepKeeper").</param>
    public static SessionTabViewModel ForPsm(ResolvedConnection connection, string path, string? stripeColor, bool manualPassword = false, string? firstStep = null)
    {
        var platform = connection.Platform;
        return new SessionTabViewModel(
            connection.Entry,
            $"{connection.Account} @ {connection.TargetAddress} · {platform?.Name} · {connection.Entry.ConnectionComponent}",
            path,
            stripeColor,
            new SessionStep(Loc.T(firstStep ?? (manualPassword ? "Session_StepPsmPassword" : "Session_StepKeePass")), platform?.Name ?? string.Empty),
            new SessionStep(Loc.T("Session_StepPsm"), platform is null ? string.Empty : $"{platform.PsmHost}:{platform.RdpPort}"),
            new SessionStep(
                Loc.T("Session_StepOpen"),
                PsmCommandBuilder.BuildStartProgram(connection.Account, connection.TargetAddress, connection.Entry.ConnectionComponent)));
    }

    /// <summary>
    /// "PVWA (SSO)" session: the support account found in the vault, then the PSM given by the PVWA,
    /// then the target machine (sent to the PVWA as PSMRemoteMachine).
    /// </summary>
    public static SessionTabViewModel ForPvwa(ResolvedConnection connection, string accountLabel, string path, string? stripeColor) =>
        new(
            connection.Entry,
            $"{accountLabel} · {connection.TargetAddress} · {Loc.T("Session_ViaPvwa")} · {connection.Entry.ConnectionComponent}",
            path,
            stripeColor,
            new SessionStep(Loc.T("Session_StepPvwaAccount"), connection.Platform?.Name ?? string.Empty),
            new SessionStep(Loc.T("Session_StepPsm"), string.Empty),
            new SessionStep(Loc.T("Session_StepOpen"), connection.TargetAddress));

    /// <summary>Direct RDP session: credentials, then the server, then the Windows session.</summary>
    public static SessionTabViewModel ForRdp(ResolvedRdp connection, string userName, string credentialsSource, string path, string? stripeColor) =>
        new(
            connection.Entry,
            $"{userName} @ {connection.Host}:{RdpEntry.Port} · {Loc.T("EntryType_Rdp")}",
            path,
            stripeColor,
            new SessionStep(Loc.T("Session_StepCredentials"), credentialsSource),
            new SessionStep(Loc.T("Session_StepServer"), $"{connection.Host}:{RdpEntry.Port}"),
            new SessionStep(Loc.T("Session_StepWindows"), userName));

    private readonly string? _stripe;

    /// <summary>Emergency session (PVWA): orange icon, no reconnect (the PSM ticket works once).</summary>
    public bool IsEmergency { get; private init; }

    /// <summary>
    /// Emergency account opened through the PVWA (PSMConnect): the PVWA already checked the
    /// user, so the first step is done; the entry is not saved and has no history line.
    /// </summary>
    public static SessionTabViewModel ForEmergency(Adm.Core.Pvwa.PvwaAccount account, string stripeColor)
    {
        var entry = new ConnectionEntry
        {
            Name = account.Address.Length > 0 ? $"{account.UserName} @ {account.Address}" : account.UserName,
            Account = account.UserName,
            TargetAddress = account.Address,
            IconColor = EntryIcons.MethodColor(AutoColors.Emergency),
        };
        return new SessionTabViewModel(
            entry,
            $"{account.UserName} @ {account.Address} · {Loc.T("Emergency")} · {ConnectionComponents.Rdp}",
            Loc.T("Emergency"),
            stripeColor,
            new SessionStep(Loc.T("Session_StepPvwa"), account.SafeName),
            new SessionStep(Loc.T("Session_StepPsm"), string.Empty),
            new SessionStep(Loc.T("Session_StepOpen"), $"{account.UserName} @ {account.Address}"))
        {
            IsEmergency = true,
        };
    }

    /// <summary>Asked by the view: the user closed the session from the remote side, or clicked Disconnect.</summary>
    public event EventHandler? CloseRequested;

    public event EventHandler? ReconnectRequested;

    public event EventHandler? FullScreenRequested;

    /// <summary>Moves the session to its own window (right-click on the tab, "Détacher").</summary>
    public event EventHandler? UndockRequested;

    /// <summary>Puts a detached session back into its tab.</summary>
    public event EventHandler? DockRequested;

    private bool _undocked;

    /// <summary>Set by the session view while the session is in its own window.</summary>
    public bool IsUndocked
    {
        get => _undocked;
        set => Set(ref _undocked, value);
    }

    public RelayCommand UndockCommand { get; }

    /// <summary>Brings the window of a detached tab to the front.</summary>
    public event EventHandler? ShowWindowRequested;

    public RelayCommand ShowWindowCommand { get; }

    /// <summary>The server refused the login or password (wrong, expired, unknown user).</summary>
    public event EventHandler? CredentialsRejected;

    /// <summary>Raised when <see cref="Settings"/> is set: the view starts the RDP client.</summary>
    public event EventHandler? StartRequested;

    public SessionEntry Entry { get; }

    /// <summary>Folders of the entry, "Production › Windows".</summary>
    public string Path { get; }

    /// <summary>History line of this session, closed when the tab closes.</summary>
    public HistoryItem? History { get; set; }

    public RdpSessionSettings? Settings => _settings;

    public override string Title => Entry.Name;

    public override Guid? LogEntryId => IsEmergency ? null : Entry.Id;

    private void Log(AdmLogLevel level, string message) =>
        AdmLog.Write(level, LogCategory.Connection, message, null, LogEntryId, SessionId);

    public override string Glyph => IsEmergency ? EntryIcons.Emergency : EntryVisuals.Glyph(Entry);

    public override string GlyphColor => EntryVisuals.ConnectionColor(Entry, true);

    public override string? StripeColor => _stripe is null ? null : ThemeManager.Adapt(_stripe);

    public override string? StatusColor => State switch
    {
        SessionState.Connected => "#13A10E",
        SessionState.Failed => "#C42B1C",
        _ => "#F7A600",
    };

    public override string ToolTip => Details;

    /// <summary>"account @ fqdn · platform · component", for the session bar.</summary>
    public string Details { get; }

    public string ConnectingTitle => Loc.F(_reconnecting ? "Session_ReconnectingTo" : "Session_ConnectingTo", Title);

    private bool _reconnecting;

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

    /// <summary>Reconnect closes the session and opens it again in the same tab: once it is open, or after a failure.</summary>
    public bool CanReconnect => !IsEmergency && _settings is not null && State is SessionState.Failed or SessionState.Connected;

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
    public void Start(RdpSessionSettings settings, string credentialsDetail)
    {
        _settings = settings;
        Log(AdmLogLevel.Info, $"Connexion lancée : {(IsEmergency ? "compte d'urgence" : LogText.KindOf(Entry))}, client RDP intégré.");
        KeePassStep.Detail = credentialsDetail;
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
        Log(AdmLogLevel.Debug, "Serveur joint, ouverture de la session.");
    }

    public void OnSessionOpen()
    {
        if (_reconnecting)
        {
            _reconnecting = false;
            OnPropertyChanged(nameof(ConnectingTitle));
        }

        PsmStep.State = StepState.Done;
        OpenStep.State = StepState.Done;
        State = SessionState.Connected;
        Log(AdmLogLevel.Info, "Session ouverte.");
        if (History is { } history)
        {
            history.Failed = false;
        }
    }

    /// <summary>
    /// The user ended the remote session (Windows logoff or disconnect): not an error, the tab
    /// stays with Reconnecter, and the user closes it.
    /// </summary>
    public void OnEnded(string message)
    {
        Log(AdmLogLevel.Info, "Session terminée : " + message);
        Error = message;
        State = SessionState.Failed;
    }

    public void OnFailed(string message)
    {
        Log(AdmLogLevel.Error, "Connexion en échec : " + message);
        foreach (var step in Steps.Where(s => s.State == StepState.Active))
        {
            step.State = StepState.Failed;
        }

        Error = message;
        State = SessionState.Failed;
        if (History is { } history)
        {
            history.Failed = true;
        }
    }

    /// <summary>
    /// Asks new credentials when the server refused the previous ones (manual PSM password).
    /// Returns null when the user cancels.
    /// </summary>
    public Func<(RdpSessionSettings Settings, string Detail)?>? AskNewCredentials { get; set; }

    /// <summary>
    /// Sessions whose PSM ticket works once (PVWA (SSO)): Reconnect asks a new one first. Null when
    /// the PVWA gave none (cancelled sign-in, error shown in the tab).
    /// </summary>
    public Func<Task<(RdpSessionSettings Settings, string Detail)?>>? RenewTicket { get; set; }

    private bool _credentialsRejected;

    public void OnCredentialsRejected()
    {
        Log(AdmLogLevel.Warn, "Identifiant ou mot de passe refusé par le serveur.");
        _credentialsRejected = true;
        CredentialsRejected?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Closes the session and opens it again in this tab, with the same credentials.</summary>
    public void Reconnect()
    {
        if (!CanReconnect)
        {
            return;
        }

        _reconnecting = true;
        NewSessionId();
        Log(AdmLogLevel.Info, "Reconnexion demandée.");
        OnPropertyChanged(nameof(ConnectingTitle));
        if (RenewTicket is not null)
        {
            _ = ReconnectWithNewTicketAsync();
            return;
        }

        if (_credentialsRejected && AskNewCredentials is not null)
        {
            if (AskNewCredentials() is not { } fresh)
            {
                return;
            }

            _credentialsRejected = false;
            Start(fresh.Settings, fresh.Detail);
            return;
        }

        ReconnectRequested?.Invoke(this, EventArgs.Empty);
    }

    private async Task ReconnectWithNewTicketAsync()
    {
        OnConnecting();
        if (await RenewTicket!() is { } fresh)
        {
            Start(fresh.Settings, fresh.Detail);
        }
        else if (State != SessionState.Failed)
        {
            OnFailed(Loc.T("Session_TicketNotRenewed"));
        }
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
