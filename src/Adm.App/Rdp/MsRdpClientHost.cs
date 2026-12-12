using System.Runtime.InteropServices;
using System.Windows.Forms;
using Adm.Core.Logging;
using Adm.Core.Psm;
using Adm.Core.Localization;

namespace Adm.App.Rdp;

/// <summary>
/// Hosts Microsoft's RDP ActiveX control (mstscax.dll, the engine behind mstsc.exe).
/// Bound late through <c>dynamic</c> so the build needs no generated interop assembly;
/// mstscax.dll ships with every supported Windows Server, so nothing extra is installed.
/// </summary>
public sealed class MsRdpClientHost : AxHost
{
    /// <summary>CLSID_MsRdpClient9NotSafeForScripting (Windows 8.1 / Server 2012 R2 and later).</summary>
    private const string ClsidMsRdpClient9 = "8b918b82-7985-4c24-89df-c33ad2bbfbcd";

    private ConnectionPointCookie? _events;
    private RdpEventSink? _sink;

    public MsRdpClientHost()
        : base(ClsidMsRdpClient9)
    {
    }

    public event EventHandler? Connected;

    public event EventHandler? LoginComplete;

    /// <summary>Raised with the disconnect reason code and its text from the control.</summary>
    public event EventHandler<RdpDisconnectedEventArgs>? Disconnected;

    public event EventHandler<int>? FatalError;

    /// <summary>The control went full screen (its own window on the monitor) or came back into the tab.</summary>
    public event EventHandler<bool>? FullScreenChanged;

    public bool IsFullScreen { get; private set; }

    private dynamic Rdp => GetOcx() ?? throw new InvalidOperationException(Loc.T("Session_RdpNotReady"));

    /// <summary>0 = disconnected, 1 = connected, 2 = connecting.</summary>
    public int ConnectionState => IsHandleCreated ? (int)Rdp.Connected : 0;

    public void Connect(RdpSessionSettings settings, int width, int height)
    {
        var rdp = Rdp;
        rdp.Server = settings.Server;
        rdp.UserName = settings.UserName;
        rdp.DesktopWidth = Math.Max(width, 640);
        rdp.DesktopHeight = Math.Max(height, 480);
        rdp.ColorDepth = 32;

        var advanced = rdp.AdvancedSettings9;
        advanced.RDPPort = settings.Port;
        advanced.ClearTextPassword = settings.Password;
        advanced.EnableCredSspSupport = settings.UseNla;
        advanced.AuthenticationLevel = 0;          // user decision (2026-12-09): accept the server certificate without asking
        advanced.SmartSizing = false;
        advanced.RedirectClipboard = settings.Options.RedirectClipboard;
        advanced.RedirectDrives = settings.Options.RedirectDrives;
        advanced.RedirectPrinters = settings.Options.RedirectPrinters;
        advanced.RedirectSmartCards = settings.Options.RedirectSmartCards;
        advanced.EnableAutoReconnect = true;
        advanced.ContainerHandledFullScreen = 0;   // the control handles full screen itself

        // The PSM reads the target from the alternate shell; a direct session has none.
        if (!string.IsNullOrEmpty(settings.StartProgram))
        {
            rdp.SecuredSettings3.StartProgram = settings.StartProgram;
        }

        rdp.Connect();
    }

    /// <summary>Resizes the remote desktop to the tab after a window resize (RDP 8.1+ servers).</summary>
    public void UpdateRemoteSize(int width, int height)
    {
        if (ConnectionState != 1 || width < 200 || height < 200)
        {
            return;
        }

        try
        {
            Rdp.UpdateSessionDisplaySettings((uint)width, (uint)height, (uint)width, (uint)height, 0u, 100u, 100u);
        }
        catch (COMException)
        {
            // Not supported by this server, or called too early: keep the current size.
        }
    }

    /// <summary>Gives the remote desktop the size of the monitor the session is on.</summary>
    public void FitToScreen()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        var bounds = Screen.FromHandle(Handle).Bounds;
        UpdateRemoteSize(bounds.Width, bounds.Height);
    }

    public void EnterFullScreen()
    {
        if (ConnectionState == 1)
        {
            Rdp.FullScreen = true;
        }
    }

    public void Disconnect()
    {
        if (ConnectionState != 0)
        {
            Rdp.Disconnect();
        }
    }

    public string DescribeDisconnect(int reason)
    {
        try
        {
            var extended = (int)Rdp.ExtendedDisconnectReason;
            return (string)Rdp.GetErrorDescription((uint)reason, (uint)extended);
        }
        catch (Exception ex)
        {
            AdmLog.Debug(LogCategory.Connection, $"Texte de la raison RDP {reason} indisponible.", ex);
            return $"code {reason}";
        }
    }

    protected override void CreateSink()
    {
        try
        {
            if (GetOcx() is not { } ocx)
            {
                // ActiveX not created (yet): no events to listen to.
                return;
            }

            _sink = new RdpEventSink(this);
            _events = new ConnectionPointCookie(ocx, _sink, typeof(IMsTscAxEvents));
        }
        catch (Exception ex)
        {
            AdmLog.Warn(LogCategory.Connection, "Événements du client RDP non branchés : état de la session non suivi.", ex);
            _events = null;
        }
    }

    protected override void DetachSink()
    {
        _events?.Disconnect();
        _events = null;
    }

    internal void RaiseConnected() => Connected?.Invoke(this, EventArgs.Empty);

    internal void RaiseLoginComplete() => LoginComplete?.Invoke(this, EventArgs.Empty);

    internal void RaiseDisconnected(int reason) => Disconnected?.Invoke(this, new RdpDisconnectedEventArgs(reason, DescribeDisconnect(reason)));

    internal void RaiseFatalError(int code) => FatalError?.Invoke(this, code);

    internal void RaiseFullScreen(bool on)
    {
        IsFullScreen = on;
        FullScreenChanged?.Invoke(this, on);
    }
}

public sealed class RdpDisconnectedEventArgs : EventArgs
{
    public RdpDisconnectedEventArgs(int reason, string description)
    {
        Reason = reason;
        Description = description;
    }

    public int Reason { get; }

    public string Description { get; }

    /// <summary>1 = local disconnect, 2 = remote logoff/disconnect by the user: not an error.</summary>
    public bool IsNormal => Reason is 1 or 2 or 3;

    /// <summary>
    /// The server refused the credentials: wrong password (0x807), unknown user (0xA07),
    /// password expired (0xF07) or to change (0x1207).
    /// </summary>
    public bool IsCredentialError => Reason is 0x807 or 0xA07 or 0xF07 or 0x1207;
}

/// <summary>Event dispinterface of the RDP control (DIID_IMsTscAxEvents), only the members ADM uses.</summary>
[ComImport]
[Guid("336d5562-efa8-482e-8cb3-c5c0fc7a7db6")]
[InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
public interface IMsTscAxEvents
{
    [DispId(2)]
    void OnConnected();

    [DispId(3)]
    void OnLoginComplete();

    [DispId(4)]
    void OnDisconnected(int discReason);

    [DispId(5)]
    void OnEnterFullScreenMode();

    [DispId(6)]
    void OnLeaveFullScreenMode();

    [DispId(10)]
    void OnFatalError(int errorCode);
}

[ClassInterface(ClassInterfaceType.None)]
[ComVisible(true)]
public sealed class RdpEventSink : IMsTscAxEvents
{
    private readonly MsRdpClientHost _host;

    public RdpEventSink(MsRdpClientHost host)
    {
        _host = host;
    }

    public void OnConnected() => _host.RaiseConnected();

    public void OnLoginComplete() => _host.RaiseLoginComplete();

    public void OnDisconnected(int discReason) => _host.RaiseDisconnected(discReason);

    public void OnEnterFullScreenMode() => _host.RaiseFullScreen(true);

    public void OnLeaveFullScreenMode() => _host.RaiseFullScreen(false);

    public void OnFatalError(int errorCode) => _host.RaiseFatalError(errorCode);
}
