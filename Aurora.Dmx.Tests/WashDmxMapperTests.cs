namespace Aurora.Dmx.Tests;

/// <summary>
/// Unit tests for <see cref="WashDmxMapper"/>: channel layout, dimmer, strobe,
/// safety channels, profile guard, null payload, clamping, and non-unity start address.
/// Float-to-byte: <c>(byte)MathF.Round(v * 255f)</c> — so 0.5 → round(127.5) = 128.
/// </summary>
public sealed class WashDmxMapperTests
{
    private static readonly WashDmxMapper Mapper = new();

    /// <summary>Creates a wash fixture at the given start address.</summary>
    private static FixtureInstance WashFixture(int startAddress = 1) =>
        new() { Id = Guid.NewGuid(), Name = "WL", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = startAddress };

    /// <summary>Converts float to byte using the same formula the mapper uses.</summary>
    private static byte F(float v) => (byte)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);

    // -------------------------------------------------------------------------
    // AllChannels_CorrectOffsets
    // -------------------------------------------------------------------------

    [Fact]
    public void AllChannels_CorrectOffsets()
    {
        // Full set of values: verify each of the 10 channels at address 1.
        // Offset 0=Dimmer, 1=R, 2=G, 3=B, 4=Lime, 5=Amber, 6=UV, 7=Strobe, 8=0, 9=0
        var fixture = WashFixture(1);
        var universe = new DmxUniverse();
        var payload  = new WashPayload { R = 1f, G = 0.5f, B = 0.25f, Lime = 0.1f, Amber = 0.8f, UV = 0.6f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0.5f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 1,  F(1f));     // Dimmer
        UniverseAssert.AssertChannel(universe, 2,  F(1f));     // R
        UniverseAssert.AssertChannel(universe, 3,  F(0.5f));   // G
        UniverseAssert.AssertChannel(universe, 4,  F(0.25f));  // B
        UniverseAssert.AssertChannel(universe, 5,  F(0.1f));   // Lime
        UniverseAssert.AssertChannel(universe, 6,  F(0.8f));   // Amber
        UniverseAssert.AssertChannel(universe, 7,  F(0.6f));   // UV
        UniverseAssert.AssertChannel(universe, 8,  F(0.5f));   // Strobe
        UniverseAssert.AssertChannel(universe, 9,  0);         // Safety CH9
        UniverseAssert.AssertChannel(universe, 10, 0);         // Safety CH10
    }

    // -------------------------------------------------------------------------
    // DimmerAtHalf_Offset0Is128
    // -------------------------------------------------------------------------

    [Fact]
    public void DimmerAtHalf_Offset0Is128()
    {
        // Dimmer=0.5 → round(0.5 × 255) = round(127.5) = 128 (round-half-to-even).
        var fixture  = WashFixture();
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0.5f, Strobe = 0f, Payload = null };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 1, 128);
    }

    // -------------------------------------------------------------------------
    // Strobe_WritesToOffset7
    // -------------------------------------------------------------------------

    [Fact]
    public void Strobe_WritesToOffset7()
    {
        // Strobe=1.0 → CH8 = 255.
        var fixture  = WashFixture();
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 1f, Payload = null };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 8, 255);
    }

    // -------------------------------------------------------------------------
    // SafetyChannels_AlwaysZero
    // -------------------------------------------------------------------------

    [Fact]
    public void SafetyChannels_AlwaysZero()
    {
        // CH9 and CH10 must always be zero regardless of payload contents.
        var fixture  = WashFixture();
        var universe = new DmxUniverse();
        var payload  = new WashPayload { R = 1f, G = 1f, B = 1f, Lime = 1f, Amber = 1f, UV = 1f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 1f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 9,  0);
        UniverseAssert.AssertChannel(universe, 10, 0);
    }

    // -------------------------------------------------------------------------
    // WrongProfile_NoWrite
    // -------------------------------------------------------------------------

    [Fact]
    public void WrongProfile_NoWrite()
    {
        // A fixture with the wrong profile ID must not write any bytes.
        var fixture = new FixtureInstance
        {
            Id           = Guid.NewGuid(),
            Name         = "X",
            ProfileId    = "wrong.profile",
            Universe     = 1,
            StartAddress = 1,
        };
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 1f, Payload = new WashPayload { R = 1f } };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertAllZero(universe);
    }

    // -------------------------------------------------------------------------
    // NullPayload_DimmerWritten_ColorsZero
    // -------------------------------------------------------------------------

    [Fact]
    public void NullPayload_DimmerWritten_ColorsZero()
    {
        // Null payload: dimmer at offset 0, all color/strobe channels zero.
        var fixture  = WashFixture();
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0.5f, Strobe = 0f, Payload = null };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 1, 128); // dimmer
        for (int ch = 2; ch <= 10; ch++)
            UniverseAssert.AssertChannel(universe, ch, 0);
    }

    // -------------------------------------------------------------------------
    // OutOfRangeFloat_Clamped
    // -------------------------------------------------------------------------

    [Fact]
    public void OutOfRangeFloat_Clamped()
    {
        // R=2.0 → clamped to 1.0 → 255; a negative value for a second fixture → 0.
        var fixture  = WashFixture();
        var universe = new DmxUniverse();

        // Over 1.0
        var payloadHigh = new WashPayload { R = 2f };
        var frameHigh   = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payloadHigh };
        Mapper.Map(fixture, frameHigh, universe);
        UniverseAssert.AssertChannel(universe, 2, 255);

        universe.Clear();

        // Under 0.0
        var payloadLow = new WashPayload { R = -0.5f };
        var frameLow   = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payloadLow };
        Mapper.Map(fixture, frameLow, universe);
        UniverseAssert.AssertChannel(universe, 2, 0);
    }

    // -------------------------------------------------------------------------
    // NonZeroStartAddress
    // -------------------------------------------------------------------------

    [Fact]
    public void NonZeroStartAddress()
    {
        // StartAddress=60 (real R2 address) → bytes land at CH60, not CH1.
        const int start  = 60;
        var fixture      = WashFixture(start);
        var universe     = new DmxUniverse();
        var payload      = new WashPayload { R = 1f };
        var frame        = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        // Expected bytes: dimmer=255, R=255, G=0, B=0, Lime=0, Amber=0, UV=0, Strobe=0, safety=0, safety=0
        byte[] expected = [255, 255, 0, 0, 0, 0, 0, 0, 0, 0];
        UniverseAssert.AssertOnlyFixtureWritten(universe, start, 10, expected);
    }
}
