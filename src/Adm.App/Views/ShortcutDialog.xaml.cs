using System.Windows;
using System.Windows.Input;
using Adm.App.Infrastructure;
using Adm.Core.Localization;

namespace Adm.App.Views;

/// <summary>Captures one key combination. Every key goes to the capture, so OK and Cancel are clicked.</summary>
public partial class ShortcutDialog : Window
{
    public ShortcutDialog(string actionLabel, string current)
    {
        InitializeComponent();
        PromptText.Text = Loc.F("ShortcutDialog_Prompt", actionLabel);
        Gesture = current;
        GestureText.Text = current.Length == 0 ? Loc.T("Raccourcis_Aucun") : current;
    }

    /// <summary>The captured gesture, e.g. "Ctrl+Shift+N".</summary>
    public string Gesture { get; private set; }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if (KeyGestures.IsModifier(key) || key == Key.None)
        {
            GestureText.Text = KeyGestures.FormatModifiers(modifiers) + "+…";
            return;
        }

        if ((modifiers & ~ModifierKeys.Shift) == ModifierKeys.None && !KeyGestures.AllowedAlone(key))
        {
            ErrorText.Text = Loc.T("ShortcutDialog_Invalid");
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        ErrorText.Visibility = Visibility.Collapsed;
        Gesture = KeyGestures.Format(key, modifiers);
        GestureText.Text = Gesture;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (Gesture.Length == 0)
        {
            ErrorText.Text = Loc.T("ShortcutDialog_Empty");
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
