using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Adm.App.Infrastructure;

/// <summary>
/// Visible when the value is "true-ish": true, a non-empty string, a non-zero number, a non-null object.
/// ConverterParameter="Invert" reverses it. Hidden instead of Collapsed with "Hidden".
/// </summary>
public sealed class VisibleWhen : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var on = value switch
        {
            null => false,
            bool b => b,
            string s => s.Length > 0,
            int i => i != 0,
            _ => true,
        };
        var mode = parameter as string ?? string.Empty;
        if (mode.Contains("Invert", StringComparison.OrdinalIgnoreCase))
        {
            on = !on;
        }

        return on ? Visibility.Visible
            : mode.Contains("Hidden", StringComparison.OrdinalIgnoreCase) ? Visibility.Hidden : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
