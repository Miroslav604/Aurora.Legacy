namespace Aurora.Rig;

/// <summary>
/// The single public service interface for Aurora.Rig. Consumed by Aurora.UI (session layer and preview).
/// Aurora.Show never calls this interface directly.
/// </summary>
/// <remarks>
/// <see cref="Render"/> is synchronous and stateless — same <see cref="RigIntent"/> always
/// produces the same <see cref="RigFrame"/>. Called on the UI/show timer thread.
/// No Start/Stop/Dispose — the session layer manages lifetime.
/// </remarks>
public interface IRigService
{
    /// <summary>The active rig definition. Set at startup; not changed during a live session.</summary>
    RigDefinition CurrentRig { get; }

    /// <summary>
    /// Produces one <see cref="FixtureFrame"/> per <see cref="FixtureInstance"/> in
    /// <see cref="CurrentRig"/>. Never throws for expected runtime problems (missing profile,
    /// missing intent, renderer errors) — those produce dark frames and are recorded in
    /// <see cref="LastRenderWarnings"/>.
    /// </summary>
    RigFrame Render(RigIntent intent);

    /// <summary>
    /// Warnings from the most recent <see cref="Render"/> call. Replaced atomically on each
    /// call; safe to read after <see cref="Render"/> returns on the same thread.
    /// </summary>
    IReadOnlyList<RigRenderWarning> LastRenderWarnings { get; }
}
