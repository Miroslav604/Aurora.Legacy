namespace Aurora.Show;

// One profile — the catalog baseline. UV, Strobe and Laser are operator-triggered instruments,
// not vibe-authored behaviour: they used to be gated per profile by StrobeAllowed/UVAllowed/
// LaserAllowed, which meant 14 of 18 vibes silently rejected every trigger and the other three
// rejected two of three. That gate is gone — the operator can always reach all three from Live,
// the same way Blackout already worked globally from the Crown. The re-trigger cooldowns went the
// same way on 2026-09-30, for the same reason: the operator is in the room and a swallowed trigger is
// indistinguishable from a broken button. All that is left for a profile to author is optional
// baseline laser content, and this one authors none. See Specs.Reference/07-Profiles.md.

internal static class EffectsProfiles
{
    internal static readonly EffectsProfile Standard = new()
    {
        Name        = "Standard",
        DisplayName = "Standard",
        Description = "Pick for no baseline laser — effect triggers are never gated.",
    };

    /// <summary>
    /// Shared by <see cref="FrontLaserClipShuffle"/> and <see cref="BackLaserClipShuffle"/> — same look,
    /// different fixture. A fresh instance per caller rather than one shared reference: both profiles'
    /// behaviours happen to be identical today, but nothing says they must stay that way, and sharing one
    /// instance would make that an accident of implementation rather than a stated fact.
    /// </summary>
    private static LaserBehavior ClipShuffleBehavior() => new()
    {
        BankA = new LaserBankBehavior
        {
            Mode = LaserContentMode.ClipShuffle,

            // Animated, not Everything — excludes the single-frame symbols (Butterfly, Flower) from the
            // draw, per LaserContentCatalog.AnimatedClips.
            ClipShuffle = new LaserClipShuffle
            {
                Pool     = LaserClipPool.Animated,
                MinLoops = 2,
                MaxLoops = 4,
                MinFps   = 4f,
                MaxFps   = 6f,
                Colors   = [LaserColorTreatment.Native],
            },

            // CH5's static-scale band — pinned once, not animated: a clip is a short authored piece, not
            // a shape the show manipulates. See "Geometry's static zoom" in BACKLOG.md.
            StaticZoom = 70,
            Color      = LaserColorTreatment.Native,
        },
    };

    internal static readonly EffectsProfile FrontLaserClipShuffle = new()
    {
        Name        = "FrontLaserClipShuffle",
        DisplayName = "Front Laser Clips",
        Description = "Front laser only, shuffling animated clips (no static symbols), native palette, "
                     + "size 70, 2–4 loops at 4–6 fps.",
        FrontLaser  = ClipShuffleBehavior(),
    };

    internal static readonly EffectsProfile BackLaserClipShuffle = new()
    {
        Name        = "BackLaserClipShuffle",
        DisplayName = "Back Laser Clips",
        Description = "Back laser only, shuffling animated clips (no static symbols), native palette, "
                     + "size 70, 2–4 loops at 4–6 fps.",
        BackLaser   = ClipShuffleBehavior(),
    };

    // ── Catalog V1 (experimental) ────────────────────────────────────────────────────────────────
    // Laser Dimension's content. Only shapes the Rig catalog does NOT flag "unconfirmed" are drawn from, motion is
    // the slowest named level, and the size is the same pinned static scale the existing clip shuffles use.
    // Physical laser output must stay disabled until projection geometry, beam containment and exposure safety
    // have been verified on the rig — selecting the Vibe authors content, it does not verify the room.

    private static LaserBehavior GeometryBehavior(string[] shapes, LaserColorTreatment[] colours, LaserMotion rotation, LaserMotion drift) => new()
    {
        BankA = new LaserBankBehavior
        {
            Mode = LaserContentMode.GeometryShuffle,
            GeometryShuffle = new LaserGeometryShuffle
            {
                Shapes = shapes, MinHoldSeconds = 8f, MaxHoldSeconds = 14f, Colors = colours,
            },
            Rotation   = rotation,
            Drift      = drift,
            StaticZoom = 70,
        },
    };

    internal static readonly EffectsProfile LaserDimension = new()
    {
        Name        = "LaserDimension",
        DisplayName = "Laser Dimension",
        Description = "Pick for laser geometry as the main event. Front laser shuffles Star, Decagon, Dot Ring, Heart Wheel, Spiral and Figure Eight in solid colours with slow rotation; back laser shuffles Ellipse Wide, Dash Bar, Rainbow Bar, Zig-Zag, Sine Wave and Backslash with slow drift. 8–14s a shape, size 70. Lasers must be physically cleared before this is selected.",
        FrontLaser  = GeometryBehavior(
            ["Star", "Decagon", "Dot Ring", "Heart Wheel", "Spiral", "Figure Eight"],
            [LaserColorTreatment.Green, LaserColorTreatment.Cyan, LaserColorTreatment.Blue, LaserColorTreatment.Pink],
            rotation: LaserMotion.Slow, drift: LaserMotion.Off),
        BackLaser   = GeometryBehavior(
            ["Ellipse Wide", "Dash Bar", "Rainbow Bar", "Zig-Zag", "Sine Wave", "Backslash"],
            [LaserColorTreatment.Pink, LaserColorTreatment.White, LaserColorTreatment.Cyan, LaserColorTreatment.Lime],
            rotation: LaserMotion.Off, drift: LaserMotion.Slow),
    };

    internal static readonly IReadOnlyList<EffectsProfile> All =
    [
        Standard,
        FrontLaserClipShuffle,
        BackLaserClipShuffle,
        LaserDimension,
    ];
}
