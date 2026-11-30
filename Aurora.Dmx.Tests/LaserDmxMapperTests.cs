namespace Aurora.Dmx.Tests;

/// <summary>
/// Unit tests for <see cref="LaserDmxMapper"/>: verbatim 34-byte passthrough, boundary bytes,
/// null payload, wrong channel count, profile guard, and dimmer-independence.
/// </summary>
public sealed class LaserDmxMapperTests
{
    private static readonly LaserDmxMapper Mapper = new();

    /// <summary>Creates a laser fixture at the given start address.</summary>
    private static FixtureInstance LaserFixture(int startAddress = 1) =>
        new() { Id = Guid.NewGuid(), Name = "Laser F", ProfileId = FixtureProfileStore.LaserProfileId, Universe = 1, StartAddress = startAddress };

    /// <summary>Creates a LaserPayload with the given bytes.</summary>
    private static LaserPayload Payload(IEnumerable<byte> bytes) =>
        new() { Channels = bytes.ToList().AsReadOnly() };

    /// <summary>Creates a valid 34-byte payload filled with a repeating pattern.</summary>
    private static LaserPayload Valid34(byte fill = 0x55) =>
        Payload(Enumerable.Repeat(fill, 34));

    // -------------------------------------------------------------------------
    // Exactly34Bytes_WrittenVerbatim
    // -------------------------------------------------------------------------

    [Fact]
    public void Exactly34Bytes_WrittenVerbatim()
    {
        // A valid 34-byte payload must be copied verbatim to the fixture's channel range.
        var fixture  = LaserFixture(1);
        var universe = new DmxUniverse();
        var bytes    = Enumerable.Range(0, 34).Select(i => (byte)i).ToArray();
        var payload  = Payload(bytes);
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertOnlyFixtureWritten(universe, 1, 34, bytes);
    }

    // -------------------------------------------------------------------------
    // FirstByte_MapsToOffset0
    // -------------------------------------------------------------------------

    [Fact]
    public void FirstByte_MapsToOffset0()
    {
        // Channels[0] = 0xAB → universe at start-1 offset = 0xAB.
        var fixture  = LaserFixture(1);
        var universe = new DmxUniverse();
        var bytes    = new byte[34];
        bytes[0]     = 0xAB;
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = Payload(bytes) };

        Mapper.Map(fixture, frame, universe);

        universe.GetChannel(1).Should().Be(0xAB, "Channels[0] maps to the fixture's first DMX channel");
    }

    // -------------------------------------------------------------------------
    // LastByte_MapsToOffset33
    // -------------------------------------------------------------------------

    [Fact]
    public void LastByte_MapsToOffset33()
    {
        // Channels[33] = 0xCD → universe at start + 32 (1-based: CH34) = 0xCD.
        var fixture  = LaserFixture(1);
        var universe = new DmxUniverse();
        var bytes    = new byte[34];
        bytes[33]    = 0xCD;
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = Payload(bytes) };

        Mapper.Map(fixture, frame, universe);

        universe.GetChannel(34).Should().Be(0xCD, "Channels[33] maps to the fixture's 34th DMX channel");
    }

    // -------------------------------------------------------------------------
    // NullPayload_AllChannelsZero
    // -------------------------------------------------------------------------

    [Fact]
    public void NullPayload_AllChannelsZero()
    {
        // Null payload → all 34 channels remain 0 (universe was already cleared).
        var fixture  = LaserFixture(1);
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = null };

        Mapper.Map(fixture, frame, universe);

        for (int ch = 1; ch <= 34; ch++)
            universe.GetChannel(ch).Should().Be(0, $"CH{ch} must be 0 for null payload");
    }

    // -------------------------------------------------------------------------
    // WrongCount_Fewer_AllChannelsZero
    // -------------------------------------------------------------------------

    [Fact]
    public void WrongCount_Fewer_AllChannelsZero()
    {
        // 33-byte payload → wrong count; no bytes written; channels stay 0.
        var fixture  = LaserFixture(1);
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame
        {
            FixtureId = fixture.Id,
            Dimmer    = 0f,
            Strobe    = 0f,
            Payload   = Payload(Enumerable.Repeat((byte)0xFF, 33)),
        };

        Mapper.Map(fixture, frame, universe);

        for (int ch = 1; ch <= 34; ch++)
            universe.GetChannel(ch).Should().Be(0, $"CH{ch} must be 0 when payload has wrong count (33)");
    }

    // -------------------------------------------------------------------------
    // WrongCount_More_AllChannelsZero
    // -------------------------------------------------------------------------

    [Fact]
    public void WrongCount_More_AllChannelsZero()
    {
        // 35-byte payload → wrong count; no bytes written; channels stay 0.
        var fixture  = LaserFixture(1);
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame
        {
            FixtureId = fixture.Id,
            Dimmer    = 0f,
            Strobe    = 0f,
            Payload   = Payload(Enumerable.Repeat((byte)0xFF, 35)),
        };

        Mapper.Map(fixture, frame, universe);

        for (int ch = 1; ch <= 34; ch++)
            universe.GetChannel(ch).Should().Be(0, $"CH{ch} must be 0 when payload has wrong count (35)");
    }

    // -------------------------------------------------------------------------
    // WrongProfile_NoWrite
    // -------------------------------------------------------------------------

    [Fact]
    public void WrongProfile_NoWrite()
    {
        var fixture = new FixtureInstance
        {
            Id           = Guid.NewGuid(),
            Name         = "X",
            ProfileId    = "wrong.profile",
            Universe     = 1,
            StartAddress = 1,
        };
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = Valid34() };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertAllZero(universe);
    }

    // -------------------------------------------------------------------------
    // DimmerIgnored_ZeroDimmer
    // -------------------------------------------------------------------------

    [Fact]
    public void DimmerIgnored_ZeroDimmer()
    {
        // Dimmer=0.0 with a valid 34-byte payload → bytes must be written verbatim; dimmer is ignored.
        var fixture  = LaserFixture(1);
        var universe = new DmxUniverse();
        var bytes    = Enumerable.Range(1, 34).Select(i => (byte)i).ToArray();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = Payload(bytes) };

        Mapper.Map(fixture, frame, universe);

        for (int i = 0; i < 34; i++)
            universe.GetChannel(i + 1).Should().Be(bytes[i], $"Dimmer=0 must not suppress laser CH{i + 1}");
    }

    // -------------------------------------------------------------------------
    // DimmerIgnored_FullDimmer
    // -------------------------------------------------------------------------

    [Fact]
    public void DimmerIgnored_FullDimmer()
    {
        // Dimmer=1.0 with a valid payload → bytes still match payload exactly (no dimmer scaling).
        var fixture  = LaserFixture(1);
        var universe = new DmxUniverse();
        var bytes    = Enumerable.Range(1, 34).Select(i => (byte)i).ToArray();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = Payload(bytes) };

        Mapper.Map(fixture, frame, universe);

        for (int i = 0; i < 34; i++)
            universe.GetChannel(i + 1).Should().Be(bytes[i], $"Dimmer=1 must not modify laser CH{i + 1}");
    }

    // -------------------------------------------------------------------------
    // NonZeroStartAddress
    // -------------------------------------------------------------------------

    [Fact]
    public void NonZeroStartAddress()
    {
        // StartAddress=35 → bytes land at CH35–68.
        const int start = 35;
        var fixture     = LaserFixture(start);
        var universe    = new DmxUniverse();
        var bytes       = Enumerable.Range(0, 34).Select(i => (byte)(i + 10)).ToArray();
        var frame       = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = Payload(bytes) };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertOnlyFixtureWritten(universe, start, 34, bytes);
    }
}
