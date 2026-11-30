namespace Aurora.Rig.Renderers;

/// <summary>
/// Renderer for PixelBar fixtures (Betopper LW2418, profile "pixelbar.rgbwauv.50ch").
/// Decomposes each pixel's semantic <see cref="RgbColor"/> into R/G/B/White/Amber via
/// <see cref="ColorMath.DecomposeToRgbwa"/> — a continuous mix, unlike the Spider's one-emitter
/// selection — and assigns UV per pixel from <see cref="FixtureIntent.SegmentUv"/>, falling back
/// to the fixture-wide <see cref="FixtureIntent.UV"/>.
/// </summary>
internal sealed class PixelBarRenderer : IRigRenderer
{
    private const int ChannelCount = 50;

    public FixtureFamily Family => FixtureFamily.PixelBar;

    public FixtureFrame Render(
        FixtureInstance  fixture,
        FixtureProfile   profile,
        FixtureIntent    intent,
        RigRenderContext context)
    {
        if (!intent.IsActive)
            return Dark(fixture.Id);

        // Raw override: copies bytes verbatim, ignoring colour, dimmer, strobe and UV. A wrong
        // count goes dark rather than corrupt the universe. Mirrors WashRenderer.
        if (intent.RawChannels != null)
        {
            if (intent.RawChannels.Count != ChannelCount)
                return Dark(fixture.Id);

            return new FixtureFrame
            {
                FixtureId = fixture.Id,
                Dimmer    = 0f,
                Strobe    = 0f,
                Payload   = new PixelBarPayload { RawChannels = intent.RawChannels },
            };
        }

        var pixels = new PixelBarPixel[PixelBarPayload.PixelCount];
        for (int i = 0; i < pixels.Length; i++)
        {
            var color = ColorFor(intent, i);
            var mix   = ColorMath.DecomposeToRgbwa(color);
            pixels[i] = mix with { UV = UvFor(intent, i) };
        }

        return new FixtureFrame
        {
            FixtureId = fixture.Id,
            Dimmer    = Math.Clamp(intent.Dimmer, 0f, 1f),
            Strobe    = Math.Clamp(intent.Strobe, 0f, 1f),
            Payload   = new PixelBarPayload { Pixels = pixels },
        };
    }

    /// <summary>The pixel's colour: its own <c>SegmentColors</c> entry (black when the list is short), else <c>Color</c>.</summary>
    private static RgbColor ColorFor(FixtureIntent intent, int pixel)
    {
        var segments = intent.SegmentColors;
        if (segments is null) return intent.Color;
        return pixel < segments.Count ? segments[pixel] : RgbColor.Black;
    }

    /// <summary>The pixel's UV: its own <c>SegmentUv</c> entry (the fixture-wide UV when the list is short), else <c>UV</c>.</summary>
    private static float UvFor(FixtureIntent intent, int pixel)
    {
        float uv = intent.SegmentUv is { } list && pixel < list.Count ? list[pixel] : intent.UV;
        return Math.Clamp(uv, 0f, 1f);
    }

    private static FixtureFrame Dark(Guid id) =>
        new() { FixtureId = id, Dimmer = 0f, Strobe = 0f, Payload = null };
}
