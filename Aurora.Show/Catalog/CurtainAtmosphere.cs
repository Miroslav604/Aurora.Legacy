namespace Aurora.Show;

/// <summary>
/// Sunset #2 — Curtain Atmosphere (S5b): an experimental Character, not a catalogue Vibe. The brief: <i>a calm, immersive curtain-and-wall composition that
/// develops through gradients, gentle spatial movement, coordinated colour relationships and occasional breathing.</i> One field of light across WL, the
/// Pixel Bar and WR; the bar is a real contributor to the room, not an accent.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only WL, WR and the Pixel Bar.</b> Home's Stage lights those three and nothing else, and the Character executes Stage, so on any Vibe every other
/// fixture goes dark once the handover blend completes. All eight bar zones are used.
/// </para>
/// <para>
/// <b>The bridge.</b> WL wears Primary and WR wears Secondary (weights of 1, so there is no roll), and the bar's Base is a static Primary → Secondary gradient:
/// the bar always shows a ramp between the two walls' actual colours. Every composition keeps this same Base, so nothing the gestures do changes the Base,
/// and a gesture fading to presence 0 leaves exactly the curtain (MotionCue does not smooth a Base change; there is none to smooth). The gestures lay over it
/// with the <c>Floor</c> background — walls dip to their floor and the bar to its base, never to black — so the Dark-background cut does not occur.
/// </para>
/// <para>
/// <b>Three kinds of composition change.</b> Motion-only (<i>tide</i>, both directions, which share Home's looks); Color (<i>answer</i> contrasting,
/// <i>gather</i> a curated family); Stage (<i>breath</i>, WR opposing WL). The Color and Stage ones need a look change, so they wait for it, and may return only
/// to Home, which restores Home's looks. Colour is otherwise the Vibe's: Home inherits it.
/// </para>
/// <para>
/// <b>Provisional.</b> The bands (walls 0.18–0.32; bar 0.50–0.70, higher than the catalogue's 0.32 because a faint bar is not what the room asked for), the
/// breath depths, cycle lengths and step times are starting points for the room, built only from existing profile capabilities. The path's orientation
/// (bar zone 0 nearest WL) is the repository's provisional assumption (<c>PathPresets</c>).
/// </para>
/// </remarks>
internal static class CurtainAtmosphere
{
    private const string Bar = "Pixel Bar";

    // ── Stage ────────────────────────────────────────────────────────────

    // ColorWeights.Primary defaults to 1, so a wall that should wear Secondary must say Primary = 0 as well.
    private static StageFixtureRules Lit(float min, float max, ColorWeights weights, bool opposesWL = false) => new()
    {
        Enabled      = true,
        MinIntensity = min,
        MaxIntensity = max,
        Ceiling      = max,
        Behavior     = StageIntensityBehavior.Random,
        ColorWeights = weights,
        Coordination    = opposesWL ? StageCoordination.Opposing : StageCoordination.Independent,
        CoordinatesWith = opposesWL ? "WL" : null,
    };

    private static StageProfile Field(string name, string display, string description, bool opposing) => new()
    {
        Name = name, DisplayName = display, Description = description,
        Fixtures = new Dictionary<string, StageFixtureRules>
        {
            ["WL"] = Lit(0.18f, 0.32f, new ColorWeights { Primary = 1f }),
            ["WR"] = Lit(0.18f, 0.32f, new ColorWeights { Primary = 0f, Secondary = 1f }, opposesWL: opposing),
            [Bar]  = Lit(0.50f, 0.70f, new ColorWeights { Primary = 1f }),
        },
    };

    internal static readonly StageProfile HomeStage = Field("CurtainAtmosphere.Home", "Curtain Atmosphere · Home",
        "WL Primary, WR Secondary and the Pixel Bar between them; walls 0.18–0.32, bar 0.50–0.70. Everything else dark.", opposing: false);

    internal static readonly StageProfile OpposingStage = Field("CurtainAtmosphere.Opposing", "Curtain Atmosphere · Opposing",
        "Home's Stage with WR opposing WL. Same fixtures, same ceilings.", opposing: true);

    // ── Motion ───────────────────────────────────────────────────────────

    /// <summary>
    /// The curtain: a static Primary → Secondary ramp over all eight zones, matching what WL and WR wear. The same in every composition. Blended in RGB, not HSV:
    /// an HSV ramp between two exactly opposite hues (a Complementary palette) has no shortest way round and flips between two paths from frame to frame, which
    /// the simulation caught as a 0.25 step in the middle zones. RGB is stable for any pair of colours (its midpoint is simply paler).
    /// </summary>
    private static readonly PixelBarSettings Curtain = new()
    {
        Base = new PixelBarBase { Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary, Blend = PixelBarBlend.Rgb, SpreadZones = 8f, Level = 1f },
    };

    private static IntensityModulation Breath(IReadOnlyList<string> names, float cycleSeconds, float depth) => new()
    {
        Kind = ModulationKind.Oscillate, Depth = depth, Timing = MotionTimingMode.Timer, CycleSeconds = cycleSeconds, FixtureNames = names,
    };

    private static MotionProfile Profile(string name, string display, string description) => new()
    {
        Name = name, DisplayName = display, Description = description, PixelBar = Curtain,
    };

    internal static readonly MotionProfile HomeField = Profile("CurtainAtmosphere.HomeField", "Curtain Atmosphere · Curtain field",
        "The curtain gradient between the walls; each wall breathes on its own slow cycle (17 s and 23 s).") with
    {
        Modulation = [Breath(["WL"], 17f, 0.25f), Breath(["WR"], 23f, 0.25f)],
    };

    private static PathChoreographySettings Tide(ProgressionMode direction) => new()
    {
        Path = PathPresets.ExtendedCurtain, Gesture = PathGesture.Wave, Direction = direction, Wrap = true,
        Width = 3, Tail = 4, Motion = PixelBarMotion.Smooth,
        Timing = MotionTimingMode.Timer, StepSeconds = 1.4f,
        ColourMode = PathColourMode.Gradient, ColourA = PaletteRole.Accent, ColourB = PaletteRole.Primary, ColourRate = 0.3f,
        Background = PathBackground.Floor, ColourBlend = PixelBarBlend.Rgb,
    };

    internal static readonly MotionProfile TideRight = Profile("CurtainAtmosphere.TideRight", "Curtain Atmosphere · Tide (WL → WR)",
        "A soft wave of light travels WL → the bar → WR, slowly (1.4 s a node), over the curtain.") with { PathChoreography = Tide(ProgressionMode.Forward) };

    internal static readonly MotionProfile TideLeft = Profile("CurtainAtmosphere.TideLeft", "Curtain Atmosphere · Tide (WR → WL)",
        "The same wave travelling the other way.") with { PathChoreography = Tide(ProgressionMode.Reverse) };

    internal static readonly MotionProfile Gather = Profile("CurtainAtmosphere.Gather", "Curtain Atmosphere · Gather",
        "Light on the bar converges toward its centre and releases back out (Converge, ping-pong), over the curtain; the walls keep their own breathing.") with
    {
        Modulation = HomeField.Modulation,
        PathChoreography = new PathChoreographySettings
        {
            Path = PathPresets.Curtain, Gesture = PathGesture.Converge, Direction = ProgressionMode.PingPong, Wrap = false,
            Width = 1, Tail = 2, Motion = PixelBarMotion.Smooth,
            Timing = MotionTimingMode.Timer, StepSeconds = 1.0f,
            ColourMode = PathColourMode.Gradient, ColourA = PaletteRole.Accent, ColourB = PaletteRole.Primary, ColourRate = 0f,
            Background = PathBackground.Floor, ColourBlend = PixelBarBlend.Rgb,
        },
    };

    internal static readonly MotionProfile Answer = Profile("CurtainAtmosphere.Answer", "Curtain Atmosphere · Answer",
        "Call and response across WL → the bar → WR: emphasis passes from one side to the other and back. Meaningful against contrasting colours.") with
    {
        PathChoreography = new PathChoreographySettings
        {
            Path = PathPresets.ExtendedCurtain, Gesture = PathGesture.CallResponse, ResponseOrder = CallResponseOrder.Alternating, ResponseDelay = 1,
            CallRole = PaletteRole.Primary, ResponseRole = PaletteRole.Secondary, ResponseLevel = 0.85f,
            Wrap = false, Width = 2, Tail = 1, Motion = PixelBarMotion.Smooth,
            Timing = MotionTimingMode.Timer, StepSeconds = 1.3f,
            Background = PathBackground.Floor, ColourBlend = PixelBarBlend.Rgb,
        },
    };

    internal static readonly MotionProfile Breathe = Profile("CurtainAtmosphere.Breathe", "Curtain Atmosphere · Breath",
        "The bar swells slowly (21 s) while the walls breathe together (16 s); with Stage's Opposing look, WR breathes against WL.") with
    {
        Modulation = [Breath([Bar], 21f, 0.30f), Breath(["WL", "WR"], 16f, 0.30f)],
    };

    // ── The Character ────────────────────────────────────────────────────

    private static Composition Comp(string id, string description, MotionProfile motion, float dwellMin, float dwellMax, float weight, float entry, float exit,
                                    ColorProfile? color = null, StageProfile? stage = null, IReadOnlyList<string>? successors = null) => new()
    {
        Id = id, Description = description, Motion = motion, Color = color, Stage = stage,
        Dwell = new DwellRange { MinSeconds = dwellMin, MaxSeconds = dwellMax }, Weight = weight,
        EntrySeconds = entry, ExitSeconds = exit, Successors = successors,
    };

    internal static readonly Character Character = new()
    {
        Name        = "Curtain Atmosphere",
        Description = "A calm, immersive curtain-and-wall composition that develops through gradients, gentle spatial movement, coordinated colour relationships and occasional breathing. WL, the Pixel Bar and WR only.",
        Executes    = ConductorEngines.Motion | ConductorEngines.Stage | ConductorEngines.Color,

        Home = Comp("home", "Curtain field: the gradient between the walls, each wall breathing on its own.", HomeField, 90f, 180f, 1f, entry: 6f, exit: 6f, stage: HomeStage),

        Compositions =
        [
            // Motion only: they share Home's looks, so they can follow one another and never wait.
            Comp("tide-right", "Tide: a soft wave from WL across the curtain to WR.", TideRight, 60f, 110f, 0.8f, entry: 8f, exit: 8f),
            Comp("tide-left",  "Tide: the same wave from WR to WL.",                   TideLeft,  60f, 110f, 0.8f, entry: 8f, exit: 8f),

            // These change a look, so each may only be followed by Home (which restores Home's looks).
            Comp("gather", "Gather: light converges on the centre of the bar and releases, in a curated palette family.", Gather, 70f, 110f, 0.6f, entry: 8f, exit: 8f,
                 color: ColorProfiles.CuratedSerene, successors: ["home"]),
            Comp("answer", "Answer: emphasis passes between the walls through the bar, in coordinated contrasting colours.", Answer, 70f, 120f, 0.7f, entry: 8f, exit: 8f,
                 color: ColorProfiles.SlowSplitComplementary, successors: ["home"]),
            Comp("breath", "Breath: the bar swells while the walls breathe in antiphase.", Breathe, 70f, 120f, 0.6f, entry: 10f, exit: 10f,
                 stage: OpposingStage, successors: ["home"]),
        ],

        Preferences = new ConductorPreferences
        {
            RestMinSeconds = 4f, RestMaxSeconds = 9f,
            HomeWeightBoost = 1.0f, MaxAwayCompositions = 2,
            HistoryDepth = 4, RecencyPenalty = 0.6f,
            Alignment = MusicAlignment.FourBars, AlignmentGraceSeconds = 12f,
            // The scheduling policy of S5b, at its defaults: wait for a look's natural blend if it is within 30 s, otherwise ask for one controlled transition.
            NaturalWaitSeconds = 30f, LookWaitSeconds = 240f,
        },
    };
}
