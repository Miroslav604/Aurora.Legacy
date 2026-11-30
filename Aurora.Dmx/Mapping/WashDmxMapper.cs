namespace Aurora.Dmx.Mapping;

using Aurora.Rig;
using Aurora.Dmx.Model;

/// <summary>
/// DMX mapper for the Betopper LPC-1218 wash fixture running in 10-channel mode
/// (profile ID <c>"wash.limeamber"</c>).
/// </summary>
/// <remarks>
/// <para><b>Channel layout (10 channels):</b></para>
/// <list type="table">
///   <listheader><term>Offset</term><description>Function</description></listheader>
///   <item><term>0 (CH1)</term><description>Master Dimmer — <see cref="FixtureFrame.Dimmer"/></description></item>
///   <item><term>1 (CH2)</term><description>Red — <see cref="WashPayload.R"/></description></item>
///   <item><term>2 (CH3)</term><description>Green — <see cref="WashPayload.G"/></description></item>
///   <item><term>3 (CH4)</term><description>Blue — <see cref="WashPayload.B"/></description></item>
///   <item><term>4 (CH5)</term><description>Lime — <see cref="WashPayload.Lime"/></description></item>
///   <item><term>5 (CH6)</term><description>Amber — <see cref="WashPayload.Amber"/></description></item>
///   <item><term>6 (CH7)</term><description>UV — <see cref="WashPayload.UV"/></description></item>
///   <item><term>7 (CH8)</term><description>Strobe — <see cref="FixtureFrame.Strobe"/></description></item>
///   <item><term>8 (CH9)</term><description>Forced to 0 — internal program activation guard</description></item>
///   <item><term>9 (CH10)</term><description>Forced to 0 — context-dependent speed/macro guard</description></item>
/// </list>
/// <para>
/// <b>Why CH9 and CH10 are always forced to zero:</b>
/// On the LPC-1218, values of 20 or above on CH9 activate built-in automatic programs
/// (color macros, rainbow effects, etc.) that override the RGB/RGBLAW mix set by
/// CH2–CH7. If CH9 were ever non-zero and crossed that threshold unintentionally,
/// the fixture would start running its own program instead of displaying the intended
/// color. CH10 is context-dependent on CH9 (it controls speed when CH9 is non-zero),
/// so both channels are zeroed to guarantee Aurora retains full color control at
/// all times.
/// </para>
/// </remarks>
internal sealed class WashDmxMapper : IDmxMapper
{
    /// <inheritdoc/>
    public string ProfileId => FixtureProfileStore.WashProfileId;

    /// <summary>
    /// Maps a wash <see cref="FixtureFrame"/> to 10 consecutive DMX channel bytes
    /// starting at <paramref name="fixture"/>.StartAddress.
    /// </summary>
    /// <remarks>
    /// If <paramref name="frame"/>.Payload is null, the dimmer byte is written and
    /// all color channels are zeroed — the fixture goes dark safely.
    /// If the payload is the wrong type (not <see cref="WashPayload"/>), no bytes
    /// are written and the channels remain at their current value (zero after
    /// <see cref="DmxUniverse.Clear"/>).
    /// </remarks>
    public void Map(FixtureInstance fixture, FixtureFrame frame, DmxUniverse universe)
    {
        if (fixture.ProfileId != ProfileId) return;

        // Span-based hot path: one bounds check on the base index, then direct array indexing.
        int b = fixture.StartAddress - 1; // convert 1-based DMX address to 0-based array index
        Span<byte> ch = universe.Channels;

        if (frame.Payload is WashPayload { RawChannels: { Count: 10 } raw })
        {
            // Raw override: all 10 bytes come from the operator verbatim, including the master
            // dimmer (CH1) and strobe (CH8) — frame.Dimmer/Strobe are not used. Unlike the
            // semantic path below, CH9/CH10 are NOT forced to 0: the whole point of this path is
            // direct per-channel commissioning access. See FixtureIntent.RawChannels.
            for (int i = 0; i < 10; i++) ch[b + i] = raw[i];
            return;
        }

        byte dimmerByte = FloatToByte(frame.Dimmer);
        byte strobeByte = FloatToByte(frame.Strobe); // CH8 is frame-level, written regardless of payload

        if (frame.Payload is WashPayload payload)
        {
            ch[b + 0] = dimmerByte;
            ch[b + 1] = FloatToByte(payload.R);
            ch[b + 2] = FloatToByte(payload.G);
            ch[b + 3] = FloatToByte(payload.B);
            ch[b + 4] = FloatToByte(payload.Lime);
            ch[b + 5] = FloatToByte(payload.Amber);
            ch[b + 6] = FloatToByte(payload.UV);
            ch[b + 7] = strobeByte;
            ch[b + 8] = 0; // CH9 always forced to 0 — see XML doc for reason
            ch[b + 9] = 0; // CH10 always forced to 0 — context-dependent on CH9
        }
        else if (frame.Payload is null)
        {
            // Fixture is dark; write dimmer and strobe, zero all color channels.
            ch[b + 0] = dimmerByte;
            ch[b + 1] = 0;
            ch[b + 2] = 0;
            ch[b + 3] = 0;
            ch[b + 4] = 0;
            ch[b + 5] = 0;
            ch[b + 6] = 0;
            ch[b + 7] = strobeByte;
            ch[b + 8] = 0;
            ch[b + 9] = 0;
        }
        // Wrong payload type: leave channels as-is (zero after Clear). No action needed.
    }

    private static byte FloatToByte(float v) => DmxMapperLibrary.FloatToByte(v);
}
