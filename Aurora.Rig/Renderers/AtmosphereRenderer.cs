namespace Aurora.Rig.Renderers;

/// <summary>
/// Renderer for Atmosphere fixtures (Antari Z-350-class, profile "atmosphere.fazer.2ch").
/// Clamps two fractions and returns them.
/// </summary>
/// <remarks>
/// <para>
/// The simplest renderer in the rig, and deliberately so. There is no decomposition, no
/// calibration, no temporal behaviour, and no use of <see cref="RigRenderContext"/> at all.
/// </para>
/// <para>
/// <b>No rate limiting, no slew, no ceiling, no smoothing.</b> A rate limit and a density ceiling
/// were both designed and dropped: the operator selects from a small set of presets, so a
/// beat-rate pump sweep is not expressible in the first place, and the top preset <i>is</i> the
/// ceiling. Renderers hold no state, so there would be nothing to rate-limit against. The pump's
/// own mechanical response is the only smoothing, and it is physical. Do not reintroduce any of
/// this here — see <c>Specs.Reference/Rig/04-Renderers.md</c>.
/// </para>
/// <para>
/// <b>Nothing optical is read.</b> <see cref="FixtureIntent.Dimmer"/>,
/// <see cref="FixtureIntent.Color"/>, <see cref="FixtureIntent.Strobe"/>,
/// <see cref="FixtureIntent.UV"/>, <see cref="FixtureIntent.SegmentColors"/> and
/// <see cref="FixtureIntent.SpiderMotion"/> are all ignored. <c>Pump</c> is not a dimmer
/// (<c>Specs.Reference/Fixtures/Antari-Z-350-Extraction.md</c> §4) and the fixture has no light source.
/// </para>
/// <para>
/// <b>"Dark" means a closed pump, not a silent machine.</b> The shared <c>Dark</c> factory is
/// right for this family — a null payload is what Aurora.Dmx maps to pump off — but the Z-350's
/// fan has no off, so the unit keeps running at its 20% hardware floor. Nor does the haze already
/// in the room disappear when the pump closes.
/// </para>
/// </remarks>
internal sealed class AtmosphereRenderer : IRigRenderer
{
    public FixtureFamily Family => FixtureFamily.Atmosphere;

    public FixtureFrame Render(
        FixtureInstance  fixture,
        FixtureProfile   profile,
        FixtureIntent    intent,
        RigRenderContext context)
    {
        if (!intent.IsActive)
            return Dark(fixture.Id);

        if (intent.Atmosphere is not { } atmosphere)
            return Dark(fixture.Id);

        return new FixtureFrame
        {
            FixtureId = fixture.Id,
            Dimmer    = 0f, // no dimmer channel exists, and the pump is not one
            Strobe    = 0f, // no strobe channel exists
            Payload   = new AtmospherePayload
            {
                // Math.Clamp, not ColorMath.Clamp01 — neither value is a colour component.
                Pump = Math.Clamp(atmosphere.Pump, 0f, 1f),
                Fan  = Math.Clamp(atmosphere.Fan,  0f, 1f),
            },
        };
    }

    private static FixtureFrame Dark(Guid id) =>
        new() { FixtureId = id, Dimmer = 0f, Strobe = 0f, Payload = null };
}
