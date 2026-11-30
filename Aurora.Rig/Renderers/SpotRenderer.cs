namespace Aurora.Rig.Renderers;

/// <summary>
/// Renderer for Spot fixtures (ADJ Saber Spot-class, profile "spot.rgbl.5ch").
/// RGB passthrough with Lime substituted out of Green — see <see cref="ColorMath.DecomposeToRgbl"/>
/// for the decomposition and why it differs from the Wash's.
/// </summary>
/// <remarks>
/// The renderer itself holds no colour logic: both fixtures that carry extra emitters decompose in
/// <see cref="ColorMath"/> so they reason about them the same way. Strobe is the one thing this
/// renderer decides on its own, and it decides to suppress it.
/// </remarks>
internal sealed class SpotRenderer : IRigRenderer
{
    private const int ChannelCount = 5;

    public FixtureFamily Family => FixtureFamily.Spot;

    public FixtureFrame Render(
        FixtureInstance  fixture,
        FixtureProfile   profile,
        FixtureIntent    intent,
        RigRenderContext context)
    {
        if (!intent.IsActive)
            return Dark(fixture.Id);

        // Raw override path: bypasses RGBL decomposition entirely, copies bytes verbatim.
        // Mirrors WashRenderer's RawChannels handling. If count is wrong, return dark rather
        // than corrupt DMX output.
        if (intent.RawChannels != null)
        {
            if (intent.RawChannels.Count != ChannelCount)
                return Dark(fixture.Id);

            return new FixtureFrame
            {
                FixtureId = fixture.Id,
                Dimmer    = 0f,
                Strobe    = 0f,
                Payload   = new SpotPayload { RawChannels = intent.RawChannels },
            };
        }

        var e = ColorMath.DecomposeToRgbl(intent.Color);

        return new FixtureFrame
        {
            FixtureId = fixture.Id,
            Dimmer    = Math.Clamp(intent.Dimmer, 0f, 1f),
            Strobe    = 0f, // Spot targets mirror ball — strobe intentionally suppressed; Wash handles strobe
            Payload   = new SpotPayload
            {
                R    = ColorMath.Clamp01(e.R),
                G    = ColorMath.Clamp01(e.G),
                B    = ColorMath.Clamp01(e.B),
                Lime = ColorMath.Clamp01(e.Lime),
            },
        };
    }

    private static FixtureFrame Dark(Guid id) =>
        new() { FixtureId = id, Dimmer = 0f, Strobe = 0f, Payload = null };
}
