namespace Aurora.Dmx.Tests;

/// <summary>
/// Unit tests for <see cref="PixelBarDmxMapper"/>: master/strobe offsets, the 8 × 6 pixel layout,
/// strobe encoding, raw override, profile guard, null and wrong payloads.
/// </summary>
public sealed class PixelBarDmxMapperTests
{
    private static readonly PixelBarDmxMapper Mapper = new();

    private static FixtureInstance Bar(int startAddress = 1) =>
        new() { Id = Guid.NewGuid(), Name = "Pixel Bar", ProfileId = FixtureProfileStore.PixelBarProfileId, Universe = 1, StartAddress = startAddress };

    private static byte F(float v) => (byte)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);

    private static FixtureFrame Frame(FixtureInstance f, PixelBarPayload? payload, float dimmer = 0f, float strobe = 0f) =>
        new() { FixtureId = f.Id, Dimmer = dimmer, Strobe = strobe, Payload = payload };

    private static PixelBarPayload Pixels(Func<int, PixelBarPixel> make) =>
        new() { Pixels = Enumerable.Range(0, 8).Select(make).ToArray() };

    [Fact]
    public void MasterDimmer_IsCh1()
    {
        var f = Bar(); var u = new DmxUniverse();
        Mapper.Map(f, Frame(f, new PixelBarPayload(), dimmer: 0.5f), u);
        UniverseAssert.AssertChannel(u, 1, F(0.5f));
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(1f, 255)]
    public void Strobe_OffAndFull(float strobe, byte expected)
    {
        var f = Bar(); var u = new DmxUniverse();
        Mapper.Map(f, Frame(f, new PixelBarPayload(), strobe: strobe), u);
        UniverseAssert.AssertChannel(u, 2, expected);
    }

    [Fact]
    public void Strobe_AnyRunningValue_StaysInTheDocumented5To255()
    {
        for (float s = 0.0001f; s <= 1f; s += 0.01f)
        {
            PixelBarDmxMapper.StrobeToByte(s).Should().BeInRange((byte)5, (byte)255, $"strobe {s}");
        }
        PixelBarDmxMapper.StrobeToByte(-1f).Should().Be(0);
        PixelBarDmxMapper.StrobeToByte(7f).Should().Be(255);
    }

    [Fact]
    public void Pixel1_StartsAtCh3_InRGBWAUvOrder()
    {
        var f = Bar(); var u = new DmxUniverse();
        var payload = Pixels(p => p == 0 ? new PixelBarPixel(0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f) : default);

        Mapper.Map(f, Frame(f, payload), u);

        UniverseAssert.AssertRange(u, 3, [F(0.1f), F(0.2f), F(0.3f), F(0.4f), F(0.5f), F(0.6f)]);
    }

    [Fact]
    public void Pixel8_EndsAtCh50()
    {
        var f = Bar(); var u = new DmxUniverse();
        var payload = Pixels(p => p == 7 ? new PixelBarPixel(1f, 0f, 0f, 0f, 0f, 1f) : default);

        Mapper.Map(f, Frame(f, payload), u);

        UniverseAssert.AssertChannel(u, 45, 255);   // pixel 8 red
        UniverseAssert.AssertChannel(u, 50, 255);   // pixel 8 UV
        UniverseAssert.AssertChannel(u, 46, 0);
    }

    [Fact]
    public void EveryPixel_LandsOnItsDocumentedChannels()
    {
        // Red = 3 + 6*(p-1) for 1-based pixel p; +1 G, +2 B, +3 W, +4 A, +5 UV (extraction, section 1).
        for (int p = 0; p < 8; p++)
        {
            var f = Bar(); var u = new DmxUniverse();
            Mapper.Map(f, Frame(f, Pixels(i => i == p ? new PixelBarPixel(1f, 0.9f, 0.8f, 0.7f, 0.6f, 0.5f) : default)), u);

            int red = 3 + 6 * p;
            UniverseAssert.AssertRange(u, red, [F(1f), F(0.9f), F(0.8f), F(0.7f), F(0.6f), F(0.5f)]);
        }
    }

    [Fact]
    public void UvIsIndependentPerPixel()
    {
        var f = Bar(); var u = new DmxUniverse();
        Mapper.Map(f, Frame(f, Pixels(p => new PixelBarPixel(0, 0, 0, 0, 0, p / 7f))), u);

        for (int p = 0; p < 8; p++)
            UniverseAssert.AssertChannel(u, 8 + 6 * p, F(p / 7f));
    }

    [Fact]
    public void StartAddress_OffsetsEverything_AndNothingOutsideTheFixtureIsWritten()
    {
        var f = Bar(300); var u = new DmxUniverse();
        var payload = Pixels(_ => new PixelBarPixel(1f, 1f, 1f, 1f, 1f, 1f));

        Mapper.Map(f, Frame(f, payload, dimmer: 1f, strobe: 1f), u);

        UniverseAssert.AssertOnlyFixtureWritten(u, 300, 50, Enumerable.Repeat((byte)255, 50).ToArray());
    }

    [Fact]
    public void ColourBytes_AreNotThresholdCompensated()
    {
        // The LM80 raises low colour bytes under a low master; the LW2418 documents no such threshold.
        var f = Bar(); var u = new DmxUniverse();
        Mapper.Map(f, Frame(f, Pixels(_ => new PixelBarPixel(0.01f, 0, 0, 0, 0, 0)), dimmer: 0.2f), u);
        UniverseAssert.AssertChannel(u, 3, F(0.01f));
    }

    [Fact]
    public void RawChannels_AreCopiedVerbatim_IgnoringFrameDimmerAndStrobe()
    {
        var f = Bar(100); var u = new DmxUniverse();
        byte[] raw = Enumerable.Range(0, 50).Select(i => (byte)(200 - i)).ToArray();

        Mapper.Map(f, Frame(f, new PixelBarPayload { RawChannels = raw }, dimmer: 1f, strobe: 1f), u);

        UniverseAssert.AssertBytes(u, 100, raw);
    }

    [Fact]
    public void RawChannels_WrongCount_FallsThroughToTheSemanticPath()
    {
        var f = Bar(); var u = new DmxUniverse();
        Mapper.Map(f, Frame(f, new PixelBarPayload { RawChannels = new byte[49] }, dimmer: 1f), u);
        UniverseAssert.AssertChannel(u, 1, 255);
    }

    [Fact]
    public void NullPayload_WritesMasterAndStrobe_AndZeroesPixels()
    {
        var f = Bar(); var u = new DmxUniverse();
        Mapper.Map(f, Frame(f, null, dimmer: 0.5f, strobe: 0f), u);

        UniverseAssert.AssertChannel(u, 1, F(0.5f));
        UniverseAssert.AssertRange(u, 3, new byte[48]);
    }

    [Fact]
    public void WrongProfile_WritesNothing()
    {
        var f = new FixtureInstance { Id = Guid.NewGuid(), Name = "X", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 1 };
        var u = new DmxUniverse();
        Mapper.Map(f, Frame(f, new PixelBarPayload(), dimmer: 1f), u);
        UniverseAssert.AssertAllZero(u);
    }

    [Fact]
    public void WrongPayloadType_WritesNothing()
    {
        var f = Bar(); var u = new DmxUniverse();
        Mapper.Map(f, new FixtureFrame { FixtureId = f.Id, Dimmer = 1f, Payload = new WashPayload { R = 1f } }, u);
        UniverseAssert.AssertAllZero(u);
    }
}
