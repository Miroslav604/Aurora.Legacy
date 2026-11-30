namespace Aurora.Dmx.Tests;

/// <summary>
/// Unit tests for <see cref="SpiderDmxMapper"/>: tilt encoding, master dimmer, strobe encoding,
/// lens offset layout, hardware threshold compensation, profile guard, and null payload.
/// </summary>
public sealed class SpiderDmxMapperTests
{
    private static readonly SpiderDmxMapper Mapper = new();

    /// <summary>Creates a spider fixture at the given start address.</summary>
    private static FixtureInstance SpiderFixture(int startAddress = 1) =>
        new() { Id = Guid.NewGuid(), Name = "Spider L", ProfileId = FixtureProfileStore.SpiderProfileId, Universe = 1, StartAddress = startAddress };

    /// <summary>Float-to-byte conversion used by mappers.</summary>
    private static byte F(float v) => (byte)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);

    /// <summary>Tilt encoding: normalized = (tilt + 1) * 0.5; byte = round(normalized * 255).</summary>
    private static byte Tilt(float t) => (byte)MathF.Round(((Math.Clamp(t, -1f, 1f) + 1f) * 0.5f) * 255f);

    // -------------------------------------------------------------------------
    // Tilt encoding
    // -------------------------------------------------------------------------

    [Fact]
    public void TiltA_Center_IsDmxMidpoint()
    {
        // TiltA=0.0 → (0+1)*0.5 = 0.5 → round(0.5 * 255) = 128.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload { TiltA = 0f, TiltB = 0f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 1, 128);
    }

    [Fact]
    public void TiltA_Max_IsDmxMax()
    {
        // TiltA=1.0 → (1+1)*0.5 = 1.0 → round(255) = 255.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload { TiltA = 1f, TiltB = 0f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 1, 255);
    }

    [Fact]
    public void TiltA_Min_IsDmxZero()
    {
        // TiltA=-1.0 → (-1+1)*0.5 = 0.0 → round(0) = 0.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload { TiltA = -1f, TiltB = 0f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 1, 0);
    }

    [Fact]
    public void TiltB_Center_IsDmxMidpoint()
    {
        // TiltB=0.0 → CH2 = 128.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload { TiltA = 0f, TiltB = 0f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 2, 128);
    }

    // -------------------------------------------------------------------------
    // Master dimmer
    // -------------------------------------------------------------------------

    [Fact]
    public void Master_WritesToOffset2()
    {
        // Dimmer=1.0 → CH3 (offset 2) = 255.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload { TiltA = 0f, TiltB = 0f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 3, 255);
    }

    // -------------------------------------------------------------------------
    // Strobe encoding
    // -------------------------------------------------------------------------

    [Fact]
    public void Strobe_Zero_Offset3IsZero()
    {
        // Strobe=0.0 → CH4 = 0 (open, no strobe).
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload { TiltA = 0f, TiltB = 0f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 4, 0);
    }

    [Fact]
    public void Strobe_Full_Offset3Is131()
    {
        // Strobe=1.0 → 8 + round(1.0 * 123) = 8 + 123 = 131.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload { TiltA = 0f, TiltB = 0f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 1f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 4, 131);
    }

    [Fact]
    public void Strobe_Half_Offset3InRange()
    {
        // Strobe=0.5 → should be in the strobe range [8, 131].
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload { TiltA = 0f, TiltB = 0f };
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0.5f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        var ch4 = universe.GetChannel(4);
        ch4.Should().BeInRange(8, 131, "half strobe must be in the strobe range 8–131");
    }

    // -------------------------------------------------------------------------
    // Lens offsets
    // -------------------------------------------------------------------------

    [Fact]
    public void LensA1_CorrectOffset()
    {
        // A1.R=1.0 → CH5 (offset 4) = 255.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload
        {
            TiltA  = 0f, TiltB = 0f,
            Lenses = new SpiderLenses { A1 = new SpiderLensValue(R: 1f, G: 0f, B: 0f, White: 0f) },
        };
        var frame = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 5, 255);
    }

    [Fact]
    public void LensA4_CorrectOffset()
    {
        // A4.White=1.0 → CH20 (offset 19) = 255.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload
        {
            TiltA  = 0f, TiltB = 0f,
            Lenses = new SpiderLenses { A4 = new SpiderLensValue(R: 0f, G: 0f, B: 0f, White: 1f) },
        };
        var frame = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 20, 255);
    }

    [Fact]
    public void LensB1_CorrectOffset()
    {
        // B1.R=1.0 → CH21 (offset 20) = 255.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload
        {
            TiltA  = 0f, TiltB = 0f,
            Lenses = new SpiderLenses { B1 = new SpiderLensValue(R: 1f, G: 0f, B: 0f, White: 0f) },
        };
        var frame = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 21, 255);
    }

    [Fact]
    public void LensB4_CorrectOffset()
    {
        // B4.White=1.0 → CH36 (offset 35) = 255.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload
        {
            TiltA  = 0f, TiltB = 0f,
            Lenses = new SpiderLenses { B4 = new SpiderLensValue(R: 0f, G: 0f, B: 0f, White: 1f) },
        };
        var frame = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 36, 255);
    }

    // -------------------------------------------------------------------------
    // Threshold compensation
    // -------------------------------------------------------------------------

    [Fact]
    public void ThresholdCompensation_LowMaster()
    {
        // masterByte = round(0.05 * 255) = round(12.75) = 13
        // colorByte  = round(0.01 * 255) = round(2.55)  = 3
        // 13 * 3 = 39 < 256 → lift to ceil(256/13) = ceil(19.69) = 20
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload
        {
            TiltA  = 0f, TiltB = 0f,
            Lenses = new SpiderLenses { A1 = new SpiderLensValue(R: 0.01f, G: 0f, B: 0f, White: 0f) },
        };
        var frame = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0.05f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        // A1.R is at CH5 (offset 4). Lifted value = ceil(256/13) = 20.
        UniverseAssert.AssertChannel(universe, 5, 20);
    }

    [Fact]
    public void ThresholdCompensation_ZeroColor_NoLift()
    {
        // Zero color channel → no lift; byte stays 0.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload
        {
            TiltA  = 0f, TiltB = 0f,
            Lenses = new SpiderLenses { A1 = new SpiderLensValue(R: 0f, G: 0f, B: 0f, White: 0f) },
        };
        var frame = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0.05f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 5, 0);
    }

    [Fact]
    public void ThresholdCompensation_FullMaster_NoLift()
    {
        // Dimmer=1.0 → masterByte=255; A1.R=0.5 → colorByte=128; 255*128=32640 ≥ 256 → no lift.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var payload  = new SpiderPayload
        {
            TiltA  = 0f, TiltB = 0f,
            Lenses = new SpiderLenses { A1 = new SpiderLensValue(R: 0.5f, G: 0f, B: 0f, White: 0f) },
        };
        var frame = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = payload };

        Mapper.Map(fixture, frame, universe);

        // No lift: colorByte = round(0.5 * 255) = 128.
        UniverseAssert.AssertChannel(universe, 5, 128);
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
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 1f, Strobe = 0f, Payload = new SpiderPayload() };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertAllZero(universe);
    }

    // -------------------------------------------------------------------------
    // NullPayload_TiltsAtCenter_LensesZero
    // -------------------------------------------------------------------------

    [Fact]
    public void NullPayload_TiltsAtCenter_LensesZero()
    {
        // Null payload → tilt channels fall back to center (128 each); all lens channels = 0.
        var fixture  = SpiderFixture();
        var universe = new DmxUniverse();
        var frame    = new FixtureFrame { FixtureId = fixture.Id, Dimmer = 0f, Strobe = 0f, Payload = null };

        Mapper.Map(fixture, frame, universe);

        UniverseAssert.AssertChannel(universe, 1, 128); // TiltA center
        UniverseAssert.AssertChannel(universe, 2, 128); // TiltB center

        // All lens channels (CH5–CH36) must be zero.
        for (int ch = 5; ch <= 36; ch++)
            UniverseAssert.AssertChannel(universe, ch, 0);
    }
}
