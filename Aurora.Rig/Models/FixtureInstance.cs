namespace Aurora.Rig;

/// <summary>
/// Represents one physical fixture connected to the rig. Immutable after rig construction.
/// Identity is a <see cref="Guid"/> assigned once at creation and never changed.
/// </summary>
public sealed record FixtureInstance
{
    /// <summary>Stable identity across sessions.</summary>
    public Guid Id { get; init; }
    /// <summary>Short label, e.g. "L1", "Spider L".</summary>
    public string Name { get; init; } = "";
    /// <summary>Resolves via <see cref="IFixtureProfileStore"/>.</summary>
    public string ProfileId { get; init; } = "";
    /// <summary>DMX universe (1-based). Only Universe 1 is supported.</summary>
    public int Universe { get; init; } = 1;
    /// <summary>DMX start address (1-based, 1–512).</summary>
    public int StartAddress { get; init; }
    public FixturePlacement Placement { get; init; } = new();
    public IReadOnlyList<string> GroupIds { get; init; } = [];

    public const int MinAddress = 1;
    public const int MaxAddress = 512;
}
