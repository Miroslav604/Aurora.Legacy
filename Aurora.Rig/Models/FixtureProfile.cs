namespace Aurora.Rig;

/// <summary>
/// Describes the complete DMX channel layout and capabilities for one fixture model.
/// Profiles are static data held by <see cref="IFixtureProfileStore"/>.
/// </summary>
public sealed record FixtureProfile
{
    /// <summary>Stable kebab-case ID, e.g. "wash.limeamber".</summary>
    public string ProfileId { get; init; } = "";
    /// <summary>e.g. "Wash RGBLA 10ch".</summary>
    public string DisplayName { get; init; } = "";
    public FixtureFamily Family { get; init; }
    public int ChannelCount { get; init; }
    public FixtureCapabilities Capabilities { get; init; } = new();
    public IReadOnlyList<FixtureChannelDefinition> Channels { get; init; } = [];
}
