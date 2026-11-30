namespace Aurora.Dmx.Services;

using System.Diagnostics;
using Aurora.Rig;
using Aurora.Dmx.Model;
using Aurora.Dmx.Transport;

/// <summary>
/// Background render-and-send loop for the DMX layer. Drives the full pipeline at
/// ~44 Hz: render <see cref="RigFrame"/> → <see cref="DmxUniverse"/> →
/// <see cref="IDmxTransport"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Threading model:</b> All state writes occur on the single worker loop task
/// spawned by <see cref="StartAsync"/>. <see cref="State"/> is exposed via
/// <c>Volatile.Read</c>/<c>Volatile.Write</c> on a plain <c>int</c> field so that
/// callers on other threads always see the latest value without a lock.
/// </para>
/// <para>
/// <b>State transitions:</b>
/// <list type="table">
///   <listheader><term>From → To</term><description>Trigger</description></listheader>
///   <item><term>Stopped → Starting</term><description><see cref="StartAsync"/> called</description></item>
///   <item><term>Starting → Preview</term><description>Worker loop starts; no prior connection</description></item>
///   <item><term>Preview → Connected</term><description><see cref="IDmxTransport.TryOpen"/> returns Success</description></item>
///   <item><term>Preview → Preview</term><description>TryOpen returns DeviceNotFound or OpenFailed (stays Preview, retried every 1 s); DllMissing (stays Preview, never retried)</description></item>
///   <item><term>Connected → Faulted</term><description>TrySend returns false; the transport is closed</description></item>
///   <item><term>Faulted → Connecting</term><description>1-second retry interval elapsed; about to retry TryOpen</description></item>
///   <item><term>Connecting → Connected</term><description>TryOpen returns Success after reconnect</description></item>
///   <item><term>Connecting → Faulted</term><description>TryOpen returns DeviceNotFound or OpenFailed on a reconnect attempt (Faulted until recovered)</description></item>
///   <item><term>Any → Stopping</term><description>Cancellation requested; shutdown safety frame in progress</description></item>
///   <item><term>Stopping → Stopped</term><description>Shutdown safety frame sent; transport closed</description></item>
/// </list>
/// </para>
/// <para>
/// <b>Timing:</b> The loop targets 44 Hz using a drift-corrected schedule: each tick
/// advances <c>nextTick</c> by exactly <c>Stopwatch.Frequency / 44</c> ticks.
/// If a tick takes longer than its period (e.g., a slow FT_Write), the next tick fires
/// immediately and the schedule does not accumulate negative sleep times.
/// </para>
/// </remarks>
internal sealed class DmxServiceWorker
{
    private readonly IDmxTransport        _transport;
    private readonly DmxRenderer          _renderer;
    private readonly Func<RigFrame?>      _getLatestRigFrame;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Action<string>?      _info;
    private readonly Action<string>?      _error;
    private readonly DmxUniverse          _universe = new();

    /// <summary>
    /// A complete copy of <see cref="_universe"/>, published once per tick immediately after
    /// <see cref="DmxRenderer.Render"/> finishes. <see cref="CopyUniverseSnapshot"/> reads from
    /// this, never from <see cref="_universe"/> directly: <c>DmxRenderer.Render</c> clears the
    /// whole buffer and then re-writes it fixture by fixture, so a lock-free reader of
    /// <see cref="_universe"/> itself would periodically land inside that window and see a
    /// fixture's channels flash to zero — this was the Rig page Channels editor's slider
    /// flicker. Copying out only after the render pass is fully done shrinks the race to the
    /// duration of one array copy instead of an entire render pass.
    /// </summary>
    private readonly byte[]               _publishedSnapshot = new byte[DmxUniverse.ChannelCount];

    private int                _state = (int)DmxServiceState.Stopped;
    private CancellationTokenSource? _cts;
    private Task?              _loopTask;
    private bool               _hasEverConnected;
    private DateTimeOffset     _nextOpenAttempt = DateTimeOffset.MinValue;

    /// <summary>Minimum time between transport open attempts after a failure.</summary>
    private static readonly TimeSpan ReconnectInterval = TimeSpan.FromSeconds(1);

    // -------------------------------------------------------------------------
    // Constructor
    // -------------------------------------------------------------------------

    /// <summary>
    /// Initialises the worker. Does not start the loop — call <see cref="StartAsync"/>.
    /// </summary>
    /// <param name="transport">
    /// The DMX hardware transport. Ownership transfers to this worker — it will be
    /// disposed when <see cref="Dispose"/> is called.
    /// </param>
    /// <param name="renderer">
    /// The frame renderer that translates <see cref="RigFrame"/> payloads to
    /// <see cref="DmxUniverse"/> channel bytes.
    /// </param>
    /// <param name="getLatestRigFrame">
    /// Delegate called each tick to obtain the most recent <see cref="RigFrame"/>.
    /// Must be thread-safe and must never throw; null is a valid return value.
    /// </param>
    /// <param name="info">Optional informational log callback (e.g., "Connected").</param>
    /// <param name="error">Optional error log callback (e.g., "Send failed").</param>
    internal DmxServiceWorker(
        IDmxTransport         transport,
        DmxRenderer           renderer,
        Func<RigFrame?>       getLatestRigFrame,
        Func<DateTimeOffset>? clock = null,
        Action<string>?       info  = null,
        Action<string>?       error = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(getLatestRigFrame);

        _transport          = transport;
        _renderer           = renderer;
        _getLatestRigFrame  = getLatestRigFrame;
        _clock              = clock ?? (() => DateTimeOffset.UtcNow);
        _info               = info;
        _error              = error;
    }

    // -------------------------------------------------------------------------
    // Public API
    // -------------------------------------------------------------------------

    /// <summary>
    /// Current lifecycle and hardware-connection state.
    /// Written exclusively by the worker loop via <c>Volatile.Write</c>;
    /// readable from any thread via <c>Volatile.Read</c> without a lock.
    /// </summary>
    internal DmxServiceState State => (DmxServiceState)Volatile.Read(ref _state);

    /// <summary>
    /// Copies the most recently published, fully-rendered 512 bytes into
    /// <paramref name="destination512"/>. Reads <see cref="_publishedSnapshot"/>, never the live
    /// <see cref="_universe"/> — see that field's remarks. Still no lock: a concurrent call can
    /// race the one-array-copy publish below, which is a far smaller and practically unobservable
    /// window than racing an entire render pass. For diagnostics/commissioning inspection only.
    /// </summary>
    internal void CopyUniverseSnapshot(Span<byte> destination512) => _publishedSnapshot.AsSpan().CopyTo(destination512);

    /// <summary>
    /// Starts the 44 Hz render-and-send loop.
    /// Sets state to <see cref="DmxServiceState.Starting"/> synchronously before returning.
    /// Idempotent — a second call while the loop is running is a no-op.
    /// </summary>
    /// <param name="cancellationToken">
    /// Unused; provided for interface symmetry. The loop is stopped via
    /// <see cref="StopAsync"/>, not via this token.
    /// </param>
    internal Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (State != DmxServiceState.Stopped)
            return Task.CompletedTask;

        Volatile.Write(ref _state, (int)DmxServiceState.Starting);

        _cts      = new CancellationTokenSource();
        _loopTask = Task.Run(() => RunLoopAsync(_cts.Token));

        return Task.CompletedTask;
    }

    /// <summary>
    /// Stops the render-and-send loop and awaits its completion.
    /// The loop sends an all-zero safety frame and closes the transport before
    /// setting state to <see cref="DmxServiceState.Stopped"/>.
    /// Safe to call when the loop is not running — returns immediately.
    /// </summary>
    /// <param name="cancellationToken">
    /// Unused in the current implementation; included for interface symmetry.
    /// </param>
    internal async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (State == DmxServiceState.Stopped)
            return;

        _cts?.Cancel();

        if (_loopTask is not null)
            await _loopTask.ConfigureAwait(false);
    }

    /// <summary>
    /// Cancels the loop task and disposes the cancellation source and the transport's
    /// unmanaged resources (FTDI device handle, pinned GC handle for the transmit buffer).
    /// Does not await the loop — call <see cref="StopAsync"/> first for clean shutdown.
    /// </summary>
    internal void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();

        // Cleared because Dispose does not await the loop: State may still be Running,
        // so a later StopAsync would otherwise Cancel an already-disposed source.
        _cts = null;

        _transport.Dispose();
    }

    // -------------------------------------------------------------------------
    // Worker loop
    // -------------------------------------------------------------------------

    /// <summary>
    /// The 44 Hz render-and-send loop. Runs on a dedicated thread pool task for the
    /// lifetime of the service between <see cref="StartAsync"/> and <see cref="StopAsync"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Loop structure per tick:</b>
    /// <list type="number">
    ///   <item>Call <c>_getLatestRigFrame()</c> and render to <c>_universe</c>.</item>
    ///   <item>Attempt to open the transport if not already open.</item>
    ///   <item>Send the frame if connected.</item>
    ///   <item>Sleep for the remaining tick budget (drift-corrected).</item>
    /// </list>
    /// </para>
    /// <para>
    /// <b>Reconnect interval:</b> Every failed open attempt, and every send failure, schedules
    /// the next <c>TryOpen</c> one second later (the first attempt is immediate). Before any
    /// connection has succeeded the state stays <see cref="DmxServiceState.Preview"/>; after one has, it is
    /// <see cref="DmxServiceState.Faulted"/> during the wait and <see cref="DmxServiceState.Connecting"/>
    /// for the attempt itself, and returns to Faulted if the attempt fails. Rendering continues
    /// throughout so the preview is always current.
    /// </para>
    /// <para>
    /// <b>DLL-missing terminal:</b> When <see cref="DmxOpenResult.DllMissing"/> is
    /// returned, <c>dllMissing</c> is set and no further <c>TryOpen</c> calls are
    /// made for this session.
    /// </para>
    /// </remarks>
    private async Task RunLoopAsync(CancellationToken token)
    {
        try
        {
            const double targetHz   = 44.0;
            long periodTicks        = (long)(Stopwatch.Frequency / targetHz);
            var  sw                 = Stopwatch.StartNew();
            long nextTick           = sw.ElapsedTicks;
            bool dllMissing         = false;

            // Loop starts in Preview — no hardware connection attempted yet.
            Volatile.Write(ref _state, (int)DmxServiceState.Preview);

            while (!token.IsCancellationRequested)
            {
                // ---- 1. Render -----------------------------------------------
                RigFrame? frame = _getLatestRigFrame();
                _renderer.Render(_universe, frame);
                _universe.CopyTo(_publishedSnapshot);

                // ---- 2. Transport management ---------------------------------
                if (!_transport.IsOpen && !dllMissing)
                {
                    // One retry interval for every way of not being connected: a failed attempt
                    // (never connected or not), or a send failure, schedules the next attempt
                    // one second later. The very first attempt is immediate.
                    var now = _clock();
                    if (now >= _nextOpenAttempt)
                    {
                        // After a prior connection the retry is announced as Connecting;
                        // a failed retry returns to Faulted below.
                        if (_hasEverConnected)
                            Volatile.Write(ref _state, (int)DmxServiceState.Connecting);

                        DmxOpenResult result = _transport.TryOpen();
                        switch (result)
                        {
                            case DmxOpenResult.Success:
                                _hasEverConnected = true;
                                Volatile.Write(ref _state, (int)DmxServiceState.Connected);
                                _info?.Invoke("[DMX] Connected to ENTTEC USB Pro.");
                                break;

                            case DmxOpenResult.DllMissing:
                                // Terminal for the session: never retried.
                                dllMissing = true;
                                Volatile.Write(ref _state, (int)DmxServiceState.Preview);
                                _info?.Invoke("[DMX] FTD2XX.dll not found — running in preview mode.");
                                break;

                            case DmxOpenResult.DeviceNotFound:
                            case DmxOpenResult.OpenFailed:
                                // Not an error before the first connection (Preview, e.g. a dev machine).
                                // Once hardware has been connected, it is Faulted until recovered.
                                // The transport logs once per distinct message internally.
                                Volatile.Write(ref _state, (int)(_hasEverConnected
                                    ? DmxServiceState.Faulted
                                    : DmxServiceState.Preview));
                                _nextOpenAttempt = now + ReconnectInterval;
                                break;
                        }
                    }
                }

                // ---- 3. Send if connected ------------------------------------
                if (State == DmxServiceState.Connected)
                {
                    bool ok = _transport.TrySend(_universe.ReadOnlyChannels);
                    if (!ok)
                    {
                        Volatile.Write(ref _state, (int)DmxServiceState.Faulted);
                        _nextOpenAttempt = _clock() + ReconnectInterval;
                        // The transport already releases its native handle on a failed write; closing here
                        // as well (idempotent) guarantees no open handle survives into the reconnect.
                        try { _transport.Close(); } catch { /* best-effort */ }
                        _error?.Invoke(
                            "[DMX] Send failed — hardware disconnected. Entering reconnect backoff.");
                    }
                }

                // ---- 4. Drift-corrected sleep --------------------------------
                nextTick += periodTicks;
                long remaining = nextTick - sw.ElapsedTicks;
                if (remaining > 0)
                {
                    int ms = (int)(remaining * 1000L / Stopwatch.Frequency);
                    // Sleep uncancellably and let the loop condition end the run. Passing the token
                    // to Task.Delay makes every shutdown throw a TaskCanceledException — caught and
                    // used as control flow, but still reported as a first-chance exception in the
                    // debugger, where it is indistinguishable from a real shutdown fault. At 44 Hz
                    // the untaken cancellation costs at most one tick period of extra latency.
                    if (ms > 0)
                        await Task.Delay(ms).ConfigureAwait(false);
                }
                // If over-budget: fire next tick immediately; no catch-up accumulation.
            }
        }
        catch (Exception ex)
        {
            // Cancellation is no longer signalled by an exception, so an OperationCanceledException
            // arriving here would come from somewhere unexpected and is reported like any other.
            _error?.Invoke(
                $"[DMX] Worker loop terminated unexpectedly: {ex.GetType().Name}: {ex.Message}");
            Volatile.Write(ref _state, (int)DmxServiceState.Faulted);
        }
        finally
        {
            // ---- Shutdown safety sequence ------------------------------------
            // Clear the universe and send an all-zero frame so fixtures do not hold
            // their last value after Aurora stops. Transport is then closed cleanly.
            _universe.Clear();
            _universe.CopyTo(_publishedSnapshot); // so a diagnostic read after Stop sees dark, not stale data
            Volatile.Write(ref _state, (int)DmxServiceState.Stopping);

            try
            {
                if (_transport.IsOpen)
                    _transport.TrySend(_universe.ReadOnlyChannels);
            }
            catch { /* best-effort safety frame */ }

            try
            {
                _transport.Close();
            }
            catch { /* best-effort close */ }

            Volatile.Write(ref _state, (int)DmxServiceState.Stopped);
        }
    }
}
