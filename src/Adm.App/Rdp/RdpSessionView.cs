using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Threading;
using Adm.App.ViewModels;
using Adm.Core.Localization;

namespace Adm.App.Rdp;

/// <summary>
/// The RDP control of a session tab. Created once per session and kept alive while the
/// session is open (see MainWindow), so switching tabs never reconnects. The control stays
/// hidden behind the steps card until the session is open: WPF cannot draw over it.
/// </summary>
public sealed class RdpSessionView : Grid
{
    /// <summary>Shows the session even if the PSM never reports the logon (a banner may wait for a click).</summary>
    private static readonly TimeSpan RevealDelay = TimeSpan.FromSeconds(10);

    private readonly WindowsFormsHost _formsHost = new() { Visibility = Visibility.Hidden };
    private readonly DispatcherTimer _resizeTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly DispatcherTimer _revealTimer = new() { Interval = RevealDelay };

    /// <summary>Second fit after the logon: the display channel of the server can be ready only a little later.</summary>
    private readonly DispatcherTimer _lateResizeTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };
    private MsRdpClientHost? _rdp;
    private SessionTabViewModel? _session;
    private bool _started;

    public RdpSessionView()
    {
        Children.Add(_formsHost);

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        _formsHost.SizeChanged += (_, _) => { _resizeTimer.Stop(); _resizeTimer.Start(); };
        _resizeTimer.Tick += (_, _) =>
        {
            _resizeTimer.Stop();
            FitToTab();
        };
        _lateResizeTimer.Tick += (_, _) =>
        {
            _lateResizeTimer.Stop();
            FitToTab();
        };
        _revealTimer.Tick += (_, _) =>
        {
            _revealTimer.Stop();
            if (_session?.State == SessionState.OpeningSession)
            {
                _session.OnSessionOpen();
                _resizeTimer.Start();
                _lateResizeTimer.Start();
            }
        };
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started || DataContext is not SessionTabViewModel session)
        {
            return;
        }

        _started = true;
        _session = session;
        session.ReconnectRequested += (_, _) => Start();
        session.StartRequested += (_, _) => Dispatcher.BeginInvoke(Start, DispatcherPriority.Loaded);
        session.FullScreenRequested += (_, _) => _rdp?.EnterFullScreen();
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SessionTabViewModel.ShowSession))
            {
                _formsHost.Visibility = session.ShowSession ? Visibility.Visible : Visibility.Hidden;
            }
        };

        // Credentials may already be there; let layout give the host its real size before connecting.
        if (session.Settings is not null)
        {
            Dispatcher.BeginInvoke(Start, DispatcherPriority.Loaded);
        }
    }

    private void Start()
    {
        if (_session?.Settings is not { } settings)
        {
            return;
        }

        DisposeClient();
        _rdp = new MsRdpClientHost { Dock = System.Windows.Forms.DockStyle.Fill };
        var session = _session;
        _rdp.Connected += (_, _) =>
        {
            session.OnPsmConnected();
            _revealTimer.Stop();
            _revealTimer.Start();
        };
        _rdp.LoginComplete += (_, _) =>
        {
            _revealTimer.Stop();
            session.OnSessionOpen();
            // The size given at connect time may not be the final size of the tab: fit once the
            // session is open, then again a little later (the server accepts it only then).
            _resizeTimer.Stop();
            _resizeTimer.Start();
            _lateResizeTimer.Stop();
            _lateResizeTimer.Start();
            if (settings.Options.StartFullScreen)
            {
                _rdp?.EnterFullScreen();
            }
        };
        _rdp.Disconnected += OnDisconnected;
        _rdp.FatalError += (_, code) =>
        {
            _revealTimer.Stop();
            session.OnFailed(Loc.F("Session_RdpError", code));
        };

        // The control is created visible (ActiveX needs its window), then hidden by the steps card.
        _formsHost.Visibility = Visibility.Visible;
        _formsHost.Child = _rdp;
        _rdp.CreateControl();

        session.OnConnecting();
        try
        {
            var size = _formsHost.Child.ClientSize;
            _rdp.Connect(settings, size.Width, size.Height);
        }
        catch (Exception ex)
        {
            session.OnFailed(Loc.F("Session_StartError", ex.Message));
        }
        finally
        {
            _formsHost.Visibility = session.ShowSession ? Visibility.Visible : Visibility.Hidden;
        }
    }

    /// <summary>Gives the remote desktop the size of the tab (option "Ajuster à la fenêtre", on by default).</summary>
    private void FitToTab()
    {
        if (_session?.Settings?.Options.AutoResize == true && _session.ShowSession && _rdp is not null)
        {
            _rdp.UpdateRemoteSize(_rdp.ClientSize.Width, _rdp.ClientSize.Height);
        }
    }

    private void OnDisconnected(object? sender, RdpDisconnectedEventArgs e)
    {
        if (_session is null)
        {
            return;
        }

        if (e.IsNormal)
        {
            // Logoff or disconnect from inside the session: close the tab, like RDM.
            _session.RequestClose();
            return;
        }

        _revealTimer.Stop();
        if (e.IsCredentialError)
        {
            _session.OnCredentialsRejected();
        }

        _session.OnFailed(Loc.F("Session_Disconnected", e.Description));
    }

    /// <summary>Fires when the tab is closed (the session leaves the list) or the window closes.</summary>
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _revealTimer.Stop();
        _lateResizeTimer.Stop();
        DisposeClient();
    }

    private void DisposeClient()
    {
        if (_rdp is null)
        {
            return;
        }

        // Our own disconnect must not be taken for a logoff (which closes the tab).
        _rdp.Disconnected -= OnDisconnected;
        try
        {
            _rdp.Disconnect();
        }
        catch (Exception)
        {
            // Already gone.
        }

        _formsHost.Child = null;
        _rdp.Dispose();
        _rdp = null;
    }
}
