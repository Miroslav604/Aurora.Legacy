namespace Aurora.Show;

// Starting points for the Strobe effect's live profile picker. Speed and Duration are starting
// guesses — no hardware measurement yet — retunable the same way as everything else in this
// catalog. See Specs.Reference/Fixtures/Betopper-LPC1218-Extraction.md §4 for the hardware CH8 behaves.

internal static class StrobeProfiles
{
    internal static readonly StrobeProfile SlowWhite = new()
    {
        Name         = "SlowWhite",
        DisplayName  = "Slow White",
        Description  = "Slow white flash, force-activated on every wash.",
        Speed        = 0.3f,
        Duration     = 1.5f,
        Color        = StrobeColorTreatment.White,
    };

    internal static readonly StrobeProfile FastWhite = new()
    {
        Name         = "FastWhite",
        DisplayName  = "Fast White",
        Description  = "Fast white flash, force-activated on every wash.",
        Speed        = 0.9f,
        Duration     = 1.0f,
        Color        = StrobeColorTreatment.White,
    };

    internal static readonly StrobeProfile ColorPulse = new()
    {
        Name         = "ColorPulse",
        DisplayName  = "Color Pulse",
        Description  = "Strobes whatever color is already on the washes; invisible if they are dark.",
        Speed        = 0.5f,
        Duration     = 1.5f,
        Color        = StrobeColorTreatment.CurrentColor,
    };

    internal static readonly IReadOnlyList<StrobeProfile> All =
    [
        SlowWhite,
        FastWhite,
        ColorPulse,
    ];
}
