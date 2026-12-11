using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Threading;
using Adm.App.ViewModels;
using Adm.Core.Localization;
using Adm.Core.Logging;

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

    /// <summary>Window of a detached tab ("Détacher"); null while the session is in its tab.</summary>
    private Views.SessionWindow? _undockWindow;

    /// <summary>Shown in the tab while the session is in its own window.</summary>
    private readonly Border _undockedCard = new() { Visibility = Visibility.Collapsed };

    public RdpSessionView()
    {
        Children.Add(_formsHost);
        Children.Add(_undockedCard);
        BuildUndockedCard();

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
        session.UndockRequested += (_, _) => Undock();
        session.DockRequested += (_, _) => Dock(fromWindow: false);
        session.ShowWindowRequested += (_, _) => ShowWindow();
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SessionTabViewModel.ShowSession))
            {
                UpdateHostVisibility();
            }
            else if (e.PropertyName == nameof(SessionTabViewModel.IsSelected) && session.IsSelected && _undockWindow is not null
                && System.Windows.Input.Mouse.RightButton != System.Windows.Input.MouseButtonState.Pressed)
            {
                // Click on the tab of a detached session: bring its window to the front.
                Dispatcher.BeginInvoke(ShowWindow, DispatcherPriority.Input);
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
        _rdp.FullScreenChanged += (_, on) =>
        {
            // Full screen: the remote desktop takes the size of the monitor; back in the tab: the size of the tab.
            _resizeTimer.Stop();
            _resizeTimer.Start();
            _lateResizeTimer.Stop();
            _lateResizeTimer.Start();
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
            var (width, height) = TabSizeInPixels();
            _rdp.Connect(settings, width, height);
        }
        catch (Exception ex)
        {
            session.OnFailed(Loc.F("Session_StartError", ex.Message));
        }
        finally
        {
            UpdateHostVisibility();
        }
    }

    /// <summary>
    /// Size of the session area in screen pixels, from the WPF layout. The control has just been
    /// created and has not been laid out yet: its own ClientSize is still the default one, which
    /// made the PSM desktop open at 640x480 (only the target session was resized after the logon).
    /// </summary>
    private (int Width, int Height) TabSizeInPixels()
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 1 || height < 1)
        {
            return (_rdp?.ClientSize.Width ?? 0, _rdp?.ClientSize.Height ?? 0);
        }

        var toDevice = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice ?? System.Windows.Media.Matrix.Identity;
        return ((int)Math.Round(width * toDevice.M11), (int)Math.Round(height * toDevice.M22));
    }

    /// <summary>
    /// Gives the remote desktop the size of the tab (option "Ajuster à la fenêtre", on by default),
    /// or of the monitor while the session is full screen.
    /// </summary>
    private void FitToTab()
    {
        if (_rdp is { IsFullScreen: true })
        {
            _rdp.FitToScreen();
            return;
        }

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

        _revealTimer.Stop();
        AdmLog.Write(e.IsNormal ? AdmLogLevel.Info : AdmLogLevel.Warn, LogCategory.Connection, $"RDP déconnecté : code {e.Reason} ({e.Description}).", null, _session.LogEntryId, _session.SessionId);
        if (e.IsNormal)
        {
            // Logoff or disconnect from inside the session: the tab stays and says so (like the
            // HTML5 sessions). Closing it from here freed the RDP control while it was still
            // ending its session; the user closes it, or reconnects.
            _session.OnEnded(Loc.T("Session_Ended"));
            return;
        }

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

    private void UpdateHostVisibility() =>
        _formsHost.Visibility = _session?.ShowSession == true && _undockWindow is null ? Visibility.Visible : Visibility.Hidden;

    private void BuildUndockedCard()
    {
        var text = new TextBlock { Text = Loc.T("Session_Undocked"), FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextSoft");
        var dock = new Button { Content = Loc.T("Menu_Dock"), Margin = new Thickness(0, 0, 8, 0) };
        dock.SetResourceReference(StyleProperty, "PrimaryButton");
        dock.Click += (_, _) => Dock(fromWindow: false);
        var show = new Button { Content = Loc.T("Session_ShowWindow") };
        show.SetResourceReference(StyleProperty, "DialogButton");
        show.Click += (_, _) => ShowWindow();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        buttons.Children.Add(dock);
        buttons.Children.Add(show);
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(text);
        panel.Children.Add(buttons);
        _undockedCard.Child = panel;
    }

    /// <summary>
    /// Moves the whole tab (ADM bar, session bar and RDP control, not a new connection) into its
    /// own window. "Rattacher" or closing that window puts it back; closing the tab closes it.
    /// </summary>
    private void Undock()
    {
        if (_rdp is null || _undockWindow is not null || _session is null)
        {
            return;
        }

        var rdp = _rdp;
        var source = PresentationSource.FromVisual(this);
        var scale = source?.CompositionTarget?.TransformFromDevice ?? System.Windows.Media.Matrix.Identity;
        var topLeft = scale.Transform(PointToScreen(new Point(0, 0)));
        _formsHost.Child = null;
        var window = new Views.SessionWindow(_session, rdp)
        {
            Left = topLeft.X + 40,
            Top = topLeft.Y,
            Width = Math.Max(640, ActualWidth) + Views.SessionWindow.Chrome.Width,
            Height = Math.Max(420, ActualHeight) + Views.SessionWindow.Chrome.Height,
        };
        window.DockClicked += (_, _) => Dock(fromWindow: false);
        window.SizeChanged += (_, _) =>
        {
            if (window.WindowState != WindowState.Minimized)
            {
                _resizeTimer.Stop();
                _resizeTimer.Start();
            }
        };
        window.Closing += (_, _) => Dock(fromWindow: true);
        if (Window.GetWindow(this) is { } main)
        {
            // ADM closes: the detached window goes with it.
            EventHandler onMainClosed = (_, _) => window.Close();
            main.Closed += onMainClosed;
            window.Closed += (_, _) => main.Closed -= onMainClosed;
        }

        _undockWindow = window;
        _session.IsUndocked = true;
        _undockedCard.Visibility = Visibility.Visible;
        UpdateHostVisibility();
        window.Show();
    }

    /// <summary>Brings the window of a detached tab to the front (click on its tab, "Afficher la fenêtre").</summary>
    private void ShowWindow()
    {
        if (_undockWindow is not { } window)
        {
            return;
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    /// <summary>Puts a detached tab back into the main window (also when its window is closed).</summary>
    private void Dock(bool fromWindow)
    {
        if (_undockWindow is not { } window)
        {
            return;
        }

        _undockWindow = null;
        window.ReleaseControl();
        if (_rdp is not null)
        {
            _formsHost.Child = _rdp;
        }

        if (!fromWindow)
        {
            window.Close();
        }

        if (_session is not null)
        {
            _session.IsUndocked = false;
            if (Window.GetWindow(this)?.DataContext is MainViewModel main)
            {
                main.SelectedTab = _session;
            }
        }

        _undockedCard.Visibility = Visibility.Collapsed;
        UpdateHostVisibility();
        _resizeTimer.Stop();
        _resizeTimer.Start();
    }

    private void DisposeClient()
    {
        if (_rdp is null)
        {
            return;
        }

        if (_undockWindow is { } window)
        {
            _undockWindow = null;
            window.ReleaseControl();
            window.Close();
            _undockedCard.Visibility = Visibility.Collapsed;
            if (_session is not null)
            {
                _session.IsUndocked = false;
            }
        }

        // Our own disconnect is not a logoff to show.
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
