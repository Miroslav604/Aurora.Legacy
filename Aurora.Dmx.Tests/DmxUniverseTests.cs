namespace Aurora.Dmx.Tests;

/// <summary>
/// Unit tests for <see cref="DmxUniverse"/>: boundary validation, read/write correctness,
/// Clear, CopyTo/CopyFrom round-trip, and span access.
/// </summary>
public sealed class DmxUniverseTests
{
    // -------------------------------------------------------------------------
    // SetChannel / GetChannel — valid range
    // -------------------------------------------------------------------------

    [Fact]
    public void SetChannel_ValidRange_Writes()
    {
        // Channels are 1-based; CH1 and CH512 are the extremes.
        var u = new DmxUniverse();

        u.SetChannel(1, 0xAB);
        u.SetChannel(512, 0xCD);

        u.GetChannel(1).Should().Be(0xAB, "CH1 should read back what was written");
        u.GetChannel(512).Should().Be(0xCD, "CH512 should read back what was written");
    }

    // -------------------------------------------------------------------------
    // SetChannel — out-of-range
    // -------------------------------------------------------------------------

    [Fact]
    public void SetChannel_ZeroChannel_Throws()
    {
        var u = new DmxUniverse();
        var act = () => u.SetChannel(0, 42);
        act.Should().Throw<ArgumentOutOfRangeException>("CH0 is below the valid 1-based range");
    }

    [Fact]
    public void SetChannel_OutOfRange_Throws()
    {
        var u = new DmxUniverse();
        var act = () => u.SetChannel(513, 42);
        act.Should().Throw<ArgumentOutOfRangeException>("CH513 is above the 512-channel limit");
    }

    // -------------------------------------------------------------------------
    // GetChannel — out-of-range
    // -------------------------------------------------------------------------

    [Fact]
    public void GetChannel_ZeroChannel_Throws()
    {
        var u = new DmxUniverse();
        var act = () => u.GetChannel(0);
        act.Should().Throw<ArgumentOutOfRangeException>("CH0 is below the valid 1-based range");
    }

    [Fact]
    public void GetChannel_OutOfRange_Throws()
    {
        var u = new DmxUniverse();
        var act = () => u.GetChannel(513);
        act.Should().Throw<ArgumentOutOfRangeException>("CH513 is above the 512-channel limit");
    }

    // -------------------------------------------------------------------------
    // Clear
    // -------------------------------------------------------------------------

    [Fact]
    public void Clear_SetsAllZero()
    {
        var u = new DmxUniverse();
        // Fill some channels with non-zero values
        u.SetChannel(1, 255);
        u.SetChannel(100, 128);
        u.SetChannel(512, 77);

        u.Clear();

        UniverseAssert.AssertAllZero(u);
    }

    // -------------------------------------------------------------------------
    // CopyTo — wrong size
    // -------------------------------------------------------------------------

    [Fact]
    public void CopyTo_WrongSize_Throws()
    {
        var u = new DmxUniverse();
        var dest = new byte[511];
        var act = () => u.CopyTo(dest.AsSpan());
        act.Should().Throw<ArgumentException>("511-byte destination is too small for 512 channels");
    }

    [Fact]
    public void CopyTo_513Byte_Throws()
    {
        var u = new DmxUniverse();
        var dest = new byte[513];
        var act = () => u.CopyTo(dest.AsSpan());
        act.Should().Throw<ArgumentException>("513-byte destination is the wrong size for 512 channels");
    }

    // -------------------------------------------------------------------------
    // CopyFrom — wrong size
    // -------------------------------------------------------------------------

    [Fact]
    public void CopyFrom_WrongSize_Throws()
    {
        var u = new DmxUniverse();
        var src = new byte[511];
        var act = () => u.CopyFrom(src.AsSpan());
        act.Should().Throw<ArgumentException>("511-byte source is the wrong size for 512 channels");
    }

    // -------------------------------------------------------------------------
    // CopyTo / CopyFrom round-trip
    // -------------------------------------------------------------------------

    [Fact]
    public void CopyTo_CopyFrom_RoundTrip()
    {
        // Write a known pattern into u1, copy out to a buffer, load into u2, verify identical.
        var u1 = new DmxUniverse();
        for (int i = 1; i <= 512; i++)
            u1.SetChannel(i, (byte)(i & 0xFF));

        var buffer = new byte[512];
        u1.CopyTo(buffer.AsSpan());

        var u2 = new DmxUniverse();
        u2.CopyFrom(buffer.AsSpan());

        for (int i = 1; i <= 512; i++)
            u2.GetChannel(i).Should().Be((byte)(i & 0xFF), $"CH{i} should survive the round-trip");
    }

    // -------------------------------------------------------------------------
    // Channels span — direct write
    // -------------------------------------------------------------------------

    [Fact]
    public void Channels_Span_DirectWrite()
    {
        // Writing via the Channels span (0-based) should be observable via GetChannel (1-based).
        var u = new DmxUniverse();
        var span = u.Channels;
        span[0]   = 0x10;  // CH1
        span[255] = 0x20;  // CH256
        span[511] = 0x30;  // CH512

        u.GetChannel(1).Should().Be(0x10, "Channels[0] is CH1");
        u.GetChannel(256).Should().Be(0x20, "Channels[255] is CH256");
        u.GetChannel(512).Should().Be(0x30, "Channels[511] is CH512");
    }

    // -------------------------------------------------------------------------
    // ReadOnlyChannels — reflects writes
    // -------------------------------------------------------------------------

    [Fact]
    public void ReadOnlyChannels_ReflectsWrites()
    {
        // Writes via SetChannel should be visible through ReadOnlyChannels.
        var u = new DmxUniverse();
        u.SetChannel(10, 0xFE);
        u.SetChannel(200, 0x42);

        var ro = u.ReadOnlyChannels;
        ro[9].Should().Be(0xFE, "ReadOnlyChannels[9] is CH10");
        ro[199].Should().Be(0x42, "ReadOnlyChannels[199] is CH200");
    }
}
