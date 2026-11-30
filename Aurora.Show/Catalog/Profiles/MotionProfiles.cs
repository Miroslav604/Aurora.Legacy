namespace Aurora.Show;

// One profile — the catalog baseline, and it moves nothing. The chase, sweep and pulsation
// settings that used to live here were tuned against no rig: chase runner sizes and step
// rates against a guess at how the six washes read as a row, spider sweep ranges against a
// guess at throw and glare, pulsation floors against a guess at how much level movement is
// visible before it looks nervous. Rebuild them one at a time with the fixtures moving.
//
// Note this leaves MotionEngine's chase, sweep and intensity-modulation paths unreachable from
// the Vibe catalog. They are still covered by tests, which build their own profiles.

internal static class MotionProfiles
{
    internal static readonly MotionProfile AllOff = new()
    {
        Name        = "AllOff",
        DisplayName = "All Off",
        Description = "Pick when the look should sit still and fixtures hold their Stage-assigned colour. Static — no chase, sweep or pulsation.",
    };

    // The one music-reactive modulation the catalog uses: every Stage-lit fixture breathes with the
    // room's overall loudness, inside Stage's Min–Max band and ceiling. Empty FixtureNames = all
    // lit fixtures. Motion only moves a level within Stage's band, so a Stage profile with a
    // narrow band leaves little to swing.
    private static IReadOnlyList<IntensityModulation> MusicBreath(float depth) =>
    [
        new IntensityModulation { Kind = ModulationKind.MusicReactive, Source = MusicReactiveSource.Overall, Depth = depth },
    ];

    // Depth is a starting guess — no hardware measurement yet for how much level swing reads as
    // "pulsing" rather than "flickering" on the LPC1218. Retune live on Studio with music playing
    // and paste the result back via ProfileSource.
    internal static readonly MotionProfile Pulsation = new()
    {
        Name        = "Pulsation",
        DisplayName = "Pulsation",
        Description = "Pick for a look that breathes with the room's overall loudness rather than holding steady. Overall pulsation.",
        Modulation = MusicBreath(0.50f),
    };

    // 2026-10-15, for Curtain Glow / Curtain Duet — Spider C's Arm A is mechanically damaged and
    // must never receive movement. Its tilt is held at a Fixed resting position: Arm A = 0 deg,
    // Arm B = -6 deg, both relative to the hardware's 105 deg physical centre (SpiderMotionIntent:
    // tilt = degrees / 45, since -1..1 spans the LM80's documented 60-150 deg range). SL/SR's own
    // scope is left unauthored, so this profile touches only the Curtain scope. No pulsation, no
    // lens animation — the fixture holds its Stage-assigned color statically.
    internal static readonly MotionProfile CurtainStaticPosition = new()
    {
        Name        = "CurtainStaticPosition",
        DisplayName = "Curtain · Static Position",
        Description = "Spider C holds a fixed curtain position (Arm A 0°, Arm B -6°) with no pulsation or lens animation. SL/SR untouched.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
    };

    // 2026-10-15, for Curtain Pulse / Pulse Duet — Same fixed Spider C position as
    // CurtainStaticPosition, but with music-reactive intensity on every lit fixture (WL, WR,
    // Spider C), all sharing one clock. Modulation only touches Dimmer and leaves
    // Color/SegmentColors intact.
    internal static readonly MotionProfile CurtainStaticPositionWithPulsation = new()
    {
        Name        = "CurtainStaticPositionWithPulsation",
        DisplayName = "Curtain · Static Position + Pulsation",
        Description = "Spider C holds a fixed curtain position (Arm A 0°, Arm B -6°) while pulsing with the music. SL/SR untouched.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
        Modulation = MusicBreath(0.50f),
    };

    // Motion Engine 2.0, Batch F — exercised via tests and Studio profile overrides only; no
    // catalog Vibe references this yet (Specs.Reference/Show/03-Engines.md, "MotionEngine — lens patterns").
    // Spider C's Arm A is mechanically damaged and must never receive movement — its tilt is held
    // at a Fixed resting position rather than animated: Arm A = 0 deg, Arm B = -6 deg, both
    // relative to the hardware's 105 deg physical centre (SpiderMotionIntent: tilt = degrees / 45,
    // since -1..1 spans the LM80's documented 60-150 deg range). SL/SR's own scope is left
    // unauthored, so this profile touches only the Curtain scope.
    internal static readonly MotionProfile ExperimentalSpiderCCurtainAnimation = new()
    {
        Name        = "ExperimentalSpiderCCurtainAnimation",
        DisplayName = "Experimental · Spider C Curtain Animation",
        Description = "Spider C holds a fixed curtain position (Arm A 0°, Arm B -6°) while a lens chase runs across all 8 lenses. SL/SR untouched. Not used by any catalog Vibe yet.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Curtain] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Chase,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.Two,
            },
        },
    };

    // 2026-10-17: Moonlight Phase — Spider C curtain lens animation profiles. All keep Spider C's
    // arms stationary (Arm A = 0 deg, Arm B = -6 deg) per the mechanical damage constraint, and
    // run a Chase pattern across all 8 lenses using the existing Motion Engine 2.0 capabilities.
    // Timer vs Beat timing distinguishes Curtain Chase (timer-driven) from Rhythm Chase/Rhythm
    // Flow (beat-driven). Foreground uses Primary; Background is Off (dark).
    internal static readonly MotionProfile CurtainTimerChase = new()
    {
        Name        = "CurtainTimerChase",
        DisplayName = "Curtain · Timer Chase",
        Description = "Spider C holds a fixed curtain position (Arm A 0°, Arm B -6°) while a timer-driven lens chase runs across all 8 lenses. SL/SR untouched.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Curtain] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Chase,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Timer,
                StepBeats   = ChaseStepBeats.Two,
            },
        },
    };

    internal static readonly MotionProfile CurtainBeatChase = new()
    {
        Name        = "CurtainBeatChase",
        DisplayName = "Curtain · Beat Chase",
        Description = "Spider C holds a fixed curtain position (Arm A 0°, Arm B -6°) while a beat-driven lens chase runs across all 8 lenses. SL/SR untouched.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Curtain] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Chase,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.Two,
            },
        },
    };

    internal static readonly MotionProfile CurtainBeatChaseWithPulsation = new()
    {
        Name        = "CurtainBeatChaseWithPulsation",
        DisplayName = "Curtain · Beat Chase + Pulsation",
        Description = "Spider C holds a fixed curtain position (Arm A 0°, Arm B -6°) while a beat-driven lens chase runs and all active fixtures pulse with the music. SL/SR untouched.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Curtain] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Chase,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.Two,
            },
        },
        Modulation = MusicBreath(0.50f),
    };

    // 2026-10-17: Starbound Phase — high-energy dance motion profiles.

    // Beam Dance: Coordinated Spider L/R arm sweeps + Mirror lens pattern
    internal static readonly MotionProfile SpidersBeamDance = new()
    {
        Name        = "SpidersBeamDance",
        DisplayName = "Spiders · Beam Dance",
        Description = "Spider L/R coordinated arm sweeps with Mirror lens animation. Beat-driven, moderate speed.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Sweep,
                Speed      = MotionSpeed.Medium,
                BaseAngle  = 0f,
                SweepRange = 0.6f,
                Mirror     = true,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Spiders] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Mirror,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.Two,
            },
        },
    };

    // Color Storm: Fast lens animations + controlled arm sweeps
    internal static readonly MotionProfile SpidersColorStorm = new()
    {
        Name        = "SpidersColorStorm",
        DisplayName = "Spiders · Color Storm",
        Description = "Spider L/R fast arm sweeps with beat-driven Chase lens animation. High energy.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Sweep,
                Speed      = MotionSpeed.Fast,
                BaseAngle  = 0f,
                SweepRange = 0.7f,
                Mirror     = false,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Spiders] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Chase,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.One,
            },
        },
    };

    // Spider Chase: All three Spiders with coordinated lens animation (SL/SR move, SC stationary)
    internal static readonly MotionProfile AllSpidersChase = new()
    {
        Name        = "AllSpidersChase",
        DisplayName = "All Spiders · Chase",
        Description = "Spider L/R with moderate arm sweeps, Spider C stationary. Coordinated beat-driven Chase lens animation across all three.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Sweep,
                Speed      = MotionSpeed.Medium,
                BaseAngle  = 0f,
                SweepRange = 0.5f,
                Mirror     = true,
            },
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Spiders] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Chase,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.Two,
            },
            [FixtureGroup.Curtain] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Chase,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.Two,
            },
        },
    };

    // Disco Fever: Spider C lens animation with music pulsation
    internal static readonly MotionProfile DiscoFeverCurtain = new()
    {
        Name        = "DiscoFeverCurtain",
        DisplayName = "Disco Fever · Curtain",
        Description = "Spider C stationary with beat-driven lens animation and music pulsation. SL/SR untouched.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Curtain] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Alternating,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.Two,
            },
        },
        Modulation = MusicBreath(0.50f),
    };

    // Beat Attack: Beat-driven Alternating + arm sweeps + pulsation
    internal static readonly MotionProfile SpidersBeatAttack = new()
    {
        Name        = "SpidersBeatAttack",
        DisplayName = "Spiders · Beat Attack",
        Description = "Spider L/R fast arm sweeps with beat-driven Alternating lens animation and music pulsation. Maximum energy.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Sweep,
                Speed      = MotionSpeed.Fast,
                BaseAngle  = 0f,
                SweepRange = 0.8f,
                Mirror     = false,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Spiders] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Alternating,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.One,
            },
        },
        Modulation = MusicBreath(0.50f),
    };

    // Full Throttle: Maximum coordinated energy across all Spiders + pulsation
    internal static readonly MotionProfile FullThrottleSpiders = new()
    {
        Name        = "FullThrottleSpiders",
        DisplayName = "Full Throttle · Spiders",
        Description = "All three Spiders with coordinated beat-driven Converging lens animation, arm movement and music pulsation. Maximum coordinated energy.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Sweep,
                Speed      = MotionSpeed.Fast,
                BaseAngle  = 0f,
                SweepRange = 0.7f,
                Mirror     = true,
            },
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Spiders] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Converging,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.One,
            },
            [FixtureGroup.Curtain] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Converging,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.One,
            },
        },
        Modulation = MusicBreath(0.50f),
    };

    // 2026-10-17: Afterglow Phase — reduced-energy motion profiles for the final party phase.
    // Slower arm sweeps, gentle lens animations, and reduced pulsation compared to Starbound.

    // Last Dance: Gentle Spider L/R arm sweeps with Mirror lens animation
    internal static readonly MotionProfile SpidersLastDance = new()
    {
        Name        = "SpidersLastDance",
        DisplayName = "Spiders · Last Dance",
        Description = "Gentle Spider L/R arm sweeps with slow Mirror lens animation. Final moving-beam experience.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Sweep,
                Speed      = MotionSpeed.Slow,
                BaseAngle  = 0f,
                SweepRange = 0.4f,
                Mirror     = true,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Spiders] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Mirror,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Timer,
                StepSeconds = 8f,
            },
        },
    };

    // Slow Groove: Spider C lens animation with gentle pulsation
    internal static readonly MotionProfile CurtainSlowGroove = new()
    {
        Name        = "CurtainSlowGroove",
        DisplayName = "Curtain · Slow Groove",
        Description = "Spider C stationary with gentle Alternating lens animation and subtle music pulsation.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Curtain] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Alternating,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Fade,
                Timing      = MotionTimingMode.Beat,
                StepBeats   = ChaseStepBeats.Four,
            },
        },
        Modulation = MusicBreath(0.35f),
    };

    // Disco Echo: Gentle music pulsation
    internal static readonly MotionProfile PulsationGentle = new()
    {
        Name        = "PulsationGentle",
        DisplayName = "Pulsation · Gentle",
        Description = "Gentle music-reactive breathing for relaxed atmosphere. Depth 35%.",
        Modulation = MusicBreath(0.35f),
    };

    // Velvet Flow: Slow timer-driven Spider C lens animation with Trail envelope
    internal static readonly MotionProfile CurtainVelvetFlow = new()
    {
        Name        = "CurtainVelvetFlow",
        DisplayName = "Curtain · Velvet Flow",
        Description = "Spider C stationary with slow timer-driven Chase lens animation and Trail intensity envelope.",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Curtain] = new SpiderMovementSettings
            {
                Mode       = SpiderMovementMode.Fixed,
                FixedTiltA = 0f,
                FixedTiltB = -6f / 45f,
            },
        },
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Curtain] = new SpiderLensAnimationSettings
            {
                Pattern     = MotionPatternKind.Chase,
                Progression = ProgressionMode.Forward,
                RunnerSize  = 2,
                Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background  = SpiderLensColorSource.Off,
                Intensity   = SpiderLensIntensityMode.Trail,
                TrailLength = 3,
                Timing      = MotionTimingMode.Timer,
                StepSeconds = 6f,
            },
        },
    };

    // ── Catalog V1 (experimental) ────────────────────────────────────────────────────────────────
    // Spider C is retired, so none of these author the Curtain scope. Spider arm values are tilt
    // units in [-1, 1] (not degrees); a sweep swings SweepRange either side of BaseAngle, so ranges above 1 run past the hardware limit; sweep Speed Slow/Medium/Fast is 0.15/0.35/0.7 Hz. Every value
    // here is provisional until seen on the rig, and the Pixel Bar's strengths especially so.

    private static readonly IReadOnlyList<string> V1Washes   = WashPresets.AllSix.Fixtures;
    private static readonly IReadOnlyList<string> V1TBar     = WashPresets.TBarWashes.Fixtures;
    private static readonly IReadOnlyList<string> V1Backdrop = WashPresets.FloorBackdropPair.Fixtures;
    private static readonly IReadOnlyList<string> V1Pairs    = ["WL", "WR", "L1", "R2", "L2", "R1"];

    private static IReadOnlyDictionary<string, SpiderMovementSettings> SpiderSweep(MotionSpeed speed, float range, bool mirror, float baseAngle = 0f) =>
        new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new() { Mode = SpiderMovementMode.Sweep, Speed = speed, BaseAngle = baseAngle, SweepRange = range, Mirror = mirror },
        };

    private static IReadOnlyDictionary<string, SpiderMovementSettings> SpiderSteps(ArmGrouping grouping, ArmRelationship relationship, float size, float limit) =>
        new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new()
            {
                Mode = SpiderMovementMode.BeatStepped, StepBeats = ChaseStepBeats.One, StepSize = size,
                StepMin = -limit, StepMax = limit, Grouping = grouping, Relationship = relationship,
            },
        };

    private static IReadOnlyDictionary<string, SpiderLensAnimationSettings> SpiderLens(SpiderLensAnimationSettings settings) =>
        new Dictionary<string, SpiderLensAnimationSettings> { [FixtureGroup.Spiders] = settings };

    private static IntensityModulation Modulate(ModulationKind kind, float depth, params string[] fixtures) =>
        new() { Kind = kind, Depth = depth, FixtureNames = fixtures };

    private static PixelBarBase BarGradient(float spread, float driftSeconds, bool threeColour = false, float level = 1f,
        ProgressionMode direction = ProgressionMode.Forward) => new()
    {
        Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary,
        RoleC = threeColour ? PaletteRole.Accent : null, SpreadZones = spread, DriftSeconds = driftSeconds,
        DriftDirection = direction, Level = level,
    };

    private static PixelBarBase BarSolid(float level) => new() { Source = PixelBarBaseSource.Solid, RoleA = PaletteRole.Primary, Level = level };

    private static PixelBarAnimation BarAnimation(PixelBarPreset look, PixelBarColour colour, float strength, PixelBarMotion motion,
        MotionTimingMode timing, ChaseStepBeats beats = ChaseStepBeats.One, int bars = 1, ProgressionMode? direction = null) =>
        look.Animation with
        {
            Colour = colour, Strength = strength, Motion = motion, Timing = timing, StepBeats = beats, StepBars = bars,
            Direction = direction ?? look.Animation.Direction,
        };

    // ── Sunset ──

    internal static readonly MotionProfile BreathingAntiphase = new()
    {
        Name        = "BreathingAntiphase",
        DisplayName = "Breathing · Antiphase",
        Description = "Pick for a slow sine breath, nine seconds a cycle, that takes the backdrop up as the T-bars go down. Timer-driven, so it needs no music.",
        Modulation  = [new IntensityModulation
        {
            Kind = ModulationKind.Oscillate, Depth = 0.80f, Timing = MotionTimingMode.Timer, CycleSeconds = 9f,
            FixtureNames = [.. V1Washes, "Pixel Bar"],
        }],
    };

    internal static readonly MotionProfile InvitationSwell = new()
    {
        Name        = "InvitationSwell",
        DisplayName = "Invitation · Swell",
        Description = "Pick for the dance area to slowly swell, hold and ease back: an eighteen-second rise-and-hold on the T-bars and Spot.",
        Modulation  = [new IntensityModulation
        {
            Kind = ModulationKind.RiseAndHold, Depth = 0.70f, Timing = MotionTimingMode.Timer, CycleSeconds = 18f,
            RiseFraction = 0.40f, HoldFraction = 0.30f, FixtureNames = [.. V1TBar, "Spot"],
        }],
    };

    internal static readonly MotionProfile IslandsDrift = new()
    {
        Name        = "IslandsDrift",
        DisplayName = "Islands · Drift",
        Description = "Pick for pools of light that move on: three non-adjacent pairs (outer, backdrop, inner) take turns, eighteen seconds each.",
        WashChoreography = new WashChoreographySettings
        {
            Pattern = WashPattern.PairExchange, Fixtures = ["L1", "R2", "WL", "WR", "L2", "R1"],
            Colors = WashColorMode.Dual, Timing = MotionTimingMode.Timer, StepSeconds = 18f,
        },
    };

    internal static readonly MotionProfile GradientSpan = new()
    {
        Name        = "GradientSpan",
        DisplayName = "Gradient · Span",
        Description = "Pick for a still two-colour ramp across the bar, Primary at one end and Secondary at the other, so the bar bridges WL (Primary) and WR (Secondary) as one field. It evolves with the palette, not on its own clock.",
        PixelBar    = new PixelBarSettings { Base = BarGradient(8f, 0f) },
    };

    internal static readonly MotionProfile UndercurrentSwell = new()
    {
        Name        = "UndercurrentSwell",
        DisplayName = "Undercurrent · Swell",
        Description = "Pick for a first hint of music: T-bars swell and ease with overall loudness, and a faint smooth comet crosses the bar once a bar.",
        Modulation  = [Modulate(ModulationKind.MusicReactive, 0.55f, [.. V1TBar])],
        PixelBar    = new PixelBarSettings
        {
            Base      = BarGradient(8f, 0f),
            Animation = BarAnimation(PixelBarPresets.Comet, PixelBarColour.Secondary, 0.5f, PixelBarMotion.Smooth, MotionTimingMode.BarSync),
        },
    };

    // ── Moonlight ──

    internal static readonly MotionProfile DiscoSparkle = new()
    {
        Name        = "DiscoSparkle",
        DisplayName = "Disco · Sparkle",
        Description = "Pick for playful accents under a mirror ball: random bar zones flash and fade on every beat over a steady base.",
        PixelBar    = new PixelBarSettings
        {
            Base      = BarSolid(0.5f),
            Animation = BarAnimation(PixelBarPresets.Sparkle, PixelBarColour.Accent, 0.9f, PixelBarMotion.Stepped, MotionTimingMode.Beat),
        },
    };

    internal static readonly MotionProfile GrooveWave = new()
    {
        Name        = "GrooveWave",
        DisplayName = "Groove · Wave",
        Description = "Pick for a smooth sustained sway: a two-wide, four-level intensity wave ping-ponging along the six washes every two beats, over a slowly drifting bar.",
        WashChoreography = new WashChoreographySettings
        {
            Pattern = WashPattern.IntensityWave, Fixtures = V1Washes, Size = 2, Levels = 4, Direction = ProgressionMode.PingPong,
            Colors = WashColorMode.Dual, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.Two,
        },
        PixelBar = new PixelBarSettings { Base = BarGradient(8f, 40f) },
    };

    internal static readonly MotionProfile SideExchange = new()
    {
        Name        = "SideExchange",
        DisplayName = "Side · Exchange",
        Description = "Pick for left/right exchange: the three left washes and the three right washes take turns every two beats, with two bar heads crossing in the middle.",
        WashChoreography = new WashChoreographySettings
        {
            Pattern = WashPattern.AlternatingGroups, Fixtures = V1Washes, Size = 3,
            Colors = WashColorMode.Dual, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.Two,
        },
        PixelBar = new PixelBarSettings
        {
            Base      = BarSolid(0.4f),
            Animation = BarAnimation(PixelBarPresets.Crossing, PixelBarColour.Accent, 0.8f, PixelBarMotion.Smooth, MotionTimingMode.Beat, ChaseStepBeats.Two),
        },
    };

    internal static readonly MotionProfile LiquidCurrent = new()
    {
        Name        = "LiquidCurrent",
        DisplayName = "Liquid · Current",
        Description = "Pick for colour visibly flowing across the curtain: a six-zone three-colour gradient travelling every sixteen seconds while WL and WR slosh against each other over ten.",
        Modulation  = [new IntensityModulation
        {
            Kind = ModulationKind.Oscillate, Depth = 0.70f, Timing = MotionTimingMode.Timer, CycleSeconds = 10f, FixtureNames = V1Backdrop,
        }],
        PixelBar = new PixelBarSettings { Base = BarGradient(6f, 16f, threeColour: true) },
    };

    internal static readonly MotionProfile GroovePulse = new()
    {
        Name        = "GroovePulse",
        DisplayName = "Groove · Pulse",
        Description = "Pick for every lit group stepping together on the beat: beat-reactive intensity on everything Stage lit, and the whole bar pulsing every second beat.",
        Modulation  = [Modulate(ModulationKind.MusicReactive, 0.45f) with { Source = MusicReactiveSource.Beat }],
        PixelBar    = new PixelBarSettings
        {
            Base      = BarSolid(0.6f),
            Animation = BarAnimation(PixelBarPresets.Pulse, PixelBarColour.Accent, 0.6f, PixelBarMotion.Smooth, MotionTimingMode.Beat, ChaseStepBeats.Two),
        },
    };

    internal static readonly MotionProfile FloatingSweep = new()
    {
        Name        = "FloatingSweep",
        DisplayName = "Floating · Sweep",
        Description = "Pick for slow, mirrored Spider sweeps: both Spiders fan at 0.15 Hz, swinging 0.5 either side of centre while a three-lens runner fades along each arm every three seconds.",
        SpiderMovement      = SpiderSweep(MotionSpeed.Slow, 0.5f, mirror: true),
        SpiderLensAnimation = SpiderLens(new SpiderLensAnimationSettings
        {
            Pattern = MotionPatternKind.Chase, RunnerSize = 3, Intensity = SpiderLensIntensityMode.Fade,
            Timing = MotionTimingMode.Timer, StepSeconds = 3f,
        }),
    };

    internal static readonly MotionProfile FestiveSpin = new()
    {
        Name        = "FestiveSpin",
        DisplayName = "Festive · Spin",
        Description = "Pick for a colour wheel turning round the room: a four-wide wash chase with travelling colours every two beats, Spiders fanning with alternating lenses, bar alternating.",
        WashChoreography = new WashChoreographySettings
        {
            Pattern = WashPattern.Chase, Fixtures = V1Washes, Size = 4, Colors = WashColorMode.Traveling,
            Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.Two,
        },
        SpiderMovement      = SpiderSweep(MotionSpeed.Medium, 0.6f, mirror: true),
        SpiderLensAnimation = SpiderLens(new SpiderLensAnimationSettings
        {
            Pattern = MotionPatternKind.Alternating, Intensity = SpiderLensIntensityMode.OnOff,
            Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.Two,
        }),
        PixelBar = new PixelBarSettings
        {
            Base      = BarGradient(8f, 0f, threeColour: true, level: 0.7f),
            Animation = BarAnimation(PixelBarPresets.Alternating, PixelBarColour.Accent, 0.6f, PixelBarMotion.Stepped, MotionTimingMode.Beat, ChaseStepBeats.Two),
        },
    };

    internal static readonly MotionProfile ClubLayers = new()
    {
        Name        = "ClubLayers",
        DisplayName = "Club · Layers",
        Description = "Pick for layers at different speeds: T-bar wave every four beats, backdrop breathing over eleven seconds, Spiders drifting with breathing lenses, a drifting bar with a slow comet.",
        WashChoreography = new WashChoreographySettings
        {
            Pattern = WashPattern.IntensityWave, Fixtures = V1TBar, Size = 2, Levels = 3,
            Colors = WashColorMode.Dual, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.Four,
        },
        Modulation = [new IntensityModulation
        {
            Kind = ModulationKind.Oscillate, Depth = 0.60f, Timing = MotionTimingMode.Timer, CycleSeconds = 11f, FixtureNames = V1Backdrop,
        }],
        SpiderMovement      = SpiderSweep(MotionSpeed.Slow, 0.5f, mirror: false),
        SpiderLensAnimation = SpiderLens(new SpiderLensAnimationSettings
        {
            Pattern = MotionPatternKind.Mirror, Intensity = SpiderLensIntensityMode.Breathing,
            Timing = MotionTimingMode.Timer, StepSeconds = 4f,
        }),
        PixelBar = new PixelBarSettings
        {
            Base      = BarGradient(8f, 30f),
            Animation = BarAnimation(PixelBarPresets.Comet, PixelBarColour.Accent, 0.5f, PixelBarMotion.Smooth, MotionTimingMode.BarSync, bars: 2),
        },
    };

    // ── Starbound ──

    internal static readonly MotionProfile MachineUnison = new()
    {
        Name        = "MachineUnison",
        DisplayName = "Machine · Unison",
        Description = "Pick for one rhythm across the whole rig: wash pairs exchange every beat, Spider arms step mirrored by fixture every beat while lenses converge, the bar pulses every beat.",
        WashChoreography = new WashChoreographySettings
        {
            Pattern = WashPattern.PairExchange, Fixtures = V1Pairs, Colors = WashColorMode.Spread,
            Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
        },
        SpiderMovement      = SpiderSteps(ArmGrouping.ByFixture, ArmRelationship.Mirrored, 0.2f, 0.6f),
        SpiderLensAnimation = SpiderLens(new SpiderLensAnimationSettings
        {
            Pattern = MotionPatternKind.Converging, RunnerSize = 2, Intensity = SpiderLensIntensityMode.Fade,
            Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
        }),
        PixelBar = new PixelBarSettings
        {
            Base      = BarSolid(0.5f),
            Animation = BarAnimation(PixelBarPresets.Pulse, PixelBarColour.Accent, 0.9f, PixelBarMotion.Stepped, MotionTimingMode.Beat),
        },
    };

    internal static readonly MotionProfile ChaseSweep = new()
    {
        Name        = "ChaseSweep",
        DisplayName = "Chase · Sweep",
        Description = "Pick for a line of light running left to right and back: a two-wide wash chase ping-ponging every beat with travelling colour, a ping-ponging bar comet, and a Spider lens chase.",
        WashChoreography = new WashChoreographySettings
        {
            Pattern = WashPattern.Chase, Fixtures = V1Washes, Size = 2, Direction = ProgressionMode.PingPong,
            Colors = WashColorMode.Spread, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
        },
        SpiderMovement      = SpiderSweep(MotionSpeed.Medium, 0.5f, mirror: false),
        SpiderLensAnimation = SpiderLens(new SpiderLensAnimationSettings
        {
            Pattern = MotionPatternKind.Chase, RunnerSize = 2, Intensity = SpiderLensIntensityMode.Fade,
            Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
        }),
        PixelBar = new PixelBarSettings
        {
            Base      = BarSolid(0.4f),
            Animation = BarAnimation(PixelBarPresets.Comet, PixelBarColour.Accent, 0.9f, PixelBarMotion.Smooth, MotionTimingMode.Beat,
                direction: ProgressionMode.PingPong),
        },
    };

    internal static readonly MotionProfile KineticBeams = new()
    {
        Name        = "KineticBeams",
        DisplayName = "Kinetic · Beams",
        Description = "Pick for expansive beams: mirrored fast Spider sweeps swinging 0.9 either side of centre, lenses converging on every beat.",
        SpiderMovement      = SpiderSweep(MotionSpeed.Fast, 0.9f, mirror: true),
        SpiderLensAnimation = SpiderLens(new SpiderLensAnimationSettings
        {
            Pattern = MotionPatternKind.Converging, RunnerSize = 2, Intensity = SpiderLensIntensityMode.Fade,
            Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
        }),
    };

    internal static readonly MotionProfile ExplosionBar = new()
    {
        Name        = "ExplosionBar",
        DisplayName = "Explosion · Bar",
        Description = "Pick for a three-colour bar with a comet crossing it each beat, under washes whose colours Stage re-deals every look.",
        PixelBar    = new PixelBarSettings
        {
            Base      = BarGradient(8f, 0f, threeColour: true, level: 0.8f),
            Animation = BarAnimation(PixelBarPresets.Comet, PixelBarColour.Accent, 0.8f, PixelBarMotion.Stepped, MotionTimingMode.Beat),
        },
    };

    internal static readonly MotionProfile SymphonyGenerative = new()
    {
        Name        = "SymphonyGenerative",
        DisplayName = "Symphony · Generative",
        Description = "Pick for Spider choreography that writes itself: every pattern family, colour mode and reveal, 3–12 lenses, occasional dark repositioning, one step a beat. A slow gradient keeps the bar alive.",
        SpiderChoreography = new SpiderChoreographySettings
        {
            Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
            DensityMin = 3, DensityMax = 12, RepositionProbability = 0.25f, MoveProbability = 0.5f,
            HoldStepsMin = 4, HoldStepsMax = 12, MoveStepsMin = 4, MoveStepsMax = 12, LifetimeMin = 16, LifetimeMax = 32,
            IndependentProbability = 0.2f, StepSize = 0.15f, StepMin = -0.7f, StepMax = 0.7f,
        },
        PixelBar = new PixelBarSettings { Base = BarGradient(8f, 45f, level: 0.6f) },
    };

    internal static readonly MotionProfile PixelMayhem = new()
    {
        Name        = "PixelMayhem",
        DisplayName = "Pixel · Mayhem",
        Description = "Pick when the bar is the show: three random zones flashing and fading on every beat over a two-colour gradient.",
        PixelBar    = new PixelBarSettings
        {
            Base      = BarGradient(8f, 0f),
            Animation = BarAnimation(PixelBarPresets.Scatter, PixelBarColour.Accent, 1f, PixelBarMotion.Stepped, MotionTimingMode.Beat),
        },
    };

    internal static readonly MotionProfile StrikePulsation = new()
    {
        Name        = "StrikePulsation",
        DisplayName = "Strike · Pulsation",
        Description = "Pick for hits out of darkness: everything Stage lit kicks to the top of its band every second beat and decays to black, and the bar flashes from nothing on the same count.",
        Modulation  = [new IntensityModulation { Kind = ModulationKind.Pulsation, Depth = 1f, StepBeats = ChaseStepBeats.Two }],
        PixelBar    = new PixelBarSettings
        {
            Base      = new PixelBarBase { Source = PixelBarBaseSource.Off },
            Animation = BarAnimation(PixelBarPresets.Pulse, PixelBarColour.Accent, 1f, PixelBarMotion.Stepped, MotionTimingMode.Beat, ChaseStepBeats.Two),
        },
    };

    // ── Afterglow ──

    internal static readonly MotionProfile DarkStep = new()
    {
        Name        = "DarkStep",
        DisplayName = "Dark · Step",
        Description = "Pick for hard stepped geometry in near-dark: Spider arms step opposed by arm every beat, lenses alternate on and off, the bar walks alternating ends.",
        SpiderMovement      = SpiderSteps(ArmGrouping.ByArm, ArmRelationship.Opposing, 0.25f, 0.7f),
        SpiderLensAnimation = SpiderLens(new SpiderLensAnimationSettings
        {
            Pattern = MotionPatternKind.Alternating, Intensity = SpiderLensIntensityMode.OnOff,
            Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
        }),
        PixelBar = new PixelBarSettings
        {
            Base      = BarSolid(0.15f),
            Animation = BarAnimation(PixelBarPresets.AlternatingEnds, PixelBarColour.Accent, 1f, PixelBarMotion.Stepped, MotionTimingMode.Beat),
        },
    };

    internal static readonly MotionProfile FestiveGlide = new()
    {
        Name        = "FestiveGlide",
        DisplayName = "Festive · Glide",
        Description = "Pick for lively but easy light: colours travel one place round the six washes every two bars (all six stay lit), a light beat lift, a slowly drifting bar.",
        WashChoreography = new WashChoreographySettings
        {
            Pattern = WashPattern.Chase, Fixtures = V1Washes, Size = 6, Colors = WashColorMode.Traveling,
            Timing = MotionTimingMode.BarSync, StepBars = 2,
        },
        Modulation = [Modulate(ModulationKind.MusicReactive, 0.25f) with { Source = MusicReactiveSource.Beat }],
        PixelBar   = new PixelBarSettings { Base = BarGradient(8f, 25f, threeColour: true) },
    };

    internal static readonly MotionProfile BallShimmer = new()
    {
        Name        = "BallShimmer",
        DisplayName = "Ball · Shimmer",
        Description = "Pick for a mirror ball that slowly brightens and eases: a fourteen-second sine on the Spot only.",
        Modulation  = [new IntensityModulation
        {
            Kind = ModulationKind.Oscillate, Depth = 0.35f, Timing = MotionTimingMode.Timer, CycleSeconds = 14f, FixtureNames = ["Spot"],
        }],
    };

    internal static readonly MotionProfile LandingTide = new()
    {
        Name        = "LandingTide",
        DisplayName = "Landing · Tide",
        Description = "Pick for light receding in order: two washes at a time fill from the left and empty again, every seven seconds a step, ending each cycle in darkness. Timer-driven.",
        WashChoreography = new WashChoreographySettings
        {
            Pattern = WashPattern.BuildRelease, Fixtures = V1Washes, Size = 2, Colors = WashColorMode.Dual,
            Timing = MotionTimingMode.Timer, StepSeconds = 7f,
        },
    };

    internal static readonly MotionProfile EchoBeat = new()
    {
        Name        = "EchoBeat",
        DisplayName = "Echo · Beat",
        Description = "Pick for a soft heartbeat that stays after the energy has gone: a gentle pulsation every fourth beat on the T-bars and Spot, and a slow smooth comet on the bar every two bars.",
        Modulation  = [new IntensityModulation
        {
            Kind = ModulationKind.Pulsation, Depth = 0.35f, StepBeats = ChaseStepBeats.Four, FixtureNames = [.. V1TBar, "Spot"],
        }],
        PixelBar = new PixelBarSettings
        {
            Base      = BarSolid(0.5f),
            Animation = BarAnimation(PixelBarPresets.Comet, PixelBarColour.Secondary, 0.4f, PixelBarMotion.Smooth, MotionTimingMode.BarSync, bars: 2),
        },
    };

    internal static readonly MotionProfile SparseDrift = new()
    {
        Name        = "SparseDrift",
        DisplayName = "Sparse · Drift",
        Description = "Pick for one deliberate gesture at a time: both Spiders drift slowly over a third of the range (not mirrored) with a single lens fading along each arm every seven seconds.",
        SpiderMovement      = SpiderSweep(MotionSpeed.Slow, 0.35f, mirror: false),
        SpiderLensAnimation = SpiderLens(new SpiderLensAnimationSettings
        {
            Pattern = MotionPatternKind.Chase, RunnerSize = 1, Intensity = SpiderLensIntensityMode.Fade,
            Timing = MotionTimingMode.Timer, StepSeconds = 7f,
        }),
    };

    // ── Curtain wave (experimental, not bound to any Vibe) ──────────────────────────────────────────────────────
    // One wave across WL → the Pixel Bar's eight zones → WR (PathChoreography). Provisional against a small living room and
    // a rig that has not yet seen it: the node order assumes bar zone 0 is nearest WL (switch Path to
    // PathPresets.CurtainBarFlipped if it reads backwards); the Dark background suppresses an unlit wash outright so the
    // wave shows even where Stage's band is flat (Min = Max), as in Curtain Field. Select through the Motion profile picker
    // alongside a Stage profile that enables WL, WR and the Pixel Bar. Spiders are untouched.

    internal static readonly MotionProfile CurtainWaveForward = new()
    {
        Name        = "CurtainWaveForward",
        DisplayName = "Curtain Wave · Forward",
        Description = "Experimental. Pick to see one slow, smooth wave glide from WL across the Pixel Bar to WR and round again, its colour drifting from Primary to Accent as it goes.",
        PathChoreography = PathPresets.CurtainForward.Settings,
    };

    internal static readonly MotionProfile CurtainWavePingPong = new()
    {
        Name        = "CurtainWavePingPong",
        DisplayName = "Curtain Wave · Ping-Pong",
        Description = "Experimental. Pick to see a smooth wave travel WL to WR, turn at each end and come back, in Primary and Secondary fixed to the room rather than the runner.",
        PathChoreography = PathPresets.CurtainPingPong.Settings,
    };

    internal static readonly MotionProfile CurtainWaveRhythmic = new()
    {
        Name        = "CurtainWaveRhythmic",
        DisplayName = "Curtain Wave · Rhythmic",
        Description = "Experimental. Pick to see a single point of light hop one position on every beat from WL across the Pixel Bar to WR, trailing a short fade, in all three palette colours that travel with it.",
        PathChoreography = PathPresets.CurtainRhythmic.Settings,
    };

    internal static readonly IReadOnlyList<MotionProfile> All =
    [
        AllOff,
        Pulsation,
        CurtainStaticPosition,
        CurtainStaticPositionWithPulsation,
        ExperimentalSpiderCCurtainAnimation,
        CurtainTimerChase,
        CurtainBeatChase,
        CurtainBeatChaseWithPulsation,
        SpidersBeamDance,
        SpidersColorStorm,
        AllSpidersChase,
        DiscoFeverCurtain,
        SpidersBeatAttack,
        FullThrottleSpiders,
        SpidersLastDance,
        CurtainSlowGroove,
        PulsationGentle,
        CurtainVelvetFlow,
        BreathingAntiphase,
        InvitationSwell,
        IslandsDrift,
        GradientSpan,
        UndercurrentSwell,
        DiscoSparkle,
        GrooveWave,
        SideExchange,
        LiquidCurrent,
        GroovePulse,
        FloatingSweep,
        FestiveSpin,
        ClubLayers,
        MachineUnison,
        ChaseSweep,
        KineticBeams,
        ExplosionBar,
        SymphonyGenerative,
        PixelMayhem,
        StrikePulsation,
        DarkStep,
        FestiveGlide,
        BallShimmer,
        LandingTide,
        EchoBeat,
        SparseDrift,
        CurtainWaveForward,
        CurtainWavePingPong,
        CurtainWaveRhythmic,
    ];
}
