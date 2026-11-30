namespace Aurora.Rig;

/// <summary>Physical position and orientation of a fixture in the venue.</summary>
public sealed record FixturePlacement
{
    public FixtureMountZone Zone      { get; init; }
    public FixtureSide      Side      { get; init; }
    public FixtureMountType MountType { get; init; }
    /// <summary>Ordinal within zone (0 = first).</summary>
    public int GroupIndex { get; init; }
    /// <summary>Optional spatial hint for preview — [0, 1] left to right.</summary>
    public float? NormalizedX { get; init; }
    /// <summary>Optional spatial hint for preview — [0, 1] back to front.</summary>
    public float? NormalizedY { get; init; }
}
