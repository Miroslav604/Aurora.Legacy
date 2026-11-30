namespace Aurora.Show.Tests.Measurement;

internal enum ControlMotion { None, Breath, Incommensurate, Antiphase, MusicBreath }
internal enum RoleMode { Unison, DualRoll, DualFixed, TriRoll }

/// <summary>
/// One fixed-profile WL/WR composition built only from existing engine capabilities (no Composition Director, no engine change): a
/// Procedural <see cref="ColorProfile"/>, a Stage profile naming only WL and WR, optional <see cref="IntensityModulation"/> rules, and a
/// layered Transition cadence. Installed through <see cref="ShowDirector.SetProfileOverrides"/>, never the catalog.
/// </summary>
internal sealed record ControlConfig(
    string Id,
    ColorHarmony Harmony, HueProgression Progression, HueStep Step, float Saturation,
    float ColourHoldMin, float ColourHoldMax, float ColourBlend,
    float StageHoldMin, float StageHoldMax, float StageBlend,
    ControlMotion Motion, float Depth, RoleMode Roles, bool RandomBand, IReadOnlyList<string>? Curated = null)
{
    internal const float BandMin = 0.18f, BandMax = 0.32f, Cap = 0.32f;

    internal static readonly string[] Fixtures = ["WL", "WR"];

    internal ProfileOverrides ToOverrides()
    {
        var color = new ColorProfile
        {
            Name = "p0-" + Id, DisplayName = "P0 " + Id, Description = "P0 fixed-profile control",
            Generation = PaletteGeneration.Procedural, Progression = Progression, DriftSpeed = Step,
            Harmony = Harmony, Saturation = Saturation, Brightness = 0.85f,
            Palettes = Curated ?? [],
        } with { Generation = Curated is null ? PaletteGeneration.Procedural : PaletteGeneration.Curated };

        StageFixtureRules Rules(string name)
        {
            bool wl = name == "WL";
            var weights = Roles switch
            {
                RoleMode.Unison    => new ColorWeights { Primary = 1f },
                RoleMode.DualRoll  => wl ? new ColorWeights { Primary = 0.65f, Secondary = 0.35f } : new ColorWeights { Primary = 0.35f, Secondary = 0.65f },
                RoleMode.TriRoll   => wl ? new ColorWeights { Primary = 0.4f, Secondary = 0.3f, Accent = 0.3f } : new ColorWeights { Primary = 0.3f, Secondary = 0.3f, Accent = 0.4f },
                _                  => wl ? new ColorWeights { Primary = 1f } : new ColorWeights { Secondary = 1f },
            };
            var rules = new StageFixtureRules
            {
                Enabled = true, MinIntensity = BandMin, MaxIntensity = BandMax, Ceiling = Cap,
                Behavior = RandomBand ? StageIntensityBehavior.Random : StageIntensityBehavior.Fixed,
                Baseline = RandomBand ? null : 0.26f,
                ColorWeights = weights,
            };
            return !wl && Motion == ControlMotion.Antiphase
                ? rules with { Coordination = StageCoordination.Opposing, CoordinatesWith = "WL" }
                : rules;
        }

        var stage = new StageProfile
        {
            Name = "p0-" + Id, DisplayName = "P0 " + Id,
            Fixtures = Fixtures.ToDictionary(n => n, Rules),
        };

        IReadOnlyList<IntensityModulation>? modulation = Motion switch
        {
            ControlMotion.Breath => [Oscillate(["WL", "WR"], 18f)],
            ControlMotion.Antiphase => [Oscillate(["WL", "WR"], 14f)],
            ControlMotion.Incommensurate => [Oscillate(["WL"], 17f), Oscillate(["WR"], 23f)],
            ControlMotion.MusicBreath => [new IntensityModulation { Kind = ModulationKind.MusicReactive, Source = MusicReactiveSource.Overall, Depth = Depth, FixtureNames = ["WL", "WR"] }],
            _ => null,
        };

        var transition = new TransitionProfile
        {
            Name = "p0-" + Id, DisplayName = "P0 " + Id, Mode = TransitionTriggerMode.Timer,
            BlendDuration = ColourBlend, Timer = new TimerSettings { MinSeconds = ColourHoldMin, MaxSeconds = ColourHoldMax },
            QuietSuppressionMinDuration = 3f,
            StageCadence = new LayerCadence
            {
                Mode = TransitionTriggerMode.Timer, BlendDuration = StageBlend,
                Timer = new TimerSettings { MinSeconds = StageHoldMin, MaxSeconds = StageHoldMax },
            },
        };

        return new ProfileOverrides
        {
            Color = color, Stage = stage, Transition = transition, Effects = EffectsProfiles.Standard,
            Motion = new MotionProfile { Name = "p0-" + Id, Modulation = modulation },
        };

        IntensityModulation Oscillate(IReadOnlyList<string> names, float cycle) => new()
        {
            Kind = ModulationKind.Oscillate, Depth = Depth, Timing = MotionTimingMode.Timer, CycleSeconds = cycle, FixtureNames = names,
        };
    }

    internal Scenario ToScenario(string name, string group, string description, string? id = null) => new(
        id ?? Id, name, group, (d, _) => d.SetProfileOverrides(ToOverrides()),
        Permitted: new HashSet<string>(Fixtures), DimmerCap: Cap, description);

    public override string ToString() =>
        $"{Harmony}/{Progression}-{Step}/sat{Saturation:0.00}/col {ColourHoldMin:0}-{ColourHoldMax:0}+{ColourBlend:0}s/stage {StageHoldMin:0}-{StageHoldMax:0}+{StageBlend:0}s/{Motion} d{Depth:0.00}/{Roles}/{(RandomBand ? "random" : "fixed")}";
}

internal static class Scenarios
{
    // ── Catalog references: Vibes used unchanged ────────────────────────────────────────────────────

    internal static Scenario Catalog(string id, string vibeName, string group, string description) => new(
        id, vibeName, group, (d, _) => d.SetVibeFromAnyPhase(vibeName), Permitted: null, DimmerCap: 1f, description);

    internal static Scenario ImmersiveGlow { get; } = Catalog("A", "ImmersiveGlow", "Reference",
        "Catalog Vibe, unchanged: six washes + bar, Meander cadence, Slow Analogous, no Motion.");

    internal static Scenario LivingGradient { get; } = Catalog("C1", "LivingGradient", "Pixel Bar",
        "Catalog Vibe, unchanged: WL/WR/bar with the Gradient Span Pixel Bar Motion.");

    internal static Scenario CurtainSerenity { get; } = Catalog("C2", "CurtainSerenity", "Pixel Bar",
        "Catalog Vibe, unchanged: curtain-centred with Pixel Bar Motion.");

    // ── Choreography references: M1/M2 path configurations installed as overrides ───────────────────

    internal static Scenario PathWave { get; } = new("D1", "Path wave WL→PB→WR", "Choreography",
        (d, _) => d.SetProfileOverrides(new ProfileOverrides
        {
            Color = ColorProfiles.SlowAnalogous, Stage = StageProfiles.CurtainField, Motion = MotionProfiles.CurtainWaveForward,
            Transition = TransitionProfiles.Meander, Effects = EffectsProfiles.Standard,
        }),
        Permitted: null, DimmerCap: 1f,
        "Experimental: the M1 Curtain Wave Forward profile over the 10-node route (Smooth, 0.8 s/node, gradient colour) on Curtain Field, Slow Analogous colour, Meander cadence.");

    internal static Scenario MusicalUndercurrent { get; } = Catalog("E1", "MusicalUndercurrent", "Music-aware reference",
        "Catalog Vibe, unchanged: the Sunset Vibe closest to music-responsive.");

    internal static Scenario PathRhythmic { get; } = new("D3", "Path wave, beat-driven", "Choreography",
        (d, _) => d.SetProfileOverrides(new ProfileOverrides
        {
            Color = ColorProfiles.SlowAnalogous, Stage = StageProfiles.CurtainField, Motion = MotionProfiles.CurtainWaveRhythmic,
            Transition = TransitionProfiles.Meander, Effects = EffectsProfiles.Standard,
        }),
        Permitted: null, DimmerCap: 1f,
        "Experimental: the M1 Curtain Wave Rhythmic profile (one hop per beat, falls back to a timer at the last tempo) on Curtain Field.");

    internal static Scenario PathConverge { get; } = new("D2", "Path converge (bar only)", "Choreography",
        (d, _) => d.SetProfileOverrides(new ProfileOverrides
        {
            Color = ColorProfiles.SlowAnalogous, Stage = StageProfiles.CurtainField, Transition = TransitionProfiles.Meander, Effects = EffectsProfiles.Standard,
            Motion = new MotionProfile { Name = "p0-converge", PathChoreography = PathPresets.Converge.Settings with { Path = PathPresets.Curtain } },
        }),
        Permitted: null, DimmerCap: 1f,
        "Experimental: M2 Converge over the Pixel Bar alone (4 rings, Smooth, 0.7 s/ring, Dark between) on Curtain Field.");

    // ── The fixed-profile WL/WR control: screening candidates ───────────────────────────────────────

    private static readonly string[] SerenePalettes = ["deep-ocean", "orchid", "meadow", "cobalt-mono", "rose-gold", "ember-gradient"];   // = ColorProfiles.CuratedSerene
    private static readonly string[] SoftPalettes   = ["linen", "rose-gold", "cobalt-mono", "meadow", "orchid"];                           // = ColorProfiles.CuratedSoft

    private static readonly ControlConfig Centre = new(
        "centre", ColorHarmony.Analogous, HueProgression.Drift, HueStep.Medium, 0.68f,
        10f, 18f, 12f, 45f, 90f, 16f, ControlMotion.Incommensurate, 0.25f, RoleMode.DualRoll, RandomBand: true);

    /// <summary>
    /// One-factor-at-a-time variations around a calm centre, plus deliberate combinations. Every candidate respects the lounge identity
    /// (saturation 0.55–0.80, Stage band 0.18–0.32, modulation depth ≤ 0.35, WL/WR only). The set is small on purpose: the aim is to find out
    /// what the existing engines can do, not to search for the highest score.
    /// </summary>
    internal static IReadOnlyList<ControlConfig> Candidates { get; } =
    [
        Centre,
        // harmony
        Centre with { Id = "h-split",     Harmony = ColorHarmony.SplitComplementary },
        Centre with { Id = "h-compl",     Harmony = ColorHarmony.Complementary, Saturation = 0.62f },
        Centre with { Id = "h-mono",      Harmony = ColorHarmony.Monochrome },
        // hue step / progression
        Centre with { Id = "s-slow",      Step = HueStep.Slow },
        Centre with { Id = "s-random",    Progression = HueProgression.Random },
        Centre with { Id = "s-fast",      Step = HueStep.Fast },
        // colour cadence
        Centre with { Id = "t-quick",     ColourHoldMin = 6f,  ColourHoldMax = 12f, ColourBlend = 10f },
        Centre with { Id = "t-slow",      ColourHoldMin = 18f, ColourHoldMax = 28f, ColourBlend = 14f },
        Centre with { Id = "t-stage-fast", StageHoldMin = 20f, StageHoldMax = 40f,  StageBlend = 12f },
        // motion
        Centre with { Id = "m-none",      Motion = ControlMotion.None },
        Centre with { Id = "m-breath",    Motion = ControlMotion.Breath },
        Centre with { Id = "m-anti",      Motion = ControlMotion.Antiphase, Depth = 0.30f },
        Centre with { Id = "m-music",     Motion = ControlMotion.MusicBreath, Depth = 0.20f },
        Centre with { Id = "m-deep",      Depth = 0.35f },
        // roles / band
        Centre with { Id = "r-unison",    Roles = RoleMode.Unison },
        Centre with { Id = "r-fixed",     Roles = RoleMode.DualFixed },
        Centre with { Id = "r-tri",       Roles = RoleMode.TriRoll },
        Centre with { Id = "b-fixed",     RandomBand = false },
        // combinations
        // curated palettes (a hand-picked set, used exactly) in place of the procedural wheel walk
        Centre with { Id = "cur-serene",      Curated = SerenePalettes },
        Centre with { Id = "cur-serene-slow", Curated = SerenePalettes, ColourHoldMin = 18f, ColourHoldMax = 28f, ColourBlend = 14f },
        Centre with { Id = "cur-soft-slow",   Curated = SoftPalettes,   ColourHoldMin = 18f, ColourHoldMax = 28f, ColourBlend = 14f },
        Centre with { Id = "c-lively",    Harmony = ColorHarmony.SplitComplementary, Progression = HueProgression.Random, ColourHoldMin = 6f, ColourHoldMax = 12f, ColourBlend = 10f, StageHoldMin = 25f, StageHoldMax = 50f, StageBlend = 12f },
        Centre with { Id = "c-calm",      Step = HueStep.Slow, ColourHoldMin = 18f, ColourHoldMax = 28f, ColourBlend = 14f, Motion = ControlMotion.Breath, Depth = 0.20f },
        Centre with { Id = "c-quick-hue", ColourHoldMin = 6f, ColourHoldMax = 12f, ColourBlend = 10f, Progression = HueProgression.Random, Roles = RoleMode.DualFixed },
        Centre with { Id = "c-split-anti", Harmony = ColorHarmony.SplitComplementary, Motion = ControlMotion.Antiphase, Depth = 0.30f, ColourHoldMin = 6f, ColourHoldMax = 12f, ColourBlend = 10f },
    ];
}
