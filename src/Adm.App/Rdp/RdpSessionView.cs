using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Threading;
using Adm.App.ViewModels;

namespace Adm.App.Rdp;

/// <summary>
/// Tab content: the RDP control plus a thin status bar. Created once per session and
/// kept alive while the session is open (see MainWindow), so switching tabs never
/// reconnects.
/// </summary>
public sealed class RdpSessionView : DockPanel
{
    private readonly WindowsFormsHost _formsHost = new();
    private readonly DispatcherTimer _resizeTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private MsRdpClientHost? _rdp;
    private SessionTabViewModel? _session;
    private bool _started;

    public RdpSessionView()
    {
        var status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
        status.SetBinding(TextBlock.TextProperty, nameof(SessionTabViewModel.Status));

        var fullScreen = new Button { Content = "Plein écran", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(4, 0, 0, 0) };
        fullScreen.SetBinding(System.Windows.Controls.Primitives.ButtonBase.CommandProperty, nameof(SessionTabViewModel.FullScreenCommand));

        var reconnect = new Button { Content = "Reconnecter", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(4, 0, 0, 0) };
        reconnect.SetBinding(System.Windows.Controls.Primitives.ButtonBase.CommandProperty, nameof(SessionTabViewModel.ReconnectCommand));

        var bar = new DockPanel { Margin = new Thickness(0, 2, 0, 2), LastChildFill = true };
        DockPanel.SetDock(fullScreen, Dock.Right);
        DockPanel.SetDock(reconnect, Dock.Right);
        bar.Children.Add(fullScreen);
        bar.Children.Add(reconnect);
        bar.Children.Add(status);

        SetDock(bar, Dock.Top);
        Children.Add(bar);
        Children.Add(_formsHost);

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        _formsHost.SizeChanged += (_, _) => { _resizeTimer.Stop(); _resizeTimer.Start(); };
        _resizeTimer.Tick += (_, _) =>
        {
            _resizeTimer.Stop();
            if (_session?.Settings.Options.AutoResize == true)
            {
                _rdp?.UpdateRemoteSize(_rdp.ClientSize.Width, _rdp.ClientSize.Height);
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
        session.FullScreenRequested += (_, _) => _rdp?.EnterFullScreen();

        // Let layout give the host its real size before connecting.
        Dispatcher.BeginInvoke(Start, DispatcherPriority.Loaded);
    }

    private void Start()
    {
        if (_session is null)
        {
            return;
        }

        DisposeClient();
        _rdp = new MsRdpClientHost { Dock = System.Windows.Forms.DockStyle.Fill };
        _rdp.Connected += (_, _) => _session.Status = "Connecté au PSM, ouverture de la session…";
        _rdp.LoginComplete += (_, _) =>
        {
            _session.Status = _session.ToolTip;
            _session.CanReconnect = false;
            if (_session.Settings.Options.StartFullScreen)
            {
                _rdp?.EnterFullScreen();
            }
        };
        _rdp.Disconnected += OnDisconnected;
        _rdp.FatalError += (_, code) =>
        {
            _session.Status = $"Erreur du client RDP (code {code}).";
            _session.CanReconnect = true;
        };

        _formsHost.Child = _rdp;
        _rdp.CreateControl();

        _session.Status = "Connexion au PSM…";
        _session.CanReconnect = false;
        try
        {
            var size = _formsHost.Child.ClientSize;
            _rdp.Connect(_session.Settings, size.Width, size.Height);
        }
        catch (Exception ex)
        {
            _session.Status = $"Impossible de lancer la connexion : {ex.Message}";
            _session.CanReconnect = true;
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

        _session.Status = $"Déconnecté : {e.Description}";
        _session.CanReconnect = true;
    }

    /// <summary>Fires when the tab is closed (the session leaves the list) or the window closes.</summary>
    private void OnUnloaded(object sender, RoutedEventArgs e) => DisposeClient();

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
