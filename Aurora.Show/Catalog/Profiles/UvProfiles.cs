namespace Aurora.Show;

// Three starting points for the UV effect's live profile picker. Intensity is a starting guess —
// no hardware measurement yet — retunable the same way as everything else in this catalog.

internal static class UvProfiles
{
    internal static readonly UvProfile BackdropGlow = new()
    {
        Name         = "BackdropGlow",
        DisplayName  = "Backdrop Glow",
        Description  = "UV on WL/WR only.",
        FixtureNames = ["WL", "WR"],
        Intensity    = 0.5f,
    };

    internal static readonly UvProfile TBarGlow = new()
    {
        Name         = "TBarGlow",
        DisplayName  = "T-Bar Glow",
        Description  = "UV on L1/L2/R1/R2 only.",
        FixtureNames = ["L1", "L2", "R1", "R2"],
        Intensity    = 0.5f,
    };

    internal static readonly UvProfile WashesGlow = new()
    {
        Name         = "WashesGlow",
        DisplayName  = "Washes Glow",
        Description  = "UV across every wash.",
        FixtureNames = ["WL", "WR", "L1", "L2", "R1", "R2"],
        Intensity    = 0.5f,
    };

    internal static readonly UvProfile PixelBarUv = new()
    {
        Name         = "PixelBarUv",
        DisplayName  = "Pixel Bar UV",
        Description  = "Pixel Bar only, UV Only enabled — illuminates the curtains with blacklight.",
        FixtureNames = ["Pixel Bar"],
        UvOnlyNames  = ["Pixel Bar"],
        Intensity    = 0.5f,
    };

    internal static readonly UvProfile FullRoom = new()
    {
        Name                 = "FullRoom",
        DisplayName          = "Full Room UV",
        Description          = "All six washes and the Pixel Bar, UV Only enabled; Spot and Spiders go dark.",
        FixtureNames         = ["WL", "WR", "L1", "L2", "R1", "R2", "Pixel Bar"],
        UvOnlyNames          = ["WL", "WR", "L1", "L2", "R1", "R2", "Pixel Bar"],
        Intensity            = 0.5f,
        DarkenSpotAndSpiders = true,
    };

    internal static readonly IReadOnlyList<UvProfile> All =
    [
        BackdropGlow,
        TBarGlow,
        WashesGlow,
        PixelBarUv,
        FullRoom,
    ];
}
