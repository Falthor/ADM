using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Adm.App.Infrastructure;

/// <summary>
/// ADM's own title bar for dialogs (style "AdmDialog"): no Windows caption, the window's header
/// (icon, name, star, location) is the title bar. Dragging it moves the window, a double-click
/// maximizes, and the buttons on the right maximize and close.
/// </summary>
public static class WindowBar
{
    /// <summary>What the bar shows on the left; nothing = the window title in small text.</summary>
    public static readonly DependencyProperty HeaderProperty = DependencyProperty.RegisterAttached(
        "Header", typeof(object), typeof(WindowBar), new PropertyMetadata(null));

    public static object? GetHeader(DependencyObject element) => element.GetValue(HeaderProperty);

    public static void SetHeader(DependencyObject element, object? value) => element.SetValue(HeaderProperty, value);

    /// <summary>
    /// Moves an element written in the window's content (so its names and bindings work) into
    /// the title bar.
    /// </summary>
    public static void UseAsHeader(Window window, FrameworkElement header)
    {
        if (header.Parent is Panel panel)
        {
            panel.Children.Remove(header);
        }

        SetHeader(window, header);
    }

    /// <summary>Name of the bar element in the AdmDialog template; its buttons carry these tags.</summary>
    public const string BarName = "AdmTitleBar";

    private static bool _registered;

    /// <summary>Hooks the clicks of every window once (called at start-up).</summary>
    public static void Register()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;
        EventManager.RegisterClassHandler(typeof(Window), ButtonBase.ClickEvent, new RoutedEventHandler(OnClick));
        EventManager.RegisterClassHandler(typeof(Window), UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler(OnMouseDown));
    }

    private static void OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window || e.OriginalSource is not FrameworkElement { Tag: string tag })
        {
            return;
        }

        switch (tag)
        {
            case "AdmClose":
                window.Close();
                e.Handled = true;
                break;
            case "AdmMinimize":
                window.WindowState = WindowState.Minimized;
                e.Handled = true;
                break;
            case "AdmMaximize":
                ToggleMaximize(window);
                e.Handled = true;
                break;
        }
    }

    private static void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Window window || !IsOnBar(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximize(window);
        }
        else if (e.ButtonState == MouseButtonState.Pressed)
        {
            window.DragMove();
        }

        e.Handled = true;
    }

    /// <summary>On the bar itself, not on one of its buttons or fields (star, icon color, maximize…).</summary>
    private static bool IsOnBar(DependencyObject? source)
    {
        for (var d = source; d is not null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is ButtonBase or TextBoxBase or Selector)
            {
                return false;
            }

            if (d is FrameworkElement { Name: BarName })
            {
                return true;
            }

            if (d is Window)
            {
                return false;
            }
        }

        return false;
    }

    private static void ToggleMaximize(Window window)
    {
        if (window.ResizeMode is ResizeMode.NoResize or ResizeMode.CanMinimize)
        {
            return;
        }

        window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
}
