namespace Aurora.Dmx;

/// <summary>
/// Public surface of Aurora.Dmx. Aurora.UI interacts with the DMX layer exclusively
/// through this interface.
/// </summary>
/// <remarks>
/// <para>
/// The implementation runs a background loop at ~44 Hz that renders the latest
/// <see cref="Aurora.Rig.RigFrame"/> to DMX channel bytes and transmits them to
/// the ENTTEC USB Pro hardware. When no hardware is present the loop renders in
/// preview mode — the full pipeline runs but no bytes reach the wire.
/// </para>
/// <para>
/// State is written only by the worker loop via <c>Volatile.Write</c>; callers
/// read it lock-free via <c>Volatile.Read</c>. No lock is needed.
/// </para>
/// </remarks>
public interface IDmxService : IAsyncDisposable
{
    /// <summary>
    /// Current lifecycle and hardware connection state. Updated by the worker loop
    /// via <c>Volatile.Write</c>; reads are always coherent without a lock.
    /// </summary>
    DmxServiceState State { get; }

    /// <summary>
    /// Starts the 44 Hz DMX sender loop.
    /// Sets <see cref="DmxServiceState.Starting"/> synchronously before returning.
    /// Idempotent — a second call while running is a no-op.
    /// </summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops the sender loop. Sends an all-zero DMX frame to prevent fixtures from
    /// holding their last value, then closes the transport.
    /// Safe to call when not running.
    /// </summary>
    Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Copies the most recently rendered 512-channel universe into <paramref name="destination512"/>.
    /// Best-effort, lock-free read of the worker loop's render target — like <see cref="State"/>,
    /// this can race a concurrent render tick and return bytes from just before or after the call.
    /// For diagnostics and hardware commissioning inspection only; never used to drive output.
    /// </summary>
    void CopyUniverseSnapshot(Span<byte> destination512);
}
