namespace Aurora.Dmx.Transport;

/// <summary>
/// Abstracts physical DMX frame delivery. Exists to allow <c>FakeDmxTransport</c>
/// in tests — not an extension point for production transports.
/// </summary>
internal interface IDmxTransport : IDisposable
{
    /// <summary>
    /// True if the transport is open and believed ready. Advisory — the device
    /// may have been disconnected since the last send.
    /// </summary>
    bool IsOpen { get; }

    /// <summary>
    /// Attempts to open the device. Must never throw — callers use the return
    /// value to drive state transitions.
    /// </summary>
    DmxOpenResult TryOpen();

    /// <summary>
    /// Closes the device. Idempotent — safe to call from any state. Must never throw.
    /// </summary>
    void Close();

    /// <summary>
    /// Sends 512 channel bytes. Returns true on success, false on transient failure.
    /// Does not throw on transient failure. Throws <see cref="ArgumentException"/>
    /// if <paramref name="universe512"/> is not exactly 512 bytes — programming error.
    /// </summary>
    bool TrySend(ReadOnlySpan<byte> universe512);
}
