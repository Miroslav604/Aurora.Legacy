namespace Aurora.Dmx.Model;

/// <summary>
/// 512-byte DMX universe render target. Holds one full DMX-512 channel frame.
/// </summary>
/// <remarks>
/// <para>
/// DMX-512 addresses channels 1–512; the underlying array uses 0-based indexing,
/// so channel N lives at index N-1. All public methods that accept a channel number
/// use 1-based addressing and validate accordingly.
/// </para>
/// <para>
/// This class is intentionally mutable and allocation-free. It is owned exclusively
/// by <see cref="Aurora.Dmx.Services.DmxServiceWorker"/> and written once per loop
/// tick by <see cref="Aurora.Dmx.Services.DmxRenderer"/>. No locking is required
/// because all writes occur on the worker loop thread before any read.
/// </para>
/// </remarks>
internal sealed class DmxUniverse
{
    /// <summary>
    /// Total number of channels in a DMX-512 universe.
    /// </summary>
    public const int ChannelCount = 512;

    private readonly byte[] _channels = new byte[ChannelCount];

    /// <summary>
    /// Direct writable span over all 512 channel bytes. Index 0 = DMX channel 1.
    /// </summary>
    /// <remarks>
    /// Mappers use this span on the hot path to avoid per-channel method call overhead.
    /// The span is valid for the lifetime of this instance.
    /// </remarks>
    public Span<byte> Channels => _channels;

    /// <summary>
    /// Read-only view of all 512 channel bytes. Passed directly to the transport's
    /// <c>TrySend</c> method without copying.
    /// </summary>
    public ReadOnlySpan<byte> ReadOnlyChannels => _channels;

    /// <summary>
    /// Sets a single DMX channel to <paramref name="value"/>.
    /// </summary>
    /// <param name="channel">1-based DMX channel number (1–512 inclusive).</param>
    /// <param name="value">Byte value to write (0–255).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown if <paramref name="channel"/> is less than 1 or greater than 512.
    /// </exception>
    public void SetChannel(int channel, byte value)
    {
        if (channel < 1 || channel > ChannelCount)
            throw new ArgumentOutOfRangeException(nameof(channel),
                channel, $"DMX channel must be in [1, {ChannelCount}].");
        _channels[channel - 1] = value;
    }

    /// <summary>
    /// Gets the current byte value of a single DMX channel.
    /// </summary>
    /// <param name="channel">1-based DMX channel number (1–512 inclusive).</param>
    /// <returns>The current byte value for that channel.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown if <paramref name="channel"/> is less than 1 or greater than 512.
    /// </exception>
    public byte GetChannel(int channel)
    {
        if (channel < 1 || channel > ChannelCount)
            throw new ArgumentOutOfRangeException(nameof(channel),
                channel, $"DMX channel must be in [1, {ChannelCount}].");
        return _channels[channel - 1];
    }

    /// <summary>
    /// Zeros all 512 channel bytes. Called at the start of every render tick to ensure
    /// no stale data from the previous frame leaks into the current output.
    /// </summary>
    public void Clear()
    {
        Array.Clear(_channels, 0, ChannelCount);
    }

    /// <summary>
    /// Copies all 512 channel bytes into <paramref name="destination512"/>.
    /// Used when a snapshot of the current universe state is needed (e.g., diagnostics).
    /// </summary>
    /// <param name="destination512">
    /// A span of exactly 512 bytes that will receive the channel data.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Thrown if <paramref name="destination512"/>.Length is not exactly 512.
    /// </exception>
    public void CopyTo(Span<byte> destination512)
    {
        if (destination512.Length != ChannelCount)
            throw new ArgumentException(
                $"Destination span must be exactly {ChannelCount} bytes; got {destination512.Length}.",
                nameof(destination512));
        _channels.CopyTo(destination512);
    }

    /// <summary>
    /// Overwrites all 512 channel bytes from <paramref name="source512"/>.
    /// Used when restoring a previously snapshotted universe state.
    /// </summary>
    /// <param name="source512">
    /// A read-only span of exactly 512 bytes whose contents will replace the channel data.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Thrown if <paramref name="source512"/>.Length is not exactly 512.
    /// </exception>
    public void CopyFrom(ReadOnlySpan<byte> source512)
    {
        if (source512.Length != ChannelCount)
            throw new ArgumentException(
                $"Source span must be exactly {ChannelCount} bytes; got {source512.Length}.",
                nameof(source512));
        source512.CopyTo(_channels);
    }
}
