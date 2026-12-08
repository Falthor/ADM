using System.Windows;
using System.Windows.Controls;
using Adm.App.Infrastructure;

namespace Adm.App.Views;

/// <summary>Password box with "show" (eye) and "copy" buttons. <see cref="Password"/> binds two-way.</summary>
public partial class PasswordField : UserControl
{
    public static readonly DependencyProperty PasswordProperty = DependencyProperty.Register(
        nameof(Password), typeof(string), typeof(PasswordField),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnPasswordChanged));

    public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(
        nameof(IsReadOnly), typeof(bool), typeof(PasswordField), new PropertyMetadata(false, OnReadOnlyChanged));

    private bool _syncing;

    public PasswordField()
    {
        InitializeComponent();
    }

    public string Password
    {
        get => (string)GetValue(PasswordProperty);
        set => SetValue(PasswordProperty, value);
    }

    public bool IsReadOnly
    {
        get => (bool)GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>False hides the Copy button (password typed by the user, like the PSM password window).</summary>
    public bool CanCopy
    {
        get => CopyButton.Visibility == Visibility.Visible;
        set => CopyButton.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Puts the caret in the password.</summary>
    public void FocusPassword()
    {
        if (Plain.Visibility == Visibility.Visible)
        {
            Plain.Focus();
        }
        else
        {
            Masked.Focus();
        }
    }

    /// <summary>Shows the password in clear (used after "Afficher" on KeePass or personal credentials).</summary>
    public void Reveal() => Eye.IsChecked = true;

    private static void OnPasswordChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var field = (PasswordField)d;
        if (field._syncing)
        {
            return;
        }

        field._syncing = true;
        var value = e.NewValue as string ?? string.Empty;
        if (field.Masked.Password != value)
        {
            field.Masked.Password = value;
        }

        if (field.Plain.Text != value)
        {
            field.Plain.Text = value;
        }

        field._syncing = false;
    }

    private static void OnReadOnlyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var field = (PasswordField)d;
        var readOnly = (bool)e.NewValue;
        field.Plain.IsReadOnly = readOnly;
        field.Masked.IsEnabled = !readOnly;
    }

    private void OnMaskedChanged(object sender, RoutedEventArgs e) => Push(Masked.Password);

    private void OnPlainChanged(object sender, TextChangedEventArgs e) => Push(Plain.Text);

    private void Push(string value)
    {
        if (_syncing)
        {
            return;
        }

        _syncing = true;
        Password = value;
        if (Masked.Password != value)
        {
            Masked.Password = value;
        }

        if (Plain.Text != value)
        {
            Plain.Text = value;
        }

        _syncing = false;
    }

    private void OnEye(object sender, RoutedEventArgs e)
    {
        var show = Eye.IsChecked == true;
        Plain.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Masked.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(Password))
        {
            SecretClipboard.Copy(Password);
        }
    }
}
