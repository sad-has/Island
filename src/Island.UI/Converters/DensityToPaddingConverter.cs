using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Island.Core.Enums;

namespace Island.UI.Converters;

/// <summary>
/// Maps <see cref="WidgetDensity"/> to balanced container padding.
/// </summary>
public sealed class DensityToPaddingConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is WidgetDensity density
            ? density switch
            {
                WidgetDensity.Compact => new Thickness(11, 8, 11, 8),
                WidgetDensity.Spacious => new Thickness(16, 14, 16, 14),
                _ => new Thickness(14, 11, 14, 11)
            }
            : new Thickness(14, 11, 14, 11);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
