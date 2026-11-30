namespace Aurora.Show;

/// <summary>
/// Sunset #1 — Wall Atmosphere (S5a): an experimental Character, not a catalogue Vibe. The brief, in one line: <i>a calm, welcoming atmosphere created by
/// two illuminated walls, with evolving colour relationships and occasional gentle intensity movement.</i>
/// </summary>
/// <remarks>
/// <para>
/// <b>Only WL and WR.</b> Its Home Stage lights those two and nothing else, and the Character executes Stage, so choosing it on any Vibe — however many
/// fixtures that Vibe lights — takes every other fixture dark once the handover blend completes. Colour is not touched: the palette stays the Vibe's,
/// which is the DJ's instruction; the Character does not derive colour from the word "Sunset".
/// </para>
/// <para>
/// <b>Provisional numbers.</b> The Stage band (0.18–0.32, ceiling 0.32), the dual-role colour weights and the incommensurate 17 s / 23 s breaths are taken
/// from the P0 fixed-profile control (<c>Aurora-Creative-Composition-P0-Results.md</c>) and are starting points for the room, not findings.
/// </para>
/// <para>
/// <b>Compositions.</b> <i>home</i> (gentle, independent breathing), <i>unison</i> (both walls breathe together), <i>dialogue-left</i> / <i>dialogue-right</i>
/// (one wall moves while the other stays near its level; the two mirror each other so successive visits lead from different walls) and <i>opposing</i> (the
/// one multi-engine composition: Stage changes the walls' relationship to Opposing, and Motion breathes both — so its gesture waits for that Stage look).
/// Everything but <i>opposing</i> keeps Home's Stage. These profiles are deliberately not in the catalogue's <c>All</c> lists, so no picker shows them.
/// </para>
/// </remarks>
internal static class WallAtmosphere
{
    private static readonly string[] Walls = ["WL", "WR"];

    // ── Stage ────────────────────────────────────────────────────────────

    private const float Floor = 0.18f, Ceil = 0.32f;

    private static StageFixtureRules Wall(bool left, bool opposing) => new()
    {
        Enabled      = true,
        MinIntensity = Floor,
        MaxIntensity = Ceil,
        Ceiling      = Ceil,
        Behavior     = StageIntensityBehavior.Random,
        // Two roles shared out the other way round on each wall, so the pair always reads as related but never identical.
        ColorWeights = left ? new ColorWeights { Primary = 0.65f, Secondary = 0.35f } : new ColorWeights { Primary = 0.35f, Secondary = 0.65f },
        Coordination    = !left && opposing ? StageCoordination.Opposing : StageCoordination.Independent,
        CoordinatesWith = !left && opposing ? "WL" : null,
    };

    /// <summary>Home's Stage: WL and WR, independent, in a low band. Every other fixture is absent from it, so dark.</summary>
    internal static readonly StageProfile HomeStage = new()
    {
        Name        = "WallAtmosphere.Home",
        DisplayName = "Wall Atmosphere · Home",
        Description = "WL and WR only, independent levels in a low band (0.18–0.32, ceiling 0.32), the two walls wearing the palette's roles the other way round.",
        Fixtures    = new Dictionary<string, StageFixtureRules> { ["WL"] = Wall(left: true, opposing: false), ["WR"] = Wall(left: false, opposing: false) },
    };

    /// <summary>The same two walls, WR now opposing WL: when one is up the other is down. Same fixtures, same ceilings.</summary>
    internal static readonly StageProfile OpposingStage = new()
    {
        Name        = "WallAtmosphere.Opposing",
        DisplayName = "Wall Atmosphere · Opposing",
        Description = "Home's Stage with WR opposing WL, so the walls' levels run in antiphase.",
        Fixtures    = new Dictionary<string, StageFixtureRules> { ["WL"] = Wall(left: true, opposing: true), ["WR"] = Wall(left: false, opposing: true) },
    };

    // ── Motion ───────────────────────────────────────────────────────────

    private static IntensityModulation Breath(IReadOnlyList<string> names, float cycleSeconds, float depth) => new()
    {
        Kind = ModulationKind.Oscillate, Depth = depth, Timing = MotionTimingMode.Timer, CycleSeconds = cycleSeconds, FixtureNames = names,
    };

    internal static readonly MotionProfile HomeBreath = new()
    {
        Name = "WallAtmosphere.HomeBreath", DisplayName = "Wall Atmosphere · Gentle breathing",
        Description = "Each wall breathes on its own slow cycle (17 s and 23 s), so the pair never lines up the same way twice.",
        Modulation  = [Breath(["WL"], 17f, 0.25f), Breath(["WR"], 23f, 0.25f)],
    };

    internal static readonly MotionProfile UnisonBreath = new()
    {
        Name = "WallAtmosphere.UnisonBreath", DisplayName = "Wall Atmosphere · Shared breathing",
        Description = "Both walls rise and fall together on one 20 s cycle.",
        Modulation  = [Breath(Walls, 20f, 0.22f)],
    };

    internal static readonly MotionProfile DialogueLeft = new()
    {
        Name = "WallAtmosphere.DialogueLeft", DisplayName = "Wall Atmosphere · Dialogue (left leads)",
        Description = "WL makes a slow, deeper swell on a 13 s cycle; WR holds its level.",
        Modulation  = [Breath(["WL"], 13f, 0.38f)],
    };

    internal static readonly MotionProfile DialogueRight = new()
    {
        Name = "WallAtmosphere.DialogueRight", DisplayName = "Wall Atmosphere · Dialogue (right leads)",
        Description = "WR makes a slow, deeper swell on a 15 s cycle; WL holds its level. The mirror of the left-leading dialogue, on a different cycle.",
        Modulation  = [Breath(["WR"], 15f, 0.38f)],
    };

    internal static readonly MotionProfile OpposingBreath = new()
    {
        Name = "WallAtmosphere.OpposingBreath", DisplayName = "Wall Atmosphere · Opposing breathing",
        Description = "One 16 s breath over both walls; Stage's Opposing relationship runs WR in antiphase. Meaningful only against the Opposing Stage look.",
        Modulation  = [Breath(Walls, 16f, 0.30f)],
    };

    // ── The Character ────────────────────────────────────────────────────

    private static Composition Comp(string id, string description, MotionProfile? motion, float dwellMin, float dwellMax, float weight,
                                    float entry, float exit, StageProfile? stage = null, IReadOnlyList<string>? successors = null) => new()
    {
        Id = id, Description = description, Motion = motion, Stage = stage,
        Dwell = new DwellRange { MinSeconds = dwellMin, MaxSeconds = dwellMax }, Weight = weight,
        EntrySeconds = entry, ExitSeconds = exit, Successors = successors,
    };

    internal static readonly Character Character = new()
    {
        Name        = "Wall Atmosphere",
        Description = "A calm, welcoming atmosphere created by two illuminated walls, with evolving colour relationships and occasional gentle intensity movement. WL and WR only.",
        Executes    = ConductorEngines.Motion | ConductorEngines.Stage,

        // Home is the longest-lived: the Character's recognisable self.
        Home = Comp("home", "Gentle atmosphere: two walls, independent slow breaths.", HomeBreath, dwellMin: 90f, dwellMax: 180f, weight: 1f, entry: 6f, exit: 6f, stage: HomeStage),

        Compositions =
        [
            Comp("unison",         "Shared breathing: both walls rise and fall together.", UnisonBreath,  60f,  120f, 1.0f, entry: 8f, exit: 8f),
            Comp("dialogue-left",  "Lead and follow: WL swells, WR holds.",                DialogueLeft,   60f,  100f, 0.7f, entry: 8f, exit: 8f),
            Comp("dialogue-right", "Lead and follow: WR swells, WL holds.",                DialogueRight,  60f,  100f, 0.7f, entry: 8f, exit: 8f),
            // The multi-engine one: Stage changes, Motion waits for it, and it always returns Home (which restores Home's Stage).
            Comp("opposing",       "Opposing atmosphere: the walls in antiphase.",         OpposingBreath, 90f,  150f, 0.6f, entry: 10f, exit: 10f, stage: OpposingStage, successors: ["home"]),
        ],

        Preferences = new ConductorPreferences
        {
            RestMinSeconds = 4f, RestMaxSeconds = 10f,
            HomeWeightBoost = 1.0f, MaxAwayCompositions = 2,
            HistoryDepth = 4, RecencyPenalty = 0.6f,
            // Move on at a phrase boundary when there is music; without it, after a short grace — the Character never waits on a beat that is not there.
            Alignment = MusicAlignment.FourBars, AlignmentGraceSeconds = 12f,
            LookWaitSeconds = 240f,
            // S5a's pacing, kept as the measured baseline: wait for the layer's own blend however far away it is. Curtain Atmosphere uses the default policy (S5b).
            NaturalWaitSeconds = 3600f,
        },
    };
}
