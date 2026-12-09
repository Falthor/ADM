using System.Windows;
using System.Windows.Controls;
using Adm.Core.Localization;

namespace Adm.App.Views;

/// <summary>
/// ADM's own message box: same buttons and results as <see cref="MessageBox"/>, drawn with the
/// app's theme. The first line of the message is the title; the rest is shown below it.
/// </summary>
public partial class AdmMessageDialog : Window
{
    private MessageBoxResult _result;

    public AdmMessageDialog(string message, string title, MessageBoxButton buttons, MessageBoxImage image)
    {
        InitializeComponent();
        Title = title;
        var (head, body) = Split(message);
        HeadText.Text = head;
        BodyText.Text = body;
        BodyText.Visibility = body.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        var (glyph, fg, bg) = image switch
        {
            MessageBoxImage.Error => ("!", "Danger", "DangerPillBg"),
            MessageBoxImage.Warning => ("!", "WarnBand", "WarnPillBg"),
            MessageBoxImage.Question => ("?", "AccentText", "ManualPillBg"),
            _ => ("i", "AccentText", "ManualPillBg"),
        };
        GlyphText.Text = glyph;
        GlyphText.SetResourceReference(TextBlock.ForegroundProperty, fg);
        GlyphBadge.SetResourceReference(Border.BackgroundProperty, bg);

        // Closing with the X or Escape gives the same answer as the Windows message box.
        _result = buttons switch
        {
            MessageBoxButton.YesNo => MessageBoxResult.No,
            MessageBoxButton.OK => MessageBoxResult.OK,
            _ => MessageBoxResult.Cancel,
        };
        switch (buttons)
        {
            case MessageBoxButton.OK:
                Add("OK", MessageBoxResult.OK, primary: true, cancel: true);
                break;
            case MessageBoxButton.OKCancel:
                Add("OK", MessageBoxResult.OK, primary: true);
                Add(Loc.T("Annuler"), MessageBoxResult.Cancel, cancel: true);
                break;
            case MessageBoxButton.YesNo:
                Add(Loc.T("Msg_Yes"), MessageBoxResult.Yes, primary: true);
                Add(Loc.T("Msg_No"), MessageBoxResult.No, cancel: true);
                break;
            default:
                Add(Loc.T("Msg_Yes"), MessageBoxResult.Yes, primary: true);
                Add(Loc.T("Msg_No"), MessageBoxResult.No);
                Add(Loc.T("Annuler"), MessageBoxResult.Cancel, cancel: true);
                break;
        }
    }

    public MessageBoxResult Result => _result;

    /// <summary>Shows the message and returns the button pressed.</summary>
    public static MessageBoxResult Show(Window? owner, string message, string title, MessageBoxButton buttons, MessageBoxImage image)
    {
        var dialog = new AdmMessageDialog(message, title, buttons, image);
        if (owner is not null && owner.IsVisible)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.ShowInTaskbar = true;
        }

        dialog.ShowDialog();
        return dialog.Result;
    }

    /// <summary>First paragraph = title line, the rest = text. A short single line stays the title alone.</summary>
    private static (string Head, string Body) Split(string message)
    {
        var text = message.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        var cut = text.IndexOf('\n');
        if (cut < 0)
        {
            return (text, string.Empty);
        }

        return (text[..cut].Trim(), text[(cut + 1)..].Trim());
    }

    private void Add(string label, MessageBoxResult result, bool primary = false, bool cancel = false)
    {
        var button = new Button
        {
            Content = label,
            IsDefault = primary,
            IsCancel = cancel,
            MinWidth = 90,
        };
        var style = "DialogButton";
        if (primary)
        {
            style = "PrimaryButton";
        }

        button.SetResourceReference(StyleProperty, style);
        button.Click += (_, _) =>
        {
            _result = result;
            DialogResult = true;
        };
        ButtonsPanel.Children.Add(button);
    }
}
