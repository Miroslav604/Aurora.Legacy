namespace Aurora.Show;

/// <summary>A named starting point for <see cref="PixelBarSettings.Animation"/>.</summary>
public sealed record PixelBarPreset(string Name, PixelBarAnimation Animation);

/// <summary>
/// The named Pixel Bar looks. Each is a set of parameters for the one runner — never a separate algorithm and
/// never a limit on it: Studio loads a preset into the editable controls, and any other combination works the
/// same. Timing, colour and motion are left at their defaults, so a preset names a <i>shape</i>; how fast it
/// moves and what colour it is are the profile's to choose. Defaults are provisional until the fixture has been
/// seen lit.
/// </summary>
public static class PixelBarPresets
{
    private static PixelBarPreset P(string name, PixelBarAnimation animation) => new(name, animation);

    /// <summary>One head, one zone, no trail.</summary>
    public static PixelBarPreset Chase { get; } = P("Chase", new() { Heads = 1, Width = 1, Decay = 0f });

    /// <summary>A chase with a four-step tail.</summary>
    public static PixelBarPreset Comet { get; } = P("Comet", new() { Heads = 1, Width = 1, Decay = 4f });

    /// <summary>Spreads from the centre to both ends.</summary>
    public static PixelBarPreset Ripple { get; } =
        P("Ripple", new() { Mirror = true, Direction = ProgressionMode.Reverse, Heads = 1, Width = 1, Decay = 2f });

    /// <summary>Two heads start at opposite ends and pass in the middle.</summary>
    public static PixelBarPreset Crossing { get; } = P("Crossing", new() { Heads = 2, Opposed = true, Width = 1, Decay = 1f });

    /// <summary>Odd zones, then even zones: four heads spaced two apart, each moving one zone per step.</summary>
    public static PixelBarPreset Alternating { get; } = P("Alternating", new() { Heads = 4, Width = 1, Decay = 0f });

    /// <summary>1 → 8 → 2 → 7 → 3 → 6 → 4 → 5.</summary>
    public static PixelBarPreset AlternatingEnds { get; } =
        P("Alternating Ends", new() { Order = PixelBarOrder.AlternatingEnds, Heads = 1, Width = 1, Decay = 1f });

    /// <summary>Fills zone by zone, then empties in the same order, ending dark.</summary>
    public static PixelBarPreset BuildRelease { get; } =
        P("Build & Release", new() { Occupancy = PixelBarOccupancy.BuildRelease, Width = 1 });

    /// <summary>Two or three random zones flash and fade.</summary>
    public static PixelBarPreset Scatter { get; } =
        P("Scatter", new() { Order = PixelBarOrder.Random, Heads = 3, Width = 1, Decay = 1.5f });

    /// <summary>One or two random zones with a short fade — texture rather than movement.</summary>
    public static PixelBarPreset Sparkle { get; } =
        P("Sparkle", new() { Order = PixelBarOrder.Random, Heads = 2, Width = 1, Decay = 2f });

    /// <summary>Fills in a random order, then empties in the same order.</summary>
    public static PixelBarPreset ShuffleFill { get; } =
        P("Shuffle Fill", new() { Order = PixelBarOrder.Shuffle, Occupancy = PixelBarOccupancy.BuildRelease, Width = 1 });

    /// <summary>The whole bar flashes and fades inside each step.</summary>
    public static PixelBarPreset Pulse { get; } = P("Pulse", new() { Heads = 1, Width = 8, Decay = 0.8f });

    public static IReadOnlyList<PixelBarPreset> All { get; } =
        [Chase, Comet, Ripple, Crossing, Alternating, AlternatingEnds, BuildRelease, Scatter, Sparkle, ShuffleFill, Pulse];
}

public static class PixelBarPresetMatching
{
    /// <summary>
    /// Whether <paramref name="animation"/> has the shape <paramref name="preset"/> names. A preset sets how the
    /// cursor moves — heads, width, decay, occupancy, order, direction, mirror and opposition — and leaves colour,
    /// strength, motion and timing to the profile, so those are not compared. Both sides are normalised first, so a
    /// combination that means the same thing still matches.
    /// </summary>
    public static bool Matches(PixelBarPreset preset, PixelBarAnimation animation)
    {
        var p = PixelBarPatterns.Normalize(preset.Animation);
        var a = PixelBarPatterns.Normalize(animation);
        return p.Heads == a.Heads && p.Width == a.Width && p.Decay == a.Decay && p.Occupancy == a.Occupancy
            && p.Order == a.Order && p.Direction == a.Direction && p.Mirror == a.Mirror && p.Opposed == a.Opposed;
    }

    /// <summary>The preset <paramref name="animation"/> matches, or null for a custom one.</summary>
    public static PixelBarPreset? Find(PixelBarAnimation animation) =>
        PixelBarPresets.All.FirstOrDefault(p => Matches(p, animation));

    /// <summary>
    /// <paramref name="current"/> with the preset's shape loaded. Colour, strength, motion and timing stay as the
    /// operator set them, so choosing a look never changes how fast it moves or what colour it is.
    /// </summary>
    public static PixelBarAnimation Apply(PixelBarPreset preset, PixelBarAnimation current)
    {
        var p = preset.Animation;
        return current with
        {
            Heads = p.Heads, Width = p.Width, Decay = p.Decay, Occupancy = p.Occupancy, Order = p.Order,
            Direction = p.Direction, Mirror = p.Mirror, Opposed = p.Opposed,
        };
    }
}

/// <summary>
/// Which animation controls mean something for the current shape — the same combinations
/// <c>PixelBarPatterns.Normalize</c> removes, stated once so Studio and the engine cannot disagree.
/// </summary>
public static class PixelBarRules
{
    /// <summary>A build lights zones as the cursor passes them; only a runner has several heads.</summary>
    public static bool UsesHeads(PixelBarAnimation a) => a.Occupancy == PixelBarOccupancy.Head;

    /// <summary>Opposition needs a second head to send the other way.</summary>
    public static bool UsesOpposed(PixelBarAnimation a) => a.Occupancy == PixelBarOccupancy.Head && a.Heads >= 2;

    /// <summary>Random, walk and shuffle have no direction; the others do.</summary>
    public static bool UsesDirection(PixelBarAnimation a) => a.Order is PixelBarOrder.Sequential or PixelBarOrder.AlternatingEnds;

    /// <summary>A build starts over rather than bouncing.</summary>
    public static bool AllowsPingPong(PixelBarAnimation a) => a.Occupancy == PixelBarOccupancy.Head;

    /// <summary>A build claims zones in a known order, so a random cursor or a walk has no meaning there.</summary>
    public static bool AllowsOrder(PixelBarAnimation a, PixelBarOrder order) =>
        a.Occupancy == PixelBarOccupancy.Head || order is not (PixelBarOrder.Random or PixelBarOrder.RandomWalk);
}
