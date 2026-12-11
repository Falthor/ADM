using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace Adm.App.Controls;

/// <summary>
/// One line of a compact form: label on the left (150 px), field on the right, optional hint in small
/// grey text under the field (for example the resolved value of a variable).
/// </summary>
[ContentProperty(nameof(Field))]
public sealed class FormRow : Grid
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(FormRow), new PropertyMetadata(string.Empty, (d, e) => ((FormRow)d)._label.Text = e.NewValue as string ?? string.Empty));

    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(
        nameof(Hint), typeof(string), typeof(FormRow), new PropertyMetadata(string.Empty, (d, e) => ((FormRow)d).ShowHint(e.NewValue as string)));

    public static readonly DependencyProperty FieldProperty = DependencyProperty.Register(
        nameof(Field), typeof(UIElement), typeof(FormRow), new PropertyMetadata(null, (d, e) => ((FormRow)d).SetField(e.OldValue as UIElement, e.NewValue as UIElement)));

    private readonly TextBlock _label = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
    private readonly TextBlock _hint = new() { FontSize = 11, Margin = new Thickness(2, -6, 0, 6), Visibility = Visibility.Collapsed, TextTrimming = TextTrimming.CharacterEllipsis };

    public FormRow()
    {
        MinHeight = 34;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _label.SetResourceReference(TextBlock.ForegroundProperty, "TextSoft");
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        _hint.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        SetColumn(_hint, 1);
        SetRow(_hint, 1);
        Children.Add(_label);
        Children.Add(_hint);
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Hint
    {
        get => (string)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    public UIElement? Field
    {
        get => (UIElement?)GetValue(FieldProperty);
        set => SetValue(FieldProperty, value);
    }

    private void ShowHint(string? text)
    {
        _hint.Text = text ?? string.Empty;
        _hint.ToolTip = string.IsNullOrEmpty(text) ? null : text;
        _hint.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetField(UIElement? old, UIElement? field)
    {
        if (old is not null)
        {
            Children.Remove(old);
        }

        if (field is null)
        {
            return;
        }

        SetColumn(field, 1);
        if (field is FrameworkElement element && element.ReadLocalValue(VerticalAlignmentProperty) == DependencyProperty.UnsetValue)
        {
            element.VerticalAlignment = VerticalAlignment.Center;
        }

        Children.Add(field);
    }
}

/// <summary>Section title of a compact form: small accent capitals over a thin line.</summary>
public sealed class FormSection : Border
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(FormSection), new PropertyMetadata(string.Empty, (d, e) =>
            ((FormSection)d)._text.Text = (e.NewValue as string ?? string.Empty).ToUpper(System.Globalization.CultureInfo.CurrentUICulture)));

    private readonly TextBlock _text = new() { FontSize = 11, FontWeight = FontWeights.Bold };

    public FormSection()
    {
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(0, 0, 0, 4);
        Margin = new Thickness(0, 14, 0, 6);
        SetResourceReference(BorderBrushProperty, "CardBorder");
        _text.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        Child = _text;
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }
}
