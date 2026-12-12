using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Adm.Core.Models;

namespace Adm.App.Infrastructure;

/// <summary>
/// Light and dark palettes of the mockup. Brushes are application resources replaced at run
/// time, so every view refers to them with DynamicResource and follows a theme change at once.
/// </summary>
public static class ThemeManager
{
    public const string DefaultAccent = "#0F6CBD";

    /// <summary>Accent colors offered in Settings &gt; Appearance (light value → dark value).</summary>
    public static IReadOnlyList<AccentChoice> Accents { get; } = new[]
    {
        new AccentChoice("#0F6CBD", "#60CDFF", "Accent_Blue"),
        new AccentChoice("#038387", "#4CC2C4", "Accent_Teal"),
        new AccentChoice("#107C10", "#6CCB5F", "Accent_Green"),
        new AccentChoice("#8764B8", "#B4A0FF", "Accent_Purple"),
        new AccentChoice("#C239B3", "#F08ADB", "Accent_Pink"),
        new AccentChoice("#C42B1C", "#FF99A4", "Accent_Red"),
        new AccentChoice("#CA5010", "#F7A26B", "Accent_Orange"),
        new AccentChoice("#5C5C5C", "#C8C8C8", "Accent_Graphite"),
    };

    private static readonly Dictionary<string, (string Light, string Dark)> Palette = new()
    {
        ["WindowBg"] = ("#F3F3F3", "#202020"),
        ["PanelBg"] = ("#FAFAFA", "#272727"),
        ["PanelBorder"] = ("#E5E5E5", "#333333"),
        ["ContentBg"] = ("#FFFFFF", "#2B2B2B"),
        ["CardBg"] = ("#FFFFFF", "#2B2B2B"),
        ["CardBorder"] = ("#E5E5E5", "#3A3A3A"),
        ["RowLine"] = ("#F0F0F0", "#343434"),
        ["InputBg"] = ("#FFFFFF", "#2D2D2D"),
        ["InputBorder"] = ("#D6D6D6", "#3A3A3A"),
        ["InputBottom"] = ("#8A8A8A", "#9E9E9E"),
        ["Text"] = ("#1B1B1B", "#FFFFFF"),
        ["TextSoft"] = ("#424242", "#D6D6D6"),
        ["TextMuted"] = ("#6B6B6B", "#9E9E9E"),
        ["TextFaint"] = ("#8A8A8A", "#8A8A8A"),
        ["HoverBg"] = ("#EDEDED", "#323232"),
        ["SelectedBg"] = ("#E8F1FB", "#3A3F45"),
        ["RailSelectedBg"] = ("#FFFFFF", "#2D2D2D"),
        ["BadgeBg"] = ("#EDEDED", "#3A3A3A"),
        ["BadgeFg"] = ("#6B6B6B", "#BDBDBD"),
        ["ButtonBg"] = ("#FFFFFF", "#3A3A3A"),
        ["ButtonBorder"] = ("#D6D6D6", "#4A4A4A"),
        ["ButtonHover"] = ("#F5F5F5", "#454545"),
        ["ButtonPressed"] = ("#EBEBEB", "#4F4F4F"),
        ["InfoCardBg"] = ("#F5F9FD", "#1F2A36"),
        ["InfoCardBorder"] = ("#D6E6F5", "#2C4A66"),
        ["WarnCardBg"] = ("#FFF8F0", "#33291F"),
        ["WarnCardBorder"] = ("#F2D7B6", "#5C4026"),
        ["Success"] = ("#13A10E", "#6CCB5F"),
        ["SuccessText"] = ("#107C10", "#6CCB5F"),
        ["Warning"] = ("#F7A600", "#F7A600"),
        ["WarningText"] = ("#B4530A", "#F0A35E"),
        ["Danger"] = ("#C42B1C", "#FF99A4"),
        ["DangerBg"] = ("#FDE7E9", "#442726"),
        // Status bands (Settings: KeePass found / missing, PSM platform linked / to choose).
        ["SuccessBandBg"] = ("#EEF7ED", "#293428"),
        ["SuccessPillBg"] = ("#D9F0D6", "#2E3F2B"),
        ["WarnBand"] = ("#C77A00", "#FCB34B"),
        ["WarnBandBg"] = ("#FFF6E8", "#3A3225"),
        ["WarnPillBg"] = ("#FCE7C4", "#473A28"),
        ["DangerBandBg"] = ("#FDEEEF", "#362C2D"),
        ["DangerPillBg"] = ("#F9D6D9", "#4A3436"),
        ["ManualBandBg"] = ("#EEF5FC", "#263038"),
        ["ManualPillBg"] = ("#D6E8F8", "#2C4250"),
        // Emergency (PVWA) accounts: orange, like the Emergency entry type.
        ["EmergencyFg"] = ("#CA5010", "#F0A35E"),
        ["EmergencyBg"] = ("#FBE9DD", "#3A2A1C"),
        ["EmergencyOn"] = ("#FFFFFF", "#141414"),
        ["EmergencyHover"] = ("#B04408", "#F5B57B"),
        // Linux / SSH (PSM-SSH): orange, like the Linux icons. SSH key pill of the top bar.
        ["SshPillFg"] = ("#CA5010", "#F7A26B"),
        ["SshPillBg"] = ("#FBE9DD", "#3A2A12"),
        ["KbdBorder"] = ("#D1D1D1", "#4A4A4A"),
        ["AvatarBg"] = ("#C7E0F4", "#0C3B5E"),
        ["AvatarFg"] = ("#0C3B5E", "#C7E0F4"),
        ["ScrollThumb"] = ("#C2C2C2", "#5A5A5A"),
        ["ScrollThumbHover"] = ("#9E9E9E", "#7A7A7A"),
    };

    /// <summary>Blue theme: the dark palette with navy surfaces (not too light).</summary>
    private static readonly Dictionary<string, string> BluePalette = new()
    {
        ["WindowBg"] = "#16233A",
        ["PanelBg"] = "#1C2B45",
        ["PanelBorder"] = "#2A3D5E",
        ["ContentBg"] = "#20314E",
        ["CardBg"] = "#20314E",
        ["CardBorder"] = "#30466B",
        ["RowLine"] = "#2A3D5E",
        ["InputBg"] = "#1F3150",
        ["InputBorder"] = "#34496E",
        ["InputBottom"] = "#8FA3C2",
        ["TextSoft"] = "#D5DFEE",
        ["TextMuted"] = "#98AAC6",
        ["TextFaint"] = "#7F93B3",
        ["HoverBg"] = "#273A5A",
        ["SelectedBg"] = "#2F4770",
        ["RailSelectedBg"] = "#24375A",
        ["BadgeBg"] = "#2F4468",
        ["BadgeFg"] = "#C2D0E6",
        ["ButtonBg"] = "#2D4266",
        ["ButtonBorder"] = "#3D5480",
        ["ButtonHover"] = "#354C74",
        ["ButtonPressed"] = "#3E5781",
        ["InfoCardBg"] = "#1E3456",
        ["InfoCardBorder"] = "#33557F",
        ["KbdBorder"] = "#3D5480",
        ["ScrollThumb"] = "#47608A",
        ["ScrollThumbHover"] = "#6680AA",
    };

    /// <summary>Light grey theme: the light palette with grey surfaces (less white, softer on the eyes).</summary>
    private static readonly Dictionary<string, string> GrayPalette = new()
    {
        ["WindowBg"] = "#E3E3E3",
        ["PanelBg"] = "#ECECEC",
        ["PanelBorder"] = "#D0D0D0",
        ["ContentBg"] = "#F5F5F5",
        ["CardBg"] = "#F5F5F5",
        ["CardBorder"] = "#D0D0D0",
        ["RowLine"] = "#DEDEDE",
        ["InputBg"] = "#F5F5F5",
        ["InputBorder"] = "#C6C6C6",
        ["Text"] = "#1F1F1F",
        ["TextSoft"] = "#3D3D3D",
        ["TextMuted"] = "#616161",
        ["HoverBg"] = "#DCDCDC",
        ["SelectedBg"] = "#D8E5F2",
        ["RailSelectedBg"] = "#F5F5F5",
        ["BadgeBg"] = "#DCDCDC",
        ["BadgeFg"] = "#5A5A5A",
        ["ButtonBg"] = "#F5F5F5",
        ["ButtonBorder"] = "#C6C6C6",
        ["ButtonHover"] = "#EBEBEB",
        ["ButtonPressed"] = "#E0E0E0",
        ["KbdBorder"] = "#C2C2C2",
        ["ScrollThumb"] = "#B3B3B3",
        ["ScrollThumbHover"] = "#949494",
    };

    /// <summary>Old resource names still used by some views.</summary>
    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["Line"] = "CardBorder",
        ["Muted"] = "TextMuted",
        ["Panel"] = "PanelBg",
        ["AccentLight"] = "SelectedBg",
    };

    private static bool _hooked;

    public static bool IsDark { get; private set; } = true;

    public static string Accent { get; private set; } = DefaultAccent;

    /// <summary>Blue theme in use (dark: <see cref="IsDark"/> is true too).</summary>
    public static bool IsBlue { get; private set; }

    /// <summary>Light grey theme in use (light: <see cref="IsDark"/> is false).</summary>
    public static bool IsGray { get; private set; }

    /// <summary>Surfaces that replace the light or dark palette for the current theme (Blue, Light grey).</summary>
    private static Dictionary<string, string>? Overrides => IsBlue ? BluePalette : IsGray ? GrayPalette : null;

    /// <summary>ADM logo in the accent color, used as the icon of every window (taskbar).</summary>
    public static ImageSource? AppIcon { get; private set; }

    /// <summary>Draws the logo (rounded square, gradient, monitor glyph) as a 64 px image.</summary>
    private static ImageSource BuildIcon(string top, string bottom, string fg)
    {
        const double size = 64;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var bg = new LinearGradientBrush(Color(top), Color(bottom), 45);
            dc.DrawRoundedRectangle(bg, null, new Rect(0, 0, size, size), 16, 16);
            var text = new FormattedText(
                "\uE7F4",
                System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                36,
                Brush(fg),
                1.0);
            dc.DrawText(text, new Point((size - text.Width) / 2, (size - text.Height) / 2));
        }

        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)size, (int)size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>Raised after the palette changed (views with computed colors refresh).</summary>
    public static event EventHandler? Changed;

    public static bool ResolveDark(string? theme) => theme switch
    {
        Themes.Light or Themes.Gray => false,
        _ => true,
    };

    public static void Apply(UserSettings settings) => Apply(settings.Theme, settings.AccentColor);

    public static void Apply(string? theme, string? accent)
    {
        IsDark = ResolveDark(theme);
        var choice = Accents.FirstOrDefault(a => string.Equals(a.Light, accent, StringComparison.OrdinalIgnoreCase)) ?? Accents[0];
        Accent = choice.Light;

        var resources = Application.Current.Resources;
        IsBlue = string.Equals(theme, Themes.Blue, StringComparison.OrdinalIgnoreCase);
        IsGray = string.Equals(theme, Themes.Gray, StringComparison.OrdinalIgnoreCase);
        var overrides = Overrides;
        foreach (var (key, (light, dark)) in Palette)
        {
            resources[key] = Brush(overrides is not null && overrides.TryGetValue(key, out var custom) ? custom : IsDark ? dark : light);
        }

        foreach (var (alias, key) in Aliases)
        {
            resources[alias] = resources[key];
        }

        var accentColor = IsDark ? choice.Dark : choice.Light;
        resources["Accent"] = Brush(accentColor);
        // Hover slightly darker in every theme: the text on the accent (white or dark) stays readable.
        resources["AccentHover"] = Brush(Mix(accentColor, "#000000", IsDark ? 0.12 : 0.15));
        resources["AccentFg"] = Brush(IsDark ? "#141414" : "#FFFFFF");
        resources["AccentText"] = Brush(IsDark ? choice.Dark : choice.Light);
        resources["SessionBg"] = IsBlue
            ? new RadialGradientBrush(Color("#28456E"), Color("#121D31")) { Center = new Point(0.5, 0.4), GradientOrigin = new Point(0.5, 0.4), RadiusX = 0.7, RadiusY = 0.7 }
            : IsDark
            ? new RadialGradientBrush(Color("#1F2A36"), Color("#161616")) { Center = new Point(0.5, 0.4), GradientOrigin = new Point(0.5, 0.4), RadiusX = 0.7, RadiusY = 0.7 }
            : Brush(IsGray ? GrayPalette["WindowBg"] : "#F3F3F3");
        // The ADM logo (top bar, window and taskbar icon) follows the accent color.
        var logoTop = IsDark ? choice.Dark : Mix(choice.Light, "#FFFFFF", 0.2);
        var logoBottom = IsDark ? Mix(choice.Dark, choice.Light, 0.6) : choice.Light;
        var logoFg = IsDark ? Mix(choice.Light, "#000000", 0.75) : "#FFFFFF";
        resources["LogoBg"] = new LinearGradientBrush(Color(logoTop), Color(logoBottom), 45);
        resources["LogoFg"] = Brush(logoFg);
        AppIcon = BuildIcon(logoTop, logoBottom, logoFg);

        HookWindows();
        foreach (Window window in Application.Current.Windows)
        {
            ApplyTitleBar(window);
            window.Icon = AppIcon;
        }

        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>A folder or entry color adapted to the theme: lighter on the dark background.</summary>
    public static string Adapt(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            hex = Accent;
        }

        return IsDark ? Mix(hex, "#FFFFFF", 0.35) : hex;
    }

    public static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush(Color(hex));
        brush.Freeze();
        return brush;
    }

    public static Color Color(string hex)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch (FormatException)
        {
            return Colors.Gray;
        }
    }

    /// <summary>Blends <paramref name="hex"/> towards <paramref name="with"/> by <paramref name="amount"/> (0..1).</summary>
    public static string Mix(string hex, string with, double amount)
    {
        var a = Color(hex);
        var b = Color(with);
        byte M(byte x, byte y) => (byte)Math.Round(x + ((y - x) * amount));
        return $"#{M(a.R, b.R):X2}{M(a.G, b.G):X2}{M(a.B, b.B):X2}";
    }

    /// <summary>Every window gets a title bar matching the theme as soon as it has a handle.</summary>
    private static void HookWindows()
    {
        if (_hooked)
        {
            return;
        }

        _hooked = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is Window w)
            {
                ApplyTitleBar(w);
                w.Icon = AppIcon;
            }
        }));
    }

    private static void ApplyTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        try
        {
            // Windows 10 1809+ / Server 2019+: dark caption. Windows 11: caption color = window color.
            var dark = IsDark ? 1 : 0;
            DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            var bg = Color(Overrides?["WindowBg"] ?? (IsDark ? "#202020" : "#F3F3F3"));
            var colorRef = bg.R | (bg.G << 8) | (bg.B << 16);
            DwmSetWindowAttribute(handle, 35, ref colorRef, sizeof(int));
        }
        catch (Exception)
        {
            // Older Windows: keep the standard title bar.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}

/// <summary>An accent color: value on light and on dark backgrounds, and its label key.</summary>
public sealed record AccentChoice(string Light, string Dark, string LabelKey);
