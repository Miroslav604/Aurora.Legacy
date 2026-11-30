namespace Aurora.Rig;

/// <summary>
/// Per-fixture rendered output. One <see cref="FixtureFrame"/> per <see cref="FixtureInstance"/>
/// in a <see cref="RigFrame"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Payload"/> == null is the standard representation for any fixture producing no
/// rendered output (inactive, missing profile, unknown family, malformed laser channels, any
/// renderer exception). <see cref="Dimmer"/> must be 0 whenever <see cref="Payload"/> is null.
/// </para>
/// <para>
/// Physical topology (<see cref="FixtureInstance.StartAddress"/> etc.) is owned by
/// <see cref="FixtureInstance"/> inside <see cref="RigDefinition"/>. Downstream consumers
/// pair by index: <c>rig.Fixtures[i]</c> and <c>frame.FixtureFrames[i]</c> always correspond
/// to the same fixture.
/// </para>
/// </remarks>
public sealed record FixtureFrame
{
    /// <summary>Matches <see cref="FixtureInstance.Id"/>; used for diagnostics and preview lookup.</summary>
    public Guid FixtureId { get; init; }
    /// <summary>[0, 1] global fixture-level output scaler. Maps to physical master dimmer channel.</summary>
    public float Dimmer { get; init; }
    /// <summary>[0, 1] strobe rate; 0 = off.</summary>
    public float Strobe { get; init; }
    /// <summary>null = fixture produced no rendered output; requires <see cref="Dimmer"/> == 0.</summary>
    public FixturePayload? Payload { get; init; }
}
