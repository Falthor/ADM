using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Adm.Core.Localization;

namespace Adm.App.Controls;

/// <summary>
/// Color button (swatch + arrow) opening a spectrum picker: hue bar, saturation/brightness square,
/// old/new preview, Hex field and recent colors. <see cref="Color"/> is "#RRGGBB" ("" = none).
/// </summary>
public sealed class SpectrumColorButton : Grid
{
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        nameof(Color), typeof(string), typeof(SpectrumColorButton),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((SpectrumColorButton)d).ShowSwatch()));

    /// <summary>Recent colors (set by the application).</summary>
    public static Func<IReadOnlyList<string>>? Recents { get; set; }

    /// <summary>Remembers a picked color (set by the application).</summary>
    public static Action<string>? Remember { get; set; }

    private const double SquareWidth = 230;
    private const double SquareHeight = 180;

    private readonly ToggleButton _button = new() { Width = 56, Height = 30, Cursor = Cursors.Hand };
    private readonly Border _swatch = new() { Width = 20, Height = 18, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1) };
    private readonly Popup _popup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
    private readonly Rectangle _hueFill = new();
    private readonly Canvas _square = new() { Width = SquareWidth, Height = SquareHeight, ClipToBounds = true, Cursor = Cursors.Cross };
    private readonly Canvas _hueBar = new() { Width = 14, Height = SquareHeight, Cursor = Cursors.Hand };
    private readonly Ellipse _squareThumb = new() { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Ellipse _hueThumb = new() { Width = 18, Height = 18, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Border _oldPreview = new() { Height = 26 };
    private readonly Border _newPreview = new() { Height = 26 };
    private readonly TextBox _hex = new() { Width = 96, Margin = new Thickness(8, 0, 0, 0) };
    private readonly WrapPanel _recents = new() { Margin = new Thickness(0, 10, 0, 0) };
    private double _hue;
    private double _saturation = 1;
    private double _value = 1;
    private string _opened = string.Empty;
    private bool _updating;

    public SpectrumColorButton()
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        _swatch.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
        var arrow = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 9, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        arrow.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        _button.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { _swatch, arrow } };
        _button.ToolTip = Loc.T("EntryColor_Pick");
        _button.SetBinding(ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding(nameof(Popup.IsOpen)) { Source = _popup, Mode = System.Windows.Data.BindingMode.TwoWay });
        Children.Add(_button);
        Children.Add(_popup);
        _popup.PlacementTarget = _button;
        _popup.Opened += (_, _) => OnOpened();
        _popup.Closed += (_, _) => OnClosed();
        _popup.Child = BuildPicker();
        ShowSwatch();
        // Automatique / Inherited: the color can't be changed, the button is greyed.
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.35;
    }

    public string Color
    {
        get => (string)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    private UIElement BuildPicker()
    {
        // Square: the hue, white from the left, black from the bottom.
        _square.Children.Add(_hueFill);
        _hueFill.Width = SquareWidth;
        _hueFill.Height = SquareHeight;
        _square.Children.Add(new Rectangle
        {
            Width = SquareWidth,
            Height = SquareHeight,
            Fill = new LinearGradientBrush(Colors.White, System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 0),
        });
        _square.Children.Add(new Rectangle
        {
            Width = SquareWidth,
            Height = SquareHeight,
            Fill = new LinearGradientBrush(System.Windows.Media.Color.FromArgb(0, 0, 0, 0), Colors.Black, 90),
        });
        _square.Children.Add(_squareThumb);
        _squareThumb.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 2, ShadowDepth = 0, Opacity = 0.8 };
        Track(_square, p =>
        {
            _saturation = Math.Clamp(p.X / SquareWidth, 0, 1);
            _value = 1 - Math.Clamp(p.Y / SquareHeight, 0, 1);
            Apply();
        });

        var hues = new GradientStopCollection();
        string[] stops = { "#FF0000", "#FFFF00", "#00FF00", "#00FFFF", "#0000FF", "#FF00FF", "#FF0000" };
        for (var i = 0; i < stops.Length; i++)
        {
            hues.Add(new GradientStop((System.Windows.Media.Color)ColorConverter.ConvertFromString(stops[i]), i / (double)(stops.Length - 1)));
        }

        _hueBar.Children.Add(new Border { Width = 14, Height = SquareHeight, CornerRadius = new CornerRadius(7), Background = new LinearGradientBrush(hues, 90) });
        _hueBar.Children.Add(_hueThumb);
        Canvas.SetLeft(_hueThumb, -2);
        Track(_hueBar, p =>
        {
            _hue = Math.Clamp(p.Y / SquareHeight, 0, 1) * 360;
            Apply();
        });

        _hex.SetResourceReference(Control.FontFamilyProperty, "MonoFont");
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ReadHex();
                e.Handled = true;
            }
        };
        _hex.LostKeyboardFocus += (_, _) => ReadHex();

        var previews = new Grid();
        previews.ColumnDefinitions.Add(new ColumnDefinition());
        previews.ColumnDefinitions.Add(new ColumnDefinition());
        SetColumn(_newPreview, 1);
        _oldPreview.ToolTip = Loc.T("EntryColor_Before");
        _newPreview.ToolTip = Loc.T("EntryColor_After");
        previews.Children.Add(_oldPreview);
        previews.Children.Add(_newPreview);
        var previewFrame = new Border { Child = previews, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), ClipToBounds = true };
        previewFrame.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
        var hexLabel = new TextBlock { Text = "Hex", Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 11 };
        hexLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        var bottom = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(_hex, Dock.Right);
        DockPanel.SetDock(hexLabel, Dock.Right);
        bottom.Children.Add(_hex);
        bottom.Children.Add(hexLabel);
        bottom.Children.Add(previewFrame);

        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(_hueBar);
        top.Children.Add(new Border { Width = 12 });
        top.Children.Add(new Border { Child = _square, CornerRadius = new CornerRadius(4), ClipToBounds = true });

        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(top);
        panel.Children.Add(bottom);
        panel.Children.Add(_recents);
        var frame = new Border { Child = panel, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(0, 4, 8, 8) };
        frame.SetResourceReference(Border.BackgroundProperty, "CardBg");
        frame.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
        frame.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.35 };
        return frame;
    }

    /// <summary>Click or drag inside <paramref name="area"/>: position relative to it.</summary>
    private static void Track(Panel area, Action<Point> moved)
    {
        if (area is Panel panel)
        {
            panel.Background ??= Brushes.Transparent;
        }

        area.MouseLeftButtonDown += (_, e) =>
        {
            area.CaptureMouse();
            moved(e.GetPosition(area));
            e.Handled = true;
        };
        area.MouseMove += (_, e) =>
        {
            if (area.IsMouseCaptured)
            {
                moved(e.GetPosition(area));
            }
        };
        area.MouseLeftButtonUp += (_, _) => area.ReleaseMouseCapture();
    }

    private void OnOpened()
    {
        _opened = Color ?? string.Empty;
        var start = TryParse(_opened) ?? Colors.Red;
        (_hue, _saturation, _value) = ToHsv(start);
        _oldPreview.Background = TryParse(_opened) is { } old ? new SolidColorBrush(old) : Brushes.Transparent;
        FillRecents();
        ShowPicker(start);
    }

    private void OnClosed()
    {
        if (Adm.Core.Workspace.IsColor(Color) && !string.Equals(Color, _opened, StringComparison.OrdinalIgnoreCase))
        {
            Remember?.Invoke(Color);
        }
    }

    private void FillRecents()
    {
        _recents.Children.Clear();
        var recents = Recents?.Invoke() ?? Array.Empty<string>();
        _recents.Visibility = recents.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (recents.Count == 0)
        {
            return;
        }

        var label = new TextBlock { Text = Loc.T("EntryColor_Recent"), FontSize = 11, Width = 62, VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        _recents.Children.Add(label);
        foreach (var recent in recents)
        {
            if (TryParse(recent) is not { } color)
            {
                continue;
            }

            var swatch = new Border
            {
                Width = 20,
                Height = 20,
                Margin = new Thickness(0, 0, 6, 0),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(color),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = recent,
            };
            swatch.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
            swatch.MouseLeftButtonUp += (_, _) =>
            {
                (_hue, _saturation, _value) = ToHsv(color);
                Apply();
            };
            _recents.Children.Add(swatch);
        }
    }

    private void ReadHex()
    {
        if (_updating)
        {
            return;
        }

        var text = _hex.Text.Trim();
        if (!text.StartsWith('#'))
        {
            text = "#" + text;
        }

        if (TryParse(text) is { } color && text.Length == 7)
        {
            (_hue, _saturation, _value) = ToHsv(color);
            Apply();
        }
        else
        {
            _hex.Text = Color;
        }
    }

    /// <summary>The picked HSV becomes <see cref="Color"/>.</summary>
    private void Apply()
    {
        var color = FromHsv(_hue, _saturation, _value);
        Color = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        ShowPicker(color);
    }

    private void ShowPicker(System.Windows.Media.Color color)
    {
        _updating = true;
        _hueFill.Fill = new SolidColorBrush(FromHsv(_hue, 1, 1));
        Canvas.SetLeft(_squareThumb, (_saturation * SquareWidth) - 7);
        Canvas.SetTop(_squareThumb, ((1 - _value) * SquareHeight) - 7);
        Canvas.SetTop(_hueThumb, (_hue / 360 * SquareHeight) - 9);
        _newPreview.Background = new SolidColorBrush(color);
        _hex.Text = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        _updating = false;
    }

    private void ShowSwatch()
    {
        if (TryParse(Color) is { } color)
        {
            _swatch.Background = new SolidColorBrush(color);
        }
        else
        {
            _swatch.SetResourceReference(Border.BackgroundProperty, "ContentBg");
        }
    }

    private static System.Windows.Media.Color? TryParse(string? hex)
    {
        if (!Adm.Core.Workspace.IsColor(hex))
        {
            return null;
        }

        var value = int.Parse(hex!.Trim()[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return System.Windows.Media.Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    private static (double H, double S, double V) ToHsv(System.Windows.Media.Color color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        double hue = 0;
        if (delta > 0)
        {
            hue = max == r ? 60 * (((g - b) / delta) % 6)
                : max == g ? 60 * (((b - r) / delta) + 2)
                : 60 * (((r - g) / delta) + 4);
        }

        if (hue < 0)
        {
            hue += 360;
        }

        return (hue, max == 0 ? 0 : delta / max, max);
    }

    private static System.Windows.Media.Color FromHsv(double hue, double saturation, double value)
    {
        var c = value * saturation;
        var x = c * (1 - Math.Abs(((hue / 60) % 2) - 1));
        var m = value - c;
        var (r, g, b) = (hue % 360) switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return System.Windows.Media.Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }
}
