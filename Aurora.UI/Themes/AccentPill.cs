using Windows.UI;

namespace Aurora.UI.Themes;

/// <summary>
/// Idle / hover / active track colours for an accent-driven toggle — currently just Live's
/// UV/Strobe/Laser switches. One function so hover and active mean the same thing on all three,
/// rather than each button inventing its own curve.
/// </summary>
/// <remarks>
/// Idle values sit one clear step above <c>AuroraBrush.Surface</c> (<c>#0A0E14</c>, the card these
/// tracks render on) rather than one step above <c>AuroraBrush.Chassis</c> — the first version used
/// <c>#111820</c>, a ~10-unit difference from the card colour that was invisible on screen once the
/// toggle stopped having a text label to anchor it. Active values are Solar Gold at 0x30 / 0x90,
/// the same two numbers the original flat ON/OFF pill used, so switching shape did not also change
/// how "on" reads.
/// </remarks>
internal static class AccentPill
{
    private static readonly Color IdleBackground = Color.FromArgb(0xFF, 0x1A, 0x1E, 0x24);
    private static readonly Color IdleBorder      = Color.FromArgb(0xFF, 0x26, 0x2C, 0x34);

    internal static Color Background(Color accent, bool active, bool hovering) => active
        ? Tint(accent, 0x30)
        : hovering
            ? Tint(accent, 0x18)
            : IdleBackground;

    internal static Color Border(Color accent, bool active, bool hovering) => active
        ? Tint(accent, 0x90)
        : hovering
            ? Tint(accent, 0x50)
            : IdleBorder;

    private static Color Tint(Color accent, byte alpha) => Color.FromArgb(alpha, accent.R, accent.G, accent.B);
}
