namespace Aurora.Rig;

/// <summary>Describes one DMX channel within a fixture profile.</summary>
public sealed record FixtureChannelDefinition
{
    /// <summary>0-based offset within the fixture's channel block.</summary>
    public int Offset { get; init; }
    /// <summary>Human-readable label, e.g. "Red", "Master".</summary>
    public string Label { get; init; } = "";
    public FixtureChannelRole Role { get; init; }
    public byte DefaultValue { get; init; }
    public byte MinValue { get; init; }
    public byte MaxValue { get; init; } = 255;
}
