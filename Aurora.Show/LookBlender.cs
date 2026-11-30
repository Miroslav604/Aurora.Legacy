namespace Aurora.Show;

/// <summary>
/// Blends Color's and Stage's looks into one frame of fixture intents: a fixture's activity and level come from Stage, its colour
/// from Stage's role resolved against Color's palette, and either layer may be mid-blend. A pure calculation — no clocks, no state,
/// no engines.
/// </summary>
/// <remarks>
/// Moved verbatim out of <c>ShowDirector.BuildBlendedIntent</c> (S1). The director keeps everything with a side effect: it reads the
/// two layers' clocks, owns the live palette, runs Motion over the result and stamps the sequence number and time.
/// </remarks>
internal static class LookBlender
{
    /// <summary>
    /// Each layer is a (from, to, progress) triple read once by the caller. <paramref name="lockstep"/> is true when one blend event
    /// drives both layers (linked): a fixture's colour is then blended between the two looks' own colours directly. Otherwise both ends
    /// use the live palette, so a Stage blend lands on whatever Color is showing at that moment.
    /// </summary>
    internal static (Dictionary<Guid, FixtureIntent> Fixtures, ColorPalette Palette) Blend(
        RigDefinition rig,
        ColorLook colorFrom, ColorLook colorTo, bool blendColor, float tc,
        StageLook stageFrom, StageLook stageTo, bool blendStage, float ts,
        bool lockstep)
    {
        var palette = blendColor ? BlendPalette(colorFrom.Palette, colorTo.Palette, tc) : colorFrom.Palette;

        var palFrom = lockstep ? colorFrom.Palette : palette;
        var palTo   = lockstep ? colorTo.Palette   : palette;

        var baseFixtures = new Dictionary<Guid, FixtureIntent>();
        foreach (var fixture in rig.Fixtures)
        {
            var id = fixture.Id;
            stageFrom.Stage.Fixtures.TryGetValue(id, out var from);
            stageTo.Stage.Fixtures.TryGetValue(id, out var to);
            bool activeFrom = from is { IsActive: true };
            bool activeTo   = to   is { IsActive: true };

            baseFixtures[id] = blendStage
                ? BlendStage(from, to, activeFrom, activeTo, ts, palFrom, palTo)
                : activeFrom
                    ? new FixtureIntent
                    {
                        IsActive      = true,
                        Dimmer        = from!.Intensity,
                        Color         = ColorOf(from, palette),
                        SegmentColors = SegmentsOf(from, palette),
                    }
                    : new FixtureIntent { IsActive = false };
        }

        return (baseFixtures, palette);
    }

    /// <summary>A fixture's colour for a composition under a palette: its rolled role, or its first lens when it wears one role per lens.</summary>
    private static RgbColor ColorOf(StageFixtureState state, ColorPalette palette)
        => SegmentsOf(state, palette) is { Count: > 0 } lenses ? lenses[0] : StageEngine.ResolveRole(state.Role, palette);

    private static IReadOnlyList<RgbColor>? SegmentsOf(StageFixtureState state, ColorPalette palette)
        => state.LensRoles is { Count: > 0 } roles ? StageEngine.ResolveSegments(roles, palette) : null;

    /// <summary>
    /// One fixture while Stage is blending. Fixtures that change active state fade their dimmer rather than
    /// snapping. Both fully active: level and colour (through HSV, to keep saturation) both interpolate, so
    /// two compositions that differ only in intensity still cross-fade. Appearing (off→on): fade in from
    /// black toward the destination. Disappearing (on→off): fade out to black from the source.
    /// </summary>
    private static FixtureIntent BlendStage(
        StageFixtureState? from, StageFixtureState? to, bool activeFrom, bool activeTo, float t,
        ColorPalette palFrom, ColorPalette palTo)
    {
        if (!activeFrom && !activeTo) return new FixtureIntent { IsActive = false };

        float levelFrom = activeFrom ? from!.Intensity : 0f;
        float levelTo   = activeTo   ? to!.Intensity   : 0f;

        float dimmer;
        RgbColor color;
        if (activeFrom && activeTo)
        {
            dimmer = levelFrom + (levelTo - levelFrom) * t;
            color  = RgbColor.LerpHsv(ColorOf(from!, palFrom), ColorOf(to!, palTo), t);
        }
        else if (!activeFrom)   // appearing
        {
            dimmer = t * levelTo;
            color  = ColorOf(to!, palTo);
        }
        else                    // disappearing
        {
            dimmer = (1f - t) * levelFrom;
            color  = ColorOf(from!, palFrom);
        }

        // Per-lens colors (Spider C today) blend the same way Color does above, lens by
        // lens — same three cases, same reasoning. Absent entirely for every fixture whose
        // group has no LensRoles, so this changes nothing for Spider L/R or any other family.
        var segmentColors = BlendSegmentColors(
            activeFrom ? SegmentsOf(from!, palFrom) : null,
            activeTo   ? SegmentsOf(to!, palTo)     : null,
            activeFrom, activeTo, t);

        return new FixtureIntent { IsActive = true, Dimmer = dimmer, Color = color, SegmentColors = segmentColors };
    }

    /// <summary>
    /// Per-lens equivalent of the Color blend three cases above (both active → HSV blend each
    /// lens, appearing → snap to destination, disappearing → hold source). Null in, null out:
    /// a fixture with no LensRoles never has segment colors on either side, so this is a no-op
    /// for every fixture except Spider C.
    /// </summary>
    private static IReadOnlyList<RgbColor>? BlendSegmentColors(
        IReadOnlyList<RgbColor>? segFrom, IReadOnlyList<RgbColor>? segTo,
        bool activeFrom, bool activeTo, float t)
    {
        if (activeFrom && activeTo && segFrom is not null && segTo is not null)
            return segFrom.Select((c, i) => RgbColor.LerpHsv(c, i < segTo.Count ? segTo[i] : c, t)).ToArray();
        if (!activeFrom && segTo is not null)
            return segTo;
        if (!activeTo && segFrom is not null)
            return segFrom;
        return null;
    }

    private static ColorPalette BlendPalette(ColorPalette a, ColorPalette b, float t) => new()
    {
        Primary      = RgbColor.LerpHsv(a.Primary,   b.Primary,   t),
        Secondary    = RgbColor.LerpHsv(a.Secondary, b.Secondary, t),
        Accent       = RgbColor.LerpHsv(a.Accent,    b.Accent,    t),

        // The carried hue angles must take the same shortest path the colours above already do,
        // or a blend crossing 0° reports an angle that disagrees with its own RGB — the swatch
        // walks 350°→10° while the reported hue walks 350°→180°→10°.
        PrimaryHue   = RgbColor.LerpHue(a.PrimaryHue,   b.PrimaryHue,   t),
        SecondaryHue = RgbColor.LerpHue(a.SecondaryHue, b.SecondaryHue, t),
        AccentHue    = RgbColor.LerpHue(a.AccentHue,    b.AccentHue,    t),
    };
}
