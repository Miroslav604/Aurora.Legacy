namespace Aurora.Rig;

/// <summary>
/// Declares what a fixture can express semantically. Consumed by Aurora.Show when
/// building <see cref="FixtureIntent"/> — callers should not request capabilities a fixture
/// does not have.
/// </summary>
public sealed record FixtureCapabilities
{
    public bool SupportsDimmer  { get; init; }
    public bool SupportsStrobe  { get; init; }
    public bool SupportsColor   { get; init; }
    /// <summary>Spider bar tilt motion.</summary>
    public bool SupportsMotion  { get; init; }
    /// <summary>Per-lens / per-segment colors (Spider).</summary>
    public bool SupportsSegments { get; init; }
    public bool SupportsUv      { get; init; }
    /// <summary>
    /// Pump + fan (Atmosphere). A seventh flag is needed because the Atmosphere profile
    /// answers <c>false</c> to all six above — without this one, "declares nothing" would be
    /// indistinguishable from a misconfigured profile.
    /// </summary>
    public bool SupportsAtmosphere { get; init; }
}
