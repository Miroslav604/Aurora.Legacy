namespace Aurora.Show;

// Vanilla Stage catalog — the integration baseline for the 32-Vibe reset (see
// Specs.Reference/Planning/Aurora-Engine-Implementation-Plan.md and
// Specs.Reference/Planning/Aurora-Legacy-32-Vibe-Catalog-Record.md for what this replaced). A small,
// consistent set of per-fixture profiles exercising participation, independent intensity, and
// independent color-role weighting — not a creative catalog. Deliberately omits Spiders, Lasers
// and Haze: Spiders stay dark until Motion authors deliberate choreography (M4+), lasers and haze
// remain Effects/operator-controlled and are never Stage-governed.
internal static class StageProfiles
{
    internal static readonly StageProfile AllDark = new()
    {
        Name        = "AllDark",
        DisplayName = "All Dark",
        Description = "Nothing enabled. A deliberate blackout baseline, not an empty default.",
        Fixtures    = new Dictionary<string, StageFixtureRules>(),
    };

    internal static readonly StageProfile BackdropOnly = new()
    {
        Name        = "BackdropOnly",
        DisplayName = "Backdrop Only",
        Description = "WL and WR only, at a modest fixed band. Primary color.",
        Fixtures = new Dictionary<string, StageFixtureRules>
        {
            ["WL"] = new() { Enabled = true, MinIntensity = 0.30f, MaxIntensity = 0.40f, ColorWeights = new ColorWeights { Primary = 1f } },
            ["WR"] = new() { Enabled = true, MinIntensity = 0.30f, MaxIntensity = 0.40f, ColorWeights = new ColorWeights { Primary = 1f } },
        },
    };

    internal static readonly StageProfile BackdropDuet = new()
    {
        Name        = "BackdropDuet",
        DisplayName = "Backdrop Duet",
        Description = "WL and WR at a modest fixed band, independently colored — WL Primary, WR Secondary.",
        Fixtures = new Dictionary<string, StageFixtureRules>
        {
            ["WL"] = new() { Enabled = true, MinIntensity = 0.30f, MaxIntensity = 0.40f, ColorWeights = new ColorWeights { Primary = 1f } },
            ["WR"] = new() { Enabled = true, MinIntensity = 0.30f, MaxIntensity = 0.40f, ColorWeights = new ColorWeights { Secondary = 1f } },
        },
    };

    internal static readonly StageProfile BackdropAndSpot = new()
    {
        Name        = "BackdropAndSpot",
        DisplayName = "Backdrop & Spot",
        Description = "WL/WR at a gentle band plus Spot as a low accent.",
        Fixtures = new Dictionary<string, StageFixtureRules>
        {
            ["WL"]   = new() { Enabled = true, MinIntensity = 0.25f, MaxIntensity = 0.35f, ColorWeights = new ColorWeights { Primary = 1f } },
            ["WR"]   = new() { Enabled = true, MinIntensity = 0.25f, MaxIntensity = 0.35f, ColorWeights = new ColorWeights { Secondary = 1f } },
            ["Spot"] = new() { Enabled = true, MinIntensity = 0.10f, MaxIntensity = 0.15f, ColorWeights = new ColorWeights { Accent = 1f } },
        },
    };

    internal static readonly StageProfile AllWashesGentle = new()
    {
        Name        = "AllWashesGentle",
        DisplayName = "All Washes · Gentle",
        Description = "All six washes lit — WL/WR as the brighter backdrop, the four T-bar washes lower and Secondary.",
        Fixtures = new Dictionary<string, StageFixtureRules>
        {
            ["WL"] = new() { Enabled = true, MinIntensity = 0.20f, MaxIntensity = 0.30f, ColorWeights = new ColorWeights { Primary = 1f } },
            ["WR"] = new() { Enabled = true, MinIntensity = 0.20f, MaxIntensity = 0.30f, ColorWeights = new ColorWeights { Primary = 1f } },
            ["L1"] = new() { Enabled = true, MinIntensity = 0.10f, MaxIntensity = 0.15f, ColorWeights = new ColorWeights { Secondary = 1f } },
            ["L2"] = new() { Enabled = true, MinIntensity = 0.10f, MaxIntensity = 0.15f, ColorWeights = new ColorWeights { Secondary = 1f } },
            ["R1"] = new() { Enabled = true, MinIntensity = 0.10f, MaxIntensity = 0.15f, ColorWeights = new ColorWeights { Secondary = 1f } },
            ["R2"] = new() { Enabled = true, MinIntensity = 0.10f, MaxIntensity = 0.15f, ColorWeights = new ColorWeights { Secondary = 1f } },
        },
    };

    // ── Catalog V1 (experimental) ────────────────────────────────────────────────────────────────
    // Spatial composition is Stage's job: which surfaces are lit, how hard, and in which palette role.
    // Bands are deliberately low and provisional — the real rig has not yet seen the Pixel Bar, and
    // "a few fixtures at high output overpower the room" (Specs.Reference/05-Rig.md). Fixed bands sit at their
    // midpoint; Random bands re-roll every look and are what gives ambient Vibes their autonomous variation.
    // Spiders and the Pixel Bar are named here only by the Vibes that mean them; UV, strobe, haze and the
    // lasers are never Stage-governed. Spider C is retired and never named.

    private const string Bar = "Pixel Bar";

    private static readonly string[] Washes   = ["WL", "L1", "L2", "R1", "R2", "WR"];
    private static readonly string[] Backdrop = ["WL", "WR"];
    private static readonly string[] TBar     = ["L1", "L2", "R1", "R2"];
    private static readonly string[] Spiders  = ["Spider L", "Spider R"];

    private static StageFixtureRules Lit(float min, float max, float primary = 0f, float secondary = 0f, float accent = 0f,
        bool random = false, IReadOnlyList<PaletteRole>? lenses = null) => new()
    {
        Enabled      = true,
        MinIntensity = min,
        MaxIntensity = max,
        Behavior     = random ? StageIntensityBehavior.Random : StageIntensityBehavior.Fixed,
        ColorWeights = new ColorWeights { Primary = primary, Secondary = secondary, Accent = accent },
        LensRoles    = lenses,
    };

    private static StageFixtureRules Against(StageFixtureRules rules, string partner) =>
        rules with { Coordination = StageCoordination.Opposing, CoordinatesWith = partner };

    private static StageProfile Compose(string name, string displayName, string description,
        (string Fixture, StageFixtureRules Rules)[] fixtures) => new()
    {
        Name        = name,
        DisplayName = displayName,
        Description = description,
        Fixtures    = fixtures.ToDictionary(f => f.Fixture, f => f.Rules),
    };

    private static (string Fixture, StageFixtureRules Rules)[] Each(IEnumerable<string> names, StageFixtureRules rules) =>
        [.. names.Select(n => (n, rules))];

    // ── Sunset ──

    internal static readonly StageProfile ImmersiveWash = Compose("ImmersiveWash", "Immersive Wash",
        "Pick for a broad, cohesive glow: all six washes and the bar in one neighbouring colour family, low and re-rolled each look.",
        [.. Each(Backdrop, Lit(0.20f, 0.32f, primary: 1f, random: true)),
         .. Each(TBar,     Lit(0.14f, 0.24f, primary: 0.6f, secondary: 0.4f, random: true)),
         (Bar,             Lit(0.15f, 0.25f, primary: 1f, random: true))]);

    internal static readonly StageProfile RegionContrast = Compose("RegionContrast", "Region Contrast",
        "Pick for three distinct colour regions: backdrop Primary, left T-bar Secondary, right T-bar Accent, bar Primary.",
        [.. Each(Backdrop, Lit(0.26f, 0.26f, primary: 1f)),
         ("L1", Lit(0.26f, 0.26f, secondary: 1f)), ("L2", Lit(0.26f, 0.26f, secondary: 1f)),
         ("R1", Lit(0.26f, 0.26f, accent: 1f)),    ("R2", Lit(0.26f, 0.26f, accent: 1f)),
         (Bar,  Lit(0.22f, 0.22f, primary: 1f))]);

    internal static readonly StageProfile CurtainField = Compose("CurtainField", "Curtain Field",
        "Pick for a curtain-only colour field: WL Primary, WR Secondary and the bar carrying the gradient between them.",
        [("WL", Lit(0.34f, 0.34f, primary: 1f)), ("WR", Lit(0.34f, 0.34f, secondary: 1f)),
         (Bar,  Lit(0.32f, 0.32f, primary: 1f))]);

    internal static readonly StageProfile LightIslands = Compose("LightIslands", "Light Islands",
        "Pick for pools of light in darkness: all six washes enabled for Motion to light two at a time.",
        Each(Washes, Lit(0.36f, 0.44f, primary: 1f, random: true)));

    internal static readonly StageProfile BreathingRoom = Compose("BreathingRoom", "Breathing Room",
        "Pick for a room that breathes: backdrop washes in antiphase with the T-bars, bar following the backdrop. Wide bands so a slow oscillation has room to swing; the T-bars sit lower because their Secondary role is paler, and so brighter, than the Primary the backdrop wears.",
        [("WL", Lit(0.12f, 0.40f, primary: 1f)), ("WR", Lit(0.12f, 0.40f, primary: 1f)),
         ("L1", Against(Lit(0.08f, 0.28f, secondary: 1f), "WL")), ("L2", Against(Lit(0.08f, 0.28f, secondary: 1f), "WL")),
         ("R1", Against(Lit(0.08f, 0.28f, secondary: 1f), "WR")), ("R2", Against(Lit(0.08f, 0.28f, secondary: 1f), "WR")),
         (Bar,  Lit(0.12f, 0.36f, primary: 1f))]);

    internal static readonly StageProfile CurtainOnly = Compose("CurtainOnly", "Curtain Only",
        "Pick for a curtain-dominant room with nothing around it: the bar is the only fixture that lights the curtain, so it leads; WL/WR (side-wall uplights) only keep the walls from going black. One colour, T-bars dark.",
        [.. Each(Backdrop, Lit(0.14f, 0.14f, primary: 1f)),
         (Bar, Lit(0.42f, 0.42f, primary: 1f))]);

    internal static readonly StageProfile DanceFloorGlow = Compose("DanceFloorGlow", "Dance Floor Glow",
        "Pick to emphasise the dance area with the Spot (aimed at the mirror ball) as the focal point: Spot well up with room to swell, T-bars a soft support, backdrop receding.",
        [.. Each(TBar, Lit(0.10f, 0.26f, primary: 1f)),
         ("Spot", Lit(0.40f, 0.70f, accent: 1f)),
         .. Each(Backdrop, Lit(0.06f, 0.06f, secondary: 1f))]);

    internal static readonly StageProfile UndercurrentRoom = Compose("UndercurrentRoom", "Undercurrent Room",
        "Pick for a calm room with a swing in the T-bars for loudness to move: backdrop steady, T-bars wide, bar low.",
        [.. Each(Backdrop, Lit(0.26f, 0.26f, primary: 1f)),
         .. Each(TBar, Lit(0.12f, 0.34f, secondary: 0.7f, accent: 0.3f)),
         (Bar, Lit(0.22f, 0.22f, primary: 1f))]);

    // ── Moonlight ──

    internal static readonly StageProfile MirrorBallRoom = Compose("MirrorBallRoom", "Mirror Ball Room",
        "Pick when the Spot is aimed at the mirror ball and should dominate: Spot up, backdrop and outer T-bars faint, bar a modest base for sparkle.",
        [("Spot", Lit(0.55f, 0.70f, accent: 1f, random: true)),
         .. Each(Backdrop, Lit(0.10f, 0.16f, primary: 1f)),
         ("L1", Lit(0.08f, 0.14f, secondary: 1f)), ("R2", Lit(0.08f, 0.14f, secondary: 1f)),
         (Bar, Lit(0.35f, 0.35f, primary: 1f))]);

    internal static readonly StageProfile GrooveSway = Compose("GrooveSway", "Groove Sway",
        "Pick for a six-wash room at mid level that a smooth wave can travel across, bar as a gentle floor.",
        [.. Each(Washes, Lit(0.18f, 0.40f, primary: 0.5f, secondary: 0.5f)),
         (Bar, Lit(0.24f, 0.24f, primary: 1f))]);

    internal static readonly StageProfile SideBySide = Compose("SideBySide", "Side By Side",
        "Pick for left/right exchange: six washes and the bar at a clear mid level, colours dealt by Motion.",
        [.. Each(Washes, Lit(0.32f, 0.44f, primary: 1f)),
         (Bar, Lit(0.30f, 0.30f, primary: 1f))]);

    internal static readonly StageProfile CurtainFlow = Compose("CurtainFlow", "Curtain Flow",
        "Pick for colour moving across the curtain: WL Primary against WR Secondary in antiphase, bar carrying a travelling gradient.",
        [("WL", Lit(0.15f, 0.42f, primary: 1f)), ("WR", Against(Lit(0.15f, 0.42f, secondary: 1f), "WL")),
         (Bar,  Lit(0.34f, 0.34f, primary: 1f))]);

    internal static readonly StageProfile UnisonRoom = Compose("UnisonRoom", "Unison Room",
        "Pick for every group hitting together: washes, Spot, bar and both Spiders with room to swing on the beat.",
        [.. Each(Washes, Lit(0.20f, 0.50f, primary: 0.5f, secondary: 0.5f)),
         ("Spot", Lit(0.25f, 0.45f, accent: 1f)),
         (Bar,   Lit(0.25f, 0.45f, primary: 1f)),
         .. Each(Spiders, Lit(0.20f, 0.35f, lenses: LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Accent)))]);

    internal static readonly StageProfile BeamRoom = Compose("BeamRoom", "Beam Room",
        "Pick when the Spiders lead: both Spiders mid-level with a faint backdrop for the beams to cross.",
        [.. Each(Spiders, Lit(0.38f, 0.52f, lenses: LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Accent))),
         .. Each(Backdrop, Lit(0.10f, 0.16f, secondary: 1f))]);

    internal static readonly StageProfile DiscoFullRoom = Compose("DiscoFullRoom", "Disco Full Room",
        "Pick for a festive room: six washes in mixed roles, Spot up for the ball, both Spiders and the bar lit.",
        [.. Each(Washes, Lit(0.28f, 0.44f, primary: 0.4f, secondary: 0.3f, accent: 0.3f, random: true)),
         ("Spot", Lit(0.50f, 0.65f, accent: 1f)),
         (Bar,   Lit(0.35f, 0.50f, primary: 1f)),
         .. Each(Spiders, Lit(0.30f, 0.45f, lenses: LensRoles.ForArms(PaletteRole.Secondary, PaletteRole.Accent)))]);

    internal static readonly StageProfile ClubLayers = Compose("ClubLayers", "Club Layers",
        "Pick for several layers moving at different speeds: backdrop, T-bars, Spiders and bar each lit independently.",
        [.. Each(Backdrop, Lit(0.15f, 0.40f, secondary: 1f)),
         .. Each(TBar,     Lit(0.18f, 0.40f, primary: 1f)),
         .. Each(Spiders,  Lit(0.25f, 0.40f, lenses: LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Accent))),
         (Bar, Lit(0.24f, 0.30f, accent: 1f))]);

    // ── Starbound ──

    internal static readonly StageProfile MachineRoom = Compose("MachineRoom", "Machine Room",
        "Pick for the whole rig on one pulse: washes with room to swing, Spot, bar and both Spiders at peak-night levels.",
        [.. Each(Washes, Lit(0.12f, 0.42f, primary: 0.4f, secondary: 0.3f, accent: 0.3f)),
         ("Spot", Lit(0.20f, 0.40f, accent: 1f)),
         (Bar,   Lit(0.35f, 0.50f, accent: 1f)),
         .. Each(Spiders, Lit(0.40f, 0.55f, lenses: LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Accent)))]);

    internal static readonly StageProfile ChaseRoom = Compose("ChaseRoom", "Chase Room",
        "Pick for a line of light running through the room: six washes, bar and Spiders lit for Motion to chase through.",
        [.. Each(Washes, Lit(0.30f, 0.48f, primary: 1f)),
         (Bar, Lit(0.40f, 0.55f, primary: 1f)),
         .. Each(Spiders, Lit(0.38f, 0.52f, lenses: LensRoles.ForArms(PaletteRole.Secondary, PaletteRole.Accent)))]);

    internal static readonly StageProfile BeamHall = Compose("BeamHall", "Beam Hall",
        "Pick for expansive Spider beams in an otherwise dark room: Spiders high, backdrop barely there.",
        [.. Each(Spiders, Lit(0.60f, 0.80f, lenses:
            [PaletteRole.Primary, PaletteRole.Primary, PaletteRole.Secondary, PaletteRole.Secondary,
             PaletteRole.Accent,  PaletteRole.Accent,  PaletteRole.Primary,   PaletteRole.Secondary])),
         .. Each(Backdrop, Lit(0.08f, 0.12f, accent: 1f))]);

    internal static readonly StageProfile ExplosionRoom = Compose("ExplosionRoom", "Explosion Room",
        "Pick for colour contrast re-rolled every look: every wash picks its own role across a wide band, Spot, bar and Spiders lit.",
        [.. Each(Washes, Lit(0.10f, 0.45f, primary: 1f, secondary: 1f, accent: 1f, random: true)),
         ("Spot", Lit(0.30f, 0.50f, accent: 1f)),
         (Bar,   Lit(0.25f, 0.45f, primary: 1f, secondary: 1f, accent: 1f, random: true)),
         .. Each(Spiders, Lit(0.30f, 0.45f, lenses: LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Secondary)))]);

    internal static readonly StageProfile SymphonyStage = Compose("SymphonyStage", "Symphony Stage",
        "Pick when generative Spider choreography leads: Spiders high, faint backdrop, a low bar.",
        [.. Each(Spiders, Lit(0.55f, 0.80f, primary: 1f)),
         .. Each(Backdrop, Lit(0.10f, 0.14f, primary: 1f)),
         (Bar, Lit(0.20f, 0.30f, secondary: 1f))]);

    internal static readonly StageProfile LaserNight = Compose("LaserNight", "Laser Night",
        "Pick for a dark room under laser geometry: the backdrop washes barely lit so the beams read against the curtain, everything else dark.",
        Each(Backdrop, Lit(0.05f, 0.08f, primary: 1f)));

    internal static readonly StageProfile BarStorm = Compose("BarStorm", "Bar Storm",
        "Pick when the Pixel Bar leads: bar up, backdrop and outer T-bars a faint frame around it.",
        [(Bar, Lit(0.45f, 0.65f, primary: 1f)),
         .. Each(Backdrop, Lit(0.10f, 0.16f, secondary: 1f)),
         ("L1", Lit(0.08f, 0.14f, accent: 1f)), ("R2", Lit(0.08f, 0.14f, accent: 1f))]);

    internal static readonly StageProfile DarkHits = Compose("DarkHits", "Dark Hits",
        "Pick for darkness struck by hits: six washes, bar and both Spiders with a floor at zero so a decaying kick falls to black.",
        [.. Each(Washes, Lit(0.00f, 0.50f, primary: 0.4f, accent: 0.6f)),
         (Bar, Lit(0.00f, 0.45f, accent: 1f)),
         .. Each(Spiders, Lit(0.00f, 0.50f, lenses: LensRoles.ForArms(PaletteRole.Accent, PaletteRole.Primary)))]);

    // ── Afterglow ──

    internal static readonly StageProfile SparseStrike = Compose("SparseStrike", "Sparse Strike",
        "Pick for sparse high contrast: only the Spiders and the bar lit, a hint of backdrop for reference.",
        [.. Each(Spiders, Lit(0.50f, 0.70f, lenses: LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Accent))),
         (Bar, Lit(0.45f, 0.55f, accent: 1f)),
         .. Each(Backdrop, Lit(0.05f, 0.08f, secondary: 1f))]);

    internal static readonly StageProfile FestiveRoom = Compose("FestiveRoom", "Festive Room",
        "Pick for communal dancing: all six washes comfortably up, Spot and bar lit, Spiders gentle. No dark floor.",
        [.. Each(Washes, Lit(0.32f, 0.46f, primary: 0.5f, secondary: 0.3f, accent: 0.2f, random: true)),
         ("Spot", Lit(0.25f, 0.35f, accent: 1f)),
         (Bar,   Lit(0.32f, 0.42f, primary: 1f)),
         .. Each(Spiders, Lit(0.22f, 0.32f, lenses: LensRoles.ForArms(PaletteRole.Secondary, PaletteRole.Accent)))]);

    internal static readonly StageProfile BallAndShadow = Compose("BallAndShadow", "Ball And Shadow",
        "Pick for a relaxed mirror ball: Spot carrying the room, backdrop and inner T-bars barely tinting it.",
        [("Spot", Lit(0.38f, 0.52f, accent: 1f)),
         .. Each(Backdrop, Lit(0.07f, 0.12f, primary: 1f)),
         ("L2", Lit(0.05f, 0.09f, secondary: 1f)), ("R1", Lit(0.05f, 0.09f, secondary: 1f))]);

    internal static readonly StageProfile LandingWashes = Compose("LandingWashes", "Landing Washes",
        "Pick for a room being turned down in order: six washes at a modest level for Motion to fill and empty slowly.",
        Each(Washes, Lit(0.20f, 0.34f, primary: 0.6f, secondary: 0.4f, random: true)));

    internal static readonly StageProfile EchoRoom = Compose("EchoRoom", "Echo Room",
        "Pick for a soft heartbeat: T-bars and Spot with room to swing, backdrop and bar steady and low.",
        [.. Each(TBar, Lit(0.12f, 0.34f, primary: 0.4f, secondary: 0.6f)),
         ("Spot", Lit(0.20f, 0.35f, accent: 1f)),
         .. Each(Backdrop, Lit(0.12f, 0.12f, primary: 1f)),
         (Bar, Lit(0.18f, 0.18f, primary: 1f))]);

    internal static readonly StageProfile DriftStage = Compose("DriftStage", "Drift Stage",
        "Pick for sparse, deliberate movement: a calm backdrop and both Spiders low, nothing else.",
        [.. Each(Backdrop, Lit(0.15f, 0.15f, primary: 1f)),
         .. Each(Spiders, Lit(0.30f, 0.42f, lenses: LensRoles.Uniform(PaletteRole.Accent)))]);

    internal static readonly StageProfile ConversationRoom = Compose("ConversationRoom", "Conversation Room",
        "Pick for comfortable, stable light: six washes at an even, readable level, Spot and bar barely there.",
        [.. Each(Washes, Lit(0.34f, 0.34f, primary: 0.7f, secondary: 0.3f)),
         ("Spot", Lit(0.12f, 0.12f, primary: 1f)),
         (Bar,   Lit(0.24f, 0.24f, primary: 1f))]);

    internal static readonly StageProfile BlackRoom = Compose("BlackRoom", "Black Room",
        "Pick to let the room go black while keeping every UV-capable fixture awake: all six washes and the bar enabled (the palette is black), nothing else lit. Not Blackout.",
        [.. Each(Washes, Lit(0.50f, 0.50f, primary: 1f)),
         (Bar, Lit(0.50f, 0.50f, primary: 1f))]);

    internal static readonly IReadOnlyList<StageProfile> All =
    [
        AllDark,
        BackdropOnly,
        BackdropDuet,
        BackdropAndSpot,
        AllWashesGentle,
        ImmersiveWash,
        RegionContrast,
        CurtainField,
        LightIslands,
        BreathingRoom,
        CurtainOnly,
        DanceFloorGlow,
        UndercurrentRoom,
        MirrorBallRoom,
        GrooveSway,
        SideBySide,
        CurtainFlow,
        UnisonRoom,
        BeamRoom,
        DiscoFullRoom,
        ClubLayers,
        MachineRoom,
        ChaseRoom,
        BeamHall,
        ExplosionRoom,
        SymphonyStage,
        LaserNight,
        BarStorm,
        DarkHits,
        SparseStrike,
        FestiveRoom,
        BallAndShadow,
        LandingWashes,
        EchoRoom,
        DriftStage,
        ConversationRoom,
        BlackRoom,
    ];
}
