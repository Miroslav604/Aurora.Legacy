namespace Aurora.Dmx.Mapping;

using Aurora.Rig;
using Aurora.Dmx.Model;

/// <summary>
/// DMX mapper for the Betopper LW2418 pixel bar running in 50-channel mode
/// (profile ID <c>"pixelbar.rgbwauv.50ch"</c>).
/// </summary>
/// <remarks>
/// <para><b>Channel layout (50 channels):</b></para>
/// <list type="table">
///   <listheader><term>Offset</term><description>Function</description></listheader>
///   <item><term>0 (CH1)</term><description>Master dimmer — <see cref="FixtureFrame.Dimmer"/></description></item>
///   <item><term>1 (CH2)</term><description>Strobe — <see cref="FixtureFrame.Strobe"/>, 0 = off, 5–255 slow to fast</description></item>
///   <item><term>2 + 6p … 7 + 6p (CH3–CH50)</term><description>Pixel p (0–7, left to right): R, G, B, White, Amber, UV</description></item>
/// </list>
/// <para>
/// <b>Strobe.</b> The manual documents CH2 as 005–255 "slow to fast" and says nothing about
/// 000–004. The mapper treats 0 as off and maps any strobe above 0 into 5–255, so a running strobe
/// can never land in the undocumented gap. Whether 0 is a true strobe-off is a commissioning
/// check (see the fixture extraction, section 4).
/// </para>
/// <para>
/// <b>No activation-threshold compensation.</b> Unlike the LM80 Spider, the LW2418 manual
/// documents no PWM activation threshold, so colour bytes are written as they are.
/// </para>
/// </remarks>
internal sealed class PixelBarDmxMapper : IDmxMapper
{
    private const int ChannelCount = 50;
    private const int FirstPixelOffset = 2;
    private const int ChannelsPerPixel = 6;

    /// <inheritdoc/>
    public string ProfileId => FixtureProfileStore.PixelBarProfileId;

    /// <summary>Maps a pixel-bar <see cref="FixtureFrame"/> to 50 consecutive DMX channel bytes.</summary>
    /// <remarks>
    /// A null payload writes the master dimmer and strobe and zeroes every pixel — the fixture goes
    /// dark safely. A wrong payload type writes nothing.
    /// </remarks>
    public void Map(FixtureInstance fixture, FixtureFrame frame, DmxUniverse universe)
    {
        if (fixture.ProfileId != ProfileId) return;

        int b = fixture.StartAddress - 1; // 1-based DMX address → 0-based array index
        Span<byte> ch = universe.Channels;

        if (frame.Payload is PixelBarPayload { RawChannels: { Count: ChannelCount } raw })
        {
            // Raw override: all 50 bytes come from the operator verbatim, including master and
            // strobe — frame.Dimmer/Strobe are not used. See FixtureIntent.RawChannels.
            for (int i = 0; i < ChannelCount; i++) ch[b + i] = raw[i];
            return;
        }

        if (frame.Payload is not (PixelBarPayload or null)) return;

        ch[b + 0] = FloatToByte(frame.Dimmer);
        ch[b + 1] = StrobeToByte(frame.Strobe);

        if (frame.Payload is not PixelBarPayload payload) return; // null payload: pixels stay zero

        int count = Math.Min(payload.Pixels.Count, PixelBarPayload.PixelCount);
        for (int p = 0; p < count; p++)
        {
            var px = payload.Pixels[p];
            int o  = b + FirstPixelOffset + p * ChannelsPerPixel;
            ch[o + 0] = FloatToByte(px.R);
            ch[o + 1] = FloatToByte(px.G);
            ch[o + 2] = FloatToByte(px.B);
            ch[o + 3] = FloatToByte(px.White);
            ch[o + 4] = FloatToByte(px.Amber);
            ch[o + 5] = FloatToByte(px.UV);
        }
    }

    /// <summary>0 → 0 (off); any strobe above 0 → 5…255.</summary>
    internal static byte StrobeToByte(float strobe)
    {
        if (strobe <= 0f) return 0;
        return (byte)Math.Min(255, 5 + (int)Math.Round(Math.Min(strobe, 1f) * 250f));
    }

    private static byte FloatToByte(float v) => DmxMapperLibrary.FloatToByte(v);
}
