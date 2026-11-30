namespace Aurora.Rig;

/// <summary>
/// Assembled once per <see cref="IRigService.Render"/> call and passed to every renderer.
/// Renderers must not store it — it is valid only for the duration of one render call.
/// Time is injected here so renderers never call <see cref="DateTimeOffset.UtcNow"/> directly,
/// ensuring deterministic output.
/// </summary>
public sealed record RigRenderContext
{
    /// <summary>Current tick time. Injected by the service; never DateTimeOffset.UtcNow inside renderers.</summary>
    public DateTimeOffset Now { get; init; }
    /// <summary>Full rig definition for group lookups or calibration data.</summary>
    public RigDefinition Rig { get; init; } = null!;
}
