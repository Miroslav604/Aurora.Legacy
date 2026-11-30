namespace Aurora.Dmx.Tests.Helpers;

/// <summary>
/// Fluent builder for <see cref="RigFrame"/> test fixtures.
/// Construct fixture frames in rig order matching a RigDefinition's Fixtures list.
/// </summary>
internal sealed class RigFrameBuilder
{
    private readonly List<FixtureFrame> _frames = new();
    private long _sequence = 1;

    /// <summary>Appends a FixtureFrame in rig order (must match rig.Fixtures index).</summary>
    public RigFrameBuilder AddFrame(FixtureFrame frame) { _frames.Add(frame); return this; }

    /// <summary>Appends a wash frame.</summary>
    public RigFrameBuilder AddWash(Guid fixtureId, WashPayload payload, float dimmer = 1f, float strobe = 0f)
        => AddFrame(new FixtureFrame { FixtureId = fixtureId, Dimmer = dimmer, Strobe = strobe, Payload = payload });

    public RigFrame Build() => new RigFrame
    {
        Sequence      = _sequence,
        ProducedAt    = DateTimeOffset.UtcNow,
        FixtureFrames = _frames.AsReadOnly(),
    };

    /// <summary>Creates a RigFrame with all fixtures dark.</summary>
    public static RigFrame AllDark(RigDefinition rig) =>
        new RigFrame
        {
            Sequence      = 1,
            ProducedAt    = DateTimeOffset.UtcNow,
            FixtureFrames = rig.Fixtures
                .Select(f => new FixtureFrame { FixtureId = f.Id, Dimmer = 0f, Strobe = 0f, Payload = null })
                .ToList()
                .AsReadOnly(),
        };
}
