namespace Aurora.Show;

/// <summary>
/// How visible Motion's creative gestures are right now: <see cref="Presence"/> 1 is the gesture exactly as authored, 0 is the
/// composition Stage (and the Pixel Bar's own base) made without it. It controls <i>visibility</i> only — a gesture keeps running
/// underneath, clocks and state included, so raising presence reveals it mid-flight rather than restarting it.
/// </summary>
/// <remarks>
/// <para>
/// Immutable and timeless: no clock, no randomness, no easing. Whatever ramps presence (the future Conductor, or a test) owns the
/// timing; <see cref="MotionEngine.Evolve"/> only applies the value it is given. <c>default(MotionCue)</c> is <see cref="Full"/>, so a caller
/// that supplies nothing gets exactly the behaviour that existed before cues did.
/// </para>
/// <para>
/// Presence is not one multiplication. Each consumer has its own "no gesture" state and maps presence to it separately
/// (see Specs.Reference/Show/03-Engines.md, "Motion presence"): the Pixel Bar scales its animation, a path and the wash choreography return the washes to
/// the level Stage composed (never to Stage's Min), and modulation scales its depth. Spiders are not yet covered.
/// </para>
/// <para>
/// Invalid values are clamped into 0..1; NaN reads as <see cref="Full"/>, so an unreadable cue never darkens the show.
/// </para>
/// </remarks>
internal readonly record struct MotionCue
{
    // Stored with a flag so the all-zero default value means "full presence", not "none".
    private readonly float _presence;
    private readonly bool  _set;

    internal MotionCue(float presence)
    {
        _presence = float.IsNaN(presence) ? 1f : Math.Clamp(presence, 0f, 1f);
        _set      = true;
    }

    /// <summary>0 = gestures invisible, 1 = as authored. Always within 0..1.</summary>
    internal float Presence => _set ? _presence : 1f;

    /// <summary>The cue that changes nothing: what every caller gets by default.</summary>
    internal static MotionCue Full => default;

    internal bool IsFull => Presence >= 1f;

    /// <summary>
    /// A factor that scales something from "no gesture" (1) toward the gesture's own factor: <c>1 − presence × (1 − factor)</c>.
    /// Exactly <paramref name="factor"/> at full presence, so the authored path is untouched.
    /// </summary>
    internal float TowardNeutralOne(float factor) => Presence >= 1f ? factor : 1f - Presence * (1f - factor);
}
