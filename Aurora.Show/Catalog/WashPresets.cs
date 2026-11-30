namespace Aurora.Show;

/// <summary>A named fixture order for <see cref="WashChoreographySettings.Fixtures"/>.</summary>
public sealed record WashPreset(string Name, IReadOnlyList<string> Fixtures);

/// <summary>
/// Convenient starting lists for a wash choreography. They are data that fills the authored list, never a
/// limit on it: the engine reads only the list, so any other subset or order works the same, and a preset
/// loaded into Studio can be re-ordered or edited freely. Orders run physically left to right.
/// </summary>
public static class WashPresets
{
    public static WashPreset FloorBackdropPair { get; } = new("Floor / backdrop pair", ["WL", "WR"]);
    public static WashPreset TBarWashes        { get; } = new("All four T-bar washes", ["L1", "L2", "R1", "R2"]);
    public static WashPreset LeftThree         { get; } = new("Left three", ["WL", "L1", "L2"]);
    public static WashPreset RightThree        { get; } = new("Right three", ["R1", "R2", "WR"]);
    public static WashPreset InnerPair         { get; } = new("Inner pair", ["L2", "R1"]);
    public static WashPreset OuterPair         { get; } = new("Outer pair", ["L1", "R2"]);
    public static WashPreset AllSix            { get; } = new("All six", ["WL", "L1", "L2", "R1", "R2", "WR"]);

    public static IReadOnlyList<WashPreset> All { get; } =
        [FloorBackdropPair, TBarWashes, LeftThree, RightThree, InnerPair, OuterPair, AllSix];
}
