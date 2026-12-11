using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Adm.Core.Models;

namespace Adm.App.Controls;

/// <summary>
/// Icon of a folder type or an entry type (<see cref="EntryIcons"/> kinds), drawn in vectors in the
/// chosen color, as in RDM. Any other <see cref="Kind"/> is drawn as a Segoe MDL2 Assets glyph.
/// </summary>
public sealed class TypeIcon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(TypeIcon), new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        nameof(Color), typeof(Brush), typeof(TypeIcon), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(TypeIcon), new FrameworkPropertyMetadata(16d, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly FontFamily GlyphFont = new("Segoe MDL2 Assets");
    private static readonly FontFamily LetterFont = new("Segoe UI");
    private static readonly Geometry FolderShape = Parse("M2,6.5 A2.5,2.5 0 0 1 4.5,4 H9 L11,6.5 H19.5 A2.5,2.5 0 0 1 22,9 V17.5 A2.5,2.5 0 0 1 19.5,20 H4.5 A2.5,2.5 0 0 1 2,17.5 Z");
    private static readonly Geometry ShieldShape = Parse("M12,2 L20,5 V11 C20,16 16.6,20.4 12,22 C7.4,20.4 4,16 4,11 V5 Z");
    private static readonly Geometry PinShape = Parse("M12,17.6 C12,17.6 8.6,14.6 8.6,12.2 A3.4,3.4 0 0 1 15.4,12.2 C15.4,14.6 12,17.6 12,17.6 Z");
    private static readonly Geometry PersonBody = Parse("M8.6,17.5 C9,15.5 10.4,14.4 12,14.4 C13.6,14.4 15,15.5 15.4,17.5 Z");
    private static readonly Geometry CompanyLines = Parse("M8.5,17.5 V10.5 H12.5 V17.5 M12.5,17.5 V12.5 H15.5 V17.5 M9.8,12.3 H11.2 M9.8,14.5 H11.2");
    private static readonly Geometry RdpArrow = Parse("M8.5,10.5 H14.5 M12.5,8 L15,10.5 L12.5,13");
    private static readonly Geometry RdpStand = Parse("M8,21 H16 M12,17 V21");
    private static readonly Geometry Prompt = Parse("M7,9 L10,12 L7,15 M12,15.5 H16.5");
    private static readonly Geometry Check = Parse("M8.5,12 L11,14.5 L15.5,9.5");
    private static readonly Geometry Bang = Parse("M12,7 V13.5 M12,16.5 V17");

    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public Brush Color
    {
        get => (Brush)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override void OnRender(DrawingContext dc)
    {
        var kind = Kind ?? string.Empty;
        var brush = Color ?? Brushes.Gray;
        if (!EntryIcons.IsKind(kind))
        {
            DrawGlyph(dc, kind, brush);
            return;
        }

        var white = new Pen(Brushes.White, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.PushTransform(new ScaleTransform(Size / 24, Size / 24));
        switch (kind)
        {
            case EntryIcons.Rdp:
                dc.DrawRoundedRectangle(brush, null, new Rect(2.5, 4, 19, 13), 2, 2);
                dc.DrawGeometry(null, new Pen(brush, 2), RdpStand);
                dc.DrawGeometry(null, Thick(white, 1.6), RdpArrow);
                break;
            case EntryIcons.Psm:
                dc.DrawGeometry(brush, null, ShieldShape);
                dc.DrawGeometry(null, Thick(white, 2), Check);
                break;
            case EntryIcons.Ssh:
                // Linux / SSH: a terminal "&gt;_".
                dc.DrawRoundedRectangle(brush, null, new Rect(2.5, 4, 19, 16), 3, 3);
                dc.DrawGeometry(null, Thick(white, 1.8), Prompt);
                break;
            case EntryIcons.Emergency:
                dc.DrawRoundedRectangle(brush, null, new Rect(3, 3, 18, 18), 5, 5);
                dc.DrawGeometry(null, Thick(white, 2.4), Bang);
                break;
            case EntryIcons.VSphere:
                // vSphere (PSM-VSPHERE): rounded square with "vS".
                dc.DrawRoundedRectangle(brush, null, new Rect(2.5, 2.5, 19, 19), 4, 4);
                DrawLetters(dc, "vS", 10.5, new Point(12, 12));
                break;
            case EntryIcons.VSphereFolder:
                dc.DrawGeometry(brush, null, FolderShape);
                DrawLetters(dc, "vS", 8.5, new Point(12, 13.2));
                break;
            default:
                dc.DrawGeometry(brush, null, FolderShape);
                DrawBadge(dc, kind, brush, white);
                break;
        }

        dc.Pop();
    }

    private static void DrawBadge(DrawingContext dc, string kind, Brush brush, Pen white)
    {
        switch (kind)
        {
            case EntryIcons.Domain:
                dc.DrawRoundedRectangle(null, white, new Rect(8.3, 9.3, 7.4, 7.4), 1, 1);
                dc.DrawEllipse(Brushes.White, null, new Point(12, 13), 1.3, 1.3);
                break;
            case EntryIcons.Site:
                dc.DrawGeometry(Brushes.White, null, PinShape);
                dc.DrawEllipse(brush, null, new Point(12, 12.2), 1.2, 1.2);
                break;
            case EntryIcons.Company:
                dc.DrawGeometry(null, Thick(white, 1.3), CompanyLines);
                break;
            case EntryIcons.Customer:
                dc.DrawEllipse(Brushes.White, null, new Point(12, 11.5), 2, 2);
                dc.DrawGeometry(Brushes.White, null, PersonBody);
                break;
        }
    }

    /// <summary>White letters centered on <paramref name="center"/> (icon units, 24 x 24).</summary>
    private void DrawLetters(DrawingContext dc, string letters, double size, Point center)
    {
        var text = new FormattedText(letters, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(LetterFont, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, Brushes.White,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }

    private void DrawGlyph(DrawingContext dc, string glyph, Brush brush)
    {
        if (glyph.Length == 0)
        {
            return;
        }

        var text = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(GlyphFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point((Size - text.Width) / 2, (Size - text.Height) / 2));
    }

    private static Pen Thick(Pen pen, double thickness) =>
        new(pen.Brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    private static Geometry Parse(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }
}
