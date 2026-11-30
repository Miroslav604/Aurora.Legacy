namespace Aurora.Dmx;

/// <summary>
/// Lifecycle and hardware-connection states of the DMX sender loop.
/// </summary>
/// <remarks>
/// <para><b>Preview</b> and <b>Connected</b> are both healthy operating states.
/// Preview is the normal state on development machines without hardware.</para>
/// <para><b>Faulted</b> means the hardware was previously sending and is now
/// unavailable. The worker retries with 1-second backoff via the Connecting state.</para>
/// </remarks>
public enum DmxServiceState
{
    /// <summary>Loop not running. No DMX frames produced.</summary>
    Stopped    = 0,
    /// <summary>StartAsync called; loop task is launching.</summary>
    Starting   = 1,
    /// <summary>
    /// Loop running; no successful hardware connection has occurred this session.
    /// Normal steady state on a development machine — not an error.
    /// </summary>
    Preview    = 2,
    /// <summary>
    /// Short transitional state entered immediately before a TryOpen() retry.
    /// Only reached after at least one prior successful connection.
    /// Not the backoff-wait state — Faulted is held during the wait.
    /// </summary>
    Connecting = 3,
    /// <summary>Transport open; frames reaching hardware at ~44 Hz.</summary>
    Connected  = 4,
    /// <summary>
    /// Hardware was previously connected; a later open or send failure occurred.
    /// Held during the 1-second reconnect backoff. Retries via Connecting.
    /// </summary>
    Faulted    = 5,
    /// <summary>StopAsync called; all-zero shutdown safety frame in progress.</summary>
    Stopping   = 6,
}
