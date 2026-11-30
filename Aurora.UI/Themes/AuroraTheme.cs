using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Aurora.UI.Themes;

/// <summary>
/// Reads resources out of <c>AuroraTheme.xaml</c> from code — for the controls that paint themselves
/// rather than binding, which is most of Aurora's.
/// </summary>
/// <remarks>
/// Nine copies of this lookup had grown across the control tree in four different shapes: a hard cast
/// that throws when a key is missing, a <c>try/catch</c> falling back to <c>Colors.Gray</c>, and two
/// <c>TryGetValue</c> variants falling back to <c>#FF8090A0</c>. The behaviours are now one, and it is
/// the forgiving one: a missing key means a mistyped string, and Aurora's answer to a missing piece is
/// to degrade rather than to stop — an exception here takes the whole window down mid-party over a
/// label's colour. The fallback is deliberately a flat grey that matches no token, so a control
/// painted in it reads as wrong at a glance instead of blending in.
/// </remarks>
internal static class AuroraTheme
{
    /// <summary>Grey for a key that is not in the dictionary. Cached — this is on paint paths.</summary>
    private static readonly SolidColorBrush MissingBrush =
        new(Color.FromArgb(0xFF, 0x80, 0x90, 0xA0));

    internal static Brush GetBrush(string key)
        => Lookup(key) is Brush brush ? brush : MissingBrush;

    /// <summary>
    /// A token's colour, optionally at a different alpha — for the places that need a
    /// <see cref="Color"/> rather than a <see cref="Brush"/>: Win2D brushes, gradient stops, and
    /// translucent fills built from an accent.
    /// </summary>
    /// <remarks>
    /// Only for colours the theme actually defines. Most of Aurora's literal colours are one-off
    /// overlays and gradient stops with no token behind them, and writing those as a token plus an
    /// invented offset would claim a relationship to the palette that is not there — a literal is the
    /// honest spelling until the design system grows a token for it.
    /// </remarks>
    internal static Color GetColor(string key, byte alpha = 0xFF)
    {
        var c = (Lookup(key) as SolidColorBrush ?? MissingBrush).Color;
        return Color.FromArgb(alpha, c.R, c.G, c.B);
    }

    /// <summary>
    /// Null rather than a fallback: a control with no style is still usable, and WinUI takes null to
    /// mean "leave the default alone".
    /// </summary>
    internal static Style? GetStyle(string key) => Lookup(key) as Style;

    private static object? Lookup(string key)
    {
        // Application.Current is null in the XAML designer and after shutdown begins; both call paths
        // that reach here can run in those windows.
        var resources = Application.Current?.Resources;
        if (resources is null) return null;

        return resources.TryGetValue(key, out var value) ? value : null;
    }
}
