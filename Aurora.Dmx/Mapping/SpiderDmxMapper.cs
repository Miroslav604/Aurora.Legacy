namespace Aurora.Dmx.Mapping;

using Aurora.Rig;
using Aurora.Dmx.Model;

/// <summary>
/// DMX mapper for the Betopper LM80 spider fixture running in 36-channel mode
/// (profile ID <c>"spider.rgbw.36ch"</c>).
/// </summary>
/// <remarks>
/// <para><b>Channel layout (36 channels):</b></para>
/// <list type="table">
///   <listheader><term>Offset</term><description>Function</description></listheader>
///   <item><term>0 (CH1)</term><description>Tilt A — <see cref="SpiderPayload.TiltA"/>, [-1..1] → [0..255], center=128</description></item>
///   <item><term>1 (CH2)</term><description>Tilt B — <see cref="SpiderPayload.TiltB"/>, [-1..1] → [0..255], center=128</description></item>
///   <item><term>2 (CH3)</term><description>Master Dimmer — <see cref="FixtureFrame.Dimmer"/></description></item>
///   <item><term>3 (CH4)</term><description>Strobe — <see cref="FixtureFrame.Strobe"/>, 0=off, 8–131=slow–fast</description></item>
///   <item><term>4–7 (CH5–8)</term><description>Lens A1 RGBW</description></item>
///   <item><term>8–11 (CH9–12)</term><description>Lens A2 RGBW</description></item>
///   <item><term>12–15 (CH13–16)</term><description>Lens A3 RGBW</description></item>
///   <item><term>16–19 (CH17–20)</term><description>Lens A4 RGBW</description></item>
///   <item><term>20–23 (CH21–24)</term><description>Lens B1 RGBW</description></item>
///   <item><term>24–27 (CH25–28)</term><description>Lens B2 RGBW</description></item>
///   <item><term>28–31 (CH29–32)</term><description>Lens B3 RGBW</description></item>
///   <item><term>32–35 (CH33–36)</term><description>Lens B4 RGBW</description></item>
/// </list>
/// <para>
/// <b>Tilt encoding:</b> The [-1, 1] tilt range maps linearly to [0, 255] with center
/// (0.0) mapping to DMX 128. Formula: <c>(tilt + 1f) * 0.5f * 255f</c>, rounded.
/// The physical interpretation of tilt direction (up/down, left/right) depends on
/// mounting orientation and requires hardware validation. Aurora models it as [-1, 1]
/// with no assumed inversion.
/// </para>
/// <para>
/// <b>Strobe encoding:</b> DMX 0 = no strobe. DMX 8–131 = strobe speed slow to fast.
/// Values below 8 are treated as off by the hardware; the encoder maps any positive
/// strobe float to the range [8, 131] to avoid the dead-zone.
/// </para>
/// <para>
/// <b>Lens activation threshold compensation:</b> The LM80 has a hardware quirk: if
/// the product of master dimmer × lens color byte is less than 256, the lens may not
/// activate due to an internal PWM threshold. <c>ToActivationByte</c> compensates by
/// raising the per-color byte just enough to clear the threshold when the master is
/// low. This ensures lenses activate visibly at low dimmer levels, at the cost of
/// a slight intensity non-linearity in the very low dimmer range.
/// </para>
/// </remarks>
internal sealed class SpiderDmxMapper : IDmxMapper
{
    /// <inheritdoc/>
    public string ProfileId => FixtureProfileStore.SpiderProfileId;

    /// <summary>
    /// Maps a spider <see cref="FixtureFrame"/> to 36 consecutive DMX channel bytes
    /// starting at <paramref name="fixture"/>.StartAddress.
    /// </summary>
    /// <remarks>
    /// If <paramref name="frame"/>.Payload is null, tilt channels are written to
    /// center (128), dimmer and strobe are written, and all lens channels are zeroed.
    /// If the payload is the wrong type (not <see cref="SpiderPayload"/>), no bytes
    /// are written and channels remain at their current value (zero after
    /// <see cref="DmxUniverse.Clear"/>).
    /// </remarks>
    public void Map(FixtureInstance fixture, FixtureFrame frame, DmxUniverse universe)
    {
        if (fixture.ProfileId != ProfileId) return;

        int b = fixture.StartAddress - 1; // convert 1-based DMX address to 0-based array index
        Span<byte> ch = universe.Channels;

        if (frame.Payload is SpiderPayload { RawChannels: { Count: 36 } raw })
        {
            // Raw override: all 36 bytes come from the operator verbatim, including tilt, master
            // dimmer and strobe — frame.Dimmer/Strobe are not used, and critically, none of
            // EncodeTilt/EncodeStrobe/ToActivationByte run: a raw lens byte reaches the wire
            // exactly as entered, with no PWM-threshold compensation. See FixtureIntent.RawChannels.
            for (int i = 0; i < 36; i++) ch[b + i] = raw[i];
            return;
        }

        byte dimmerByte = FloatToByte(frame.Dimmer);
        byte strobeByte = EncodeStrobe(frame.Strobe);

        if (frame.Payload is SpiderPayload payload)
        {
            ch[b + 0] = EncodeTilt(payload.TiltA);
            ch[b + 1] = EncodeTilt(payload.TiltB);
            ch[b + 2] = dimmerByte;
            ch[b + 3] = strobeByte;

            SpiderLenses lenses = payload.Lenses;
            WriteLens(ch, b + 4,  lenses.A1, dimmerByte);
            WriteLens(ch, b + 8,  lenses.A2, dimmerByte);
            WriteLens(ch, b + 12, lenses.A3, dimmerByte);
            WriteLens(ch, b + 16, lenses.A4, dimmerByte);
            WriteLens(ch, b + 20, lenses.B1, dimmerByte);
            WriteLens(ch, b + 24, lenses.B2, dimmerByte);
            WriteLens(ch, b + 28, lenses.B3, dimmerByte);
            WriteLens(ch, b + 32, lenses.B4, dimmerByte);
        }
        else if (frame.Payload is null)
        {
            // Fixture is dark: park tilt at center, write dimmer/strobe, zero all lenses.
            ch[b + 0] = 128; // tilt center
            ch[b + 1] = 128; // tilt center
            ch[b + 2] = dimmerByte;
            ch[b + 3] = strobeByte;
            for (int i = 4; i < 36; i++)
                ch[b + i] = 0;
        }
        // Wrong payload type: leave channels as-is (zero after Clear). No action needed.
    }

    // -------------------------------------------------------------------------
    // Encoding helpers
    // -------------------------------------------------------------------------

    private static byte FloatToByte(float v) => DmxMapperLibrary.FloatToByte(v);

    /// <summary>
    /// Encodes a tilt value in [-1, 1] to a DMX byte in [0, 255].
    /// Center (0.0) maps to DMX 128.
    /// Values outside [-1, 1] are clamped internally by the multiplication.
    /// </summary>
    private static byte EncodeTilt(float tilt) =>
        (byte)MathF.Round((tilt + 1f) * 0.5f * 255f);

    /// <summary>
    /// Encodes a strobe intensity in [0, 1] to a DMX byte.
    /// Returns 0 (off) when <paramref name="strobe"/> is zero or negative.
    /// Maps positive values to the hardware strobe range [8, 131]:
    /// values below DMX 8 are treated as off by the LM80 firmware, so 8 is the
    /// minimum active value and 131 is the maximum speed.
    /// </summary>
    private static byte EncodeStrobe(float strobe)
    {
        if (strobe <= 0f) return 0;
        return (byte)(8 + (int)(Math.Clamp(strobe, 0f, 1f) * 123f + 0.5f));
    }

    /// <summary>
    /// Converts a normalized lens color channel float to a DMX byte, applying
    /// activation threshold compensation for the LM80's internal PWM minimum.
    /// </summary>
    /// <param name="value">Normalized color channel intensity [0, 1].</param>
    /// <param name="masterByte">The master dimmer byte already computed for this frame.</param>
    /// <returns>
    /// 0 if <paramref name="value"/> is zero or negative, or if <paramref name="masterByte"/>
    /// is zero (lens cannot light up when master is fully off).<br/>
    /// The standard scaled byte if <c>masterByte × colorByte ≥ 256</c> (threshold already met).<br/>
    /// A raised byte (<c>⌈256 / masterByte⌉</c>) otherwise — just enough to clear the
    /// internal activation threshold while keeping the lens visible.
    /// </returns>
    private static byte ToActivationByte(float value, byte masterByte)
    {
        if (value <= 0f || masterByte == 0) return 0;
        int colorByte = (int)MathF.Round(MathF.Min(1f, value) * 255f);
        if (masterByte * colorByte >= 256) return (byte)colorByte;
        int threshold = (int)Math.Ceiling(256.0 / masterByte);
        return (byte)Math.Min(threshold, 255);
    }

    /// <summary>
    /// Writes four RGBW bytes for one spider lens into <paramref name="ch"/> at the
    /// given <paramref name="offset"/>, applying activation threshold compensation.
    /// </summary>
    /// <param name="ch">Span over the full 512-byte universe array.</param>
    /// <param name="offset">0-based index of the first (R) byte for this lens.</param>
    /// <param name="lens">Normalized RGBW values for the lens.</param>
    /// <param name="masterByte">Pre-computed master dimmer byte for this fixture.</param>
    private static void WriteLens(Span<byte> ch, int offset, SpiderLensValue lens, byte masterByte)
    {
        ch[offset + 0] = ToActivationByte(lens.R,     masterByte);
        ch[offset + 1] = ToActivationByte(lens.G,     masterByte);
        ch[offset + 2] = ToActivationByte(lens.B,     masterByte);
        ch[offset + 3] = ToActivationByte(lens.White, masterByte);
    }
}
