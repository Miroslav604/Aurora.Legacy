using Aurora.Rig;

namespace Aurora.UI.Controls.Fixtures;

/// <summary>
/// Converts rendered emitter values into the RGB triple the preview draws on screen.
/// </summary>
/// <remarks>
/// A fixture and a monitor are different instruments. A wash mixes light from five emitters
/// with their own spectra; the screen has three primaries and a black background. Something
/// has to stand in for Lime and Amber, and this is where that decision lives — previously it
/// lived in five places with two different sets of coefficients.
///
/// Dimmer is deliberately not applied here. Each caller needs it differently: the lens cards
/// fold it into the colour's alpha, the mirror ball drives layer opacities with it, and
/// <c>BeamEditor</c> multiplies it into the RGB it hands a colour picker, which has no opacity
/// of its own. Only the emitter mixing is shared.
/// </remarks>
internal static class EmitterPreview
{
    // Screen-appearance weights for the enhancement emitters — how much of each display
    // primary a fully-driven Lime or Amber LED stands in for. These are estimates, not
    // measurements: nobody has yet compared a lit fixture against the card beside it. Amber
    // reads as red-dominant with a strong green component; Lime as almost entirely green.
    private const float LimeToGreen  = 0.85f;
    private const float AmberToRed   = 0.60f;
    private const float AmberToGreen = 0.40f;

    /// <summary>
    /// Wash (RGB + Lime + Amber + UV). UV has no display equivalent and is ignored, so a
    /// UV-only wash previews as off. Revisit when UV gets a visual treatment of its own.
    /// </summary>
    /// <remarks>
    /// A raw Channels override (<see cref="WashPayload.RawChannels"/> non-null) leaves R/G/B/
    /// Lime/Amber at their defaults — those fields only exist on the semantic decomposition path,
    /// which a raw override bypasses entirely (see <c>WashRenderer</c>). Decoding CH2-6 first,
    /// before falling into the same weighting formula below, is what keeps this one implementation
    /// correct for both representations rather than needing a second preview path for raw output.
    /// </remarks>
    internal static (float R, float G, float B) ToDisplayRgb(WashPayload wash)
    {
        var (r, g, b, lime, amber) = wash.RawChannels is { Count: 10 } raw
            ? (raw[1] / 255f, raw[2] / 255f, raw[3] / 255f, raw[4] / 255f, raw[5] / 255f)
            : (wash.R, wash.G, wash.B, wash.Lime, wash.Amber);

        return (
            Clamp(r + amber * AmberToRed),
            Clamp(g + lime  * LimeToGreen + amber * AmberToGreen),
            Clamp(b));
    }

    /// <summary>
    /// The Wash master dimmer to drive <see cref="LensVisual.Dimmer"/> with, read from whichever
    /// source is authoritative for <paramref name="wash"/>: <see cref="FixtureFrame.Dimmer"/> for
    /// the semantic path, or CH1 of <see cref="WashPayload.RawChannels"/> for a raw override —
    /// <c>FixtureFrame.Dimmer</c> is always 0 for a raw payload (see <c>WashRenderer</c>), so
    /// reading it unconditionally is what previewed a raw-overridden Wash as fully dark. Exactly
    /// one of the two is ever meaningful for a given payload, so this never applies the master
    /// dimmer twice.
    /// </summary>
    internal static float WashDimmer(FixtureFrame frame, WashPayload wash) =>
        wash.RawChannels is { Count: 10 } raw ? raw[0] / 255f : Clamp(frame.Dimmer);

    /// <summary>
    /// Wash UV display fraction — CH7 of <see cref="WashPayload.RawChannels"/> for a raw override,
    /// <see cref="WashPayload.UV"/> otherwise, the same source split as <see cref="ToDisplayRgb"/>.
    /// </summary>
    internal static float WashUv(WashPayload wash) =>
        wash.RawChannels is { Count: 10 } raw ? raw[6] / 255f : Clamp(wash.UV);

    /// <summary>Spot (RGB + Lime).</summary>
    /// <remarks>
    /// A raw Channels override (<see cref="SpotPayload.RawChannels"/> non-null) leaves R/G/B/Lime
    /// at their defaults, the same reason <see cref="ToDisplayRgb(WashPayload)"/> decodes CH2-6
    /// first — see its remarks. CH1-4 here, not CH2-5: the Spot's layout starts color at CH1 (no
    /// leading master-dimmer channel like the Wash), with the dimmer trailing at CH5 instead.
    /// </remarks>
    internal static (float R, float G, float B) ToDisplayRgb(SpotPayload spot)
    {
        var (r, g, b, lime) = spot.RawChannels is { Count: 5 } raw
            ? (raw[0] / 255f, raw[1] / 255f, raw[2] / 255f, raw[3] / 255f)
            : (spot.R, spot.G, spot.B, spot.Lime);

        return (
            Clamp(r),
            Clamp(g + lime * LimeToGreen),
            Clamp(b));
    }

    /// <summary>
    /// The Spot master dimmer to drive its preview with, read from whichever source is
    /// authoritative for <paramref name="spot"/>: <see cref="FixtureFrame.Dimmer"/> for the
    /// semantic path, or CH5 (last, not first — see <see cref="ToDisplayRgb(SpotPayload)"/>) of
    /// <see cref="SpotPayload.RawChannels"/> for a raw override. Mirrors <see cref="WashDimmer"/>;
    /// never applies the master dimmer twice.
    /// </summary>
    internal static float SpotDimmer(FixtureFrame frame, SpotPayload spot) =>
        spot.RawChannels is { Count: 5 } raw ? raw[4] / 255f : Clamp(frame.Dimmer);

    /// <summary>
    /// Spider lens (RGBW). Unlike the wash and spot, this is exact rather than an estimate:
    /// White carries what <c>SpiderRenderer</c> subtracted from all three chromatic channels,
    /// so adding it back to each reconstructs the colour the renderer was given. Do not
    /// "calibrate" this one — there is nothing to calibrate.
    /// </summary>
    internal static (float R, float G, float B) ToDisplayRgb(SpiderLensValue lens) => (
        Clamp(lens.R + lens.White),
        Clamp(lens.G + lens.White),
        Clamp(lens.B + lens.White));

    /// <summary>
    /// The lens value to preview for one of a Spider's 8 lenses: decoded from its 4-byte block in
    /// <see cref="SpiderPayload.RawChannels"/> for a raw override, or <paramref name="semantic"/>
    /// (the already-decomposed value <c>SpiderRenderer</c> produced) otherwise — the same source
    /// split as <see cref="ToDisplayRgb(WashPayload)"/>. The result still goes through
    /// <see cref="ToDisplayRgb(SpiderLensValue)"/> unchanged, so raw and semantic lenses share the
    /// one color-mixing calculation.
    /// </summary>
    /// <param name="lensOffset">
    /// 0-based byte offset of this lens's first (R) byte within the 36-byte block — 0 for A1, 4 for
    /// A2, 8 for A3, 12 for A4, 16 for B1, 20 for B2, 24 for B3, 28 for B4 (CH5, CH9, ... in
    /// SpiderDmxMapper's 1-based channel numbering).
    /// </param>
    internal static SpiderLensValue SpiderLens(SpiderPayload spider, SpiderLensValue semantic, int lensOffset)
    {
        if (spider.RawChannels is not { Count: 36 } raw) return semantic;

        int i = 4 + lensOffset;
        return new SpiderLensValue(raw[i] / 255f, raw[i + 1] / 255f, raw[i + 2] / 255f, raw[i + 3] / 255f);
    }

    /// <summary>
    /// The Spider master dimmer to drive the lens previews with — CH3 of
    /// <see cref="SpiderPayload.RawChannels"/> for a raw override, <see cref="FixtureFrame.Dimmer"/>
    /// otherwise. Mirrors <see cref="WashDimmer"/>; never applies the master dimmer twice.
    /// </summary>
    internal static float SpiderDimmer(FixtureFrame frame, SpiderPayload spider) =>
        spider.RawChannels is { Count: 36 } raw ? raw[2] / 255f : Clamp(frame.Dimmer);

    /// <summary>
    /// Spider TiltA/TiltB display value in [-1, 1], decoded from CH1/CH2 of
    /// <see cref="SpiderPayload.RawChannels"/> for a raw override — the inverse of
    /// <c>SpiderDmxMapper.EncodeTilt</c> — or the semantic float otherwise.
    /// </summary>
    internal static float SpiderTiltA(SpiderPayload spider) =>
        spider.RawChannels is { Count: 36 } raw ? DecodeTilt(raw[0]) : Math.Clamp(spider.TiltA, -1f, 1f);

    /// <summary>See <see cref="SpiderTiltA"/>; CH2 instead of CH1.</summary>
    internal static float SpiderTiltB(SpiderPayload spider) =>
        spider.RawChannels is { Count: 36 } raw ? DecodeTilt(raw[1]) : Math.Clamp(spider.TiltB, -1f, 1f);

    private static float DecodeTilt(byte b) => b / 255f * 2f - 1f;

    /// <summary>
    /// PixelBar pixel (R, G, B, White, Amber; UV has no display equivalent and is read separately
    /// via <see cref="PixelBarPixelValue"/>). White adds equally to all three display primaries —
    /// the exact inverse of what <see cref="ColorMath.DecomposeToRgbwa"/> subtracted — and Amber
    /// uses the Wash's amber weights, an estimate until a lit fixture is held against the screen.
    /// </summary>
    internal static (float R, float G, float B) ToDisplayRgb(PixelBarPixel pixel) => (
        Clamp(pixel.R + pixel.White + pixel.Amber * AmberToRed),
        Clamp(pixel.G + pixel.White + pixel.Amber * AmberToGreen),
        Clamp(pixel.B + pixel.White));

    /// <summary>
    /// One PixelBar pixel's six emitter levels: decoded from its 6-byte block (CH3 onward) of
    /// <see cref="PixelBarPayload.RawChannels"/> for a raw override, or the already-decomposed
    /// <see cref="PixelBarPayload.Pixels"/> entry otherwise — the same source split as
    /// <see cref="ToDisplayRgb(WashPayload)"/>.
    /// </summary>
    internal static PixelBarPixel PixelBarPixelValue(PixelBarPayload bar, int pixel)
    {
        if (bar.RawChannels is { Count: 50 } raw)
        {
            int i = 2 + pixel * 6;
            return new PixelBarPixel(raw[i] / 255f, raw[i + 1] / 255f, raw[i + 2] / 255f,
                                     raw[i + 3] / 255f, raw[i + 4] / 255f, raw[i + 5] / 255f);
        }
        return pixel < bar.Pixels.Count ? bar.Pixels[pixel] : default;
    }

    /// <summary>The PixelBar master dimmer: CH1 of a raw override, <see cref="FixtureFrame.Dimmer"/> otherwise. Never applied twice.</summary>
    internal static float PixelBarDimmer(FixtureFrame frame, PixelBarPayload bar) =>
        bar.RawChannels is { Count: 50 } raw ? raw[0] / 255f : Clamp(frame.Dimmer);

    /// <summary>
    /// The PixelBar strobe as a [0, 1] speed for <see cref="LensVisual.Strobe"/>: CH2 of a raw
    /// override (0 = off, 5–255 slow to fast — the inverse of the mapper's encoding), or
    /// <see cref="FixtureFrame.Strobe"/> otherwise.
    /// </summary>
    internal static float PixelBarStrobe(FixtureFrame frame, PixelBarPayload bar) =>
        bar.RawChannels is { Count: 50 } raw ? (raw[1] < 5 ? 0f : Clamp((raw[1] - 5) / 250f)) : Clamp(frame.Strobe);

    /// <summary>
    /// The lowest and highest UV level across the bar's eight zones, read from the same place the lenses are
    /// (raw override bytes, else the decomposed pixels). Washes have one UV level and show it; the bar has eight,
    /// so the readout is one figure when they agree and a range when they do not.
    /// </summary>
    internal static (float Min, float Max) PixelBarUvRange(PixelBarPayload bar)
    {
        float min = 1f, max = 0f;
        for (int i = 0; i < PixelBarPayload.PixelCount; i++)
        {
            float uv = Clamp(PixelBarPixelValue(bar, i).UV);
            min = Math.Min(min, uv);
            max = Math.Max(max, uv);
        }
        return (min, max);
    }

    /// <summary>
    /// Perceptual encoding for a drive level: how much of the screen's range a fixture running
    /// at <paramref name="drive"/> should occupy. Returns a multiplier in [0..1], usable as an
    /// opacity or as a scale on sRGB colour components.
    /// </summary>
    /// <remarks>
    /// A DMX value of 0.1 runs the LED at roughly 10% radiance, but 10% radiance does not look
    /// like 10% — perceived lightness is nearer 35%. XAML opacity and sRGB bytes are both
    /// gamma-encoded, so handing either the linear value asks the screen for a tenth of the
    /// brightness the fixture actually appears to have. That is the whole reason dim previewed
    /// as off while the real rig was plainly lit. Encoding fixes it: 0.05 drive lands at 0.26,
    /// and 0.01 still registers at 0.12. Nothing at full output changes, since 1 raised to any
    /// power is 1. No artificial floor is needed — the curve alone lifts the bottom of the range
    /// out of the dead zone, and a floor would make a genuinely dark fixture glow.
    ///
    /// Every surface that claims to show what the room will look like goes through here. That
    /// is deliberate: there is one curve to calibrate once a lit fixture can be held against
    /// the screen, and the lens visuals and the palette swatches cannot drift apart again. The
    /// swatches were dark for exactly as long as they had their own linear path.
    /// </remarks>
    internal static double ToDisplayLevel(double drive) =>
        drive <= 0.0 ? 0.0 : Math.Pow(Math.Min(drive, 1.0), 1.0 / DisplayGamma);

    private const double DisplayGamma = 2.2;

    private static float Clamp(float v) => Math.Clamp(v, 0f, 1f);
}
