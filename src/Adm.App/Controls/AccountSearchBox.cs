using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Adm.App.ViewModels;
using Adm.Core.Localization;

namespace Adm.App.Controls;

/// <summary>
/// "Compte # adresse" field of the Linux servers: free text, with suggestions under it, the recent
/// accounts first, then a CyberArk search (server side, 20 results at most) from 3 characters,
/// when the PVWA session is open. Picking a suggestion fills the field.
/// </summary>
public sealed class AccountSearchBox : Grid
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(AccountSearchBox),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((AccountSearchBox)d).OnTextChanged((string?)e.NewValue)));

    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(
        nameof(Placeholder), typeof(string), typeof(AccountSearchBox), new PropertyMetadata(string.Empty, (d, e) => ((AccountSearchBox)d)._placeholder.Text = e.NewValue as string ?? string.Empty));

    /// <summary>The user's Linux variables (Paramètres › Variables), offered first (set by the application).</summary>
    public static Func<IReadOnlyList<Adm.Core.VariableValue>>? Variables { get; set; }

    public static readonly DependencyProperty ShowVariablesProperty = DependencyProperty.Register(
        nameof(ShowVariables), typeof(bool), typeof(AccountSearchBox), new PropertyMetadata(true));

    /// <summary>False in the variable editor itself (a variable can't hold another one).</summary>
    public bool ShowVariables
    {
        get => (bool)GetValue(ShowVariablesProperty);
        set => SetValue(ShowVariablesProperty, value);
    }

    /// <summary>Recent accounts (set by the application).</summary>
    public static Func<IReadOnlyList<string>>? Recents { get; set; }

    /// <summary>CyberArk search (set by the application); empty when there is no PVWA session.</summary>
    public static Func<string, CancellationToken, Task<IReadOnlyList<SshAccountChoice>>>? Search { get; set; }

    /// <summary>True when the PVWA session is open (else the list says how to search CyberArk).</summary>
    public static Func<bool>? CanSearch { get; set; }

    /// <summary>Host of the PVWA searched (the "SSO PVWA" of the top bar).</summary>
    public static Func<string>? PvwaHost { get; set; }

    /// <summary>"Se connecter au PVWA" from the list: PingID sign-in, true when signed in.</summary>
    public static Func<Task<bool>>? SignIn { get; set; }

    private readonly TextBox _box = new();
    private readonly TextBlock _placeholder = new() { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0), FontStyle = FontStyles.Italic };
    private readonly Popup _popup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
    private readonly ListBox _list = new() { BorderThickness = new Thickness(0), MaxHeight = 320 };
    private readonly TextBlock _info = new() { Margin = new Thickness(10, 6, 10, 6), FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private readonly Button _signIn = new() { Margin = new Thickness(10, 0, 10, 8), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
    private readonly TextBlock _error = new() { Margin = new Thickness(2, 4, 0, 0), FontSize = 11, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private CancellationTokenSource? _searching;
    private bool _updating;

    public AccountSearchBox()
    {
        _box.SetResourceReference(Control.FontFamilyProperty, "MonoFont");
        _placeholder.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        _placeholder.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        _info.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        _error.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        _error.Text = Loc.T("Ssh_AccountFormat");
        _signIn.SetResourceReference(StyleProperty, "LinkButton");
        _signIn.Content = Loc.T("Ssh_SearchSignIn");
        _signIn.Click += async (_, _) => await SignInAsync();
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        SetRow(_error, 1);
        Children.Add(_box);
        Children.Add(_placeholder);
        Children.Add(_error);
        _box.TextChanged += (_, _) =>
        {
            RefreshState();
            if (!_updating)
            {
                _updating = true;
                Text = _box.Text;
                _updating = false;
                _ = SuggestAsync(_box.Text);
            }
        };
        _box.GotKeyboardFocus += (_, _) =>
        {
            RefreshState();
            _ = SuggestAsync(_box.Text);
        };
        _box.LostKeyboardFocus += (_, _) => RefreshState();
        _box.PreviewKeyDown += OnKey;
        // No space in "compte#adresse": typed spaces are ignored, pasted ones removed.
        _box.PreviewTextInput += (_, e) => e.Handled = e.Text.Any(char.IsWhiteSpace);
        DataObject.AddPastingHandler(_box, OnPaste);

        _list.ItemTemplate = BuildItemTemplate();
        _list.PreviewMouseLeftButtonUp += (_, _) => Pick(_list.SelectedItem as SshAccountChoice);
        var panel = new StackPanel();
        panel.Children.Add(_list);
        panel.Children.Add(_info);
        panel.Children.Add(_signIn);
        var border = new Border { Child = panel, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(4), Margin = new Thickness(0, 2, 0, 0) };
        border.SetResourceReference(Border.BackgroundProperty, "CardBg");
        border.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
        _popup.Child = border;
        _popup.PlacementTarget = _box;
        _popup.SetBinding(WidthProperty, new Binding(nameof(ActualWidth)) { Source = _box });
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string Placeholder
    {
        get => (string)GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <summary>Placeholder only while empty and not focused; format error once left (or at once for '@' or a 2nd '#').</summary>
    private void RefreshState()
    {
        var text = _box.Text.Trim();
        var focused = _box.IsKeyboardFocusWithin;
        _placeholder.Visibility = text.Length == 0 && !focused ? Visibility.Visible : Visibility.Collapsed;
        var bad = text.Length > 0 && !text.Contains('$') && !Adm.Core.Ssh.PsmpTarget.IsValidAccount(text)
                  && (!focused || text.Contains('@') || text.Count(c => c == '#') > 1);
        _error.Visibility = bad ? Visibility.Visible : Visibility.Collapsed;
        if (bad)
        {
            _box.SetResourceReference(Control.BorderBrushProperty, "Danger");
        }
        else
        {
            _box.ClearValue(Control.BorderBrushProperty);
        }
    }

    private void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(DataFormats.UnicodeText) is not string pasted || !pasted.Any(char.IsWhiteSpace))
        {
            return;
        }

        e.CancelCommand();
        _box.SelectedText = new string(pasted.Where(c => !char.IsWhiteSpace(c)).ToArray());
        _box.CaretIndex = _box.SelectionStart + _box.SelectionLength;
        _box.SelectionLength = 0;
    }

    private async Task SignInAsync()
    {
        _popup.IsOpen = false;
        if (SignIn is null || !await SignIn())
        {
            return;
        }

        _box.Focus();
        await SuggestAsync(_box.Text);
    }

    private void OnTextChanged(string? text)
    {
        if (_updating)
        {
            return;
        }

        _updating = true;
        _box.Text = text ?? string.Empty;
        _updating = false;
    }

    private async Task SuggestAsync(string text)
    {
        _searching?.Cancel();
        if (!_box.IsKeyboardFocusWithin)
        {
            return;
        }

        var typed = text.Trim();
        var variables = (ShowVariables ? Variables?.Invoke() ?? Array.Empty<Adm.Core.VariableValue>() : Array.Empty<Adm.Core.VariableValue>())
            .Where(v => typed.Length == 0 || v.Token.Contains(typed, StringComparison.OrdinalIgnoreCase) || v.Value.Contains(typed, StringComparison.OrdinalIgnoreCase))
            .Where(v => !string.Equals(v.Token, typed, StringComparison.OrdinalIgnoreCase))
            .Select(v => new SshAccountChoice(v.Token, v.Value));
        var recentAccounts = (Recents?.Invoke() ?? Array.Empty<string>())
            .Where(r => typed.Length == 0 || r.Contains(typed, StringComparison.OrdinalIgnoreCase))
            .Where(r => !string.Equals(r, typed, StringComparison.OrdinalIgnoreCase))
            .Take(8)
            .Select(r => new SshAccountChoice(r, Loc.T("Ssh_Recent")));
        var recents = variables.Concat(recentAccounts).ToList();
        var canSearch = CanSearch?.Invoke() == true;
        Show(recents, canSearch ? (typed.Length >= 3 ? Loc.T("Ssh_Searching") : Loc.T("Ssh_SearchHint")) : Loc.F("Ssh_SearchNeedsSso", PvwaHost?.Invoke() ?? string.Empty), !canSearch && SignIn is not null);
        if (typed.Length < 3 || Search is null || CanSearch?.Invoke() != true)
        {
            return;
        }

        var cancel = new CancellationTokenSource();
        _searching = cancel;
        try
        {
            await Task.Delay(350, cancel.Token);
            var found = await Search(typed, cancel.Token);
            if (cancel.IsCancellationRequested)
            {
                return;
            }

            var all = recents.Concat(found.Where(f => !recents.Any(r => string.Equals(r.Value, f.Value, StringComparison.OrdinalIgnoreCase)))).ToList();
            Show(all, found.Count == 0 ? Loc.F("Ssh_SearchNone", typed) : Loc.F("Ssh_SearchCount", found.Count), false);
        }
        catch (TaskCanceledException)
        {
            // Typing goes on.
        }
    }

    private void Show(IReadOnlyList<SshAccountChoice> items, string info, bool signIn)
    {
        _signIn.Visibility = signIn ? Visibility.Visible : Visibility.Collapsed;
        _list.ItemsSource = items;
        _list.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _info.Text = info;
        _popup.IsOpen = _box.IsKeyboardFocusWithin;
    }

    private void Pick(SshAccountChoice? choice)
    {
        if (choice is null)
        {
            return;
        }

        _searching?.Cancel();
        _updating = true;
        _box.Text = choice.Value;
        Text = choice.Value;
        _updating = false;
        _box.CaretIndex = _box.Text.Length;
        _popup.IsOpen = false;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!_popup.IsOpen || _list.Items.Count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                _list.SelectedIndex = Math.Min(_list.Items.Count - 1, _list.SelectedIndex + 1);
                e.Handled = true;
                break;
            case Key.Up:
                _list.SelectedIndex = Math.Max(0, _list.SelectedIndex - 1);
                e.Handled = true;
                break;
            case Key.Enter when _list.SelectedItem is SshAccountChoice choice:
                Pick(choice);
                e.Handled = true;
                break;
            case Key.Escape:
                _popup.IsOpen = false;
                e.Handled = true;
                break;
        }
    }

    private static DataTemplate BuildItemTemplate()
    {
        var dock = new FrameworkElementFactory(typeof(DockPanel));
        var source = new FrameworkElementFactory(typeof(TextBlock));
        source.SetValue(DockPanel.DockProperty, Dock.Right);
        source.SetBinding(TextBlock.TextProperty, new Binding(nameof(SshAccountChoice.Source)));
        source.SetValue(TextBlock.FontSizeProperty, 11d);
        source.SetValue(TextBlock.MarginProperty, new Thickness(12, 0, 0, 0));
        source.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        var value = new FrameworkElementFactory(typeof(TextBlock));
        value.SetBinding(TextBlock.TextProperty, new Binding(nameof(SshAccountChoice.Value)));
        value.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        dock.AppendChild(source);
        dock.AppendChild(value);
        return new DataTemplate { VisualTree = dock };
    }
}
