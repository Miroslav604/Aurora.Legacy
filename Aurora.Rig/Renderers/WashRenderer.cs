namespace Aurora.Rig.Renderers;

/// <summary>
/// Renderer for Wash fixtures (Betopper LPC1218-class, profile "wash.limeamber").
/// Decomposes semantic RgbColor into RGBLA channels via
/// <see cref="ColorMath.DecomposeToRgbla"/>, then assigns UV from
/// <see cref="FixtureIntent.UV"/> independently.
/// </summary>
internal sealed class WashRenderer : IRigRenderer
{
    private const int ChannelCount = 10;

    public FixtureFamily Family => FixtureFamily.Wash;

    public FixtureFrame Render(
        FixtureInstance  fixture,
        FixtureProfile   profile,
        FixtureIntent    intent,
        RigRenderContext context)
    {
        if (!intent.IsActive)
            return Dark(fixture.Id);

        // Raw override path: bypasses RGBLA decomposition and UV/Dimmer/Strobe entirely, copies
        // bytes verbatim. Mirrors LaserRenderer's RawChannels handling. If count is wrong, return
        // dark rather than corrupt DMX output.
        if (intent.RawChannels != null)
        {
            if (intent.RawChannels.Count != ChannelCount)
                return Dark(fixture.Id);

            return new FixtureFrame
            {
                FixtureId = fixture.Id,
                Dimmer    = 0f,
                Strobe    = 0f,
                Payload   = new WashPayload { RawChannels = intent.RawChannels },
            };
        }

        // Decompose semantic RGB into the 4 chromatic channels plus Lime and Amber.
        // UV is always 0 in decomposition output — we assign it separately from intent.UV.
        var emitter = ColorMath.DecomposeToRgbla(intent.Color);

        // UV is independent of color decomposition — Aurora.Show controls it separately
        // (e.g., effects engine may trigger UV independently of the color palette).
        float uv = Math.Clamp(intent.UV, 0f, 1f);

        return new FixtureFrame
        {
            FixtureId = fixture.Id,
            Dimmer    = Math.Clamp(intent.Dimmer, 0f, 1f),
            Strobe    = Math.Clamp(intent.Strobe, 0f, 1f),
            Payload   = new WashPayload
            {
                R     = emitter.R,
                G     = emitter.G,
                B     = emitter.B,
                Lime  = emitter.Lime,
                Amber = emitter.Amber,
                UV    = uv,
            },
        };
    }

    private static FixtureFrame Dark(Guid id) =>
        new() { FixtureId = id, Dimmer = 0f, Strobe = 0f, Payload = null };
}
