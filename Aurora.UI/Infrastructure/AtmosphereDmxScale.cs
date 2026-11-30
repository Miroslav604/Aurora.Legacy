namespace Aurora.UI.Infrastructure;

/// <summary>
/// The conventions shared by Aurora's two haze-tuning surfaces — Studio's Fog / Haze panel and the
/// Rig page's Haze mode. Chiefly: the only place in Aurora where a haze level is a DMX byte.
/// </summary>
/// <remarks>
/// Operator ruling 2026-09-27: haze sliders are DMX-byte-native (0-255), matching the Antari Z-350
/// manual's own DMX Channel Function table 1:1, rather than the semantic percentages every other
/// tunable surface in Aurora uses. That is a deliberate, scoped exception to <c>Specs.Reference/05-Rig.md</c>'s
/// "never as raw channel bytes" — see that file's "The hazer is an operator instrument..." section
/// for the amended note.
/// <para>
/// The exception stops at this class. <c>AtmosphereProfile.Pump</c>/<c>Fan</c>, <c>EffectsEngine</c>,
/// <c>PreviewAtmosphereProfile</c>, <c>AtmosphereIntent</c> and <c>AtmosphereDmxMapper</c> are all
/// still fraction-only — this is the one explicit boundary where a byte becomes a fraction and back,
/// mirroring <c>Aurora.Dmx.Mapping.AtmosphereDmxMapper</c>'s <c>MapPump</c>/<c>MapFan</c> (internal
/// to a different assembly, so duplicated rather than referenced). Keep all four conversions in sync
/// with that mapper if its formula ever changes — <c>Specs.Reference/Dmx/05-Mappers.md</c> is the source of
/// truth either way.
/// </para>
/// <para>
/// Lifted out of <c>EffectsEngineControl</c> when the Rig page grew its own Pump/Fan pair: two
/// surfaces tuning the same two channels must not each carry a copy of the formula, or a mapper
/// change corrects one page and silently skews the other.
/// </para>
/// </remarks>
internal static class AtmosphereDmxScale
{
    /// <summary>
    /// First byte the fazer reads as a live command. Bytes 0-4 are a hardware deadband on both
    /// channels (manual §9.2) — but they do not mean the same thing on each, see the inverses below.
    /// </summary>
    internal const byte DmxFirstLiveValue = 5;

    /// <summary>
    /// Id a tuning surface stamps on a Pump/Fan pair that matches no catalog entry, pushed through
    /// <c>IShowService.PreviewAtmosphereProfile</c>. A real word rather than
    /// <c>AtmosphereProfile.OffId</c> — a draft dragged up from Off that still reported <c>OffId</c>
    /// would read as "not running" to every surface that tests the status id, no matter what the
    /// pump was doing — and not a colliding catalog id either. Show carries it without interpreting
    /// it, which is why it lives here rather than beside <c>OffId</c>.
    /// </summary>
    internal const string CustomDraftId = "atmosphere.custom";

    internal static byte FractionToPumpByte(float pumpFraction)
    {
        float v = Math.Clamp(pumpFraction, 0f, 1f);
        if (v <= 0f) return 0; // pump closed

        int raw = DmxFirstLiveValue + (int)MathF.Round((v * 100f - 1f) * 250f / 99f);
        return (byte)Math.Clamp(raw, DmxFirstLiveValue, 255);
    }

    internal static byte FractionToFanByte(float fanFraction)
    {
        float v = Math.Clamp(fanFraction, 0f, 1f);
        if (v <= 0.20f) return 0; // hardware floor, fan at 20%

        int raw = DmxFirstLiveValue + (int)MathF.Round((v * 100f - 21f) * 250f / 79f);
        return (byte)Math.Clamp(raw, DmxFirstLiveValue, 255);
    }

    /// <summary>
    /// Inverse of <see cref="FractionToPumpByte"/>. Bytes 0-4 all mean the same thing per the
    /// manual's table ("Faze Off") — this is a real off, unlike fan below, so they all invert to 0.
    /// </summary>
    internal static float PumpByteToFraction(byte b)
    {
        if (b < DmxFirstLiveValue) return 0f;
        float percent = 1f + (b - DmxFirstLiveValue) * 99f / 250f;
        return percent / 100f;
    }

    /// <summary>
    /// Inverse of <see cref="FractionToFanByte"/>. Bytes 0-4 all mean "Fan 20%" per the manual's
    /// table — the hardware floor, not a stopped fan, so they invert to 0.20f rather than 0f.
    /// </summary>
    internal static float FanByteToFraction(byte b)
    {
        if (b < DmxFirstLiveValue) return 0.20f;
        float percent = 21f + (b - DmxFirstLiveValue) * 79f / 250f;
        return percent / 100f;
    }
}
