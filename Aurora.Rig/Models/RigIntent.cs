namespace Aurora.Rig;

/// <summary>
/// Per-tick input to <see cref="IRigService.Render"/>. Produced by Aurora.Show and
/// passed through the session layer unchanged.
/// </summary>
public sealed record RigIntent
{
    /// <summary>Monotonic counter from Aurora.Show; propagated to <see cref="RigFrame.Sequence"/>.</summary>
    public long Sequence { get; init; }
    /// <summary>When Aurora.Show produced this intent; propagated to <see cref="RigFrame.ProducedAt"/>.</summary>
    public DateTimeOffset ProducedAt { get; init; }
    /// <summary>
    /// Keyed by <see cref="FixtureInstance.Id"/>. Aurora.Show emits an entry for every fixture in
    /// the rig — a fixture that should be off carries an entry with <c>IsActive = false</c>.
    /// An absent fixture is rendered dark and recorded in <see cref="IRigService.LastRenderWarnings"/>.
    /// </summary>
    public IReadOnlyDictionary<Guid, FixtureIntent> Fixtures { get; init; }
        = new Dictionary<Guid, FixtureIntent>();
}
