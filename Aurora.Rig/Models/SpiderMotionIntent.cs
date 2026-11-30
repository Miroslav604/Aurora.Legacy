namespace Aurora.Rig;

/// <summary>
/// Current-tick target pose for a Spider fixture's two tilt axes.
/// Motion rate, easing, and sweep progression belong to MotionEngine in Aurora.Show
/// and are resolved before this intent is emitted.
/// </summary>
public readonly record struct SpiderMotionIntent
{
    /// <summary>[-1, 1] — maps to CH1 (Tilt 1 movement); -1 = DMX 0, +1 = DMX 255.</summary>
    public float TiltA { get; init; }
    /// <summary>[-1, 1] — maps to CH2 (Tilt 2 movement).</summary>
    public float TiltB { get; init; }
}
