namespace Aurora.Rig;

/// <summary>
/// Base type for family-specific normalized relative emitter intensities.
/// Derived types carry float fields in [0, 1]; no DMX bytes.
/// <see cref="FixtureFrame.Dimmer"/> is the global fixture-level scaler applied on top.
/// </summary>
public abstract record FixturePayload;

/// <summary>
/// Wash fixture (Betopper LPC1218) six-channel emitter mix.
/// R/G/B/Lime/Amber channels come from hue-aware RGBLA decomposition.
/// UV is assigned independently from <see cref="FixtureIntent.UV"/>.
/// </summary>
public sealed record WashPayload : FixturePayload
{
    public float R     { get; init; }
    public float G     { get; init; }
    public float B     { get; init; }
    public float Lime  { get; init; }
    public float Amber { get; init; }
    public float UV    { get; init; }

    /// <summary>
    /// Raw 10-byte override for 10-channel mode. When non-null and exactly 10 entries,
    /// WashDmxMapper copies these verbatim — including the master dimmer and strobe bytes —
    /// and ignores every other field on this payload and on <see cref="FixtureFrame"/>.
    /// Mirrors <see cref="LaserPayload.Channels"/>. For diagnostics and commissioning only.
    /// </summary>
    public IReadOnlyList<byte>? RawChannels { get; init; }
}

/// <summary>
/// Spot fixture (ADJ Saber Spot) four-channel emitter mix.
/// </summary>
public sealed record SpotPayload : FixturePayload
{
    public float R    { get; init; }
    public float G    { get; init; }
    public float B    { get; init; }
    public float Lime { get; init; }

    /// <summary>
    /// Raw 5-byte override for the ADJ Saber Spot's 5-channel mode. When non-null and exactly 5
    /// entries, SpotDmxMapper copies these verbatim — including the master dimmer, which is CH5
    /// (last), not CH1 — and ignores every other field on this payload and on
    /// <see cref="FixtureFrame"/>. Mirrors <see cref="WashPayload.RawChannels"/>. For diagnostics
    /// and commissioning only.
    /// </summary>
    public IReadOnlyList<byte>? RawChannels { get; init; }
}

/// <summary>Per-lens RGBW values for one Spider lens. All channels [0, 1].</summary>
public readonly record struct SpiderLensValue(float R, float G, float B, float White);

/// <summary>All eight Spider lens values (A1–A4 Bar A, B1–B4 Bar B).</summary>
public sealed record SpiderLenses
{
    // Bar A — hardware LEDs 1–4, CH5–20
    public SpiderLensValue A1 { get; init; }
    public SpiderLensValue A2 { get; init; }
    public SpiderLensValue A3 { get; init; }
    public SpiderLensValue A4 { get; init; }
    // Bar B — hardware LEDs 5–8, CH21–36
    public SpiderLensValue B1 { get; init; }
    public SpiderLensValue B2 { get; init; }
    public SpiderLensValue B3 { get; init; }
    public SpiderLensValue B4 { get; init; }
}

/// <summary>
/// Spider fixture (Betopper LM80) payload. Two tilt axes and 8 RGBW lenses.
/// A/B are logical bars — physical left/right orientation is unresolved pending hardware
/// validation. <see cref="FixtureFrame.Dimmer"/> maps to CH3 (master dimmer).
/// </summary>
public sealed record SpiderPayload : FixturePayload
{
    /// <summary>[-1, 1] → CH1 (Tilt 1 movement); -1 = DMX 0, +1 = DMX 255.</summary>
    public float TiltA { get; init; }
    /// <summary>[-1, 1] → CH2 (Tilt 2 movement).</summary>
    public float TiltB { get; init; }
    public SpiderLenses Lenses { get; init; } = new();

    /// <summary>
    /// Raw 36-byte override for 36-channel mode. When non-null and exactly 36 entries,
    /// SpiderDmxMapper copies these verbatim — including tilt, master dimmer and strobe — and
    /// ignores every other field on this payload and on <see cref="FixtureFrame"/>. Critically,
    /// this also bypasses the mapper's activation-threshold compensation (<c>ToActivationByte</c>):
    /// a raw lens byte reaches the wire exactly as entered, with no PWM-threshold boost. Mirrors
    /// <see cref="WashPayload.RawChannels"/>. For diagnostics and commissioning only.
    /// </summary>
    public IReadOnlyList<byte>? RawChannels { get; init; }
}

/// <summary>
/// Laser fixture (34ch) raw channel passthrough. Aurora.Rig performs no transformation.
/// <see cref="FixtureFrame.Dimmer"/> is always 0f — the laser has no dimmer channel.
/// Active state is indicated by <see cref="FixtureFrame.Payload"/> being non-null.
/// All physical output is determined by the 34 payload bytes.
/// </summary>
public sealed record LaserPayload : FixturePayload
{
    /// <summary>Exactly 34 entries. Index 0 = CH1, index 33 = CH34.</summary>
    public IReadOnlyList<byte> Channels { get; init; } = [];
}

/// <summary>
/// Atmosphere fixture (Antari Z-350 fazer) pump and fan targets. Emits no light.
/// <see cref="FixtureFrame.Dimmer"/> and <see cref="FixtureFrame.Strobe"/> are always 0f —
/// the fixture has neither channel. A null payload means the pump is closed.
/// </summary>
/// <remarks>
/// Semantic fractions, not bytes: unlike <see cref="LaserPayload"/>, two named mechanisms do have
/// a meaningful semantic decomposition, so the deadband translation belongs in Aurora.Dmx.
/// Both values are sustained targets re-emitted every tick, the same contract
/// <see cref="FixtureIntent.Color"/> uses — the room integrates haze over minutes.
/// </remarks>
public sealed record AtmospherePayload : FixturePayload
{
    /// <summary>[0, 1] pump / density output. 0 = pump closed.</summary>
    public float Pump { get; init; }

    /// <summary>
    /// [0, 1] fan / dispersal. 0 means the hardware's 20% floor, <b>not</b> a stopped fan —
    /// the Z-350's fan has no off position.
    /// </summary>
    public float Fan { get; init; }
}

/// <summary>
/// One PixelBar pixel's six emitter levels, all [0, 1]: the LW2418's Red, Green, Blue, White,
/// Amber and UV/Violet. Every emitter is independent — UV in particular is a per-pixel value.
/// </summary>
public readonly record struct PixelBarPixel(float R, float G, float B, float White, float Amber, float UV);

/// <summary>
/// PixelBar fixture (Betopper LW2418, 50-channel mode) payload: eight pixels, left to right.
/// <see cref="FixtureFrame.Dimmer"/> maps to CH1 (master dimmer) and <see cref="FixtureFrame.Strobe"/>
/// to CH2 (hardware strobe); the pixels carry colour only.
/// </summary>
public sealed record PixelBarPayload : FixturePayload
{
    /// <summary>Pixels per fixture: eight logical sections of three LEDs each.</summary>
    public const int PixelCount = 8;

    /// <summary>Exactly <see cref="PixelCount"/> entries; index 0 = left-most pixel (CH3–8).</summary>
    public IReadOnlyList<PixelBarPixel> Pixels { get; init; } = new PixelBarPixel[PixelCount];

    /// <summary>
    /// Raw 50-byte override for 50-channel mode. When non-null and exactly 50 entries,
    /// PixelBarDmxMapper copies these verbatim — including master dimmer and strobe — and ignores
    /// every other field on this payload and on <see cref="FixtureFrame"/>. Mirrors
    /// <see cref="WashPayload.RawChannels"/>. For diagnostics and commissioning only.
    /// </summary>
    public IReadOnlyList<byte>? RawChannels { get; init; }
}
