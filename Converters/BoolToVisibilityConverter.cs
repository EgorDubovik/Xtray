using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Xtray.Converters
{
    /// <summary>
    /// Converts a boolean value to Visibility (supports optional inversion via property or ConverterParameter).
    /// </summary>
    public sealed class BoolToVisibilityConverter : IValueConverter
    {
        public bool Invert { get; set; }

        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            bool flag = value is bool b && b;
            bool shouldInvert = Invert || (parameter is string s && s.Equals("Invert", StringComparison.OrdinalIgnoreCase));
            if (shouldInvert)
            {
                flag = !flag;
            }

            return flag ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            bool visible = value is Visibility v && v == Visibility.Visible;
            bool shouldInvert = Invert || (parameter is string s && s.Equals("Invert", StringComparison.OrdinalIgnoreCase));
            return shouldInvert ? !visible : visible;
        }
    }
}
