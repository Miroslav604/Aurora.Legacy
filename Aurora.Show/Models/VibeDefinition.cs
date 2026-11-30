namespace Aurora.Show;

public sealed record VibeDefinition
{
    public Guid              Id          { get; init; }
    public string            Name        { get; init; } = "";
    public string            DisplayName { get; init; } = "";
    public ColorProfile      Color       { get; init; } = null!;
    public StageProfile      Stage       { get; init; } = null!;
    public MotionProfile     Motion      { get; init; } = null!;
    public TransitionProfile Transition  { get; init; } = null!;
    public EffectsProfile    Effects     { get; init; } = null!;

    /// <summary>The creative identity a Conductor develops this Vibe through. Null for every catalogue Vibe, which then behaves exactly as before.</summary>
    public Character?        Character   { get; init; }
}
