using Microsoft.UI.Xaml.Data;

namespace Aurora.UI.Controls.Rig;

/// <summary>
/// Formats a tilt slider value (-45..+45 degrees) for the thumb tooltip.
/// </summary>
internal sealed class TiltDegreeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is not double d) return "0°";
        int deg = (int)Math.Round(d);
        return $"{(deg >= 0 ? "+" : "")}{deg}°";
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotImplementedException();
}
