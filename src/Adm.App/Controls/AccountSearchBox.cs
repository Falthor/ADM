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

    /// <summary>Recent accounts (set by the application).</summary>
    public static Func<IReadOnlyList<string>>? Recents { get; set; }

    /// <summary>CyberArk search (set by the application); empty when there is no PVWA session.</summary>
    public static Func<string, CancellationToken, Task<IReadOnlyList<SshAccountChoice>>>? Search { get; set; }

    /// <summary>True when the PVWA session is open (else the list says how to search CyberArk).</summary>
    public static Func<bool>? CanSearch { get; set; }

    private readonly TextBox _box = new();
    private readonly TextBlock _placeholder = new() { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0), FontStyle = FontStyles.Italic };
    private readonly Popup _popup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
    private readonly ListBox _list = new() { BorderThickness = new Thickness(0), MaxHeight = 320 };
    private readonly TextBlock _info = new() { Margin = new Thickness(10, 6, 10, 6), FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private CancellationTokenSource? _searching;
    private bool _updating;

    public AccountSearchBox()
    {
        _box.SetResourceReference(Control.FontFamilyProperty, "MonoFont");
        _placeholder.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        _placeholder.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        _info.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        Children.Add(_box);
        Children.Add(_placeholder);
        _box.TextChanged += (_, _) =>
        {
            _placeholder.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!_updating)
            {
                _updating = true;
                Text = _box.Text;
                _updating = false;
                _ = SuggestAsync(_box.Text);
            }
        };
        _box.GotKeyboardFocus += (_, _) => _ = SuggestAsync(_box.Text);
        _box.PreviewKeyDown += OnKey;

        _list.ItemTemplate = BuildItemTemplate();
        _list.PreviewMouseLeftButtonUp += (_, _) => Pick(_list.SelectedItem as SshAccountChoice);
        var panel = new StackPanel();
        panel.Children.Add(_list);
        panel.Children.Add(_info);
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
        var recents = (Recents?.Invoke() ?? Array.Empty<string>())
            .Where(r => typed.Length == 0 || r.Contains(typed, StringComparison.OrdinalIgnoreCase))
            .Where(r => !string.Equals(r, typed, StringComparison.OrdinalIgnoreCase))
            .Take(8)
            .Select(r => new SshAccountChoice(r, Loc.T("Ssh_Recent")))
            .ToList();
        Show(recents, typed.Length >= 3 ? (CanSearch?.Invoke() == true ? Loc.T("Ssh_Searching") : Loc.T("Ssh_SearchNeedsSso")) : Loc.T("Ssh_SearchHint"));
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
            Show(all, found.Count == 0 ? Loc.F("Ssh_SearchNone", typed) : Loc.F("Ssh_SearchCount", found.Count));
        }
        catch (TaskCanceledException)
        {
            // Typing goes on.
        }
    }

    private void Show(IReadOnlyList<SshAccountChoice> items, string info)
    {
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
