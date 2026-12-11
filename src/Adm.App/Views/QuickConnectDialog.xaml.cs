using System.Windows;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>
/// "Connexion rapide à un serveur": Windows (PSM-RDP) or Linux (PSM-SSH), the account, the server
/// typed; optionally saved as an entry in the current folder. Goes into the history like any entry.
/// </summary>
public partial class QuickConnectDialog : Window
{
    private readonly Workspace _workspace;
    private readonly Guid? _folderId;
    private readonly List<Platform> _windowsPlatforms;

    public QuickConnectDialog(Workspace workspace, Guid? folderId, string server, bool linux)
    {
        InitializeComponent();
        _workspace = workspace;
        _folderId = folderId;
        ServerBox.Text = server;
        // Windows only: Linux always goes through the PSMP of the IT list.
        _windowsPlatforms = workspace.ItConfig.WindowsPlatforms.Where(p => p.Enabled).ToList();
        PlatformBox.ItemsSource = _windowsPlatforms;
        var inherited = workspace.InheritedPlatform(folderId).Platform;
        PlatformBox.SelectedItem = _windowsPlatforms.Contains(inherited!) ? inherited : _windowsPlatforms.FirstOrDefault();
        RdpAccountBox.ItemsSource = workspace.AccountVariables(VariableSystem.Windows).Select(v => v.Token).ToList();
        SaveBox.Content = Loc.F("QuickSsh_Save", folderId is null ? Loc.T("Common_Root") : workspace.FolderPath(folderId).Replace("\\", " › ", StringComparison.Ordinal));
        (linux ? LinuxChoice : WindowsChoice).IsChecked = true;
        Loaded += (_, _) => (ServerBox.Text.Length == 0 ? ServerBox : (UIElement)(IsLinux ? SshAccountBox : RdpAccountBox)).Focus();
    }

    private bool IsLinux => LinuxChoice.IsChecked == true;

    /// <summary>The entry to open (not in the tree unless <see cref="Save"/>).</summary>
    public ConnectionEntry? Entry { get; private set; }

    /// <summary>"Enregistrer comme entrée dans…" ticked.</summary>
    public bool Save => SaveBox.IsChecked == true;

    private void OnSystemChanged(object sender, RoutedEventArgs e)
    {
        if (SshAccountRow is null || RdpAccountRow is null)
        {
            return;
        }

        SshAccountRow.Visibility = IsLinux ? Visibility.Visible : Visibility.Collapsed;
        RdpAccountRow.Visibility = IsLinux ? Visibility.Collapsed : Visibility.Visible;
        PlatformRow.Visibility = !IsLinux && _windowsPlatforms.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var server = ServerBox.Text.Trim();
        var account = (IsLinux ? SshAccountBox.Text : RdpAccountBox.Text).Trim();
        var protocol = IsLinux ? ConnectionProtocol.Ssh : ConnectionProtocol.Rdp;
        var entry = new ConnectionEntry
        {
            Name = server.Split('.')[0],
            ParentId = _folderId,
            Protocol = protocol,
            Account = account,
            TargetAddress = server,
            PlatformId = !IsLinux && PlatformBox.SelectedItem is Platform platform && !ReferenceEquals(platform, _workspace.InheritedPlatform(_folderId).Platform) ? platform.Id : null,
        };
        var problems = _workspace.Resolve(entry).Problems;
        if (server.Length == 0 || problems.Count > 0)
        {
            ErrorText.Text = server.Length == 0 ? Loc.T("Error_FqdnRequired") : string.Join(Environment.NewLine, problems);
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        Entry = entry;
        DialogResult = true;
    }
}
