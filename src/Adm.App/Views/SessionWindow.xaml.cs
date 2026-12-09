using System.Windows;
using System.Windows.Forms.Integration;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;

namespace Adm.App.Views;

/// <summary>
/// A detached session tab ("Détacher"): the ADM bar, the session bar and the RDP control of the
/// tab, in its own window. The RDP control is moved, not reconnected. "Rattacher" or closing the
/// window puts the session back into its tab.
/// </summary>
public partial class SessionWindow : Window
{
    private readonly WindowsFormsHost _host = new();

    public SessionWindow(SessionTabViewModel session, System.Windows.Forms.Control rdp)
    {
        InitializeComponent();
        WindowBar.UseAsHeader(this, TitleHeader);
        DataContext = session;
        Title = $"{session.Title} — ADM";
        _host.Child = rdp;
        HostSite.Child = _host;
    }

    /// <summary>Asked to put the session back into its tab ("Rattacher" button).</summary>
    public event EventHandler? DockClicked;

    /// <summary>The ADM area around the remote desktop (bars and frame), to size the window from the tab.</summary>
    public static readonly Size Chrome = new(2, 36 + 40 + 2);

    /// <summary>Gives the RDP control back (before docking or disposing it).</summary>
    public void ReleaseControl()
    {
        _host.Child = null;
        HostSite.Child = null;
        _host.Dispose();
    }

    private void OnDock(object sender, RoutedEventArgs e) => DockClicked?.Invoke(this, EventArgs.Empty);
}
