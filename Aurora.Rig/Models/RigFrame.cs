namespace Aurora.Rig;

/// <summary>
/// Per-tick output of <see cref="IRigService.Render"/>. Immutable record.
/// One <see cref="FixtureFrame"/> per <see cref="FixtureInstance"/> in
/// <see cref="RigDefinition.Fixtures"/>. Order matches rig order — the Nth frame
/// corresponds to the Nth fixture. Dark frames (Dimmer=0, Payload=null) are never omitted.
/// </summary>
public sealed record RigFrame
{
    public long Sequence { get; init; }
    public DateTimeOffset ProducedAt { get; init; }
    public IReadOnlyList<FixtureFrame> FixtureFrames { get; init; } = [];
}
