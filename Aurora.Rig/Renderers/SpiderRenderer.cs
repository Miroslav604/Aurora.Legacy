namespace Aurora.Rig.Renderers;

/// <summary>
/// Renderer for Spider fixtures (Betopper LM80-class, profile "spider.rgbw.36ch").
/// Resolves 8 lens colors from <see cref="FixtureIntent.SegmentColors"/> (or expands
/// <see cref="FixtureIntent.Color"/> to all lenses), converts each to continuous RGBW with plain white
/// extraction, then applies per-bar calibration (neutral) and center-lens attenuation.
/// Processing order: RGB → RGBW → calibration → attenuation → clamp.
/// </summary>
internal sealed class SpiderRenderer : IRigRenderer
{
    private const int ChannelCount = 36;

    public FixtureFamily Family => FixtureFamily.Spider;

    // Per-bar hardware brightness calibration — all 1.0 pending physical measurement.
    // Separate Bar_A / Bar_B constants will be restored once per-channel output is validated on hardware.
    private const float Bar_R = 1.00f, Bar_G = 1.00f, Bar_B = 1.00f, Bar_W = 1.00f;

    // Center-emitter ergonomic attenuation — center lenses point near eye level.
    private const float OuterLens  = 1.0f;
    private const float CenterLens = 0.7f;

    public FixtureFrame Render(
        FixtureInstance  fixture,
        FixtureProfile   profile,
        FixtureIntent    intent,
        RigRenderContext context)
    {
        if (!intent.IsActive)
            return Dark(fixture.Id);

        // Raw override path: bypasses segment-color expansion, RGBW conversion,
        // calibration and attenuation entirely — copies bytes verbatim. Mirrors WashRenderer's
        // RawChannels handling. If count is wrong, return dark rather than corrupt DMX output.
        if (intent.RawChannels != null)
        {
            if (intent.RawChannels.Count != ChannelCount)
                return Dark(fixture.Id);

            return new FixtureFrame
            {
                FixtureId = fixture.Id,
                Dimmer    = 0f,
                Strobe    = 0f,
                Payload   = new SpiderPayload { RawChannels = intent.RawChannels },
            };
        }

        var segments   = intent.SegmentColors;
        var lensColors = new RgbColor[8];

        if (segments == null)
        {
            for (int i = 0; i < 8; i++) lensColors[i] = intent.Color;
        }
        else
        {
            for (int i = 0; i < 8; i++)
                lensColors[i] = i < segments.Count ? segments[i] : RgbColor.Black;
        }

        float tiltA = Math.Clamp(intent.SpiderMotion?.TiltA ?? 0f, -1f, 1f);
        float tiltB = Math.Clamp(intent.SpiderMotion?.TiltB ?? 0f, -1f, 1f);

        return new FixtureFrame
        {
            FixtureId = fixture.Id,
            Dimmer    = Math.Clamp(intent.Dimmer, 0f, 1f),
            Strobe    = Math.Clamp(intent.Strobe, 0f, 1f),
            Payload   = new SpiderPayload
            {
                TiltA  = tiltA,
                TiltB  = tiltB,
                Lenses = new SpiderLenses
                {
                    A1 = ApplyLens(lensColors[0], OuterLens),
                    A2 = ApplyLens(lensColors[1], CenterLens),
                    A3 = ApplyLens(lensColors[2], CenterLens),
                    A4 = ApplyLens(lensColors[3], OuterLens),
                    B1 = ApplyLens(lensColors[4], OuterLens),
                    B2 = ApplyLens(lensColors[5], CenterLens),
                    B3 = ApplyLens(lensColors[6], CenterLens),
                    B4 = ApplyLens(lensColors[7], OuterLens),
                },
            },
        };
    }

    /// <summary>
    /// Converts one lens colour to RGBW, then applies calibration and ergonomic attenuation.
    /// Processing order is strict: RGB → RGBW → calibration → attenuation → clamp.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Continuous mixing.</b> Emitters operate together: yellow drives Red and Green, cyan drives Green
    /// and Blue, orange drives Red and a half-strength Green. A single-emitter look is simply a palette
    /// colour that has one non-zero channel — pure Red, Green, Blue or White — and there is deliberately no
    /// separate discrete mode. An earlier release snapped every lens to one emitter because separately
    /// coloured dots were visible when the bars were used as a curtain; the Spiders are now beam fixtures
    /// seen through haze, where the beams merge.
    /// </para>
    /// <para>
    /// <b>White extraction</b> is the textbook one: the neutral part of the colour, <c>min(R, G, B)</c>, moves
    /// to the White emitter and is subtracted from R, G and B. Every channel stays in range and no emitter is
    /// ever asked for more than the colour contained. It assumes White's output equals the RGB it replaces,
    /// which is unmeasured (see <c>Specs.Reference/Rig/03-Coloring.md</c>).
    /// </para>
    /// <para>
    /// <b>Calibration</b> (<c>Bar_*</c>) is neutral at 1.0 pending measurement. <b>Attenuation</b> reduces the
    /// centre lenses for glare (they point near eye level in Aurora's vertical mounting) and is applied after
    /// calibration so calibration values represent true hardware output.
    /// </para>
    /// </remarks>
    private static SpiderLensValue ApplyLens(RgbColor c, float attenuation)
    {
        float r = Math.Clamp(c.R, 0f, 1f);
        float g = Math.Clamp(c.G, 0f, 1f);
        float b = Math.Clamp(c.B, 0f, 1f);

        float w = MathF.Min(r, MathF.Min(g, b));
        r -= w; g -= w; b -= w;

        return new SpiderLensValue(
            Math.Clamp(r * Bar_R * attenuation, 0f, 1f),
            Math.Clamp(g * Bar_G * attenuation, 0f, 1f),
            Math.Clamp(b * Bar_B * attenuation, 0f, 1f),
            Math.Clamp(w * Bar_W * attenuation, 0f, 1f));
    }

    private static FixtureFrame Dark(Guid id) =>
        new() { FixtureId = id, Dimmer = 0f, Strobe = 0f, Payload = null };
}
