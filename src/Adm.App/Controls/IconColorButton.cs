using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Controls;

/// <summary>
/// Header icon of the entry and folder windows. A click opens a small bubble with the 11 colors only;
/// picking one applies it and closes the bubble. The type is never changed here.
/// </summary>
public sealed class IconColorButton : ContentControl
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(IconColorButton), new PropertyMetadata(EntryIcons.Folder, (d, _) => ((IconColorButton)d).Sync()));

    public static readonly DependencyProperty SelectedColorProperty = DependencyProperty.Register(
        nameof(SelectedColor), typeof(string), typeof(IconColorButton),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((IconColorButton)d).Sync()));

    private readonly TypeIcon _icon = new() { Size = 26, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly IconColorPicker _picker = new() { Width = 250 };
    private readonly Popup _popup;
    private bool _syncing;

    public IconColorButton()
    {
        var toggle = new ToggleButton { Width = 38, Height = 38, Content = _icon, ToolTip = Loc.T("Icon_ClickForColor") };
        toggle.SetResourceReference(StyleProperty, "IconToggle");

        var title = new TextBlock { Text = Loc.T("Icon_Color"), FontSize = 11, Margin = new Thickness(6, 2, 0, 6) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        var panel = new StackPanel();
        panel.Children.Add(title);
        panel.Children.Add(_picker);
        var border = new Border { Child = panel };
        border.SetResourceReference(StyleProperty, "PopupPanel");

        _popup = new Popup
        {
            PlacementTarget = toggle,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = border,
        };
        toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(Popup.IsOpen)) { Source = _popup, Mode = BindingMode.TwoWay });
        _popup.Closed += (_, _) => toggle.IsChecked = false;

        _picker.SelectionChanged += (_, _) =>
        {
            if (_syncing || !_popup.IsOpen)
            {
                return;
            }

            SelectedColor = _picker.SelectedColor ?? string.Empty;
            _popup.IsOpen = false;
        };

        var grid = new Grid();
        grid.Children.Add(toggle);
        grid.Children.Add(_popup);
        Content = grid;
        Sync();
    }

    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string SelectedColor
    {
        get => (string)GetValue(SelectedColorProperty);
        set => SetValue(SelectedColorProperty, value);
    }

    private void Sync()
    {
        _syncing = true;
        var kind = Kind ?? EntryIcons.Folder;
        _picker.Kind = kind;
        _picker.SelectedColor = SelectedColor ?? string.Empty;
        _icon.Kind = kind;
        _icon.Color = ThemeManager.Brush(ThemeManager.Adapt(SelectedColor is { Length: > 0 } c ? c : EntryIcons.DefaultColor(kind)));
        _syncing = false;
    }
}
