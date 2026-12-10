using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Controls;

/// <summary>The 11 RDM icon colors as pastilles; <see cref="SelectedColor"/> is "" for "Automatique".</summary>
public sealed class IconColorPicker : ListBox
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(IconColorPicker), new PropertyMetadata(EntryIcons.Folder, (d, _) => ((IconColorPicker)d).Rebuild()));

    public static readonly DependencyProperty SelectedColorProperty = DependencyProperty.Register(
        nameof(SelectedColor), typeof(string), typeof(IconColorPicker),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((IconColorPicker)d).SelectCurrent()));

    /// <summary>Raw color of the first pastille ("Automatique"); empty = the type's default color.</summary>
    public static readonly DependencyProperty AutoColorProperty = DependencyProperty.Register(
        nameof(AutoColor), typeof(string), typeof(IconColorPicker), new PropertyMetadata(string.Empty, (d, _) => ((IconColorPicker)d).Rebuild()));

    public static readonly DependencyProperty CompactProperty = DependencyProperty.Register(
        nameof(Compact), typeof(bool), typeof(IconColorPicker), new PropertyMetadata(false, (d, e) => ((IconColorPicker)d).ApplySize((bool)e.NewValue)));

    public static readonly DependencyProperty PastilleSizeProperty = DependencyProperty.Register(
        nameof(PastilleSize), typeof(double), typeof(IconColorPicker), new PropertyMetadata(24d));

    /// <summary>False for Text color / Tab color: no "Automatique" pastille, nothing selected when the color is empty.</summary>
    public static readonly DependencyProperty ShowAutoProperty = DependencyProperty.Register(
        nameof(ShowAuto), typeof(bool), typeof(IconColorPicker), new PropertyMetadata(true, (d, _) => ((IconColorPicker)d).Rebuild()));

    private bool _syncing;

    public IconColorPicker()
    {
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        SetResourceReference(ItemContainerStyleProperty, "ColorPastille");
        ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
        var ellipse = new FrameworkElementFactory(typeof(Ellipse));
        var size = new Binding(nameof(PastilleSize)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(IconColorPicker), 1) };
        ellipse.SetBinding(WidthProperty, size);
        ellipse.SetBinding(HeightProperty, size);
        ellipse.SetValue(Shape.StrokeProperty, new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x60, 0x80, 0x80, 0x80)));
        ellipse.SetBinding(Shape.FillProperty, new Binding(nameof(ColorChoice.Fill)));
        ellipse.SetBinding(ToolTipProperty, new Binding(nameof(ColorChoice.Label)));
        ItemTemplate = new DataTemplate { VisualTree = ellipse };
        SelectionChanged += (_, _) =>
        {
            if (!_syncing && SelectedItem is ColorChoice choice)
            {
                SelectedColor = choice.Key;
            }
        };
        Rebuild();
        // Not changeable (Automatique / Hérité): the pastilles are greyed.
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.4;
    }

    public bool ShowAuto
    {
        get => (bool)GetValue(ShowAutoProperty);
        set => SetValue(ShowAutoProperty, value);
    }

    /// <summary>Small pastilles (18 px) for the one-line rows of the compact forms.</summary>
    public bool Compact
    {
        get => (bool)GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    public double PastilleSize
    {
        get => (double)GetValue(PastilleSizeProperty);
        set => SetValue(PastilleSizeProperty, value);
    }

    private void ApplySize(bool compact)
    {
        PastilleSize = compact ? 18d : 24d;
        var style = compact ? "ColorPastilleSmall" : "ColorPastille";
        SetResourceReference(ItemContainerStyleProperty, style);
    }

    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string AutoColor
    {
        get => (string)GetValue(AutoColorProperty);
        set => SetValue(AutoColorProperty, value);
    }

    public string SelectedColor
    {
        get => (string)GetValue(SelectedColorProperty);
        set => SetValue(SelectedColorProperty, value);
    }

    private void Rebuild()
    {
        _syncing = true;
        ItemsSource = EntryIcons.Colors
            .Where(c => ShowAuto || c.Key.Length > 0)
            .Select(c => new ColorChoice(c.Key, Loc.T($"Color_{c.Name}"), ThemeManager.Adapt(c.Key.Length > 0 ? c.Key : AutoColor is { Length: > 0 } auto ? auto : EntryIcons.DefaultColor(Kind))))
            .ToList();
        _syncing = false;
        SelectCurrent();
    }

    private void SelectCurrent()
    {
        if (ItemsSource is not IEnumerable<ColorChoice> choices)
        {
            return;
        }

        _syncing = true;
        var list = choices.ToList();
        SelectedItem = list.FirstOrDefault(c => string.Equals(c.Key, SelectedColor ?? string.Empty, StringComparison.OrdinalIgnoreCase)) ?? (ShowAuto ? list[0] : null);
        _syncing = false;
    }

    public sealed record ColorChoice(string Key, string Label, string Fill);
}
