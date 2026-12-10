using System.Windows;
using System.Windows.Threading;
using Adm.App.Infrastructure;
using Adm.Core.Localization;

namespace Adm.App.Views;

/// <summary>
/// "Mot de passe emergency": account, address and the password from the PVWA (hidden until the
/// eye is pressed, Copy clears the clipboard after 30 s). Closes by itself after 2 minutes.
/// </summary>
public partial class EmergencyPasswordDialog : Window
{
    private static readonly TimeSpan AutoClose = TimeSpan.FromMinutes(2);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DateTime _closeAt = DateTime.Now + AutoClose;

    public EmergencyPasswordDialog(string userName, string address, string password, string reason)
    {
        InitializeComponent();
        ReasonText.Text = Loc.F("Emergency_ReasonSent", reason);
        UserBox.Text = userName;
        AddressBox.Text = address;
        PasswordBox.Password = password;
        SecretClipboard.Copied += OnCopied;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Closed += (_, _) =>
        {
            _timer.Stop();
            SecretClipboard.Copied -= OnCopied;
            PasswordBox.Password = string.Empty;
        };
    }

    private void OnCopyUser(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(UserBox.Text);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Clipboard busy.
        }
    }

    private void OnCopied(object? sender, EventArgs e)
    {
        CopiedBand.Visibility = Visibility.Visible;
        Tick();
    }

    private void Tick()
    {
        if (DateTime.Now >= _closeAt)
        {
            Close();
            return;
        }

        if (CopiedBand.Visibility == Visibility.Visible)
        {
            var left = (int)Math.Ceiling((SecretClipboard.ClearsAt - DateTime.Now).TotalSeconds);
            CopiedText.Text = left > 0 ? Loc.F("Emergency_CopiedClears", left) : Loc.T("Emergency_CopiedCleared");
        }
    }
}
