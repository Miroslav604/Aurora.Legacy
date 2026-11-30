namespace Aurora.Dmx.Tests;

/// <summary>
/// Hardware-dependent tests for the ENTTEC USB Pro transport.
/// All tests are skipped unless a physical ENTTEC USB Pro device and FTD2XX.dll are present.
/// </summary>
public sealed class EnttecUsbProTransportTests
{
    [Fact(Skip = "Requires FTD2XX.dll and ENTTEC USB Pro device")]
    public void TryOpen_WithDevice_ReturnsSuccess()
    {
        // With FTD2XX.dll present and ENTTEC USB Pro connected, TryOpen returns Success.
        // var transport = new EnttecUsbProTransport();
        // transport.TryOpen().Should().Be(DmxOpenResult.Success);
        // transport.Dispose();
    }

    [Fact(Skip = "Requires FTD2XX.dll and ENTTEC USB Pro device")]
    public void TryOpen_NoDll_ReturnsDllMissing()
    {
        // With FTD2XX.dll absent, TryOpen must return DllMissing without throwing.
        // var transport = new EnttecUsbProTransport();
        // transport.TryOpen().Should().Be(DmxOpenResult.DllMissing);
    }

    [Fact(Skip = "Requires FTD2XX.dll and ENTTEC USB Pro device")]
    public void TryOpen_NoDevice_ReturnsDeviceNotFound()
    {
        // With DLL present but no device attached, TryOpen must return DeviceNotFound.
        // var transport = new EnttecUsbProTransport();
        // transport.TryOpen().Should().Be(DmxOpenResult.DeviceNotFound);
    }

    [Fact(Skip = "Requires FTD2XX.dll and ENTTEC USB Pro device")]
    public void TrySend_512Bytes_ReturnsTrue()
    {
        // With a successfully opened device, a 512-byte frame must return true.
        // var transport = new EnttecUsbProTransport();
        // transport.TryOpen().Should().Be(DmxOpenResult.Success);
        // var frame = new byte[512];
        // transport.TrySend(frame).Should().BeTrue();
        // transport.Dispose();
    }

    [Fact(Skip = "Requires FTD2XX.dll and ENTTEC USB Pro device")]
    public void TrySend_WrongSize_Throws()
    {
        // Non-512-byte input must throw ArgumentException regardless of transport state.
        // var transport = new EnttecUsbProTransport();
        // var shortFrame = new byte[511];
        // var act = () => transport.TrySend(shortFrame);
        // act.Should().Throw<ArgumentException>();
        // transport.Dispose();
    }

    [Fact(Skip = "Requires FTD2XX.dll and ENTTEC USB Pro device")]
    public void Close_Idempotent()
    {
        // Calling Close twice must not throw.
        // var transport = new EnttecUsbProTransport();
        // transport.TryOpen();
        // transport.Close();
        // var act = () => transport.Close();
        // act.Should().NotThrow();
        // transport.Dispose();
    }
    // ── Not hardware-dependent: the handle-safety contract with no device and, usually, no DLL ──

    [Fact]
    public void TrySend_NeverOpened_ReturnsFalse_WithoutThrowing_AndStaysClosed()
    {
        using var transport = new EnttecUsbProTransport();
        var act = () => transport.TrySend(new byte[512]);
        act.Should().NotThrow();
        transport.TrySend(new byte[512]).Should().BeFalse("there is no open handle to write to");
        transport.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void TrySend_WrongSize_ThrowsEvenWhenClosed()
    {
        using var transport = new EnttecUsbProTransport();
        var act = () => transport.TrySend(new byte[511]);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Close_IsIdempotent_InEveryState_AndDisposeAfterCloseIsSafe()
    {
        var transport = new EnttecUsbProTransport();
        var act = () => { transport.Close(); transport.Close(); transport.Dispose(); transport.Dispose(); };
        act.Should().NotThrow();
        transport.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void TryOpen_RepeatedAttempts_NeverThrow_AndIsOpenMatchesTheResult()
    {
        // Each TryOpen first releases any leftover handle. Without a device the result is DllMissing or
        // DeviceNotFound on every call; with one it is Success on every call. Either way it is consistent.
        using var transport = new EnttecUsbProTransport();
        for (int i = 0; i < 3; i++)
        {
            DmxOpenResult result = default;
            var act = () => result = transport.TryOpen();
            act.Should().NotThrow();
            transport.IsOpen.Should().Be(result == DmxOpenResult.Success);
        }
    }
}
