using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Adm.Core.Models;

namespace Adm.App.Infrastructure;

/// <summary>
/// Paramètres &gt; Accessibilité at run time. Each part of ADM (l:Zoom.Zone="tree", "forms"...)
/// is enlarged or reduced with a LayoutTransform kept in an application resource ("Zoom.tree"),
/// so every element of that part follows a change at once, hard-coded font sizes included.
/// Sessions (RDP control, browser) are never inside a zone: they keep their own resolution.
/// Ctrl + mouse wheel, Ctrl + "+" / "-" change the part under the mouse or the focus, Ctrl+0
/// puts it back to its default size.
/// </summary>
public static class Zoom
{
    /// <summary>Lists placed inside a dialog: their own size, not the dialog's times theirs.</summary>
    public const string FormLists = "formlists";

    /// <summary>Parts that only follow the overall size (rail, steps card...).</summary>
    public const string Global = "global";

    private const string Prefix = "Zoom.";

    public static readonly DependencyProperty ZoneProperty = DependencyProperty.RegisterAttached(
        "Zone", typeof(string), typeof(Zoom), new PropertyMetadata(null, OnZoneChanged));

    /// <summary>Base size of a dialog before the "forms" size is applied (to resize it again on a change).</summary>
    private static readonly DependencyProperty BaseSizeProperty = DependencyProperty.RegisterAttached(
        "BaseSize", typeof(Size?), typeof(Zoom), new PropertyMetadata(null));

    private static AccessibilitySettings _current = new();
    private static bool _registered;

    /// <summary>Saves the settings after a change made with the keyboard or the wheel.</summary>
    public static Action? Save { get; set; }

    /// <summary>Raised after every change (Settings page refreshes its values).</summary>
    public static event EventHandler? Changed;

    public static AccessibilitySettings Current => _current;

    public static string? GetZone(DependencyObject element) => (string?)element.GetValue(ZoneProperty);

    public static void SetZone(DependencyObject element, string? value) => element.SetValue(ZoneProperty, value);

    /// <summary>Applies the settings to every open window (and the next ones).</summary>
    public static void Apply(AccessibilitySettings? settings)
    {
        _current = settings ?? new AccessibilitySettings();
        var resources = Application.Current.Resources;
        foreach (var zone in AccessibilityZones.All)
        {
            resources[Prefix + zone] = Transform(_current.FactorOf(zone));
        }

        resources[Prefix + FormLists] = Transform(_current.FactorOf(AccessibilityZones.Lists) / _current.FactorOf(AccessibilityZones.Forms));
        resources[Prefix + Global] = Transform(_current.FactorOf(string.Empty));

        // Row heights (tree, lists), padding of list items.
        resources["Density.Row"] = _current.RowHeight(30);
        resources["Density.ListRow"] = _current.RowHeight(28);
        resources["Density.ItemPadding"] = _current.Density switch
        {
            Densities.Compact => new Thickness(8, 3, 8, 3),
            Densities.Comfortable => new Thickness(8, 9, 8, 9),
            _ => new Thickness(8, 6, 8, 6),
        };

        resources["UiFont"] = _current.Font.Length > 0
            ? new FontFamily(_current.Font)
            : new FontFamily("Segoe UI Variable Text, Segoe UI");

        foreach (Window window in Application.Current.Windows)
        {
            FitDialog(window);
        }

        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Hooks the windows once (start-up): dialog sizes and the zoom shortcuts.</summary>
    public static void Register()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) => FitDialog((Window)s, first: true)));
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnWheel));
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewKeyDownEvent, new KeyEventHandler(OnKey));
    }

    /// <summary>Usable part of the screen of a window (taskbar excluded), in WPF units.</summary>
    public static Rect WorkArea(Window? window)
    {
        if (window is not null && PresentationSource.FromVisual(window) is { CompositionTarget: { } target })
        {
            var screen = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(window).Handle).WorkingArea;
            var toWpf = target.TransformFromDevice;
            var topLeft = toWpf.Transform(new Point(screen.Left, screen.Top));
            var bottomRight = toWpf.Transform(new Point(screen.Right, screen.Bottom));
            return new Rect(topLeft, bottomRight);
        }

        return SystemParameters.WorkArea;
    }

    /// <summary>
    /// A dialog is as large as written in its XAML times the "forms" size, but never larger than
    /// 95 % of the width and 90 % of the height of its screen (14-inch laptop).
    /// </summary>
    public static void FitDialog(Window window, bool first = false)
    {
        // Sessions and browsers (their own "Zoom.forms" resource) keep the size they were given.
        if (window.Template?.FindName(WindowBar.BarName, window) is null || window.WindowState != WindowState.Normal
            || window.Resources.Contains(Prefix + AccessibilityZones.Forms))
        {
            return;
        }

        if (window.GetValue(BaseSizeProperty) is not Size size)
        {
            if (!first)
            {
                return;
            }

            size = new Size(window.Width, window.Height);
            window.SetValue(BaseSizeProperty, size);
            window.SetValue(BaseMinProperty, new Size(window.MinWidth, window.MinHeight));
        }

        var factor = _current.FactorOf(AccessibilityZones.Forms);
        var area = WorkArea(window);
        var min = (Size)window.GetValue(BaseMinProperty);
        var oldWidth = window.ActualWidth;
        var oldHeight = window.ActualHeight;
        if (window.SizeToContent is SizeToContent.Manual or SizeToContent.Height && !double.IsNaN(size.Width))
        {
            window.MinWidth = Math.Min(min.Width * factor, area.Width * 0.95);
            window.Width = Math.Min(size.Width * factor, area.Width * 0.95);
        }

        if (window.SizeToContent is SizeToContent.Manual or SizeToContent.Width && !double.IsNaN(size.Height))
        {
            window.MinHeight = Math.Min(min.Height * factor, area.Height * 0.9);
            window.Height = Math.Min(size.Height * factor, area.Height * 0.9);
        }

        Recenter(window, area, oldWidth, oldHeight);
    }

    /// <summary>Changes the height a dialog had in XAML (Settings growing for its lists), then fits it again.</summary>
    public static void SetBaseHeight(Window window, double height)
    {
        if (window.GetValue(BaseSizeProperty) is Size size)
        {
            window.SetValue(BaseSizeProperty, new Size(size.Width, height));
            FitDialog(window);
        }
    }

    public static double BaseHeight(Window window) =>
        window.GetValue(BaseSizeProperty) is Size size ? size.Height : window.Height;

    private static readonly DependencyProperty BaseMinProperty = DependencyProperty.RegisterAttached(
        "BaseMin", typeof(Size), typeof(Zoom), new PropertyMetadata(new Size(0, 0)));

    /// <summary>Keeps the window centred on where it was, and inside its screen.</summary>
    private static void Recenter(Window window, Rect area, double oldWidth, double oldHeight)
    {
        if (double.IsNaN(window.Left) || double.IsNaN(window.Top) || oldWidth <= 0)
        {
            return;
        }

        var width = double.IsNaN(window.Width) ? oldWidth : window.Width;
        var height = double.IsNaN(window.Height) ? oldHeight : window.Height;
        var left = window.Left + (oldWidth - width) / 2;
        var top = window.Top + (oldHeight - height) / 2;
        window.Left = Math.Max(area.Left, Math.Min(left, area.Right - width));
        window.Top = Math.Max(area.Top, Math.Min(top, area.Bottom - height));
    }

    private static ScaleTransform Transform(double factor)
    {
        var transform = new ScaleTransform(factor, factor);
        transform.Freeze();
        return transform;
    }

    private static void OnZoneChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is FrameworkElement fe && e.NewValue is string { Length: > 0 } zone)
        {
            fe.SetResourceReference(FrameworkElement.LayoutTransformProperty, Prefix + zone);
        }
    }

    /// <summary>The part an element belongs to: the nearest l:Zoom.Zone above it.</summary>
    private static string? ZoneOf(DependencyObject? element)
    {
        while (element is not null)
        {
            if (GetZone(element) is { Length: > 0 } zone)
            {
                return zone switch
                {
                    FormLists => AccessibilityZones.Lists,
                    Global => null,
                    _ => zone,
                };
            }

            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }

        return null;
    }

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || ZoneOf(e.OriginalSource as DependencyObject) is not { } zone)
        {
            return;
        }

        Step(zone, e.Delta > 0 ? 0.5 : -0.5);
        e.Handled = true;
    }

    private static void OnKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
        {
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        double? step = key switch
        {
            Key.OemPlus or Key.Add => 0.5,
            Key.OemMinus or Key.Subtract => -0.5,
            Key.D0 or Key.NumPad0 => 0,
            _ => null,
        };
        if (step is null)
        {
            return;
        }

        var source = Keyboard.FocusedElement as DependencyObject ?? e.OriginalSource as DependencyObject;
        var zone = ZoneOf(Mouse.DirectlyOver as DependencyObject) ?? ZoneOf(source);
        if (zone is null)
        {
            return;
        }

        if (step == 0)
        {
            _current.SetSize(zone, AccessibilitySettings.DefaultSize);
            Apply(_current);
            Save?.Invoke();
        }
        else
        {
            Step(zone, step.Value);
        }

        e.Handled = true;
    }

    private static void Step(string zone, double delta)
    {
        _current.SetSize(zone, _current.SizeOf(zone) + delta);
        Apply(_current);
        Save?.Invoke();
    }
}
