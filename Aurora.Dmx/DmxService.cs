namespace Aurora.Dmx;

using Aurora.Dmx.Services;

/// <summary>
/// Public facade over <see cref="DmxServiceWorker"/>. Aurora.UI constructs this type
/// (or receives it via DI) and interacts with Aurora.Dmx exclusively through
/// <see cref="IDmxService"/>.
/// </summary>
/// <remarks>
/// <para>
/// All substantive logic lives in <see cref="DmxServiceWorker"/>. This class exists
/// to present a clean public surface, enforce the disposal contract, and keep the
/// worker internal to the assembly.
/// </para>
/// <para>
/// <see cref="DisposeAsync"/> is idempotent — multiple calls are safe. It calls
/// <see cref="StopAsync"/> if the worker is not already stopped, then disposes
/// the worker's unmanaged resources (pinned packet buffer, transport handle).
/// </para>
/// </remarks>
public sealed class DmxService : IDmxService
{
    private readonly DmxServiceWorker _worker;
    private bool _disposed;

    /// <summary>
    /// Initialises a new <see cref="DmxService"/> wrapping the supplied worker.
    /// Aurora.UI is expected to build the full object graph and supply a fully
    /// configured <paramref name="worker"/>.
    /// </summary>
    /// <param name="worker">
    /// The background render-and-send loop. Must not be null. Ownership transfers
    /// to this instance — it will be disposed when <see cref="DisposeAsync"/> is called.
    /// </param>
    internal DmxService(DmxServiceWorker worker)
    {
        ArgumentNullException.ThrowIfNull(worker);
        _worker = worker;
    }

    /// <summary>
    /// Builds a fully-wired <see cref="DmxService"/> using the ENTTEC USB Pro transport.
    /// This is the standard entry point for Aurora.UI — it assembles the entire internal
    /// object graph (transport, renderer, mapper library, worker) and returns the public facade.
    /// </summary>
    /// <param name="rig">The fixed rig definition used to drive DMX rendering.</param>
    /// <param name="getFrame">Delegate called each tick to obtain the latest <see cref="Aurora.Rig.RigFrame"/>.</param>
    /// <param name="info">Optional informational log callback.</param>
    /// <param name="error">Optional error log callback.</param>
    public static DmxService Create(
        Aurora.Rig.RigDefinition   rig,
        Func<Aurora.Rig.RigFrame?> getFrame,
        Action<string>?            info  = null,
        Action<string>?            error = null)
    {
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(getFrame);

        var mapperLib = new Mapping.DmxMapperLibrary(
        [
            new Mapping.WashDmxMapper(),
            new Mapping.SpotDmxMapper(),
            new Mapping.SpiderDmxMapper(),
            new Mapping.LaserDmxMapper(),
            new Mapping.AtmosphereDmxMapper(),
            new Mapping.PixelBarDmxMapper(),
        ]);
        var transport = new Transport.EnttecUsbProTransport(info, error);
        var renderer  = new Services.DmxRenderer(rig, mapperLib, error);
        var worker    = new Services.DmxServiceWorker(transport, renderer, getFrame, info: info, error: error);
        return new DmxService(worker);
    }

    /// <inheritdoc/>
    public DmxServiceState State => _worker.State;

    /// <inheritdoc/>
    /// <remarks>
    /// Delegates directly to <see cref="DmxServiceWorker.StartAsync"/>. Idempotent —
    /// a second call while the loop is already running returns immediately.
    /// </remarks>
    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _worker.StartAsync(cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Delegates directly to <see cref="DmxServiceWorker.StopAsync"/>. Safe to call
    /// when the worker is already stopped.
    /// </remarks>
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _worker.StopAsync(cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Deliberately does not throw after disposal. The Rig page's channel read-back polls this from a
    /// UI timer, and shutdown disposes the service one dispatch before the window actually closes, so
    /// a tick can land in that gap. The snapshot is a plain byte array that outlives the worker.
    /// </remarks>
    public void CopyUniverseSnapshot(Span<byte> destination512) =>
        _worker.CopyUniverseSnapshot(destination512);

    /// <summary>
    /// Stops the worker loop if running, then releases all unmanaged resources
    /// held by the worker (pinned DMX packet buffer, FTDI device handle).
    /// Idempotent — subsequent calls are no-ops.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        if (_worker.State != DmxServiceState.Stopped)
        {
            await _worker.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        _worker.Dispose();
    }
}
