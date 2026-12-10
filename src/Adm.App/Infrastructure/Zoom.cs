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
    /// Only the overall size changes the size of a dialog (the size of a part, "forms" included,
    /// never does: its content scrolls, the user enlarges the window if he wants). At opening:
    /// size written in XAML times the overall size; later changes of the overall size scale the
    /// current size (a size set by hand is kept in proportion). Never larger than 95 % of the
    /// width and 90 % of the height of its screen. The window stays where it is, and only moves
    /// to stay inside its screen.
    /// </summary>
    public static void FitDialog(Window window, bool first = false)
    {
        // Sessions and browsers (their own "Zoom.forms" resource) keep the size they were given.
        if (window.Template?.FindName(WindowBar.BarName, window) is null || window.WindowState != WindowState.Normal
            || window.Resources.Contains(Prefix + AccessibilityZones.Forms))
        {
            return;
        }

        var factor = _current.FactorOf(string.Empty);
        double ratio;
        if (window.GetValue(AppliedProperty) is double applied)
        {
            ratio = factor / applied;
            if (Math.Abs(ratio - 1) < 0.001)
            {
                return;
            }
        }
        else if (first)
        {
            ratio = factor;
        }
        else
        {
            return;
        }

        window.SetValue(AppliedProperty, factor);
        var area = WorkArea(window);
        if (window.SizeToContent is SizeToContent.Manual or SizeToContent.Height && !double.IsNaN(window.Width))
        {
            window.MinWidth = Math.Min(window.MinWidth * ratio, area.Width * 0.95);
            window.Width = Math.Min(window.Width * ratio, area.Width * 0.95);
        }

        if (window.SizeToContent is SizeToContent.Manual or SizeToContent.Width && !double.IsNaN(window.Height))
        {
            window.MinHeight = Math.Min(window.MinHeight * ratio, area.Height * 0.9);
            window.Height = Math.Min(window.Height * ratio, area.Height * 0.9);
        }

        KeepInside(window, area);
    }

    /// <summary>Makes a dialog taller (Settings for its lists), up to 90 % of its screen.</summary>
    public static void GrowHeight(Window window, double extra)
    {
        if (window.WindowState != WindowState.Normal || extra <= 0 || double.IsNaN(window.Height))
        {
            return;
        }

        var area = WorkArea(window);
        var height = Math.Min(window.Height + extra, area.Height * 0.9);
        if (height > window.Height + 0.5)
        {
            window.Height = height;
            KeepInside(window, area);
        }
    }

    /// <summary>Overall size the dialog was last sized for.</summary>
    private static readonly DependencyProperty AppliedProperty = DependencyProperty.RegisterAttached(
        "Applied", typeof(double?), typeof(Zoom), new PropertyMetadata(null));

    /// <summary>The window keeps its place; it only moves back inside its screen.</summary>
    private static void KeepInside(Window window, Rect area)
    {
        if (double.IsNaN(window.Left) || double.IsNaN(window.Top))
        {
            return;
        }

        var width = double.IsNaN(window.Width) ? window.ActualWidth : window.Width;
        var height = double.IsNaN(window.Height) ? window.ActualHeight : window.Height;
        if (window.Left + width > area.Right)
        {
            window.Left = Math.Max(area.Left, area.Right - width);
        }

        if (window.Top + height > area.Bottom)
        {
            window.Top = Math.Max(area.Top, area.Bottom - height);
        }

        if (window.Left < area.Left)
        {
            window.Left = area.Left;
        }

        if (window.Top < area.Top)
        {
            window.Top = area.Top;
        }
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

        Step(zone, e.Delta > 0 ? 1 : -1);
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
            Key.OemPlus or Key.Add => 1,
            Key.OemMinus or Key.Subtract => -1,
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
