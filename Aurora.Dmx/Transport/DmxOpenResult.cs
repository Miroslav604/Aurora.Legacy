namespace Aurora.Dmx.Transport;

/// <summary>
/// Outcome of <see cref="IDmxTransport.TryOpen"/>. Used by <c>DmxServiceWorker</c>
/// to route state transitions — a bool cannot distinguish the four cases.
/// </summary>
internal enum DmxOpenResult
{
    /// <summary>Transport opened and ready; <c>IsOpen</c> is now true.</summary>
    Success,
    /// <summary>
    /// FTD2XX.dll is absent on this machine. Session-terminal: no further
    /// TryOpen attempts will be made. State remains Preview.
    /// </summary>
    DllMissing,
    /// <summary>
    /// DLL present but no matching ENTTEC device found. Not terminal — the worker
    /// retries on the backoff interval. State remains Preview.
    /// </summary>
    DeviceNotFound,
    /// <summary>
    /// Device found but FT_Open, purge, or mode-set failed. If the service has
    /// never connected, state becomes Preview; if it has previously connected,
    /// state becomes Faulted and the worker enters reconnect backoff.
    /// </summary>
    OpenFailed,
}
