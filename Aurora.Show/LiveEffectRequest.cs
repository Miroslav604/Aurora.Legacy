namespace Aurora.Show;

public sealed record LiveEffectRequest
{
    public LiveEffectType Effect        { get; init; }

    /// <summary>
    /// Only meaningful when <see cref="Effect"/> is <see cref="LiveEffectType.Strobe"/>. Null falls
    /// back to a default burst — see <see cref="EffectsEngine"/>.
    /// </summary>
    public StrobeProfile? StrobeProfile { get; init; }
}

/// <summary>
/// UV and Laser are not one of these. UV left this enum 2026-10-01; Laser followed 2026-10-02 when
/// its momentary burst was retired in favour of baseline content picked from the catalog. Both are
/// held targets now, not momentary triggers — UV via <see cref="IShowService.SetUvProfile"/>, Laser
/// via <see cref="IShowService.SetProfileOverrides"/> (<see cref="ProfileOverrides.Effects"/>).
/// </summary>
public enum LiveEffectType
{
    Strobe,
    Blackout,
}
