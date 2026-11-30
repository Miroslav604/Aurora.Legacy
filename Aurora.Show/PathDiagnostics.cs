namespace Aurora.Show;

/// <summary>
/// A read-only look at the path wave as the last tick actually produced it, for Studio's path strip. It is the engine's own
/// output (the heat and colour each node was given), not a second simulation: nothing in the UI advances a clock of its own.
/// Null on <see cref="ShowStatus.Path"/> while no path is playing. The Stage preview, from <c>RigFrame</c>, remains the
/// authoritative picture of the composed light; this says only what the wave asked of each node.
/// </summary>
public sealed record PathDiagnostics
{
    /// <summary>Which gesture produced this picture.</summary>
    public PathGesture Gesture { get; init; }

    /// <summary>The authored nodes, in path order.</summary>
    public IReadOnlyList<PathNode> Nodes { get; init; } = [];

    /// <summary>Per node: whether its fixture was lit by Stage (an absent node is skipped and the path closes up around it).</summary>
    public IReadOnlyList<bool> Present { get; init; } = [];

    /// <summary>Per node: how much of the runner covers it, [0,1]. Zero for an absent node.</summary>
    public IReadOnlyList<float> Heat { get; init; } = [];

    /// <summary>Per node: the palette colour the wave gave it. Black for an absent node.</summary>
    public IReadOnlyList<RgbColor> Colour { get; init; } = [];

    /// <summary>+1 while the head travels toward the last node, −1 toward the first.</summary>
    public int Travel { get; init; } = 1;

    /// <summary>The authored node the head is on (nearest, among those present), or −1 if none is present.</summary>
    public int HeadNode { get; init; } = -1;

    /// <summary>Per node: +1 or -1 where the gesture has a lead pointing toward the last or first node (two leads for the symmetric gestures, one per active region for call and response), else 0.</summary>
    public IReadOnlyList<int> Marker { get; init; } = [];
}
