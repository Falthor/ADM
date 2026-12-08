using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Controls;

/// <summary>The 11 RDM icon colors as pastilles; <see cref="SelectedColor"/> is "" for "Default".</summary>
public sealed class IconColorPicker : ListBox
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(IconColorPicker), new PropertyMetadata(EntryIcons.Folder, (d, _) => ((IconColorPicker)d).Rebuild()));

    public static readonly DependencyProperty SelectedColorProperty = DependencyProperty.Register(
        nameof(SelectedColor), typeof(string), typeof(IconColorPicker),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((IconColorPicker)d).SelectCurrent()));

    private bool _syncing;

    public IconColorPicker()
    {
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        SetResourceReference(ItemContainerStyleProperty, "ColorPastille");
        ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
        var ellipse = new FrameworkElementFactory(typeof(Ellipse));
        ellipse.SetValue(WidthProperty, 24d);
        ellipse.SetValue(HeightProperty, 24d);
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

    private void Rebuild()
    {
        _syncing = true;
        ItemsSource = EntryIcons.Colors
            .Select(c => new ColorChoice(c.Key, Loc.T($"Color_{c.Name}"), ThemeManager.Adapt(c.Key.Length > 0 ? c.Key : EntryIcons.DefaultColor(Kind))))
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
        SelectedItem = list.FirstOrDefault(c => string.Equals(c.Key, SelectedColor ?? string.Empty, StringComparison.OrdinalIgnoreCase)) ?? list[0];
        _syncing = false;
    }

    public sealed record ColorChoice(string Key, string Label, string Fill);
}
