namespace Aurora.Dmx.Tests;

/// <summary>
/// Unit tests for <see cref="SpotDmxMapper"/>: channel layout (R=0, G=1, B=2, Lime=3, Master=4),
/// profile guard, null payload, and non-unity start address.
/// </summary>
public sealed class SpotDmxMapperTests
{
    private static readonly SpotDmxMapper Mapper = new();

    /// <summary>Creates a spot fixture at the given start address.</summary>
    private static FixtureInstance SpotFixture(int startAddress = 1) =>
        new() { Id = Guid.NewGuid(), Name = "Spot", ProfileId = FixtureProfileStore.SpotProfileId, Universe = 1, StartAddress = startAddress };

    /// <summary>Converts float to byte using the same formula the mapper uses.</summary>
    private static byte F(float v) => (byte)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);

    // -------------------------------------------------------------------------
    // AllChannels_CorrectOffsets
    // -------------------------------------------------------------------------

    [Fact]
    public void AllChannels_CorrectOffsets()
    {
        // R=offset0, G=1, B=2, Lime=3, Master=4 (CH1–5).
        var fixture  = SpotFixture(1);
        var universe = new DmxUniverse();
        var payload  = new SpotPayload { R = 0.8f, G = 0.6f, B = 0.4f, Lime = 0.2f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 1, F(0.8f)); // R
        UniverseAssert.AssertChannel(universe, 2, F(0.6f)); // G
        UniverseAssert.AssertChannel(universe, 3, F(0.4f)); // B
        UniverseAssert.AssertChannel(universe, 4, F(0.2f)); // Lime
        UniverseAssert.AssertChannel(universe, 5, F(1f));   // Master
    }

    // -------------------------------------------------------------------------
    // MasterIsOffset4
    // -------------------------------------------------------------------------

    [Fact]
    public void MasterIsOffset4()
    {
        // Dimmer=1.0 → CH5 (offset 4) = 255.
        var fixture  = SpotFixture();
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = null };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 5, 255);
    }

    // -------------------------------------------------------------------------
    // MasterNotOffset0
    // -------------------------------------------------------------------------

    [Fact]
    public void MasterNotOffset0()
    {
        // When only Dimmer=1.0 and all colors are 0, CH1 must not be 255.
        var fixture  = SpotFixture();
        var universe = new DmxUniverse();
        var payload  = new SpotPayload { R = 0f, G = 0f, B = 0f, Lime = 0f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 1, 0);   // R at offset 0 must be 0
        UniverseAssert.AssertChannel(universe, 5, 255); // Master at offset 4 = 255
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
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = new SpotPayload { R = 1f } };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertAllZero(universe);
    }

    // -------------------------------------------------------------------------
    // NullPayload_DimmerWritten_ColorsZero
    // -------------------------------------------------------------------------

    [Fact]
    public void NullPayload_DimmerWritten_ColorsZero()
    {
        // Null payload: master dimmer at offset 4, all color channels zero.
        var fixture  = SpotFixture();
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0.5f, Strobe = 0f, Payload = null };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 5, 128); // master
        UniverseAssert.AssertChannel(universe, 1, 0);   // R
        UniverseAssert.AssertChannel(universe, 2, 0);   // G
        UniverseAssert.AssertChannel(universe, 3, 0);   // B
        UniverseAssert.AssertChannel(universe, 4, 0);   // Lime
    }

    // -------------------------------------------------------------------------
    // NonZeroStartAddress
    // -------------------------------------------------------------------------

    [Fact]
    public void NonZeroStartAddress()
    {
        // StartAddress=70 (real Spot address) → bytes land at CH70–74.
        const int start = 70;
        var fixture     = SpotFixture(start);
        var universe    = new DmxUniverse();
        var payload     = new SpotPayload { R = 1f, G = 0f, B = 0f, Lime = 0f };
        var frame       = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        // R=255 at offset 0, G=0, B=0, Lime=0, Master=255 at offset 4
        byte[] expected = [255, 0, 0, 0, 255];
        UniverseAssert.AssertOnlyFixtureWritten(universe, start, 5, expected);
    }
}
