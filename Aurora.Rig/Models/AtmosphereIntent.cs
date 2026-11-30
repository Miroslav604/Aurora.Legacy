namespace Aurora.Rig;

/// <summary>
/// Current-tick pump and fan targets for an Atmosphere fixture. Produced by Aurora.Show from
/// the operator's preset selection; translated to an <see cref="AtmospherePayload"/> by
/// <see cref="Renderers.AtmosphereRenderer"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b><see cref="Pump"/> and <see cref="Fan"/> are a pair, not a magnitude and a modifier.</b>
/// The same pump with the fan up reads as an even medium across the room; with the fan down it
/// reads as a plume near the unit. Aurora.Show sends both together because a preset names a
/// combination, not a density with a dispersal knob beside it.
/// </para>
/// <para>
/// <b>A sustained target, re-emitted every tick — exactly as <see cref="FixtureIntent.Color"/>
/// is.</b> The room integrates haze over minutes, but nothing in software models that: renderers
/// are stateless and this is a current-tick instruction like any other. The consequence is that
/// <see cref="Pump"/> must never be driven at musical rates — it is a Party Phase-timescale
/// value. <see cref="Fan"/> is the only atmosphere parameter physically free to move faster, and
/// Aurora does not currently move it.
/// </para>
/// <para>
/// <b>Neither value is authored by a Vibe or a Party Phase.</b> The operator selects a named
/// pump-and-fan preset and it holds until they select another. There is no atmosphere engine.
/// See <c>Specs.Reference/05-Rig.md</c>, "The hazer is an operator instrument, not an engine".
/// </para>
/// </remarks>
public readonly record struct AtmosphereIntent
{
    /// <summary>[0, 1] density output. 0 = pump closed.</summary>
    public float Pump { get; init; }

    /// <summary>
    /// [0, 1] dispersal. 0 means the hardware's 20% floor, <b>not</b> a stopped fan — the
    /// Z-350's fan has no off position.
    /// </summary>
    public float Fan { get; init; }
}
