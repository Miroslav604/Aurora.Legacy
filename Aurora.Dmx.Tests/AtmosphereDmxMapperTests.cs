namespace Aurora.Dmx.Tests;

/// <summary>
/// Unit tests for <see cref="AtmosphereDmxMapper"/>: channel layout (Pump=CH1, Fan=CH2), the
/// 000–004 deadband maps on both channels, the fan's 20% hardware floor, profile guard, null
/// payload, and a high start address.
/// </summary>
/// <remarks>
/// The deadband map is the one piece of byte arithmetic in Aurora that a reader cannot check by
/// eye, so the boundary cases are the point of this set. See <c>Specs.Reference/Dmx/06-Tests.md</c>.
/// </remarks>
public sealed class AtmosphereDmxMapperTests
{
    private static readonly AtmosphereDmxMapper Mapper = new();

    /// <summary>Creates an atmosphere fixture at the given start address (510 in the real rig).</summary>
    private static FixtureInstance HazeFixture(int startAddress = 510) =>
        new() { Id = Guid.NewGuid(), Name = "Haze", ProfileId = FixtureProfileStore.AtmosphereProfileId, Universe = 1, StartAddress = startAddress };

    /// <summary>Wraps a payload in a frame. Dimmer and Strobe are always 0f for this family.</summary>
    private static FixtureFrame Frame(FixtureInstance fixture, float pump, float fan, float dimmer = 0f) =>
        new()
        {
            FixtureId = fixture.Id,
            Dimmer    = dimmer,
            Strobe    = 0f,
            Payload   = new AtmospherePayload { Pump = pump, Fan = fan },
        };

    /// <summary>Maps one intent at start address 1 and returns (CH1, CH2).</summary>
    private static (byte Ch1, byte Ch2) MapAt1(float pump, float fan)
    {
        var fixture  = HazeFixture(1);
        var universe = new DmxUniverse();
        Mapper.Map(fixture, Frame(fixture, pump, fan), universe);
        return (universe.GetChannel(1), universe.GetChannel(2));
    }

    // -------------------------------------------------------------------------
    // Pump — CH1. Has a real off.
    // -------------------------------------------------------------------------

    [Fact]
    public void PumpZero_Ch1IsZero()
    {
        // Pump = 0 is the one value that means "closed" rather than "lowest output".
        MapAt1(0f, 0f).Ch1.Should().Be(0);
    }

    [Fact]
    public void PumpOnePercent_Ch1IsFive()
    {
        // 5 is the first live value — NOT 3, which is what v x 255 would give.
        // A byte of 3 sits inside the 000-004 deadband and produces nothing at all.
        MapAt1(0.01f, 0f).Ch1.Should().Be(5);
    }

    [Fact]
    public void PumpFull_Ch1Is255()
    {
        MapAt1(1f, 0f).Ch1.Should().Be(255);
    }

    [Fact]
    public void PumpNeverLandsInDeadband()
    {
        // Every non-zero pump target must command 0 or >= 5, never 1-4. Values below 1% are the
        // trap: the unclamped formula rounds 0.005f to 4, which the hardware ignores silently.
        for (int i = 0; i <= 10_000; i++)
        {
            float pump = i / 10_000f;
            byte ch1 = MapAt1(pump, 0f).Ch1;

            if (pump <= 0f)
                ch1.Should().Be(0, "pump 0 means closed");
            else
                ch1.Should().BeGreaterThanOrEqualTo(5, $"pump {pump} must not land in the 000-004 deadband (got {ch1})");
        }
    }

    // -------------------------------------------------------------------------
    // Fan — CH2. Has no off.
    // -------------------------------------------------------------------------

    [Fact]
    public void FanZero_Ch2IsZero()
    {
        // 0 on CH2 is the hardware's 20% floor, not a stopped fan. The Z-350's fan has no off.
        MapAt1(0f, 0f).Ch2.Should().Be(0);
    }

    [Fact]
    public void FanTwentyPercent_Ch2IsZero()
    {
        // Identical to Fan = 0f, because the hardware has no lower state to express.
        MapAt1(0f, 0.20f).Ch2.Should().Be(0);
        MapAt1(0f, 0.20f).Ch2.Should().Be(MapAt1(0f, 0f).Ch2);
    }

    [Fact]
    public void FanTwentyOnePercent_Ch2IsFive()
    {
        MapAt1(0f, 0.21f).Ch2.Should().Be(5);
    }

    [Fact]
    public void FanFull_Ch2Is255()
    {
        MapAt1(0f, 1f).Ch2.Should().Be(255);
    }

    [Fact]
    public void FanNeverLandsInDeadband()
    {
        // Same trap as the pump, one step higher: 0.205f rounds to 3 without the floor clamp.
        for (int i = 0; i <= 10_000; i++)
        {
            float fan = i / 10_000f;
            byte ch2 = MapAt1(0f, fan).Ch2;

            if (fan <= 0.20f)
                ch2.Should().Be(0, "at or below the 20% floor there is nothing to command");
            else
                ch2.Should().BeGreaterThanOrEqualTo(5, $"fan {fan} must not land in the 000-004 deadband (got {ch2})");
        }
    }

    // -------------------------------------------------------------------------
    // Channel independence and order
    // -------------------------------------------------------------------------

    [Fact]
    public void PumpAndFanAreIndependent()
    {
        var (ch1, ch2) = MapAt1(0f, 1f);

        ch1.Should().Be(0, "pump closed");
        ch2.Should().Be(255, "fan at maximum");
    }

    [Fact]
    public void ChannelOrder_PumpIsCh1_FanIsCh2()
    {
        // Guards the reversal that existed in Aurora's specs until 2026-09-26. Swapping these
        // commands dispersal with the density value and density with the dispersal value.
        var fixture  = HazeFixture(510);
        var universe = new DmxUniverse();

        Mapper.Map(fixture, Frame(fixture, pump: 1f, fan: 0.21f), universe);

        universe.ReadOnlyChannels[509].Should().Be(255, "CH1 (index 509) is the pump");
        universe.ReadOnlyChannels[510].Should().Be(5, "CH2 (index 510) is the fan");
    }

    // -------------------------------------------------------------------------
    // Guards
    // -------------------------------------------------------------------------

    [Fact]
    public void NullPayload_BothChannelsZero()
    {
        var fixture  = HazeFixture(510);
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = null };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertAllZero(universe);
    }

    [Fact]
    public void WrongProfile_NoWrite()
    {
        var fixture = new FixtureInstance
        {
            Id = Guid.NewGuid(), Name = "Not a fazer",
            ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 510,
        };
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame
        {
            FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f,
            Payload   = new AtmospherePayload { Pump = 1f, Fan = 1f },
        };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertAllZero(universe);
    }

    [Fact]
    public void WrongPayloadType_NoWrite()
    {
        var fixture  = HazeFixture(510);
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame
        {
            FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f,
            Payload   = new SpotPayload { R = 1f, G = 1f, B = 1f, Lime = 1f },
        };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertAllZero(universe);
    }

    [Fact]
    public void DimmerIgnored()
    {
        // Guards routing Dimmer to the pump. The pump drives fluid against a heat exchanger;
        // it is not a dimmer, and a full dimmer must not open it.
        var fixture  = HazeFixture(510);
        var universe = new DmxUniverse();

        Mapper.Map(fixture, Frame(fixture, pump: 0f, fan: 0f, dimmer: 1f), universe);

        universe.GetChannel(510).Should().Be(0, "a full dimmer must not open the pump");
        universe.GetChannel(511).Should().Be(0);
    }

    [Fact]
    public void HighStartAddress_WritesWithinUniverse()
    {
        // 510 + 2 - 1 = 511 <= 512. The real rig address; the last fixture in the universe.
        var fixture  = HazeFixture(510);
        var universe = new DmxUniverse();

        var act = () => Mapper.Map(fixture, Frame(fixture, pump: 1f, fan: 1f), universe);

        act.Should().NotThrow();
        universe.GetChannel(510).Should().Be(255);
        universe.GetChannel(511).Should().Be(255);
        universe.GetChannel(512).Should().Be(0, "nothing may be written past the fixture's 2 channels");
        universe.GetChannel(509).Should().Be(0, "nothing may be written before the start address");
    }

    [Fact]
    public void OutOfRangeValues_Clamped()
    {
        var (ch1, ch2) = MapAt1(1.5f, -1f);

        ch1.Should().Be(255, "pump clamps to 1.0");
        ch2.Should().Be(0, "fan clamps to 0, which is the 20% hardware floor");
    }

    [Fact]
    public void OnlyTwoChannelsWritten()
    {
        var fixture  = HazeFixture(510);
        var universe = new DmxUniverse();

        Mapper.Map(fixture, Frame(fixture, pump: 0.5f, fan: 0.5f), universe);

        UniverseAssert.AssertOnlyFixtureWritten(
            universe, startAddress: 510, channelCount: 2,
            expectedBytes: [universe.GetChannel(510), universe.GetChannel(511)]);
    }

    [Fact]
    public void RepeatedMap_IsIdentical()
    {
        // The mapper holds no state: the same payload maps to the same bytes forever. This is the
        // test that fails if rate limiting or smoothing is ever introduced at the DMX layer —
        // both were designed on 2026-09-26 and deliberately dropped.
        var fixture = HazeFixture(510);
        var frame   = Frame(fixture, pump: 0.07f, fan: 0.6f);

        var first = new DmxUniverse();
        Mapper.Map(fixture, frame, first);
        byte ch1 = first.GetChannel(510), ch2 = first.GetChannel(511);

        for (int i = 0; i < 50; i++)
        {
            var next = new DmxUniverse();
            Mapper.Map(fixture, frame, next);
            next.GetChannel(510).Should().Be(ch1);
            next.GetChannel(511).Should().Be(ch2);
        }
    }
}
