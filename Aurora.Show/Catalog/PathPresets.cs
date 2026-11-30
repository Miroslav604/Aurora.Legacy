namespace Aurora.Show;

/// <summary>
/// Named path geometries for <see cref="PathChoreographySettings.Path"/>, and the named gestures that play over them. Data, like
/// <see cref="WashPresets"/>: the engine reads only the node list, so any other order or subset works the same.
/// </summary>
/// <remarks>
/// <b>Physical orientation is provisional.</b> The repository records WL as the left side wall and the bar's zones as
/// "left to right", but never from which side of the room, and nothing records which bar end is nearest WL. If a path reads
/// wrong on the rig, flip the bar inside it (<see cref="PathGeometry.BarFlipped"/>) or reverse the whole path
/// (<see cref="PathGeometry.Reversed"/> / Direction Reverse) — no code change.
/// </remarks>
public static class PathPresets
{
    private const string Bar = "Pixel Bar";

    private static PathNode Wash(string name) => new() { Fixture = name };
    private static PathNode Zone(int zone)    => new() { Fixture = Bar, Zone = zone };
    private static IEnumerable<PathNode> BarZones => Enumerable.Range(0, 8).Select(Zone);

    // ── Geometry ─────────────────────────────────────────────────────────────

    /// <summary>The Pixel Bar alone: PB1 … PB8.</summary>
    public static PathGeometry Curtain { get; } = new() { Label = "Curtain", Nodes = [.. BarZones] };

    /// <summary>WL → PB1 … PB8 → WR: ten nodes, assuming zone 0 is the end nearest WL. M1's path, and the default.</summary>
    public static PathGeometry ExtendedCurtain { get; } = new() { Label = "Extended curtain", Nodes = [Wash("WL"), .. BarZones, Wash("WR")] };

    /// <summary>WL → PB1 … PB8: the left wall flowing onto the curtain.</summary>
    public static PathGeometry LeftCascade { get; } = new() { Label = "Left cascade", Nodes = [Wash("WL"), .. BarZones] };

    /// <summary>PB1 … PB8 → WR: the curtain flowing onto the right wall.</summary>
    public static PathGeometry RightCascade { get; } = new() { Label = "Right cascade", Nodes = [.. BarZones, Wash("WR")] };

    /// <summary>WL ↔ WR: the two side walls, nothing between.</summary>
    public static PathGeometry WallDialogue { get; } = new() { Label = "Wall dialogue", Nodes = [Wash("WL"), Wash("WR")] };

    public static IReadOnlyList<PathGeometry> All { get; } = [Curtain, ExtendedCurtain, LeftCascade, RightCascade, WallDialogue];

    /// <summary>
    /// The named geometry a route equals, and whether its bar is flipped; null = Custom. A route with no bar in it cannot be told
    /// flipped from not (there is nothing to flip) and reads as not.
    /// </summary>
    public static (PathGeometry Preset, bool Flipped)? Identify(PathGeometry route)
    {
        foreach (var g in All)
        {
            if (g.Nodes.SequenceEqual(route.Nodes)) return (g, false);
            if (g.HasBar && g.BarFlipped().Nodes.SequenceEqual(route.Nodes)) return (g, true);
        }
        return null;
    }

    // ── Gesture presets (behaviour, not geometry) ───────────────────────────────────────────────────────────────
    // The three Curtain Wave experimental Motion profiles are built from the first three, and Studio's Spatial Path editor
    // loads any of these into a profile without touching its route or anything else in it. Provisional against a small living
    // room; the Dark background keeps a gesture visible under a flat Stage band (Min = Max).

    public static PathWavePreset CurtainForward { get; } = new("Curtain Wave — Forward", new PathChoreographySettings
    {
        Direction   = ProgressionMode.Forward,
        Wrap        = true,
        Width       = 2,
        Tail        = 3,
        Motion      = PixelBarMotion.Smooth,
        Timing      = MotionTimingMode.Timer,
        StepSeconds = 0.8f,
        ColourMode  = PathColourMode.Gradient,
        ColourA     = PaletteRole.Primary,
        ColourB     = PaletteRole.Accent,
        ColourRate  = 0.5f,
        Background  = PathBackground.Dark,
    });

    public static PathWavePreset CurtainPingPong { get; } = new("Curtain Wave — Ping-Pong", new PathChoreographySettings
    {
        Direction   = ProgressionMode.PingPong,
        Wrap        = false,   // a ping-pong turns; it never wraps
        Width       = 2,
        Tail        = 2,
        Motion      = PixelBarMotion.Smooth,
        Timing      = MotionTimingMode.Timer,
        StepSeconds = 0.6f,
        ColourMode  = PathColourMode.Gradient,
        ColourA     = PaletteRole.Primary,
        ColourB     = PaletteRole.Secondary,
        ColourRate  = 0f,
        Background  = PathBackground.Dark,
    });

    public static PathWavePreset CurtainRhythmic { get; } = new("Curtain Wave — Rhythmic", new PathChoreographySettings
    {
        Direction   = ProgressionMode.Forward,
        Wrap        = true,
        Width       = 1,
        Tail        = 2,
        Motion      = PixelBarMotion.Stepped,
        Timing      = MotionTimingMode.Beat,
        StepBeats   = ChaseStepBeats.One,
        ColourMode  = PathColourMode.Gradient,
        ColourA     = PaletteRole.Primary,
        ColourB     = PaletteRole.Secondary,
        ColourC     = PaletteRole.Accent,
        ColourRate  = 1f,
        Background  = PathBackground.Dark,
    });

    public static PathWavePreset Converge { get; } = new("Converge", new PathChoreographySettings
    {
        Gesture     = PathGesture.Converge,
        Wrap        = false,
        Width       = 1,
        Tail        = 2,
        Motion      = PixelBarMotion.Smooth,
        Timing      = MotionTimingMode.Timer,
        StepSeconds = 0.7f,
        ColourMode  = PathColourMode.Gradient,
        ColourA     = PaletteRole.Primary,
        ColourB     = PaletteRole.Accent,
        ColourRate  = 0f,
        Background  = PathBackground.Dark,
    });

    public static PathWavePreset Diverge { get; } = new("Diverge", Converge.Settings with { Gesture = PathGesture.Diverge });

    public static PathWavePreset CallResponseSequential { get; } = new("Call & Response — Sequential", new PathChoreographySettings
    {
        Gesture       = PathGesture.CallResponse,
        Wrap          = false,
        ResponseOrder = CallResponseOrder.Sequential,
        ResponseDelay = 1,
        CallRole      = PaletteRole.Primary,
        ResponseRole  = PaletteRole.Accent,
        ResponseLevel = 0.8f,
        Width         = 2,
        Tail          = 1,
        Motion        = PixelBarMotion.Smooth,
        Timing        = MotionTimingMode.Timer,
        StepSeconds   = 0.6f,
        Background    = PathBackground.Dark,
    });

    public static PathWavePreset CallResponseAlternating { get; } = new("Call & Response — Alternating", CallResponseSequential.Settings with
    {
        ResponseOrder = CallResponseOrder.Alternating,
        ResponseDelay = 1,
        Width         = 2,
        Tail          = 0,
        StepSeconds   = 0.8f,
    });

    public static IReadOnlyList<PathWavePreset> Waves { get; } =
        [CurtainForward, CurtainPingPong, CurtainRhythmic, Converge, Diverge, CallResponseSequential, CallResponseAlternating];

    /// <summary>The named gesture a path equals in behaviour, ignoring its route (a preset leaves the route alone); null = Custom.</summary>
    public static PathWavePreset? MatchingWave(PathChoreographySettings settings) =>
        Waves.FirstOrDefault(p => ProfileValues.Equal(settings with { Path = p.Settings.Path }, p.Settings));
}

/// <summary>A named gesture: <see cref="PathChoreographySettings"/> with its geometry. Data that fills the settings, never a limit on them.</summary>
public sealed record PathWavePreset(string Name, PathChoreographySettings Settings);
