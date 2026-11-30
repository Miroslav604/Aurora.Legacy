namespace Aurora.Show;

// ---------------------------------------------------------------------------
// ColorProfile + ColorPalette
// ---------------------------------------------------------------------------

public sealed record ColorProfile
{
    public string        Name        { get; init; } = "";
    public string        DisplayName { get; init; } = "";
    public string        Description { get; init; } = "";

    /// <summary>
    /// Where the palette comes from. <see cref="PaletteGeneration.Procedural"/> — the default — builds it from a
    /// seed hue and a harmony. <see cref="PaletteGeneration.Curated"/> takes an exact palette from the hand-picked
    /// catalog instead, and then ignores <see cref="Progression"/>, <see cref="DriftSpeed"/>,
    /// <see cref="Harmony"/>, <see cref="Saturation"/> and <see cref="Brightness"/>: a curated palette carries its own.
    /// </summary>
    public PaletteGeneration Generation { get; init; } = PaletteGeneration.Procedural;

    // ── Procedural ──────────────────────────────────────────────────────────

    /// <summary>
    /// How the seed hue moves from one look to the next, across the whole hue wheel. Color generates colors
    /// only — when a new palette is requested is Transition's concern, never this field's.
    /// </summary>
    public HueProgression Progression { get; init; } = HueProgression.Drift;

    /// <summary>
    /// The Hue Step: movement magnitude, kept separate from <see cref="Progression"/> — the per-look advance for
    /// Drift, and the minimum separation between successive palettes for Random.
    /// </summary>
    public HueStep       DriftSpeed  { get; init; }

    public ColorHarmony  Harmony     { get; init; }

    /// <summary>
    /// [0..1]. A new profile starts vivid (90%). Studio offers 80–100% in steps of 5, but a profile may hold any
    /// value — the catalog uses 60–95% — and Studio carries it unchanged until the slider is moved.
    /// </summary>
    public float         Saturation  { get; init; } = 0.9f;

    /// <summary>
    /// [0..1], HSV value. Full by default (the catalog uses 85%) and not offered in Studio: the room\'s light level
    /// is Stage\'s, not Color\'s. The engine still honours it, so a profile that states one keeps its look.
    /// </summary>
    public float         Brightness  { get; init; } = 1f;

    // ── Curated ─────────────────────────────────────────────────────────────

    /// <summary>The curated palettes (<see cref="CuratedPalette.Id"/>) this profile may use. Empty = the whole catalog.</summary>
    public IReadOnlyList<string> Palettes { get; init; } = [];

    /// <summary>
    /// Whether two profiles say the same thing, by parameter values rather than identity (names are ignored) —
    /// Studio\'s test for "this edited profile is back on a catalog entry". Only the settings the active
    /// <see cref="Generation"/> actually reads are compared: a Curated profile reads nothing but its palette set.
    /// </summary>
    public bool HasSameSettingsAs(ColorProfile other)
    {
        if (Generation != other.Generation) return false;

        if (Generation == PaletteGeneration.Curated)
        {
            // An empty set and a set naming every palette enable the same thing.
            return CuratedPalettes.Resolve(Palettes).Select(p => p.Id).SequenceEqual(
                   CuratedPalettes.Resolve(other.Palettes).Select(p => p.Id));
        }

        static bool Close(float a, float b) => Math.Abs(a - b) <= 0.001f;

        return Progression == other.Progression &&
               DriftSpeed  == other.DriftSpeed &&
               Harmony     == other.Harmony &&
               Close(Saturation, other.Saturation) &&
               Close(Brightness, other.Brightness);
    }
}

public enum HueStep { Slow, Medium, Fast }

/// <summary>How a <see cref="ColorProfile"/> arrives at its three colours.</summary>
public enum PaletteGeneration
{
    /// <summary>A seed hue moves by <see cref="ColorProfile.Progression"/> and a harmony turns it into three roles.</summary>
    Procedural,

    /// <summary>A catalog palette is chosen each look from the enabled set — equally likely, never the same twice running — and used exactly.</summary>
    Curated,
}

/// <summary>How the seed hue advances per look, across the whole wheel. See <see cref="ColorProfile.Progression"/>.</summary>
public enum HueProgression
{
    /// <summary>Advance forward around the wheel by a <see cref="HueStep"/>-sized increment.</summary>
    Drift,

    /// <summary>Jump to a fresh hue anywhere on the wheel, at least a <see cref="HueStep"/>-sized distance from the last.</summary>
    Random,
}

public enum ColorHarmony
{
    Analogous,
    Complementary,
    Triadic,
    SplitComplementary,
    Monochrome,
}

public sealed record ColorPalette
{
    public RgbColor Primary   { get; init; }
    public RgbColor Secondary { get; init; }
    public RgbColor Accent    { get; init; }

    // Hue angles [0..360) — carried alongside RGB so consumers (e.g. hue wheel)
    // don't need to reverse-engineer HSV from the rendered color values.
    public float PrimaryHue   { get; init; }
    public float SecondaryHue { get; init; }
    public float AccentHue    { get; init; }
}

// ---------------------------------------------------------------------------
// StageProfile — per-fixture authoring. Individual fixtures are the only engine-level
// configuration unit; there is no group concept left in this model at all. Groups survive only
// as Studio-side fixture-chip selection conveniences (Aurora.UI), entirely outside this type. See
// Specs.Reference/Planning/Aurora-Engine-Implementation-Plan.md, M2.
// ---------------------------------------------------------------------------

public sealed record StageProfile
{
    public string Name        { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>
    /// Keyed by <see cref="Aurora.Rig.FixtureInstance.Name"/> (e.g. "WL", "L1", "Spider C") — the
    /// same stable string key <see cref="UvProfile.FixtureNames"/> already uses. A fixture absent
    /// from this dictionary is simply dark; there is no implicit default participation.
    /// </summary>
    public IReadOnlyDictionary<string, StageFixtureRules> Fixtures { get; init; }
        = new Dictionary<string, StageFixtureRules>();

    /// <summary>
    /// The room-level brightness budget (M8). Null — what every catalog profile carries — means no
    /// budget: output is exactly what the composition produced. Stage <i>owns</i> this configuration;
    /// <c>ShowDirector</c> <i>evaluates</i> it, once, on the final output after Motion and Effects have
    /// run. It is read live every tick and takes no part in generating a look, so tuning it never
    /// re-rolls or re-blends anything.
    /// </summary>
    public RoomBrightnessBudget? Budget { get; init; }
}

/// <summary>
/// A maximum — never a target — on the estimated combined brightness of the room. When the estimate of the
/// final output exceeds <see cref="MaxBrightness"/>, every lit fixture's master dimmer is scaled down by the
/// same factor, which keeps their relative balance, their colours and their choreography; nothing is ever
/// raised, so fewer lit fixtures never make the rest brighter.
/// </summary>
/// <remarks>
/// <para>
/// <b>The estimate is not the sum of dimmer percentages.</b> Each fixture contributes its weight times its
/// master dimmer times how much light its colours carry (a weighted sum of red, green and blue, so a blue wash
/// counts for far less than a white one). A Spider counts per lens: a fixture with every lens dark contributes
/// nothing however its arms move, and half its lenses lit contributes about half. Contributions add up and are
/// divided by the rig's total weight, so <see cref="MaxBrightness"/> reads as a fraction of the whole rig at full
/// white — 1.0 can never be exceeded.
/// </para>
/// <para>
/// <b>Provisional.</b> Every default weight below is a placeholder pending measurement on the real rig. This
/// mechanism being in place does not mean the budget is calibrated for the room.
/// </para>
/// </remarks>
public sealed record RoomBrightnessBudget
{
    /// <summary>Off by default, so a profile that carries a budget it has not switched on changes nothing.</summary>
    public bool Enabled { get; init; }

    /// <summary>[0..1] fraction of the whole rig at full white that the estimated output may reach.</summary>
    public float MaxBrightness { get; init; } = 0.5f;

    /// <summary>
    /// How long the scale takes to ease back up to 1 after a clamp, so a fixture switching off does not make
    /// the rest leap brighter. Reduction itself is always immediate — the budget is never exceeded while
    /// easing. 0 releases at once.
    /// </summary>
    public float ReleaseSeconds { get; init; } = 0.25f;

    // ── Provisional fixture weights: how much of the room's light a fixture at full white accounts for ──

    public float WashWeight   { get; init; } = 1.0f;
    public float SpotWeight   { get; init; } = 0.6f;
    public float SpiderWeight { get; init; } = 1.2f;

    /// <summary>
    /// The Pixel Bar (Betopper LW2418). **Provisional and uncalibrated**: 2.0 is simply the ratio of LED count to a
    /// wash (24 × 18 W against 12 × 18 W) — the manual lists 120 W for both, which does not reconcile, and the unit
    /// has not been compared against a wash on the rig. Retune it once it can be.
    /// </summary>
    public float PixelBarWeight { get; init; } = 2.0f;

    /// <summary>A wash's (or the Pixel Bar's) UV, as a share of that fixture's own weight at full UV — blacklight carries little visible light.</summary>
    public float UvWeight { get; init; } = 0.15f;

    /// <summary>Per-fixture weights (keyed by fixture name, as <see cref="StageProfile.Fixtures"/>) overriding the family weight.</summary>
    public IReadOnlyDictionary<string, float> FixtureWeights { get; init; } = new Dictionary<string, float>();
}

public enum StageIntensityBehavior { Fixed, Random }

/// <summary>
/// How this fixture's sampled baseline relates to another fixture's, for fixtures authored to
/// move together without any permanent structural pairing — the relationship exists only as a
/// name reference evaluated fresh each look, not a persistent group. Time-varying modulation
/// (oscillating in or out of phase) is Motion's concern (M4); Stage's own role is limited to how
/// the two fixtures' per-look baselines relate. See <see cref="StageFixtureRules.CoordinatesWith"/>.
/// </summary>
public enum StageCoordination { Independent, Synchronized, Opposing }

public sealed record StageFixtureRules
{
    public bool  Enabled      { get; init; }

    // Per-look intensity envelope [0..1]. This is the composition's level control;
    // ColorProfile.Brightness is the palette's character — they are deliberately separate, since
    // dimming by shrinking RGB values changes which Lime/Amber emitters fire at all, so colour
    // shifts as it dims (see Specs.Reference/05-Rig.md). Defaults to full output.
    public float MinIntensity { get; init; } = 1f;
    public float MaxIntensity { get; init; } = 1f;

    /// <summary>
    /// The value <see cref="StageIntensityBehavior.Fixed"/> uses every look. Null means the
    /// envelope's own midpoint — the explicit default the requirements call for, rather than an
    /// author having to compute it by hand.
    /// </summary>
    public float? Baseline { get; init; }

    /// <summary>
    /// Individual ceiling — this fixture's sampled intensity is clamped to this value after
    /// sampling, independent of the combined room-brightness budget (a separate, not-yet-built
    /// cross-fixture concept — M8). Defaults to uncapped.
    /// </summary>
    public float Ceiling { get; init; } = 1f;

    public StageIntensityBehavior Behavior { get; init; } = StageIntensityBehavior.Fixed;

    public StageCoordination Coordination { get; init; } = StageCoordination.Independent;

    /// <summary>
    /// The partner fixture's <see cref="Aurora.Rig.FixtureInstance.Name"/> for
    /// <see cref="StageCoordination.Synchronized"/>/<see cref="StageCoordination.Opposing"/>.
    /// Ignored for <see cref="StageCoordination.Independent"/>. If the named fixture does not
    /// exist, is not itself enabled, or is left unset, coordination falls back to Independent —
    /// a dangling reference degrades gracefully rather than throwing.
    /// </summary>
    public string? CoordinatesWith { get; init; }

    /// <summary>
    /// Weighted random pick among Primary/Secondary/Accent, rolled once per look. The sole color
    /// mechanism now — every fixture is independently authored, so a "split" or "alternating"
    /// look across several fixtures is simply different ColorWeights on each one, authored
    /// directly, rather than one shared pattern roll distributed by position. Defaults to Primary.
    /// </summary>
    public ColorWeights ColorWeights { get; init; } = new();

    /// <summary>
    /// Per-lens palette-role assignment for an 8-lens Spider-shaped fixture (index 0..7 = A1..A4,
    /// B1..B4 — see <see cref="Aurora.Rig.FixtureIntent.SegmentColors"/>). Null means "use
    /// ColorWeights instead". When set, it bypasses ColorWeights entirely: a single random roll
    /// has nothing meaningful to assign across 8 independently-colored lenses.
    /// </summary>
    public IReadOnlyList<PaletteRole>? LensRoles { get; init; }
}

/// <summary>Which <see cref="ColorPalette"/> slot a Stage fixture or lens draws its color from.</summary>
public enum PaletteRole { Primary, Secondary, Accent }

/// <summary>
/// Builds the 8-entry <see cref="StageFixtureRules.LensRoles"/> list for the common cases a Stage
/// profile actually authors. Lens order matches <see cref="Aurora.Rig.FixtureIntent.SegmentColors"/>:
/// index 0..3 = Arm A (A1..A4), 4..7 = Arm B (B1..B4).
/// </summary>
public static class LensRoles
{
    public static IReadOnlyList<PaletteRole> Uniform(PaletteRole role) =>
        new[] { role, role, role, role, role, role, role, role };

    public static IReadOnlyList<PaletteRole> ForArms(PaletteRole armA, PaletteRole armB) =>
        new[] { armA, armA, armA, armA, armB, armB, armB, armB };
}

public sealed record ColorWeights
{
    public float Primary   { get; init; } = 1f;
    public float Secondary { get; init; }
    public float Accent    { get; init; }
}

// ---------------------------------------------------------------------------
// MotionProfile
// ---------------------------------------------------------------------------

public sealed record MotionProfile
{
    public string                  Name        { get; init; } = "";
    public string                  DisplayName { get; init; } = "";
    public string                  Description { get; init; } = "";
    /// <summary>
    /// A spatial choreography across any ordered subset of the six washes (M7) — chases, pair exchanges,
    /// ripples, build/release, alternating groups and intensity waves. Replaces the old chase, whose scope
    /// was one of two hardcoded fixture sets.
    /// </summary>
    public WashChoreographySettings? WashChoreography { get; init; }

    /// <summary>
    /// Motion's time-varying intensity behaviors, each scoped to the fixtures it names. Replaces the
    /// single global <c>Pulsation</c> setting. A fixture is governed by at most one rule — the first
    /// listed that names it — so two music-reactive effects can never stack on one fixture. Null or
    /// empty leaves every level exactly as Stage composed it.
    /// </summary>
    public IReadOnlyList<IntensityModulation>? Modulation { get; init; }

    /// <summary>
    /// Spider bar-tilt movement, scoped per animation target — keyed by
    /// <see cref="Aurora.Rig.FixtureGroup.Spiders"/> (SL/SR) or
    /// <see cref="Aurora.Rig.FixtureGroup.Curtain"/> (SC), independently of each other. Replaces
    /// the single rig-wide <c>Sweep</c> field this profile used to carry, which <c>MotionEngine</c>
    /// applied identically to every Spider-profile fixture regardless of mount — making Spider C
    /// impossible to move differently from (or leave stationary while) SL/SR move. A scope absent
    /// from this map, or a null map, leaves that scope's Spiders at neutral tilt (TiltA=TiltB=0),
    /// the same as the old null-<c>Sweep</c> behavior.
    /// </summary>
    public IReadOnlyDictionary<string, SpiderMovementSettings>? SpiderMovement { get; init; }

    /// <summary>
    /// Per-lens animation, scoped the same way as <see cref="SpiderMovement"/> and set
    /// independently of it — a scope can animate lenses without moving arms, move arms without
    /// animating lenses, both, or neither. A scope absent from this map, or a null map, leaves
    /// Stage's static per-look <c>SegmentColors</c> (<see cref="StageFixtureRules.LensRoles"/>)
    /// untouched — this is the compatibility guarantee existing Sunset Vibes 5–8 depend on.
    /// </summary>
    public IReadOnlyDictionary<string, SpiderLensAnimationSettings>? SpiderLensAnimation { get; init; }

    /// <summary>
    /// A generative multi-stage choreography for Spider L/R (M6). While set it takes over the
    /// <c>Spiders</c> scope's lens animation and arm movement; Spider C is unaffected.
    /// </summary>
    public SpiderChoreographySettings? SpiderChoreography { get; init; }

    /// <summary>
    /// The Pixel Bar's eight zones: a continuous <see cref="PixelBarSettings.Base"/> with at most one
    /// <see cref="PixelBarSettings.Animation"/> over it. Null says nothing — Stage's solid colour stands, which is
    /// exactly what every pre-bar profile did. The rig has one bar, so this is one record, not a scope map.
    /// </summary>
    public PixelBarSettings? PixelBar { get; init; }

    /// <summary>
    /// A single coordinated wave across an ordered path of nodes spanning more than one fixture — for the first path,
    /// WL → the Pixel Bar's eight zones → WR. Null says nothing: every other field behaves exactly as it did before
    /// this one existed. While set, the path owns the washes it names (<see cref="WashChoreography"/> skips them) and
    /// the Pixel Bar's zones it names (<see cref="PixelBarSettings.Animation"/> does not run; the Base still draws
    /// underneath). Spiders are untouched.
    /// </summary>
    public PathChoreographySettings? PathChoreography { get; init; }
}

/// <summary>What a Pixel Bar's base layer shows under any animation.</summary>
public enum PixelBarBaseSource { Off, Solid, Gradient }

/// <summary>How a gradient blends between two anchor colours.</summary>
public enum PixelBarBlend
{
    /// <summary>Through HSV, shortest hue path — keeps saturation, so a saturated palette stays vivid (the default).</summary>
    Hsv,
    /// <summary>Straight RGB — passes through desaturated midpoints; a deliberate pastel look.</summary>
    Rgb,
}

/// <summary>How the animation's cursor chooses which zones are lit.</summary>
public enum PixelBarOrder
{
    /// <summary>Walks the zones in order, in <see cref="PixelBarAnimation.Direction"/>.</summary>
    Sequential,
    /// <summary>Picks uniformly each step, never the zone it just left.</summary>
    Random,
    /// <summary>Moves one zone either way each step, bouncing at the ends.</summary>
    RandomWalk,
    /// <summary>Visits every zone once in a random permutation, then reshuffles.</summary>
    Shuffle,
    /// <summary>1 → 8 → 2 → 7 → 3 → 6 → 4 → 5: the two ends, then the next pair in, and so on.</summary>
    AlternatingEnds,
}

/// <summary>What the animation does with the zones its cursor has passed.</summary>
public enum PixelBarOccupancy
{
    /// <summary>Only the cursor's zones are lit (chase, comet, ripple, pulse).</summary>
    Head,
    /// <summary>Zones stay lit as the cursor passes them until the cycle ends.</summary>
    Build,
    /// <summary>Build, then release in the same order, ending dark.</summary>
    BuildRelease,
}

/// <summary>The colour an animation lays over its base.</summary>
public enum PixelBarColour { Primary, Secondary, Accent, Dark }

/// <summary>Whether the cursor jumps from step to step or glides between them.</summary>
public enum PixelBarMotion { Stepped, Smooth }

/// <summary>
/// The Pixel Bar's base layer — continuous illumination under everything else. Anchors are palette roles,
/// so the colours follow the live palette while the shape stays put.
/// </summary>
public sealed record PixelBarBase
{
    public PixelBarBaseSource Source { get; init; } = PixelBarBaseSource.Solid;

    /// <summary>First anchor. Null on a Solid or uniform base means "the colour Stage rolled for this look".</summary>
    public PaletteRole? RoleA { get; init; }

    public PaletteRole  RoleB { get; init; } = PaletteRole.Secondary;

    /// <summary>Optional third anchor; set it for a three-colour gradient A → B → C.</summary>
    public PaletteRole? RoleC { get; init; }

    public PixelBarBlend Blend { get; init; } = PixelBarBlend.Hsv;

    /// <summary>
    /// Zones one pass of the anchors spans. Static: an open ramp from A at zone 0 to the last anchor at zone
    /// <c>Spread − 1</c>. Drifting: the period of a seamless cycle. 0 = the whole bar one colour at any instant.
    /// </summary>
    public float SpreadZones { get; init; } = 8f;

    /// <summary>Seconds for one full cycle of the anchors. 0 = static. Wall-clock, never beat-locked.</summary>
    public float DriftSeconds { get; init; }

    /// <summary>Forward / Reverse; PingPong sweeps one period and returns.</summary>
    public ProgressionMode DriftDirection { get; init; } = ProgressionMode.Forward;

    /// <summary>Base brightness as a fraction of its colour, so an animation can pop over a low base.</summary>
    public float Level { get; init; } = 1f;
}

/// <summary>
/// One parametric runner laid over the base. Every named look (chase, comet, ripple, crossing, alternating,
/// build &amp; release, scatter, sparkle, shuffle fill, pulse) is a set of these parameters — see
/// <c>PixelBarPresets</c> — not a separate algorithm.
/// </summary>
public sealed record PixelBarAnimation
{
    /// <summary>Cursors at once (1–4), spaced evenly around the traversal.</summary>
    public int Heads { get; init; } = 1;

    /// <summary>Consecutive zones each cursor lights (1–8).</summary>
    public int Width { get; init; } = 1;

    /// <summary>Steps over which a lit zone fades back to the base. 0 = lit only while the cursor is on it.</summary>
    public float Decay { get; init; }

    public PixelBarOccupancy Occupancy { get; init; } = PixelBarOccupancy.Head;

    public PixelBarOrder Order { get; init; } = PixelBarOrder.Sequential;

    public ProgressionMode Direction { get; init; } = ProgressionMode.Forward;

    /// <summary>Folds the bar about its centre so zones i and 7 − i move together. Forward then runs outside → inside.</summary>
    public bool Mirror { get; init; }

    /// <summary>With two or more heads, every second head travels the opposite way — the crossing.</summary>
    public bool Opposed { get; init; }

    public PixelBarColour Colour { get; init; } = PixelBarColour.Accent;

    /// <summary>1 replaces the base under a lit zone; less blends toward it.</summary>
    public float Strength { get; init; } = 1f;

    public PixelBarMotion Motion { get; init; } = PixelBarMotion.Stepped;

    public MotionTimingMode Timing { get; init; } = MotionTimingMode.Beat;
    public ChaseStepBeats   StepBeats { get; init; } = ChaseStepBeats.One;
    public int              StepBars { get; init; } = 1;
    public float            StepSeconds { get; init; } = 1f;
}

/// <summary>A Pixel Bar's eight zones: a base, and at most one animation over it.</summary>
public sealed record PixelBarSettings
{
    public PixelBarBase       Base      { get; init; } = new();
    public PixelBarAnimation? Animation { get; init; }
}

/// <summary>The spatial patterns a wash choreography can play over its ordered fixtures.</summary>
public enum WashPattern
{
    /// <summary>A runner of <see cref="WashChoreographySettings.Size"/> fixtures travels the order.</summary>
    Chase,

    /// <summary>The order is read as consecutive pairs; one pair is lit at a time, stepping through them.</summary>
    PairExchange,

    /// <summary>A ring lights from the middle of the order outward (or, reversed, from the ends inward).</summary>
    Ripple,

    /// <summary>Fixtures come on a chunk at a time until all are lit, then go out a chunk at a time, ending in darkness.</summary>
    BuildRelease,

    /// <summary>Blocks of <see cref="WashChoreographySettings.Size"/> fixtures take turns: first, third… then second, fourth…</summary>
    AlternatingGroups,

    /// <summary>A bright head with a tail that fades through <see cref="WashChoreographySettings.Levels"/> intensity levels.</summary>
    IntensityWave,
}

/// <summary>How palette roles are dealt to the lit washes. Motion only ever picks among the palette's three colours.</summary>
public enum WashColorMode
{
    /// <summary>Every lit wash is Primary.</summary>
    Primary,

    /// <summary>The pattern's lead fixture is Primary, the rest Secondary.</summary>
    Dual,

    /// <summary>Primary, Secondary and Accent dealt in turn along the order.</summary>
    Spread,

    /// <summary>As <see cref="Spread"/>, but the three colours move one place along the order every step.</summary>
    Traveling,
}

/// <summary>
/// A choreography over the washes, in the order given: any subset of WL, WR, L1, L2, R1, R2 in any order.
/// The fixture names are only keys — the engine has no idea which ones are "left" or "inner"; the
/// presets in <see cref="WashPresets"/> are conveniences that fill this list, never limits.
/// </summary>
/// <remarks>
/// Stage decides which fixtures may light at all; this decides which of them, at which instant. A listed
/// fixture Stage left off is not a participant (the pattern runs over the others, in order), a fixture
/// not listed is left exactly as Stage composed it, and nothing here can light a fixture Stage disabled.
/// A step is a beat count, a bar count or a number of seconds (<see cref="Timing"/>); beat and bar steps
/// keep going at the last-heard tempo if the beat is lost.
/// </remarks>
public sealed record WashChoreographySettings
{
    public WashPattern Pattern { get; init; } = WashPattern.Chase;

    /// <summary>Fixture names (<c>WL</c>, <c>L1</c> …) in the order the pattern runs along. Empty does nothing.</summary>
    public IReadOnlyList<string> Fixtures { get; init; } = [];

    /// <summary>Forward, Reverse, or PingPong (out and back) along the pattern's cycle.</summary>
    public ProgressionMode Direction { get; init; } = ProgressionMode.Forward;

    /// <summary>Runner length (Chase), block size (AlternatingGroups), chunk per step (BuildRelease), wave width (IntensityWave). Clamped to the fixture count.</summary>
    public int Size { get; init; } = 1;

    /// <summary>IntensityWave only: how many intensity levels the tail steps through (2 = on/off).</summary>
    public int Levels { get; init; } = 3;

    public WashColorMode Colors { get; init; } = WashColorMode.Primary;

    public MotionTimingMode Timing { get; init; } = MotionTimingMode.Beat;
    public ChaseStepBeats StepBeats { get; init; } = ChaseStepBeats.One;
    public int StepBars { get; init; } = 1;
    public float StepSeconds { get; init; } = 0.5f;
}

// ---------------------------------------------------------------------------
// Path choreography — one wave across fixtures of more than one family
// ---------------------------------------------------------------------------

/// <summary>
/// One position on a path: a whole wash (<see cref="Zone"/> null), or one of the Pixel Bar's eight zones
/// (<see cref="Fixture"/> is the bar's name, <see cref="Zone"/> 0–7, 0 being the bar's left-most zone in the
/// Rig spec's sense). Names are keys into the rig, as <see cref="WashChoreographySettings.Fixtures"/> treats them.
/// </summary>
public sealed record PathNode
{
    public string Fixture { get; init; } = "";
    public int?   Zone    { get; init; }
}

/// <summary>
/// Where a path goes, apart from how anything moves along it. Geometry is data, so a different physical layout (or a
/// second path later) is a different <see cref="PathGeometry"/>, not different engine code.
/// </summary>
public sealed record PathGeometry
{
    /// <summary>What the geometry is called. Not <c>Name</c>: the profile-source emitter blanks every property of that name for retyping.</summary>
    public string Label { get; init; } = "";

    /// <summary>The nodes in order. The cursor's Forward direction runs first → last.</summary>
    public IReadOnlyList<PathNode> Nodes { get; init; } = [];

    /// <summary>The same nodes last → first. Only needed when the physical order turns out to be the other way round.</summary>
    public PathGeometry Reversed() => this with { Label = Label + " (reversed)", Nodes = [.. Nodes.Reverse()] };

    /// <summary>True when any node is one of the Pixel Bar's zones.</summary>
    public bool HasBar => Nodes.Any(n => n.Zone is not null);

    /// <summary>
    /// Each run of Pixel Bar zones in the path read the other way, the washes where they were: <c>WL, PB1…PB8, WR</c> becomes
    /// <c>WL, PB8…PB1, WR</c>. For a bar whose zone 0 turns out to be the end nearer the other wash. Flipping twice is the original.
    /// </summary>
    public PathGeometry BarFlipped()
    {
        var flipped = new List<PathNode>(Nodes.Count);
        for (int i = 0; i < Nodes.Count;)
        {
            if (Nodes[i].Zone is null) { flipped.Add(Nodes[i++]); continue; }
            int end = i;
            while (end < Nodes.Count && Nodes[end].Zone is not null) end++;
            for (int k = end - 1; k >= i; k--) flipped.Add(Nodes[k]);
            i = end;
        }
        return this with { Label = Label + " (bar flipped)", Nodes = flipped };
    }
}

/// <summary>What a path node shows while the wave is not on it.</summary>
public enum PathBackground
{
    /// <summary>A wash rests at Stage's Min (still lit); a Pixel Bar zone rests at the bar's Base layer (black if none is authored).</summary>
    Floor,
    /// <summary>A wash goes fully dark (the same suppression the wash chase uses); a bar zone goes black. The Base does not show under path zones.</summary>
    Dark,
}

/// <summary>How the wave's colour is chosen along the path.</summary>
public enum PathColourMode
{
    /// <summary>Every lit node is <see cref="PathChoreographySettings.ColourA"/>.</summary>
    Fixed,
    /// <summary>A cyclic gradient A → B (→ C) laid along the path. A wash takes the nearest of the three roles; a bar zone blends.</summary>
    Gradient,
}

/// <summary>
/// One wave over the nodes of a <see cref="PathGeometry"/>. One cursor, one clock: every node's brightness is read from
/// the same head position, so the wave is a single object rather than separate animations that happen to coincide.
/// Intensity and colour travel independently — <see cref="ColourRate"/> sets how fast the colour pattern follows the head.
/// </summary>
/// <remarks>
/// Brightness is a heat in [0,1] per node. A wash is dimmed between Stage's Min and the level Stage composed (never
/// above it); a Pixel Bar zone mixes from its background toward the wave colour. Only palette roles are ever used —
/// no hue is generated. A node whose fixture Stage left inactive is skipped and the path closes up around the gap;
/// nothing here activates a fixture. <see cref="Direction"/> PingPong ignores <see cref="Wrap"/>.
/// </remarks>
public sealed record PathChoreographySettings
{
    public PathGeometry Path { get; init; } = PathPresets.ExtendedCurtain;

    public ProgressionMode Direction { get; init; } = ProgressionMode.Forward;

    /// <summary>Forward/Reverse: the runner continues across the end of the path onto its start (a ring). Off: it restarts at the start.</summary>
    public bool Wrap { get; init; } = true;

    /// <summary>Nodes lit at full by the head (1 – node count).</summary>
    public int Width { get; init; } = 1;

    /// <summary>Nodes of fade left behind the runner. 0 = no trail.</summary>
    public int Tail { get; init; }

    /// <summary>Stepped: the head sits on whole nodes and jumps. Smooth: it glides between them. (The Pixel Bar's own enum, reused.)</summary>
    public PixelBarMotion Motion { get; init; } = PixelBarMotion.Smooth;

    public MotionTimingMode Timing { get; init; } = MotionTimingMode.Beat;
    public ChaseStepBeats   StepBeats { get; init; } = ChaseStepBeats.One;
    public int              StepBars { get; init; } = 1;
    /// <summary>Seconds the head takes to move one node, for <see cref="MotionTimingMode.Timer"/>.</summary>
    public float            StepSeconds { get; init; } = 0.5f;

    public PathColourMode ColourMode { get; init; } = PathColourMode.Fixed;
    public PaletteRole    ColourA    { get; init; } = PaletteRole.Primary;
    public PaletteRole    ColourB    { get; init; } = PaletteRole.Secondary;
    public PaletteRole?   ColourC    { get; init; }

    /// <summary>
    /// How fast the gradient follows the head, as a multiple of it: 1 = the colour pattern is pinned to the head,
    /// 0 = a static gradient the brightness moves across, 0.5 = half speed, negative = against it.
    /// </summary>
    public float ColourRate { get; init; }

    public PixelBarBlend ColourBlend { get; init; } = PixelBarBlend.Hsv;

    public PathBackground Background { get; init; } = PathBackground.Floor;

    // ── Gestures (M2) ────────────────────────────────────────────────────────────────────────────────────────
    // Every gesture reads the same clock and the same per-node trail; they differ only in which nodes the head covers when.

    /// <summary>Which shape the light makes. Wave: one runner along the path. Converge/Diverge: paired runners meeting at / leaving the middle. CallResponse: one region plays, then the other answers.</summary>
    public PathGesture Gesture { get; init; } = PathGesture.Wave;

    /// <summary>Beat timing only: step on the bar line (beat 1, then every <see cref="StepBeats"/> beats) instead of counting from wherever the layer started.</summary>
    public bool BarAligned { get; init; }

    // ── Call & Response only ──
    /// <summary>Sequential: the answering region sweeps after the caller has. Alternating: each region lights as a block, taking turns.</summary>
    public CallResponseOrder ResponseOrder { get; init; } = CallResponseOrder.Sequential;

    /// <summary>Steps of silence between the call and the response (and before the call comes round again). 0–8.</summary>
    public int ResponseDelay { get; init; } = 1;

    public PaletteRole CallRole     { get; init; } = PaletteRole.Primary;
    public PaletteRole ResponseRole { get; init; } = PaletteRole.Secondary;

    /// <summary>How hard the answer lights relative to the call, [0,1]. The call is always full.</summary>
    public float ResponseLevel { get; init; } = 1f;
}

/// <summary>The shapes a path can make. They share one clock, one cursor convention and one trail; none is a separate animation.</summary>
public enum PathGesture
{
    /// <summary>One runner along the path in <see cref="PathChoreographySettings.Direction"/>.</summary>
    Wave,
    /// <summary>The path is read as nested pairs (outermost first). A runner of pairs moves from the ends toward the middle.</summary>
    Converge,
    /// <summary>As Converge, from the middle out to the ends.</summary>
    Diverge,
    /// <summary>The first half of the path calls; the second half answers after <see cref="PathChoreographySettings.ResponseDelay"/>.</summary>
    CallResponse,
}

public enum CallResponseOrder { Sequential, Alternating }

/// <summary>What a path wave did on the last tick. Other layers may react to these; there is no bus — the engine reads the flag.</summary>
[Flags]
internal enum PathEvents
{
    None           = 0,
    /// <summary>A Forward/Reverse head completed the path and began again, or a call-and-response cycle began again.</summary>
    Wrapped        = 1 << 0,
    /// <summary>A Ping-Pong head turned round at an end.</summary>
    Reversed       = 1 << 1,
    /// <summary>A gesture cycle began: a wrap, a Ping-Pong turn back to the start, or the start of a call.</summary>
    SegmentStarted = 1 << 2,
}

/// <summary>When a Spider choreography may begin its next execution. Immediately is the original behaviour (never held).</summary>
public enum ChoreographyStart
{
    Immediately,
    /// <summary>On the next four-bar phrase boundary (at the last tempo heard when there is no rhythm lock).</summary>
    PhraseBoundary,
    /// <summary>On the next time the path wave wraps. Immediately if no path is playing.</summary>
    PathWrapped,
    /// <summary>On the next time a Ping-Pong path turns round. Immediately if no path is playing.</summary>
    PathReversed,
    /// <summary>On the next time the path begins a gesture cycle. Immediately if no path is playing.</summary>
    PathSegmentStarted,
}

public enum ChaseStepBeats { One = 1, Two = 2, Four = 4 }

public enum MotionSpeed { Slow, Medium, Fast }

/// <summary>Which of the two non-oscillating/oscillating shapes a <see cref="SpiderMovementSettings"/> carries.</summary>
public enum SpiderMovementMode { Fixed, Sweep, BeatStepped }

/// <summary>
/// One animation scope's bar-tilt behavior: either a non-oscillating <see cref="SpiderMovementMode.Fixed"/>
/// target or the oscillating <see cref="SpiderMovementMode.Sweep"/> shape the rig-wide <c>SpiderSweepSettings</c>
/// used to carry alone. One record with a mode flag — the same convention <see cref="LaserBankBehavior"/>
/// already uses for its own per-mode field sets — rather than a type hierarchy, since the two shapes
/// are small and mutually exclusive.
/// </summary>
public sealed record SpiderMovementSettings
{
    public SpiderMovementMode Mode { get; init; } = SpiderMovementMode.Fixed;

    // ── Fixed mode ───────────────────────────────────────────────────────
    /// <summary>[-1..1] held tilt target, no oscillation. See <see cref="Aurora.Rig.SpiderMotionIntent"/>.</summary>
    public float FixedTiltA { get; init; }
    /// <summary>[-1..1] held tilt target, no oscillation.</summary>
    public float FixedTiltB { get; init; }

    // ── Sweep mode — same fields the old rig-wide SpiderSweepSettings carried ───────────────
    public MotionSpeed Speed      { get; init; }
    public float       BaseAngle  { get; init; }
    public float       SweepRange { get; init; }
    public bool        Mirror     { get; init; }

    // ── BeatStepped mode — incremental movement on the musical clock (M5) ──────────────────
    // One shared position walks [StepMin, StepMax] by StepSize on every StepBeats beats (timer
    // fallback at the last-heard tempo while there is no rhythm lock), bouncing at the ends. The
    // four arms of Spider L/R are split into two groups by Grouping; the second group follows the
    // first by Relationship. Spider C is never stepped (see MotionEngine) — its arms stay Fixed.
    public ChaseStepBeats StepBeats { get; init; } = ChaseStepBeats.One;

    /// <summary>Tilt units moved per step, in the same [-1..1] units as <see cref="FixedTiltA"/> (1 = 45°). 0 is a valid, stationary setting.</summary>
    public float StepSize { get; init; } = 0.1f;

    /// <summary>Soft bounds the stepped position bounces between. Always clamped to the hardware range [-1..1].</summary>
    public float StepMin { get; init; } = -0.5f;
    public float StepMax { get; init; } = 0.5f;

    public ArmGrouping Grouping { get; init; } = ArmGrouping.AllFour;
    public ArmRelationship Relationship { get; init; } = ArmRelationship.Identical;
}

/// <summary>How Spider L/R's four arms (L-A, L-B, R-A, R-B) divide into two movement groups.</summary>
public enum ArmGrouping
{
    /// <summary>All four arms are one group and move together.</summary>
    AllFour,

    /// <summary>2+2: Spider L's arms against Spider R's.</summary>
    ByFixture,

    /// <summary>2+2: both Arm A against both Arm B.</summary>
    ByArm,

    /// <summary>2+2: L-A with R-B against L-B with R-A.</summary>
    Crossed,
}

/// <summary>How the second arm group's position follows the first's. Ignored for <see cref="ArmGrouping.AllFour"/>.</summary>
public enum ArmRelationship
{
    Identical,

    /// <summary>Reflected about neutral: the second group sits at the negative of the first's tilt.</summary>
    Mirrored,

    /// <summary>Reflected about the middle of the step band, so the groups always move in opposite directions.</summary>
    Opposing,
}

// ---------------------------------------------------------------------------
// Spider lens animation
// ---------------------------------------------------------------------------

/// <summary>
/// The closed set of spatial pattern generators <c>SpiderPatternGenerator</c> implements. Each is
/// a pure function of (layout, phase) → per-lens heat — see <c>Specs.Reference/Show/03-Engines.md</c>,
/// "MotionEngine — lens patterns". Deliberately closed (no plugin/scripting surface): a Vibe
/// author picks one of these and tunes its small set of parameters, rather than authoring new
/// pattern code.
/// </summary>
public enum MotionPatternKind { Chase, Alternating, Mirror, CenterOut, Converging }

/// <summary>How a pattern's phase advances tick over tick.</summary>
public enum ProgressionMode { Forward, Reverse, PingPong }

/// <summary>How a pattern's phase is stepped forward.</summary>
public enum MotionTimingMode
{
    /// <summary>Continuous, wall-clock-paced advance — no audio dependency.</summary>
    Timer,
    /// <summary>Steps every <see cref="SpiderLensAnimationSettings.StepBeats"/> beats, with the
    /// same beat-wrap-detection + energy-delta fallback <c>MotionEngine</c>'s Wash chase already uses.</summary>
    Beat,
    /// <summary>Steps every <see cref="SpiderLensAnimationSettings.StepBars"/> bars, detected via
    /// <c>RhythmState</c>'s monotonic <c>BarIndex</c> rather than the single-frame
    /// <c>IsBarBoundary</c> flag, to stay immune to Show's audio-poll aliasing the same way beat
    /// stepping already is by reading <c>Beat.Phase</c> instead of <c>IsBeat</c>.</summary>
    BarSync,
}

/// <summary>How a per-lens heat value becomes a visible intensity.</summary>
public enum SpiderLensIntensityMode
{
    /// <summary>Heat thresholds to fully on or fully off — no soft edges.</summary>
    OnOff,
    /// <summary>Heat is used continuously, giving soft-edged runners/expansions.</summary>
    Fade,
    /// <summary>Like Fade, but the falloff trails only behind a runner's direction of travel,
    /// using <see cref="SpiderLensAnimationSettings.TrailLength"/> instead of <c>RunnerSize</c>.</summary>
    Trail,
    /// <summary>The pattern's own binary shape, multiplied by a slow sine envelope over time —
    /// the spatial arrangement stays crisp while the whole thing pulses together.</summary>
    Breathing,
}

/// <summary>Which kind of value colors one side (foreground or background) of a lens animation.</summary>
public enum SpiderLensColorSourceKind
{
    /// <summary>Palette-derived — <see cref="SpiderLensColorSource.Role"/> picks Primary/Secondary/Accent.</summary>
    Palette,
    /// <summary>An explicit discrete color authored directly, independent of the palette.</summary>
    Explicit,
    /// <summary>Fully dark — the valid "no background" state the brief calls out explicitly.</summary>
    Off,
}

/// <summary>
/// One side (foreground or background) of a lens animation's color assignment. Either palette-
/// derived or an explicit color feed into the same assignment step, per the architecture review —
/// Motion does not need two different code paths for "role" vs "literal color."
/// </summary>
public sealed record SpiderLensColorSource
{
    public SpiderLensColorSourceKind Kind  { get; init; } = SpiderLensColorSourceKind.Palette;
    public PaletteRole               Role  { get; init; } = PaletteRole.Primary;
    public RgbColor                  Color { get; init; }

    public static SpiderLensColorSource FromRole(PaletteRole role) =>
        new() { Kind = SpiderLensColorSourceKind.Palette, Role = role };

    public static SpiderLensColorSource FromColor(RgbColor color) =>
        new() { Kind = SpiderLensColorSourceKind.Explicit, Color = color };

    public static SpiderLensColorSource Off => new() { Kind = SpiderLensColorSourceKind.Off };
}

/// <summary>
/// One animation scope's per-lens pattern: Pattern + Color assignment + Intensity envelope +
/// Progression + Timing, composed per the Motion Engine 2.0 architecture review. Written into
/// <see cref="Aurora.Rig.FixtureIntent.SegmentColors"/> only — no new Rig-layer field, so per-lens
/// intensity (fade/trail/breathing) is realized as color scaling toward <see cref="Background"/>,
/// computed here, before the color ever reaches Aurora.Rig.
/// </summary>
public sealed record SpiderLensAnimationSettings
{
    public MotionPatternKind Pattern     { get; init; } = MotionPatternKind.Chase;
    public ProgressionMode   Progression { get; init; } = ProgressionMode.Forward;

    /// <summary>Cells wide the lit runner/expansion is, for <see cref="SpiderLensIntensityMode.OnOff"/>
    /// and <see cref="SpiderLensIntensityMode.Fade"/>. Clamped to [1, 8].</summary>
    public int RunnerSize { get; init; } = 1;

    public SpiderLensColorSource Foreground { get; init; } = SpiderLensColorSource.FromRole(PaletteRole.Primary);
    public SpiderLensColorSource Background { get; init; } = SpiderLensColorSource.Off;

    public SpiderLensIntensityMode Intensity { get; init; } = SpiderLensIntensityMode.OnOff;

    /// <summary>Cells of trailing falloff behind a runner's head, used only by
    /// <see cref="SpiderLensIntensityMode.Trail"/> instead of <see cref="RunnerSize"/>. Clamped to [1, 8].</summary>
    public int TrailLength { get; init; } = 3;

    public MotionTimingMode Timing { get; init; } = MotionTimingMode.Beat;

    /// <summary>Seconds for one full pattern cycle, used only by <see cref="MotionTimingMode.Timer"/>.</summary>
    public float StepSeconds { get; init; } = 4f;

    /// <summary>Beats per step, used only by <see cref="MotionTimingMode.Beat"/>. Reuses
    /// <see cref="ChaseStepBeats"/> rather than inventing a second beats-per-step enum.</summary>
    public ChaseStepBeats StepBeats { get; init; } = ChaseStepBeats.One;

    /// <summary>Bars per step, used only by <see cref="MotionTimingMode.BarSync"/>.</summary>
    public int StepBars { get; init; } = 1;

    // ── Spider L/R topology (M5) — read by the "Spiders" scope only; Spider C (a single fixture) ignores them ──

    /// <summary>
    /// How Spider R's lens activation derives from Spider L's: the same pattern (Identical, the
    /// default — exactly the pre-M5 behaviour), reflected, inverted, phase-shifted, or run
    /// separately. Applies to which lenses are lit, independently of <see cref="ColorRelationship"/>.
    /// </summary>
    public LensRelationship ActivationRelationship { get; init; } = LensRelationship.Identical;

    /// <summary>How Spider R's lens colour roles derive from Spider L's. Independent of <see cref="ActivationRelationship"/>.</summary>
    public LensRelationship ColorRelationship { get; init; } = LensRelationship.Identical;

    /// <summary>Offset activation: how far Spider R's pattern is shifted from Spider L's, as a fraction of a cycle [0..1).</summary>
    public float RelationshipOffset { get; init; } = 0.5f;

    /// <summary>Offset colour: how many places each palette role is advanced (Primary → Secondary → Accent → Primary).</summary>
    public int ColorOffsetSteps { get; init; } = 1;

    /// <summary>Independent activation: the pattern Spider R runs on its own, on the same musical clock.</summary>
    public MotionPatternKind IndependentPattern { get; init; } = MotionPatternKind.Chase;

    /// <summary>Colour of each fixture's Arm B lit lenses. Null = same as <see cref="Foreground"/> (one colour per fixture).</summary>
    public SpiderLensColorSource? ArmBForeground { get; init; }

    /// <summary>Independent colour: what Spider R's lit lenses use. Null = same as Spider L's.</summary>
    public SpiderLensColorSource? IndependentForeground { get; init; }

    /// <summary>
    /// Global choreography: when set, the lens pattern is a runner along this explicit order over all
    /// 16 lenses of both fixtures, and the relationship fields above are not used. Null = the
    /// relationship-based generation.
    /// </summary>
    public GlobalLensPattern? Global { get; init; }
}

/// <summary>How one Spider fixture's lens activation or colour derives from the other's.</summary>
public enum LensRelationship
{
    /// <summary>The same arrangement on both. The default, and what every pre-M5 profile does.</summary>
    Identical,

    /// <summary>
    /// Point-reflected across the fixture: each lens takes the value of the lens at the opposite arm and
    /// the opposite end (L-A1 ↔ R-B4, …). Logical, not physical — whether this reads as a stage-centre
    /// mirror depends on how each fixture is mounted and its REV setting, which is a rig check.
    /// </summary>
    Mirrored,

    /// <summary>Activation: lit where the other is dark. Colour: each palette role swapped for its complement (Primary ↔ Secondary, Accent → Primary).</summary>
    Complementary,

    /// <summary>Activation: the pattern shifted by <see cref="SpiderLensAnimationSettings.RelationshipOffset"/>. Colour: roles advanced by <see cref="SpiderLensAnimationSettings.ColorOffsetSteps"/>.</summary>
    Offset,

    /// <summary>Not derived: Spider R runs <see cref="SpiderLensAnimationSettings.IndependentPattern"/> / <see cref="SpiderLensAnimationSettings.IndependentForeground"/> itself.</summary>
    Independent,
}

/// <summary>What one lens is assigned to show: a palette role, or nothing.</summary>
public enum LensRole { Off, Primary, Secondary, Accent }

/// <summary>
/// An explicit choreography over Spider L/R's 16 lenses. Cells are addressed by a flat index in
/// the logical order [L-A1..A4, L-B1..B4, R-A1..A4, R-B1..B4] (<c>SpiderTopology</c>) — arbitrary
/// order, any subset, across all four arms. A runner (<see cref="SpiderLensAnimationSettings.RunnerSize"/>
/// wide) walks <see cref="Order"/> on the shared musical clock.
/// </summary>
public sealed record GlobalLensPattern
{
    /// <summary>Cell indices 0..15, in the order the runner visits them. Empty lights nothing; out-of-range and repeated entries are ignored.</summary>
    public IReadOnlyList<int> Order { get; init; } = [];

    /// <summary>
    /// Role of each entry in <see cref="Order"/> (same positions); <see cref="LensRole.Off"/> leaves that
    /// lens dark when the runner reaches it. Null, or entries missing past its end, use
    /// <see cref="SpiderLensAnimationSettings.Foreground"/>.
    /// </summary>
    public IReadOnlyList<LensRole>? Roles { get; init; }
}


// ---------------------------------------------------------------------------
// Spider choreography — multi-stage, generative (M6)
// ---------------------------------------------------------------------------

/// <summary>
/// How an execution orders the sixteen Spider L/R lenses — each a generator of one ordering over the
/// unified topology (<c>SpiderTopology</c>). Equal probability among the enabled families by default.
/// </summary>
public enum ChoreographyFamily
{
    /// <summary>One corresponding lens across L-A, L-B, R-A, R-B in turn, then the next position along the arms.</summary>
    ArmToArm,

    /// <summary>Whole arms in turn: L-A, L-B, R-A, R-B.</summary>
    ArmByArm,

    /// <summary>Spider L's loop A1→A4→B4→B1, then Spider R's.</summary>
    Serpentine,

    /// <summary>Spider L and Spider R alternating along their loops.</summary>
    Interleave,

    /// <summary>Outer lenses first, closing in on the centre.</summary>
    Converge,

    /// <summary>Centre lenses first, opening outward.</summary>
    Ripple,

    /// <summary>A seeded shuffle of all sixteen.</summary>
    Scatter,
}

/// <summary>How lenses come on (Build) or go out (Release).</summary>
public enum RevealStyle
{
    /// <summary>One lens per step.</summary>
    Progressive,

    /// <summary><see cref="SpiderChoreographySettings.GroupSize"/> lenses per step.</summary>
    Grouped,

    /// <summary>All at once, taking no steps at all.</summary>
    Instant,
}

/// <summary>How an execution assigns palette roles to its lenses.</summary>
public enum ChoreographyColorMode
{
    /// <summary>Every lens the same role.</summary>
    Uniform,

    /// <summary>Spider L one role, Spider R another.</summary>
    PerFixture,

    /// <summary>Each of the four arms its own role.</summary>
    PerArm,

    /// <summary>Roles dealt round the lenses in the order they come on.</summary>
    PerLens,
}

/// <summary>
/// A generative, multi-stage choreography for Spider L/R (the <c>Spiders</c> scope; Spider C is never
/// choreographed and stays at its fixed position). While set, it takes over that scope's lens
/// animation and arm movement. Each <i>execution</i> is planned from the ranges and pools below —
/// ordering family, lens count, colours, reveal styles, durations, arm movement — then plays
/// <b>[Reposition] → Build → (Hold | Move)* → Release</b> to completion, and only then is a new one
/// planned. A parametric template is the same settings with the ranges collapsed to single values.
/// </summary>
/// <remarks>
/// Every duration is counted in <i>steps</i> of the choreography clock: <see cref="Timing"/> picks
/// whether a step is some beats, some bars, or some seconds. All pools default to "everything", so an
/// empty list is the full set. Nothing is random outside these pools and ranges.
/// </remarks>
public sealed record SpiderChoreographySettings
{
    // ── The clock: what one step is ──────────────────────────────────────────

    /// <summary>Beat: a step is <see cref="StepBeats"/> beats. BarSync: <see cref="StepBars"/> bars. Timer: <see cref="StepSeconds"/>. Beat and BarSync fall back to a timer at the last-heard tempo without a rhythm lock.</summary>
    public MotionTimingMode Timing { get; init; } = MotionTimingMode.Beat;
    public ChaseStepBeats StepBeats { get; init; } = ChaseStepBeats.One;
    public int StepBars { get; init; } = 1;
    public float StepSeconds { get; init; } = 0.5f;

    // ── Lenses ───────────────────────────────────────────────────────────────

    /// <summary>Orderings an execution may use. Empty = all.</summary>
    public IReadOnlyList<ChoreographyFamily> Families { get; init; } = [];

    /// <summary>Palette roles an execution may assign (Off is ignored). Empty = Primary, Secondary and Accent.</summary>
    public IReadOnlyList<LensRole> Colors { get; init; } = [];

    /// <summary>How roles are dealt to lenses. Empty = all.</summary>
    public IReadOnlyList<ChoreographyColorMode> ColorModes { get; init; } = [];

    /// <summary>How many lenses an execution lights, 0–16. Zero is a valid, fully dark composition.</summary>
    public int DensityMin { get; init; } = 1;
    public int DensityMax { get; init; } = 8;

    /// <summary>Allowed ways to come on / go out. Empty = all.</summary>
    public IReadOnlyList<RevealStyle> BuildStyles { get; init; } = [];
    public IReadOnlyList<RevealStyle> ReleaseStyles { get; init; } = [];

    /// <summary>Lenses per step for <see cref="RevealStyle.Grouped"/>.</summary>
    public int GroupSize { get; init; } = 2;

    // ── Stages ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Chance an execution opens with a dark repositioning: every lens off while the arms travel to a new
    /// position, with illumination starting only once they have arrived. 0 never, 1 always.
    /// </summary>
    public float RepositionProbability { get; init; }

    /// <summary>After Build, the middle of an execution is a run of Hold (stationary) and Move (arms stepping) segments; this is the chance each segment is a Move.</summary>
    public float MoveProbability { get; init; } = 0.5f;

    /// <summary>Segment lengths, in steps. A kind whose maximum is 0 never occurs.</summary>
    public int HoldStepsMin { get; init; } = 4;
    public int HoldStepsMax { get; init; } = 8;
    public int MoveStepsMin { get; init; } = 4;
    public int MoveStepsMax { get; init; } = 8;

    /// <summary>
    /// How many steps of Hold/Move an execution aims for before it releases. A soft target: the segment
    /// in progress always finishes, so the middle runs at least this long, never cut short. 0 skips the middle.
    /// </summary>
    public int LifetimeMin { get; init; } = 8;
    public int LifetimeMax { get; init; } = 16;

    /// <summary>
    /// During Move, slide the lit window around the ordering so the picture travels. A Move segment then
    /// finishes only after a whole revolution (sixteen steps), so the travel always completes its cycle.
    /// </summary>
    public bool LensMotion { get; init; }

    // ── Arms ─────────────────────────────────────────────────────────────────

    /// <summary>Arm groupings an execution may use. Empty = all.</summary>
    public IReadOnlyList<ArmGrouping> Groupings { get; init; } = [];

    /// <summary>How the second arm group follows the first. Empty = all.</summary>
    public IReadOnlyList<ArmRelationship> Relationships { get; init; } = [];

    /// <summary>Chance the second group of a 2+2 grouping walks on its own instead of following the first. Uncommon by design.</summary>
    public float IndependentProbability { get; init; }

    /// <summary>Tilt units per step and the band moved within, as <see cref="SpiderMovementSettings"/> — clamped to the hardware's [-1..1].</summary>
    public float StepSize { get; init; } = 0.1f;
    public float StepMin { get; init; } = -0.5f;
    public float StepMax { get; init; } = 0.5f;

    // ── Coordination (M2) ──

    /// <summary>When the next execution may begin. Immediately (the default) never holds one back; any other value keeps the Spiders dark and still after an execution until that event arrives.</summary>
    public ChoreographyStart StartOn { get; init; } = ChoreographyStart.Immediately;
}

/// <summary>A named, recognisable choreography: <see cref="SpiderChoreographySettings"/> with its ranges collapsed.</summary>
public sealed record ChoreographyTemplate(string Name, string Description, SpiderChoreographySettings Settings);
// ---------------------------------------------------------------------------
// Intensity modulation — Motion's exclusive time-varying level behavior (M4)
// ---------------------------------------------------------------------------

public enum ModulationKind
{
    /// <summary>Rhythmic: kicks to the top of the swing on each cycle start and decays away.</summary>
    Pulsation,

    /// <summary>Continuous sine swing around Stage's baseline.</summary>
    Oscillate,

    /// <summary>Rises over part of the cycle, holds at the top, then releases back down.</summary>
    RiseAndHold,

    /// <summary>Follows the music itself (loudness, energy rises, or each beat) rather than a cycle.</summary>
    MusicReactive,

    /// <summary>
    /// Takes the fixtures fully dark for part of each cycle. Structurally separate from the four
    /// level behaviors: it switches the fixture off outright, so Stage's Min never applies to it.
    /// </summary>
    Suppression,
}

public enum MusicReactiveSource
{
    /// <summary>Overall loudness, swinging both above and below the baseline.</summary>
    Overall,

    /// <summary>Energy rises (builds, drops) lift the level above the baseline; otherwise it rests there.</summary>
    Delta,

    /// <summary>Each detected beat lifts the level above the baseline, decaying over one beat. Needs a rhythm lock.</summary>
    Beat,
}

/// <summary>
/// One intensity behavior applied to a named set of fixtures. Level behaviors move a fixture around
/// the baseline Stage composed for it, strictly inside Stage's Min–Max band and ceiling; they can
/// neither exceed those limits nor light a fixture Stage left off. <see cref="ModulationKind.Suppression"/>
/// is the one exception to the floor — it switches fixtures off outright — but it too can only
/// darken, never light or brighten.
/// </summary>
public sealed record IntensityModulation
{
    public ModulationKind Kind { get; init; }

    /// <summary>
    /// Fixture names (the same keys <see cref="StageProfile.Fixtures"/> uses) this rule governs.
    /// Empty means every fixture Stage has lit. All fixtures in a rule share one clock, so they move
    /// together unless Stage marks one <see cref="StageCoordination.Opposing"/> to a partner in the
    /// same rule, which inverts it.
    /// </summary>
    public IReadOnlyList<string> FixtureNames { get; init; } = [];

    /// <summary>
    /// [0..1] fraction of Stage's available swing to use. 1 spans the whole Min–Max band when the
    /// baseline sits at its midpoint. Ignored by Suppression.
    /// </summary>
    public float Depth { get; init; } = 0.5f;

    // ── Cycle timing — every kind except MusicReactive ───────────────────────

    /// <summary>
    /// Beat: one cycle spans <see cref="StepBeats"/> beats. BarSync: <see cref="StepBars"/> bars.
    /// Timer: <see cref="CycleSeconds"/>, ignoring the music. Beat and BarSync fall back to a timer at
    /// the last-heard tempo (or <see cref="FallbackBpm"/>) while there is no rhythm lock.
    /// </summary>
    public MotionTimingMode Timing { get; init; } = MotionTimingMode.Beat;

    public ChaseStepBeats StepBeats { get; init; } = ChaseStepBeats.Two;
    public int StepBars { get; init; } = 1;

    /// <summary>Seconds per cycle, used only by <see cref="MotionTimingMode.Timer"/>.</summary>
    public float CycleSeconds { get; init; } = 4f;

    /// <summary>Tempo assumed by the timer fallback until a real one has been heard.</summary>
    public float FallbackBpm { get; init; } = 120f;

    // ── Kind-specific ────────────────────────────────────────────────────────

    /// <summary>RiseAndHold: share of the cycle spent rising.</summary>
    public float RiseFraction { get; init; } = 0.5f;

    /// <summary>RiseAndHold: share of the cycle spent holding at the top. The remainder is the release.</summary>
    public float HoldFraction { get; init; } = 0.25f;

    /// <summary>Suppression: share of each cycle spent dark, from the cycle start. 1 holds the fixtures dark.</summary>
    public float DarkFraction { get; init; } = 0.5f;

    /// <summary>MusicReactive: what the level follows.</summary>
    public MusicReactiveSource Source { get; init; } = MusicReactiveSource.Overall;
}

// ---------------------------------------------------------------------------
// TransitionProfile
// ---------------------------------------------------------------------------

public sealed record TransitionProfile
{
    public string                Name                        { get; init; } = "";
    public string                DisplayName                 { get; init; } = "";
    public string                Description                 { get; init; } = "";
    public TransitionTriggerMode Mode                        { get; init; }
    public float                 BlendDuration               { get; init; } = 2f;
    public TimerSettings?        Timer                       { get; init; }
    public MusicSettings?        Music                       { get; init; }
    public float                 QuietSuppressionMinDuration { get; init; } = 3f;

    /// <summary>
    /// Stage's own cadence (M10). Null — every catalog profile — means Stage follows the cadence above: one
    /// clock starts one blend and Color and Stage change together, exactly as before layers existed. Set, the
    /// fields above schedule <b>Color</b> alone and this schedules <b>Stage</b>, each blending on its own clock.
    /// Evolution within a Vibe only: a handover between Vibes (or any forced look) starts both layers at once.
    /// </summary>
    public LayerCadence?         StageCadence                { get; init; }

    /// <summary>
    /// The timing fields that govern Stage, as a profile of their own so the one blend-clock engine can run
    /// them unchanged. Same profile when Stage is linked; the quiet-suppression window is shared either way.
    /// </summary>
    public TransitionProfile StageTimings() => StageCadence is not { } s ? this : this with
    {
        Mode          = s.Mode,
        BlendDuration = s.BlendDuration,
        Timer         = s.Timer,
        Music         = s.Music,
        StageCadence  = null,
    };
}

/// <summary>One layer's trigger, interval and blend — the timing fields of <see cref="TransitionProfile"/> for a layer scheduled apart from Color.</summary>
public sealed record LayerCadence
{
    public TransitionTriggerMode Mode          { get; init; }
    public float                 BlendDuration { get; init; } = 2f;
    public TimerSettings?        Timer         { get; init; }
    public MusicSettings?        Music         { get; init; }
}

public enum TransitionTriggerMode { Timer, Music, Manual }

public sealed record TimerSettings
{
    public float MinSeconds { get; init; }
    public float MaxSeconds { get; init; }
}

public sealed record MusicSettings
{
    public MusicTriggerType      Triggers              { get; init; }
    public float                 MinStrength           { get; init; }
    public float                 Cooldown              { get; init; }
    public float                 FallbackWindowSeconds { get; init; }
    public TransitionQuantization Quantization         { get; init; } = TransitionQuantization.Immediate;
    public RhythmReliability     MinReliability        { get; init; } = RhythmReliability.Approximate;
}

public enum TransitionQuantization
{
    Immediate,  // fire on the qualifying event
    Bar,        // arm on event, fire at next bar boundary (beat 1)
    Phrase4,    // arm on event, fire at next 4-bar phrase boundary
    Phrase8,    // arm on event, fire at next 8-bar phrase boundary
}

[Flags]
public enum MusicTriggerType
{
    None       = 0,
    Beat       = 1 << 0,
    BassHit    = 1 << 1,
    Transient  = 1 << 2,
    EnergyRise = 1 << 3,
}

// ---------------------------------------------------------------------------
// ProfileOverrides + VibeProfiles
// ---------------------------------------------------------------------------

public sealed record ProfileOverrides
{
    public ColorProfile?      Color      { get; init; }
    public StageProfile?      Stage      { get; init; }
    public MotionProfile?     Motion     { get; init; }
    public TransitionProfile? Transition { get; init; }
    public EffectsProfile?    Effects    { get; init; }

    /// <summary>
    /// An experimental Character to develop the active Vibe through, in place of the Vibe's own (none, for every catalogue Vibe).
    /// A selection, not a tuning: it is not one of the five engine overrides, does not count in <see cref="HasAny"/>, does not suspend
    /// the Conductor, and survives <see cref="IShowService.ClearProfileOverrides"/> — only setting it to null removes it.
    /// </summary>
    public Character?         Character  { get; init; }

    public bool HasAny =>
        Color != null || Stage != null || Motion != null ||
        Transition != null || Effects != null;
}

public sealed record VibeProfiles
{
    public required ColorProfile      Color      { get; init; }
    public required StageProfile      Stage      { get; init; }
    public required MotionProfile     Motion     { get; init; }
    public required TransitionProfile Transition { get; init; }
    public required EffectsProfile    Effects    { get; init; }
}

// ---------------------------------------------------------------------------
// EffectsProfile
// ---------------------------------------------------------------------------

/// <remarks>
/// There is no re-trigger rate limit here. Strobe and Laser used to carry a <c>StrobeCooldown</c> and a
/// <c>LaserCooldown</c> that swallowed a trigger arriving too soon after the last one. The operator is
/// the only author, stands in the room, and hears and sees the result immediately — a control that
/// silently does nothing is worse than one that fires twice, because the only feedback it gives is
/// indistinguishable from a broken button. Removed 2026-09-30 at the operator's instruction.
/// </remarks>
public sealed record EffectsProfile
{
    public string                     Name           { get; init; } = "";
    public string                     DisplayName    { get; init; } = "";
    public string                     Description    { get; init; } = "";

    /// <summary>
    /// Baseline behaviour for the room-centre laser. Null = that fixture stays dark.
    /// </summary>
    public LaserBehavior?             FrontLaser     { get; init; }

    /// <summary>
    /// Baseline behaviour for the backdrop laser. Null = that fixture stays dark.
    /// </summary>
    /// <remarks>
    /// Authored separately from <see cref="FrontLaser"/> rather than derived from it. The two fixtures
    /// are aimed at different surfaces from different throws, so nothing about one implies anything
    /// about the other — and a profile that wants them matched says so by authoring the same content
    /// twice, which is cheaper than a mirroring rule that would have to be opted out of.
    /// </remarks>
    public LaserBehavior?             BackLaser      { get; init; }
}

/// <summary>
/// Which of the rig's two lasers a <see cref="LaserBehavior"/> addresses.
/// </summary>
/// <remarks>
/// Two values, not a general per-fixture key, because the rig has exactly two lasers and will not grow
/// a third — see the non-goals in CLAUDE.md. The mapping from fixture to slot is physical and lives in
/// <c>ShowDirector.SlotOf</c>: the backdrop laser is the back one, and the room-centre laser is the
/// front one. Nothing in a profile names a fixture id, so re-addressing or re-mounting a laser does not
/// invalidate authored content.
/// </remarks>
public enum LaserSlot
{
    Front = 0,
    Back  = 1,
}

/// <summary>
/// Authored baseline laser behaviour for one physical fixture. Describes movement, not a frozen
/// frame: EffectsEngine derives the current frame or pattern from how long this behaviour has been
/// active. Content is named — every byte comes from <see cref="LaserContentCatalog"/> in Aurora.Rig.
/// </summary>
/// <remarks>
/// The fixture composites two projection banks through one shared scanner, so a second bank layers
/// content into the <i>same</i> beam field rather than covering more of the room — unlike Spider's
/// bars A and B, which really do point at opposite walls. Most looks therefore want one bank, and
/// <see cref="BankB"/> is null by default. When a second bank is wanted it is authored outright,
/// exactly as the first one is: there is no mirroring, contrasting or other derivation from bank A,
/// because a derived twin through one aperture bought confusion rather than looks.
/// <para>
/// The two documented reasons to reach for a second bank: scene composition (a subject over its
/// support layer — the running ostrich standing on the ground lines) and layering two geometry
/// shapes that visibly interact. Two <i>animated clips</i> on one fixture exhaust the scanner point
/// budget and flicker — see Specs.Reference/Rig/07-Laser.md. Nothing prevents authoring that; the operator is
/// the only author and hears the result immediately.
/// </para>
/// </remarks>
public sealed record LaserBehavior
{
    public LaserBankBehavior  BankA { get; init; } = new();

    /// <summary>Second projection bank. Null — the default — leaves it dark.</summary>
    public LaserBankBehavior? BankB { get; init; }
}

/// <summary>
/// One projection bank's authored content, motion and colour. Both banks carry the same fields and
/// are authored independently.
/// </summary>
public sealed record LaserBankBehavior
{
    public LaserContentMode Mode { get; init; }

    // ── Clip mode ────────────────────────────────────────────────────────
    /// <summary>Clip name in <see cref="LaserContentCatalog"/>. Unknown names leave this bank dark.</summary>
    public string            ClipName        { get; init; } = "";
    public LaserClipPlayback Playback        { get; init; } = LaserClipPlayback.ForwardLoop;
    public float             FramesPerSecond { get; init; } = 10f;

    // ── Geometry mode ────────────────────────────────────────────────────
    /// <summary>Seconds each pattern is held before advancing. 0 = hold the first pattern.</summary>
    public float             ShapeHoldSeconds { get; init; } = 8f;

    /// <summary>
    /// Autonomous transform motion. Read by <see cref="LaserContentMode.Geometry"/> and
    /// <see cref="LaserContentMode.GeometryShuffle"/> alike — motion is authored in both, never rolled,
    /// because it is the look's character rather than its content. A shuffle that also randomised how
    /// the shape moves would read as a malfunction instead of as variety.
    /// </summary>
    public LaserMotion       Rotation         { get; init; }
    public LaserMotion       Zoom             { get; init; }
    public LaserMotion       Drift            { get; init; }

    /// <summary>
    /// CH5/CH22's static-scale band (0–127) — the pattern's fixed size while <see cref="Zoom"/> is Off.
    /// Ignored whenever <see cref="Zoom"/> is Slow/Medium/Fast: the two bands share one byte, so an
    /// autonomous zoom speed and a pinned size cannot both be true at once. Raw and unverified on
    /// purpose, the same honesty <c>LaserEditor</c>'s own manual sliders already use for this channel —
    /// <c>Specs.Reference/Rig/07-Laser.md</c> documents the band's existence but not which direction larger values
    /// move the size.
    /// </summary>
    public byte              StaticZoom       { get; init; }

    // ── Shuffle modes ────────────────────────────────────────────────────
    /// <summary>Content pool for <see cref="LaserContentMode.ClipShuffle"/>. Null leaves the bank dark.</summary>
    public LaserClipShuffle?     ClipShuffle     { get; init; }

    /// <summary>Shape pool for <see cref="LaserContentMode.GeometryShuffle"/>. Null leaves the bank dark.</summary>
    public LaserGeometryShuffle? GeometryShuffle { get; init; }

    // ── Every mode except the shuffles, which roll their own ─────────────
    public LaserColorTreatment Color { get; init; }
}

public enum LaserContentMode
{
    Clip,             // one named movie-frame sequence, advanced frame by frame
    Geometry,         // the whole curated geometry list, walked in catalog order
    ClipShuffle,      // a pool of clips, one at a time, re-rolled every few loops
    GeometryShuffle,  // a pool of named shapes, one at a time, re-rolled on a timer
}

/// <summary>
/// Which clips a <see cref="LaserClipShuffle"/> draws from. A named pool rather than an authored list of
/// clip names: membership is a property of the content, so deriving it means it cannot contradict the
/// catalog or go stale as the catalog grows — the same reason
/// <c>LaserContentCatalog.SelectableClips</c> derives support-layer membership instead of flagging it.
/// </summary>
public enum LaserClipPool
{
    /// <summary>Every selectable clip that animates. Excludes the single-frame symbols.</summary>
    Animated,

    /// <summary>Every selectable clip, still frames included.</summary>
    Everything,
}

/// <summary>
/// A pool of clips played one at a time, with the clip, its frame rate and its colour re-rolled
/// together every few complete loops.
/// </summary>
/// <remarks>
/// The three roll as <i>one selection</i> on one clock, rather than drifting on three timers of their
/// own. Each landing then reads as a deliberate look — this clip, at this speed, in this colour, for
/// this long — where independent clocks would cross and read as churn. Chosen by the operator
/// 2026-09-30.
/// <para>
/// Playback style is not authored here. It comes from each clip's own <c>LaserClip.Recommended</c>,
/// which is what that field is for and what makes a heterogeneous pool safe: Pearl Dancer ping-pongs,
/// Pooh &amp; Butterfly runs once and holds, and the rest loop forward, without the pool having to say
/// so clip by clip.
/// </para>
/// <para>
/// Min and Max may be equal, which pins the value — <c>MinLoops == MaxLoops == 1</c> is "every clip
/// once through", and equal rates pin the frame rate while the clip still varies.
/// </para>
/// </remarks>
public sealed record LaserClipShuffle
{
    public LaserClipPool Pool { get; init; } = LaserClipPool.Animated;

    /// <summary>Complete cycles of the chosen clip before the next roll. Inclusive range.</summary>
    public int   MinLoops { get; init; } = 2;
    public int   MaxLoops { get; init; } = 4;

    /// <summary>Frames per second for the chosen clip, rolled with it.</summary>
    public float MinFps   { get; init; } = 8f;
    public float MaxFps   { get; init; } = 12f;

    /// <summary>
    /// Colours to roll between. Empty — the default — plays every clip in its own authored palette,
    /// which is what <see cref="LaserColorTreatment.Native"/> means.
    /// </summary>
    public IReadOnlyList<LaserColorTreatment> Colors { get; init; } = [];
}

/// <summary>
/// A pool of named geometry shapes held one at a time, with the shape and its colour re-rolled together
/// after a random hold.
/// </summary>
/// <remarks>
/// The pool is an authored list of names here, unlike <see cref="LaserClipShuffle.Pool"/>'s derived one,
/// and the asymmetry is deliberate: "clips that animate" is a property of the content that the catalog
/// can answer, while there is no property that distinguishes a good geometry shape from a poor one. For
/// the 25 curated shapes the curation <i>is</i> the artistic choice, so it has to be authored.
/// <para>
/// This is also the only way a profile can author <b>one specific named shape</b>: a one-item pool.
/// <see cref="LaserContentMode.Geometry"/> can only walk the whole list or hold whichever shape happens
/// to sit at index 0, which is a gap this closes as a side effect.
/// </para>
/// </remarks>
public sealed record LaserGeometryShuffle
{
    /// <summary>
    /// Shape names from <c>LaserContentCatalog.GeometryPatterns</c>. Unknown names are skipped; a pool
    /// with nothing resolvable in it leaves the bank dark, never a guessed shape. A single name holds
    /// that shape indefinitely.
    /// </summary>
    public IReadOnlyList<string> Shapes { get; init; } = [];

    /// <summary>Seconds a chosen shape is held before the next roll. Inclusive range; equal values pin it.</summary>
    public float MinHoldSeconds { get; init; } = 6f;
    public float MaxHoldSeconds { get; init; } = 12f;

    /// <summary>Colours to roll between. Empty plays each shape in its native palette.</summary>
    public IReadOnlyList<LaserColorTreatment> Colors { get; init; } = [];
}

// ---------------------------------------------------------------------------
// UvProfile
// ---------------------------------------------------------------------------

/// <summary>
/// A live-trigger parameter, not a per-vibe axis: which washes light up under UV and at what
/// level, picked by the operator on the Live page when toggling the UV effect. Never referenced
/// from <see cref="EffectsProfile"/> or any other catalog profile.
/// </summary>
public sealed record UvProfile
{
    public string                Name         { get; init; } = "";
    public string                DisplayName  { get; init; } = "";
    public string                Description  { get; init; } = "";
    public IReadOnlyList<string> FixtureNames { get; init; } = [];
    public float                 Intensity    { get; init; } = 1f;

    /// <summary>
    /// True turns this into a blacklight-only look rather than a washes-only accent: Spot and
    /// Spider go dark for as long as this profile's UV is lit, on top of the usual UV-targeted
    /// washes. Laser is untouched — not asked for, and it has no dimmer/color channels this would
    /// mean anything for anyway.
    /// </summary>
    public bool DarkenSpotAndSpiders { get; init; }

    /// <summary>
    /// Fixtures from <see cref="FixtureNames"/> that carry only UV while this profile's UV is lit: their colour
    /// output is faded to black, every zone of a multi-zone fixture included, and the master dimmer is brought up
    /// to full so the UV level is the profile's own rather than whatever Stage had set. It is how a Pixel Bar
    /// becomes a curtain blacklight and how Full Room turns it off as colour. Names not also in
    /// <see cref="FixtureNames"/> do nothing. Empty (every catalog profile before the Pixel Bar) changes nothing.
    /// </summary>
    public IReadOnlyList<string> UvOnlyNames { get; init; } = [];
}

// ---------------------------------------------------------------------------
// StrobeProfile
// ---------------------------------------------------------------------------

/// <summary>
/// A live-trigger parameter, not a per-vibe axis — the same role <see cref="UvProfile"/> plays,
/// picked by the operator on the Live page (or drafted on Studio) at the moment they trigger
/// <see cref="LiveEffectType.Strobe"/>. Never referenced from <see cref="EffectsProfile"/> or any
/// other catalog profile. Fires once per trigger — a momentary burst, not a toggle like UV — for
/// <see cref="Duration"/> seconds, then the show resumes normally. Nothing gates how soon the next
/// trigger may start a new burst: a re-trigger mid-burst takes the fixture over with whatever profile it
/// carries and restarts the duration from that moment.
/// </summary>
/// <remarks>
/// Wash-only, deliberately narrower than the hardware allows — Spider also has a real strobe
/// channel (`Specs.Reference/Fixtures/`), but this effect does not reach it. See
/// <c>Specs.Reference/Show/03-Engines.md</c>, "EffectsEngine".
/// </remarks>
public sealed record StrobeProfile
{
    public string Name        { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>
    /// [0..1] — the Wash LPC1218's CH8 is a single continuous "stroboscopic, slow to fast" range
    /// with no deadband (`Specs.Reference/Fixtures/Betopper-LPC1218-Extraction.md` §4), so this maps to a DMX
    /// byte with the same plain linear formula every other channel on that fixture uses
    /// (<c>DmxMapperLibrary.FloatToByte</c>) — unlike <see cref="AtmosphereProfile"/>'s channels,
    /// nothing here needs a deadband or a rescale.
    /// </summary>
    public float Speed { get; init; }

    /// <summary>Seconds the burst holds before the show resumes normally.</summary>
    public float Duration { get; init; } = 1.5f;

    public StrobeColorTreatment Color { get; init; }
}

/// <summary>
/// <see cref="StrobeColorTreatment.CurrentColor"/> merges the strobe channel onto whichever Wash
/// fixtures Stage (or UV) already lit — invisible if Stage left them dark, the only behaviour this
/// effect had before this type existed (`BACKLOG.md`, "Strobe doesn't punch through a dark Stage").
/// <see cref="White"/> force-activates every Wash fixture to full white for the burst's duration,
/// the same "this look wins outright" shape UV's own force-activate already uses, and is what
/// actually fixes that gap.
/// </summary>
public enum StrobeColorTreatment { CurrentColor, White }

// ---------------------------------------------------------------------------
// AtmosphereProfile
// ---------------------------------------------------------------------------

/// <summary>
/// A named pump-and-fan pair the operator selects to set the room's haze level. Like
/// <see cref="UvProfile"/> this is not a per-vibe axis and no <see cref="VibeDefinition"/> binds one.
/// Held and restated by <see cref="EffectsEngine"/>, the same held-and-restated role it already plays
/// for <see cref="UvProfile"/> — no engine computes this value, it only carries it.
/// See <c>Specs.Reference/07-Profiles.md</c>, "AtmosphereProfile — a catalog with no per-Vibe binding".
/// </summary>
/// <remarks>
/// <para>
/// <b>A pair, not a magnitude with a modifier.</b> The same pump with the fan up reads as an even
/// medium across the room; with the fan down it gives a plume near the unit. Same fluid, same
/// consumption, different room — which is why <see cref="Fan"/> is authored here rather than derived
/// from <see cref="Pump"/>, and why a dispersal variant is a second profile rather than a second field.
/// </para>
/// <para>
/// <b>No ceiling and no rate limit field, deliberately.</b> Both were designed and dropped: the
/// profiles <i>are</i> the commissioned numbers, so the top of the ladder is the ceiling, and a
/// discrete selector makes a beat-rate pump sweep unrepresentable for free. Do not reintroduce either.
/// </para>
/// </remarks>
public sealed record AtmosphereProfile
{
    /// <summary>The fan cannot stop. <c>Specs.Reference/Dmx/05-Mappers.md</c> maps anything at or below this
    /// to the same byte, so authoring a lower value would be a lie about the hardware.</summary>
    public const float FanFloor = 0.20f;

    /// <summary>
    /// The one rung of the ladder any caller needs to name. An operator surface offers the live
    /// profiles in a picker and reaches for this from an OFF control, so both sides need to agree on
    /// which id means "closed pump" without either of them spelling the string.
    /// </summary>
    public const string OffId = "atmosphere.off";

    /// <summary>
    /// Stable key, e.g. <c>"atmosphere.medium"</c>. What <c>SetAtmosphereProfile</c> takes. Named
    /// <c>Id</c> rather than <c>ProfileId</c> — <see cref="Aurora.Rig.FixtureProfileStore"/>'s
    /// <c>AtmosphereProfileId</c> already names a different concept, the DMX channel-config id
    /// (<c>"atmosphere.fazer.2ch"</c>); reusing that word here would collide in meaning.
    /// </summary>
    public string Id          { get; init; } = "";
    public string DisplayName { get; init; } = "";
    /// <summary>What the room looks like at this setting.</summary>
    public string Description { get; init; } = "";

    /// <summary>[0..1] density output. 0 = pump closed.</summary>
    public float  Pump { get; init; }
    /// <summary>[<see cref="FanFloor"/>..1] dispersal.</summary>
    public float  Fan  { get; init; } = FanFloor;
}
