namespace Adm.Core.Models;

/// <summary>
/// Paramètres &gt; Accessibilité: text size of each part of ADM, set apart from the others, plus
/// an overall size, the height of list rows and the font. Personal, never exported. RDP and
/// browser sessions are never changed: only ADM's own interface.
/// </summary>
public sealed class AccessibilitySettings
{
    /// <summary>Size of the text everywhere when nothing is changed (WPF units, as the styles use).</summary>
    public const double DefaultSize = 13;

    public const double MinSize = 9;

    public const double MaxSize = 20;

    /// <summary>What "100 %" really is: the former 90 % (Amaury, 2026-12-10), the 100 % of the first versions was too big.</summary>
    public const double BaseScale = 0.9;

    /// <summary>Overall sizes offered (multiply every part).</summary>
    public static IReadOnlyList<double> Scales { get; } = new[] { 0.9, 1.0, 1.1, 1.25, 1.5 };

    /// <summary>Fonts offered; empty = the default one (Segoe UI Variable, else Segoe UI).</summary>
    public static IReadOnlyList<string> Fonts { get; } = new[] { string.Empty, "Segoe UI", "Calibri", "Arial", "Verdana", "Tahoma" };

    private Dictionary<string, double> _sizes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Overall size: 1 = 100 %.</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>Height of the rows of lists and of the tree: <see cref="Densities"/>.</summary>
    public string Density { get; set; } = Densities.Normal;

    /// <summary>Font of the interface; empty = default.</summary>
    public string Font { get; set; } = string.Empty;

    /// <summary>Text size per part (<see cref="AccessibilityZones"/>); missing = <see cref="DefaultSize"/>.</summary>
    public Dictionary<string, double> Sizes
    {
        get => _sizes;
        set => _sizes = new Dictionary<string, double>(value ?? new(), StringComparer.OrdinalIgnoreCase);
    }

    public bool IsDefault => Math.Abs(Scale - 1.0) < 0.001 && Density == Densities.Normal && Font.Length == 0
        && AccessibilityZones.All.All(z => !IsChanged(z));

    /// <summary>Text size of a part, kept between <see cref="MinSize"/> and <see cref="MaxSize"/>.</summary>
    public double SizeOf(string zone) =>
        _sizes.TryGetValue(zone, out var size) ? Clamp(Math.Round(size, MidpointRounding.AwayFromZero)) : DefaultSize;

    /// <summary>Sizes offered in the dropdowns: whole sizes from <see cref="MinSize"/> to <see cref="MaxSize"/>.</summary>
    public static IReadOnlyList<double> SizeChoices { get; } =
        Enumerable.Range((int)MinSize, (int)(MaxSize - MinSize) + 1).Select(i => (double)i).ToList();

    public bool IsChanged(string zone) => Math.Abs(SizeOf(zone) - DefaultSize) > 0.001;

    /// <summary>Sets the size of a part (whole size); the default size removes the setting.</summary>
    public void SetSize(string zone, double size)
    {
        size = Clamp(Math.Round(size, MidpointRounding.AwayFromZero));
        if (Math.Abs(size - DefaultSize) < 0.001)
        {
            _sizes.Remove(zone);
        }
        else
        {
            _sizes[zone] = size;
        }
    }

    /// <summary>How much a part is enlarged: its size against the default one, times the overall size.</summary>
    public double FactorOf(string zone) => SizeOf(zone) / DefaultSize * ClampScale(Scale) * BaseScale;

    /// <summary>Row height of lists and of the tree for the chosen density (normal = <paramref name="normal"/>).</summary>
    public double RowHeight(double normal) => Density switch
    {
        Densities.Compact => Math.Round(normal * 0.84),
        Densities.Comfortable => Math.Round(normal * 1.2),
        _ => normal,
    };

    public void Reset()
    {
        Scale = 1.0;
        Density = Densities.Normal;
        Font = string.Empty;
        _sizes.Clear();
    }

    public AccessibilitySettings Clone() => new()
    {
        Scale = Scale,
        Density = Density,
        Font = Font,
        Sizes = new Dictionary<string, double>(_sizes, StringComparer.OrdinalIgnoreCase),
    };

    private static double Clamp(double size) => Math.Clamp(size, MinSize, MaxSize);

    private static double ClampScale(double scale) => scale is >= 0.5 and <= 3 ? scale : 1.0;
}

/// <summary>Parts of ADM whose text size is set apart.</summary>
public static class AccessibilityZones
{
    /// <summary>Settings and the property windows of entries and folders (every dialog).</summary>
    public const string Forms = "forms";

    /// <summary>Connections tree, favourites and the quick search.</summary>
    public const string Tree = "tree";

    /// <summary>Lists: KeePass/Keeper Identifiants, import and export, history.</summary>
    public const string Lists = "lists";

    /// <summary>Home tab: favourites, last connections, platforms.</summary>
    public const string Home = "home";

    /// <summary>Tabs and the top bar.</summary>
    public const string Tabs = "tabs";

    /// <summary>Right-click menus, drop-down lists and tooltips.</summary>
    public const string Menus = "menus";

    public static IReadOnlyList<string> All { get; } = new[] { Forms, Tree, Lists, Home, Tabs, Menus };
}

/// <summary>Values of <see cref="AccessibilitySettings.Density"/>.</summary>
public static class Densities
{
    public const string Compact = "compact";

    public const string Normal = "normal";

    public const string Comfortable = "comfortable";
}
