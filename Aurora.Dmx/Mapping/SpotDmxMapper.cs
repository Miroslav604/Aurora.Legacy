namespace Aurora.Dmx.Mapping;

using Aurora.Rig;
using Aurora.Dmx.Model;

/// <summary>
/// DMX mapper for the ADJ Saber Spot running in 5-channel mode
/// (profile ID <c>"spot.rgbl.5ch"</c>).
/// </summary>
/// <remarks>
/// <para><b>Channel layout (5 channels):</b></para>
/// <list type="table">
///   <listheader><term>Offset</term><description>Function</description></listheader>
///   <item><term>0 (CH1)</term><description>Red — <see cref="SpotPayload.R"/></description></item>
///   <item><term>1 (CH2)</term><description>Green — <see cref="SpotPayload.G"/></description></item>
///   <item><term>2 (CH3)</term><description>Blue — <see cref="SpotPayload.B"/></description></item>
///   <item><term>3 (CH4)</term><description>Lime — <see cref="SpotPayload.Lime"/></description></item>
///   <item><term>4 (CH5)</term><description>Master Dimmer — <see cref="FixtureFrame.Dimmer"/></description></item>
/// </list>
/// <para>
/// <b>Note on channel order:</b> The ADJ Saber Spot places the master dimmer on CH5
/// (the last channel), unlike most fixtures that use CH1. Callers that hard-code
/// "dimmer at offset 0" will produce incorrect output for this fixture.
/// </para>
/// <para>
/// <b>No strobe channel:</b> The 5-channel personality does not include a strobe
/// channel. <see cref="FixtureFrame.Strobe"/> is ignored. Strobe effects on this
/// fixture require a different channel personality not used by Aurora.
/// </para>
/// <para>
/// <b>No safety channels:</b> The 5-channel layout has no macro or speed channels;
/// nothing additional needs to be forced.
/// </para>
/// </remarks>
internal sealed class SpotDmxMapper : IDmxMapper
{
    /// <inheritdoc/>
    public string ProfileId => FixtureProfileStore.SpotProfileId;

    /// <summary>
    /// Maps a spot <see cref="FixtureFrame"/> to 5 consecutive DMX channel bytes
    /// starting at <paramref name="fixture"/>.StartAddress.
    /// </summary>
    /// <remarks>
    /// If <paramref name="frame"/>.Payload is null, the dimmer byte is written at
    /// offset 4 and all color channels (offsets 0–3) are zeroed — the fixture goes
    /// dark safely.
    /// If the payload is the wrong type (not <see cref="SpotPayload"/>), no bytes
    /// are written and channels remain at their current value (zero after
    /// <see cref="DmxUniverse.Clear"/>).
    /// </remarks>
    public void Map(FixtureInstance fixture, FixtureFrame frame, DmxUniverse universe)
    {
        if (fixture.ProfileId != ProfileId) return;

        int b = fixture.StartAddress - 1; // convert 1-based DMX address to 0-based array index
        Span<byte> ch = universe.Channels;

        if (frame.Payload is SpotPayload { RawChannels: { Count: 5 } raw })
        {
            // Raw override: all 5 bytes come from the operator verbatim, including the master
            // dimmer at CH5 (last, not first — see this mapper's remarks) — frame.Dimmer is not
            // used. See FixtureIntent.RawChannels.
            for (int i = 0; i < 5; i++) ch[b + i] = raw[i];
            return;
        }

        byte dimmerByte = FloatToByte(frame.Dimmer);

        if (frame.Payload is SpotPayload payload)
        {
            ch[b + 0] = FloatToByte(payload.R);
            ch[b + 1] = FloatToByte(payload.G);
            ch[b + 2] = FloatToByte(payload.B);
            ch[b + 3] = FloatToByte(payload.Lime);
            ch[b + 4] = dimmerByte; // CH5 is master dimmer on the ADJ Saber Spot
        }
        else if (frame.Payload is null)
        {
            // Fixture is dark; zero color channels and write dimmer (which should be 0).
            ch[b + 0] = 0;
            ch[b + 1] = 0;
            ch[b + 2] = 0;
            ch[b + 3] = 0;
            ch[b + 4] = dimmerByte;
        }
        // Wrong payload type: leave channels as-is (zero after Clear). No action needed.
    }

    private static byte FloatToByte(float v) => DmxMapperLibrary.FloatToByte(v);
}
