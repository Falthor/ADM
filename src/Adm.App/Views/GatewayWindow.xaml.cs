using System.Windows;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;

namespace Adm.App.Views;

/// <summary>
/// A detached HTML5 gateway tab ("Détacher"): the tab's browser is moved here, not reloaded.
/// "Rattacher" or closing the window puts it back into its tab.
/// </summary>
public partial class GatewayWindow : Window
{
    public GatewayWindow(GatewayTabViewModel tab, UIElement browser)
    {
        InitializeComponent();
        WindowBar.UseAsHeader(this, TitleHeader);
        DataContext = tab;
        Title = $"{tab.Title} — ADM";
        HostSite.Child = browser;
    }

    /// <summary>The ADM area around the browser (bars and frame), to size the window from the tab.</summary>
    public static readonly Size Chrome = new(2, 36 + 40 + 2);

    public event EventHandler? DockClicked;

    /// <summary>Gives the browser back (before docking or freeing it).</summary>
    public void ReleaseBrowser() => HostSite.Child = null;

    private void OnDock(object sender, RoutedEventArgs e) => DockClicked?.Invoke(this, EventArgs.Empty);
}
