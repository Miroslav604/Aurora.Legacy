namespace Aurora.Dmx.Tests.Helpers;

/// <summary>
/// In-memory IDmxTransport for tests. Captures all sent frames and allows
/// controlling TryOpen and TrySend return values.
/// </summary>
internal sealed class FakeDmxTransport : IDmxTransport
{
    private readonly List<byte[]> _sentFrames = new();
    private readonly object _lock = new();

    /// <summary>Results to return from TryOpen() in sequence. Returns DeviceNotFound when exhausted.</summary>
    public Queue<DmxOpenResult> OpenResults { get; } = new();

    /// <summary>When true, TrySend returns false and clears IsOpen.</summary>
    public bool SendFails { get; set; } = false;

    /// <summary>How many times TryOpen() was called.</summary>
    public int OpenCallCount { get; private set; }

    /// <summary>How many times TrySend() was called.</summary>
    public int SendCallCount { get; private set; }

    /// <summary>How many times Close() was called.</summary>
    public int CloseCallCount { get; private set; }

    /// <summary>Invoked at the start of every TryOpen(), so a test can observe the worker's state during the attempt.</summary>
    public Action? OnTryOpen { get; set; }

    public bool IsOpen { get; private set; }

    /// <summary>All 512-byte frames sent via TrySend, in order.</summary>
    public IReadOnlyList<byte[]> SentFrames { get { lock (_lock) return _sentFrames.ToList(); } }

    /// <summary>The most recently sent 512-byte frame, or null if nothing sent yet.</summary>
    public byte[]? LastSentFrame { get { lock (_lock) return _sentFrames.Count > 0 ? _sentFrames[^1] : null; } }

    public DmxOpenResult TryOpen()
    {
        OpenCallCount++;
        OnTryOpen?.Invoke();
        DmxOpenResult result;
        if (OpenResults.Count > 0) result = OpenResults.Dequeue();
        else result = DmxOpenResult.DeviceNotFound;
        IsOpen = result == DmxOpenResult.Success;
        return result;
    }

    public void Close() { CloseCallCount++; IsOpen = false; }

    public bool TrySend(ReadOnlySpan<byte> universe512)
    {
        if (universe512.Length != 512)
            throw new ArgumentException($"Expected 512 bytes, got {universe512.Length}.", nameof(universe512));
        SendCallCount++;
        if (SendFails) { IsOpen = false; return false; }
        var copy = new byte[512];
        universe512.CopyTo(copy);
        lock (_lock) _sentFrames.Add(copy);
        return true;
    }

    public void Dispose() => Close();
}
