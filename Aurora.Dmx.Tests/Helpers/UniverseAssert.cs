namespace Aurora.Dmx.Tests.Helpers;

/// <summary>
/// Fluent assertion helpers for DmxUniverse byte inspection in tests.
/// All channel numbers are 1-based (DMX convention).
/// </summary>
internal static class UniverseAssert
{
    /// <summary>Asserts that DMX channel <paramref name="channel"/> (1-based) equals <paramref name="expected"/>.</summary>
    public static void AssertChannel(DmxUniverse universe, int channel, byte expected)
        => universe.GetChannel(channel).Should().Be(expected, $"DMX CH{channel} should be {expected}");

    /// <summary>Asserts a contiguous range starting at <paramref name="startChannel"/> (1-based) matches <paramref name="expected"/>.</summary>
    public static void AssertRange(DmxUniverse universe, int startChannel, byte[] expected)
    {
        for (int i = 0; i < expected.Length; i++)
            universe.GetChannel(startChannel + i).Should().Be(expected[i],
                $"DMX CH{startChannel + i} should be {expected[i]}");
    }

    /// <summary>Asserts all 512 channels are zero.</summary>
    public static void AssertAllZero(DmxUniverse universe)
    {
        var span = universe.ReadOnlyChannels;
        for (int i = 0; i < 512; i++)
            span[i].Should().Be(0, $"DMX byte[{i}] (CH{i + 1}) should be 0");
    }

    /// <summary>
    /// Asserts the bytes at <paramref name="startAddress"/> (1-based) match <paramref name="expectedBytes"/>.
    /// </summary>
    public static void AssertBytes(DmxUniverse universe, int startAddress, byte[] expectedBytes)
        => AssertRange(universe, startAddress, expectedBytes);

    /// <summary>
    /// Asserts all channels OUTSIDE the fixture's range are zero,
    /// and that the fixture's range has the expected bytes.
    /// </summary>
    public static void AssertOnlyFixtureWritten(DmxUniverse universe, int startAddress, int channelCount, byte[] expectedBytes)
    {
        // Outside fixture range must be zero
        var span = universe.ReadOnlyChannels;
        for (int i = 0; i < 512; i++)
        {
            int ch = i + 1;
            bool inRange = ch >= startAddress && ch < startAddress + channelCount;
            if (!inRange)
                span[i].Should().Be(0, $"DMX byte[{i}] (CH{ch}) outside fixture range must be 0");
        }
        // Inside range must match expected
        AssertBytes(universe, startAddress, expectedBytes);
    }
}
