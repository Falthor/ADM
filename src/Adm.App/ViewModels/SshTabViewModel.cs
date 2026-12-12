using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Adm.Core.Models;
using Adm.Core.Ssh;

namespace Adm.App.ViewModels;

/// <summary>
/// Linux server opened in SSH through the PSM SSH proxy (PSMP): a terminal in the tab, signed in
/// with the MFA caching key. The view (<see cref="Views.SshTerminal"/>) draws the terminal and
/// starts the session once it knows its size.
/// </summary>
public sealed class SshTabViewModel : TabViewModel
{
    private readonly string? _stripe;
    private PsmpSession? _session;
    private string _status;
    private bool _isError;
    private bool _isConnected;
    private bool _starting;

    public SshTabViewModel(ConnectionEntry entry, string details, string path, string? stripeColor)
    {
        Entry = entry;
        Details = details;
        Path = path;
        _stripe = stripeColor;
        _status = Loc.T("Ssh_Connecting");
        ReconnectCommand = new RelayCommand(_ => Reconnect(), _ => CanReconnect);
        CloseCommand = new RelayCommand(_ => CloseRequested?.Invoke(this, EventArgs.Empty));
    }

    public ConnectionEntry Entry { get; }

    public override Guid? LogEntryId => Entry.Id;

    /// <summary>"login@compte#adresse@serveur@psmp".</summary>
    public string Details { get; private set; }

    /// <summary>The login is known once the session starts: the line of the bar shows the real string.</summary>
    public void SetDetails(string details)
    {
        Details = details;
        OnPropertyChanged(nameof(Details));
        OnPropertyChanged(nameof(ToolTip));
    }

    public string Path { get; }

    /// <summary>Opens the SSH session (key, login, PSMP); null when it was cancelled, the reason shown already.</summary>
    public Func<uint, uint, Task<PsmpSession?>>? Open { get; set; }

    public HistoryItem? History { get; set; }

    /// <summary>True once the tab is closed: the view then frees its browser.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Remote output, on a background thread: the view writes it in the terminal.</summary>
    public event Action<byte[]>? Output;

    /// <summary>A line written by ADM in the terminal (start, end, errors).</summary>
    public event Action<string>? Notice;

    public event EventHandler? CloseRequested;

    public RelayCommand ReconnectCommand { get; }

    public RelayCommand CloseCommand { get; }

    public override string Title => Entry.Name;

    public override string Glyph => EntryVisuals.Glyph(Entry);

    public override string GlyphColor => EntryVisuals.ConnectionColor(Entry, true);

    public override string? StripeColor => _stripe is { Length: > 0 } stripe ? ThemeManager.Adapt(stripe) : null;

    public override string? StatusColor => IsConnected ? "#6CCB5F" : IsError ? "#FF99A4" : null;

    public override string? ToolTip => $"{Path} · {Details}";

    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (Set(ref _isConnected, value))
            {
                OnPropertyChanged(nameof(StatusColor));
                OnPropertyChanged(nameof(CanReconnect));
                ReconnectCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool CanReconnect => !_starting && !IsConnected && Open is not null;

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
        set
        {
            if (Set(ref _isError, value))
            {
                OnPropertyChanged(nameof(StatusColor));
            }
        }
    }

    private uint _columns = 120;
    private uint _rows = 32;

    /// <summary>Called by the view once the terminal is drawn, with its size.</summary>
    public async Task StartAsync(uint columns, uint rows)
    {
        _columns = columns;
        _rows = rows;
        if (_starting || IsConnected || Open is null)
        {
            return;
        }

        _starting = true;
        OnPropertyChanged(nameof(CanReconnect));
        ReconnectCommand.RaiseCanExecuteChanged();
        IsError = false;
        Status = Loc.T("Ssh_Connecting");
        Notice?.Invoke(Loc.F("Ssh_NoticeConnecting", Details));
        try
        {
            var session = await Open(columns, rows);
            if (session is null)
            {
                Status = Loc.T("Ssh_Cancelled");
                Notice?.Invoke(Loc.T("Ssh_Cancelled"));
                return;
            }

            _session = session;
            session.Closed += error => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => OnClosed(session, error));
            session.ReadOutput(bytes => Output?.Invoke(bytes));
            IsConnected = true;
            Status = string.Empty;
            if (session.HasEnded)
            {
                OnClosed(session, session.EndError);
            }
        }
        catch (Exception ex)
        {
            AdmLog.Error(LogCategory.Connection, "Connexion SSH en échec : " + ex.Message, ex, Entry.Id, SessionId);
            Fail(ex.Message);
        }
        finally
        {
            _starting = false;
            OnPropertyChanged(nameof(CanReconnect));
            ReconnectCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>Keys typed in the terminal.</summary>
    public void Send(string text) => _session?.Send(text);

    public void Resize(uint columns, uint rows)
    {
        _columns = columns;
        _rows = rows;
        _session?.Resize(columns, rows);
    }

    public void Reconnect()
    {
        if (CanReconnect)
        {
            NewSessionId();
            AdmLog.Info(LogCategory.Connection, "Reconnexion SSH demandée.", Entry.Id, SessionId);
            _ = StartAsync(_columns, _rows);
        }
    }

    /// <summary>The tab closes: ends the SSH session.</summary>
    public void Stop()
    {
        IsClosed = true;
        var session = _session;
        _session = null;
        session?.Dispose();
        IsConnected = false;
    }

    private void Fail(string message)
    {
        IsError = true;
        Status = message;
        Notice?.Invoke(message);
        if (History is { Ended: null } history)
        {
            history.Failed = true;
        }
    }

    private void OnClosed(PsmpSession session, string? error)
    {
        if (!ReferenceEquals(session, _session))
        {
            return;
        }

        _session = null;
        session.Dispose();
        IsConnected = false;
        if (error is null)
        {
            IsError = false;
            Status = Loc.T("Ssh_Ended");
            Notice?.Invoke(Loc.T("Ssh_Ended"));
        }
        else
        {
            Fail(Loc.F("Ssh_Lost", error));
        }
    }
}
