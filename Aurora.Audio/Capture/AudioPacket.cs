using NAudio.Wave;

namespace Aurora.Audio;

[Flags]
internal enum PacketFlags
{
    None = 0,
    /// <summary>The device marked the packet as silence; its data are undefined and are replaced by zeros.</summary>
    Silent = 1,
    /// <summary>The device reported a discontinuity before this packet (data may have been lost).</summary>
    Discontinuity = 2,
    /// <summary>The device reported its timestamp as unreliable; the packet is used for samples but not for the clock.</summary>
    TimestampError = 4,
}

/// <summary>
/// One capture packet exactly as the device delivered it, plus when it was stamped and when it arrived. Instances
/// are pooled by <see cref="PacketQueue"/>; the capture thread only fills them.
/// </summary>
internal sealed class AudioPacket
{
    public byte[] Data = Array.Empty<byte>();
    public int Bytes;
    public int Frames;
    public PacketFlags Flags;
    public long DevicePosition;

    /// <summary>Device timestamp of the packet's first frame (QPC domain). Meaningful only if <see cref="HasStamp"/>.</summary>
    public AudioTime Stamp;
    public bool HasStamp;

    /// <summary>When the capture thread received the packet (monotonic). Diagnostic and fallback only.</summary>
    public AudioTime Arrival;

    public WaveFormat Format = null!;
}

/// <summary>
/// Single-producer / single-consumer queue of preallocated packets between the capture thread and the analysis thread.
/// The producer never blocks and never allocates once the slots have grown to the largest packet seen; if the consumer
/// falls behind and the queue is full, the producer drops the new packet and counts it (the consumer then sees a gap
/// and fills it, marked synthetic).
/// </summary>
internal sealed class PacketQueue
{
    private readonly AudioPacket[] _slots;
    private long _write;      // next slot to write (producer)
    private long _read;       // next slot to read (consumer)
    private long _dropped;
    private readonly SemaphoreSlim _signal = new(0);
    private int _signalPending;

    public PacketQueue(int capacity = 256)
    {
        _slots = new AudioPacket[capacity];
        for (int i = 0; i < capacity; i++) _slots[i] = new AudioPacket();
    }

    public long Dropped => Volatile.Read(ref _dropped);
    public int Count => (int)(Volatile.Read(ref _write) - Volatile.Read(ref _read));

    /// <summary>Producer: the slot to fill, or null if the queue is full (the packet is counted as dropped).</summary>
    public AudioPacket? BeginWrite(int bytes)
    {
        if (Volatile.Read(ref _write) - Volatile.Read(ref _read) >= _slots.Length)
        {
            Interlocked.Increment(ref _dropped);
            return null;
        }
        var slot = _slots[Volatile.Read(ref _write) % _slots.Length];
        if (slot.Data.Length < bytes) slot.Data = new byte[Math.Max(bytes, slot.Data.Length * 2)];
        return slot;
    }

    /// <summary>Producer: publish the slot returned by <see cref="BeginWrite"/>.</summary>
    public void Commit()
    {
        Volatile.Write(ref _write, Volatile.Read(ref _write) + 1);
        if (Interlocked.Exchange(ref _signalPending, 1) == 0) _signal.Release();
    }

    /// <summary>Consumer: the oldest unread packet, or null. Valid until <see cref="Release"/>.</summary>
    public AudioPacket? Peek()
    {
        long r = Volatile.Read(ref _read);
        return r < Volatile.Read(ref _write) ? _slots[r % _slots.Length] : null;
    }

    public void Release() => Volatile.Write(ref _read, Volatile.Read(ref _read) + 1);

    /// <summary>Consumer: waits until a packet is available or the timeout elapses.</summary>
    public bool Wait(int milliseconds)
    {
        if (Peek() != null) return true;
        _signal.Wait(milliseconds);
        Interlocked.Exchange(ref _signalPending, 0);
        return Peek() != null;
    }

    /// <summary>Wake a waiting consumer without a packet (stop requests).</summary>
    public void Poke()
    {
        if (Interlocked.Exchange(ref _signalPending, 1) == 0) _signal.Release();
    }
}
