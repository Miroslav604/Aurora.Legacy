namespace Aurora.Dmx.Transport;

using System.Runtime.InteropServices;

/// <summary>
/// ENTTEC USB Pro transport. Delivers 512-channel DMX frames to the ENTTEC USB Pro
/// dongle via direct P/Invoke to FTD2XX.dll (FTDI's USB driver library).
/// </summary>
/// <remarks>
/// <para>
/// <b>Hardware protocol:</b> The ENTTEC USB Pro uses the FTDI FT232R chip in a custom
/// firmware mode. After opening via <c>FT_Open</c>, the dongle is put into ENTTEC DMX
/// mode by sending a 6-byte mode command (<c>0x7E 0x03 0x01 0x00 0x00 0xE7</c>).
/// Each DMX frame is then wrapped in an 518-byte packet:
/// <c>[0x7E][0x06][0x01][0x02][0x00][512 bytes of DMX][0xE7]</c>.
/// </para>
/// <para>
/// <b>Buffer pinning:</b> The 518-byte transmit packet is allocated once and pinned via
/// a <see cref="GCHandle"/> so its address is stable for the lifetime of the transport.
/// This avoids a GC allocation on every <see cref="TrySend"/> call and allows
/// <c>FT_Write</c> to be called with a cached <see cref="IntPtr"/> directly.
/// </para>
/// <para>
/// <b>DLL discovery:</b> FTD2XX.dll is searched in System32, the application directory,
/// and the current directory. The search result is cached after the first call. If the
/// DLL is absent, <see cref="TryOpen"/> returns <see cref="DmxOpenResult.DllMissing"/>
/// and no further attempts are made this session.
/// </para>
/// <para>
/// <b>Error suppression:</b> To avoid log spam during normal preview operation, repeated
/// identical open-failure messages are suppressed; only the first occurrence is logged.
/// </para>
/// </remarks>
internal sealed class EnttecUsbProTransport : IDmxTransport
{
    // -------------------------------------------------------------------------
    // P/Invoke declarations
    // -------------------------------------------------------------------------

    /// <summary>FT_STATUS code returned by all FTDI API calls; 0 = FT_OK.</summary>
    private const int FT_OK = 0;

    [DllImport("FTD2XX.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int FT_CreateDeviceInfoList(out uint numDevices);

    [DllImport("FTD2XX.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int FT_GetDeviceInfoDetail(
        uint index,
        out uint flags,
        out uint type,
        out uint id,
        out uint locId,
        [Out] byte[] serialNumber,   // 16 bytes
        [Out] byte[] description,    // 64 bytes
        out IntPtr handle);

    [DllImport("FTD2XX.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int FT_Open(uint deviceIndex, out IntPtr handle);

    [DllImport("FTD2XX.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int FT_Close(IntPtr handle);

    [DllImport("FTD2XX.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int FT_Write(IntPtr handle, IntPtr buffer, uint bytesToWrite, out uint bytesWritten);

    [DllImport("FTD2XX.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int FT_Purge(IntPtr handle, uint mask);

    [DllImport("FTD2XX.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern int FT_SetBaudRate(IntPtr handle, uint baudRate);

    // -------------------------------------------------------------------------
    // Constants
    // -------------------------------------------------------------------------

    /// <summary>ENTTEC USB Pro device description substring used for device matching.</summary>
    private const string EnttecDescription = "DMX USB PRO";

    /// <summary>FT_Purge mask to flush both Rx and Tx buffers.</summary>
    private const uint FtPurgeBoth = 3u;

    /// <summary>
    /// ENTTEC USB Pro mode-set command. Sent once after open to enable DMX output.
    /// Format: START(0x7E) LABEL(0x03) LSB(0x01) MSB(0x00) DATA(0x00) END(0xE7).
    /// </summary>
    private static readonly byte[] SetDmxModeCommand = [0x7E, 0x03, 0x01, 0x00, 0x00, 0xE7];

    /// <summary>Total size of one ENTTEC USB Pro DMX packet including framing bytes.</summary>
    private const int TxPacketSize = 518; // 2 header + 3 label/length + 512 data + 1 end

    // -------------------------------------------------------------------------
    // Fields
    // -------------------------------------------------------------------------

    private readonly Action<string>? _info;
    private readonly Action<string>? _error;

    private IntPtr _handle = IntPtr.Zero;
    private bool _isDllAvailable;
    private string? _dllMissingReason;

    /// <summary>Pre-allocated 518-byte transmit packet. Header bytes are written once at construction.</summary>
    private readonly byte[] _txPacket;

    /// <summary>GCHandle keeping _txPacket at a fixed address for P/Invoke calls.</summary>
    private readonly GCHandle _pinnedPacket;

    /// <summary>Stable pointer to the first byte of _txPacket, valid for the instance lifetime.</summary>
    private readonly IntPtr _pinnedPtr;

    /// <summary>Tracks the last open-failure message to suppress repeated identical log entries.</summary>
    private string? _lastOpenError;

    // -------------------------------------------------------------------------
    // Constructor
    // -------------------------------------------------------------------------

    /// <summary>
    /// Initialises the transport and pre-allocates the pinned transmit buffer.
    /// Does not open the device — call <see cref="TryOpen"/> to connect.
    /// </summary>
    /// <param name="info">
    /// Optional callback for informational log messages (e.g., "Connected to ENTTEC").
    /// Never called on the hot path.
    /// </param>
    /// <param name="error">
    /// Optional callback for error log messages. Never called on the hot path after
    /// the first repeated failure (suppressed to avoid log spam).
    /// </param>
    internal EnttecUsbProTransport(Action<string>? info = null, Action<string>? error = null)
    {
        _info  = info;
        _error = error;

        // Check DLL availability up front; result is cached.
        _isDllAvailable = CheckDllAvailability(out _dllMissingReason);

        // Allocate and pin the transmit packet once. The header bytes are constant.
        _txPacket = new byte[TxPacketSize];
        // ENTTEC USB Pro output packet framing:
        //   [0x7E]  = start-of-message
        //   [0x06]  = Output Only Send DMX Packet Request label
        //   [0x01]  = data length LSB (513 bytes = 0x0201 → LSB=0x01, MSB=0x02)
        //   [0x02]  = data length MSB
        //   [0x00]  = DMX start code (always 0 for standard DMX-512)
        //   ... 512 bytes of channel data at offsets 5–516 ...
        //   [0xE7]  = end-of-message at offset 517
        _txPacket[0] = 0x7E;
        _txPacket[1] = 0x06;
        _txPacket[2] = 0x01; // length LSB: (512 + 1 start code) = 513 = 0x0201
        _txPacket[3] = 0x02; // length MSB
        _txPacket[4] = 0x00; // DMX start code
        _txPacket[517] = 0xE7;

        _pinnedPacket = GCHandle.Alloc(_txPacket, GCHandleType.Pinned);
        _pinnedPtr    = _pinnedPacket.AddrOfPinnedObject();
    }

    // -------------------------------------------------------------------------
    // IDmxTransport
    // -------------------------------------------------------------------------

    /// <inheritdoc/>
    public bool IsOpen { get; private set; }

    /// <summary>
    /// Attempts to open the ENTTEC USB Pro device.
    /// </summary>
    /// <returns>
    /// <see cref="DmxOpenResult.DllMissing"/> if FTD2XX.dll cannot be found —
    /// no further attempts should be made this session.<br/>
    /// <see cref="DmxOpenResult.DeviceNotFound"/> if the DLL loaded but no ENTTEC
    /// USB Pro device was enumerated — caller should retry later.<br/>
    /// <see cref="DmxOpenResult.OpenFailed"/> if the device was found but
    /// <c>FT_Open</c>, <c>FT_Purge</c>, or the mode-set command failed.<br/>
    /// <see cref="DmxOpenResult.Success"/> if the device is now open and ready.
    /// </returns>
    /// <remarks>
    /// Must never throw. All exceptions are caught internally. Repeated identical
    /// failure messages are suppressed to avoid log spam.
    /// </remarks>
    public DmxOpenResult TryOpen()
    {
        try
        {
            // Never hold two native handles: release any leftover one before opening again.
            Close();

            if (!_isDllAvailable)
            {
                LogOnce(ref _lastOpenError,
                    $"[DMX] FTD2XX.dll not available: {_dllMissingReason}");
                return DmxOpenResult.DllMissing;
            }

            // Enumerate connected FTDI devices.
            int listStatus = FT_CreateDeviceInfoList(out uint numDevices);
            if (listStatus != FT_OK || numDevices == 0)
                return DmxOpenResult.DeviceNotFound;

            // Search for an ENTTEC USB Pro by description substring.
            uint deviceIndex = uint.MaxValue;
            var serialBuf     = new byte[16];
            var descBuf       = new byte[64];

            for (uint i = 0; i < numDevices; i++)
            {
                int detailStatus = FT_GetDeviceInfoDetail(
                    i,
                    out _,
                    out _,
                    out _,
                    out _,
                    serialBuf,
                    descBuf,
                    out _);

                if (detailStatus != FT_OK) continue;

                string desc = System.Text.Encoding.ASCII.GetString(descBuf).TrimEnd('\0');
                if (desc.Contains(EnttecDescription, StringComparison.OrdinalIgnoreCase))
                {
                    deviceIndex = i;
                    break;
                }
            }

            if (deviceIndex == uint.MaxValue)
                return DmxOpenResult.DeviceNotFound;

            // Open the device.
            int openStatus = FT_Open(deviceIndex, out IntPtr handle);
            if (openStatus != FT_OK)
            {
                LogOnce(ref _lastOpenError,
                    $"[DMX] FT_Open failed (status={openStatus}). Device found but could not be opened.");
                return DmxOpenResult.OpenFailed;
            }

            // Purge Rx and Tx buffers before use.
            int purgeStatus = FT_Purge(handle, FtPurgeBoth);
            if (purgeStatus != FT_OK)
            {
                FT_Close(handle);
                LogOnce(ref _lastOpenError,
                    $"[DMX] FT_Purge failed (status={purgeStatus}).");
                return DmxOpenResult.OpenFailed;
            }

            // Send the ENTTEC mode-set command to enable DMX output.
            if (!SendModeCommand(handle))
            {
                FT_Close(handle);
                LogOnce(ref _lastOpenError,
                    "[DMX] Mode-set command failed — device may not be an ENTTEC USB Pro.");
                return DmxOpenResult.OpenFailed;
            }

            _handle   = handle;
            IsOpen    = true;
            _lastOpenError = null; // reset so future errors are reported fresh
            _info?.Invoke("[DMX] ENTTEC USB Pro opened successfully.");
            return DmxOpenResult.Success;
        }
        catch (DllNotFoundException ex)
        {
            _isDllAvailable    = false;
            _dllMissingReason  = $"DllNotFoundException: {ex.Message}";
            LogOnce(ref _lastOpenError, $"[DMX] FTD2XX.dll not found: {ex.Message}");
            return DmxOpenResult.DllMissing;
        }
        catch (BadImageFormatException ex)
        {
            _isDllAvailable    = false;
            _dllMissingReason  = $"BadImageFormatException: {ex.Message}";
            LogOnce(ref _lastOpenError,
                $"[DMX] FTD2XX.dll architecture mismatch (32/64-bit): {ex.Message}");
            return DmxOpenResult.DllMissing;
        }
        catch (EntryPointNotFoundException ex)
        {
            _isDllAvailable    = false;
            _dllMissingReason  = $"EntryPointNotFoundException: {ex.Message}";
            LogOnce(ref _lastOpenError,
                $"[DMX] FTD2XX.dll missing expected export: {ex.Message}");
            return DmxOpenResult.DllMissing;
        }
        catch (Exception ex)
        {
            LogOnce(ref _lastOpenError,
                $"[DMX] Unexpected exception in TryOpen: {ex.GetType().Name}: {ex.Message}");
            return DmxOpenResult.OpenFailed;
        }
    }

    /// <summary>
    /// Closes the FTDI device handle. Idempotent — safe to call when not open.
    /// </summary>
    /// <remarks>
    /// All exceptions from <c>FT_Close</c> are swallowed. The handle is always
    /// reset to <see cref="IntPtr.Zero"/> and <see cref="IsOpen"/> set to false.
    /// </remarks>
    public void Close()
    {
        IsOpen = false;
        if (_handle == IntPtr.Zero) return;

        try { FT_Close(_handle); }
        catch { /* best-effort */ }
        finally { _handle = IntPtr.Zero; }
    }

    /// <summary>
    /// Copies <paramref name="universe512"/> into the pre-allocated packet buffer and
    /// transmits the full 518-byte ENTTEC frame to the hardware.
    /// </summary>
    /// <param name="universe512">
    /// Exactly 512 bytes of DMX channel data (channel 1 at index 0, channel 512 at index 511).
    /// </param>
    /// <returns>
    /// <c>true</c> if the frame was written successfully; <c>false</c> if the underlying
    /// <c>FT_Write</c> call reported a failure or an exception occurred.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// Thrown if <paramref name="universe512"/> is not exactly 512 bytes. This is a
    /// programming error — the caller is responsible for correct sizing.
    /// </exception>
    public bool TrySend(ReadOnlySpan<byte> universe512)
    {
        if (universe512.Length != 512)
            throw new ArgumentException(
                $"universe512 must be exactly 512 bytes; got {universe512.Length}.",
                nameof(universe512));

        // Nothing to write to without an open handle; never hand a null handle to native code.
        if (!IsOpen || _handle == IntPtr.Zero)
        {
            IsOpen = false;
            return false;
        }

        try
        {
            // Copy 512 channel bytes into the packet at offset 5 (after the 5-byte header).
            universe512.CopyTo(_txPacket.AsSpan(5, 512));

            int writeStatus = FT_Write(_handle, _pinnedPtr, TxPacketSize, out uint written);
            if (writeStatus != FT_OK || written != TxPacketSize)
            {
                Close();   // a failed write must not leave the native handle open
                return false;
            }

            return true;
        }
        catch (Exception)
        {
            Close();
            return false;
        }
    }

    /// <summary>
    /// Closes the device and frees the pinned GC handle for the transmit buffer.
    /// </summary>
    public void Dispose()
    {
        Close();
        if (_pinnedPacket.IsAllocated)
            _pinnedPacket.Free();
    }

    // -------------------------------------------------------------------------
    // Private helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Checks whether FTD2XX.dll is available in System32, the application base directory,
    /// or the current directory. The result is cached by the constructor.
    /// </summary>
    private static bool CheckDllAvailability(out string? reason)
    {
        const string dllName = "FTD2XX.dll";

        string system32   = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System), dllName);
        string appDir     = Path.Combine(
            AppContext.BaseDirectory, dllName);
        string currentDir = Path.Combine(
            Directory.GetCurrentDirectory(), dllName);

        if (File.Exists(system32) || File.Exists(appDir) || File.Exists(currentDir))
        {
            reason = null;
            return true;
        }

        reason = $"Not found in System32 ({system32}), app dir ({appDir}), or current dir ({currentDir}).";
        return false;
    }

    /// <summary>
    /// Sends the ENTTEC USB Pro mode-set command over the given handle.
    /// Returns false if the write fails or is incomplete.
    /// </summary>
    private bool SendModeCommand(IntPtr handle)
    {
        try
        {
            var cmd = SetDmxModeCommand;
            unsafe
            {
                fixed (byte* ptr = cmd)
                {
                    int status = FT_Write(handle, (IntPtr)ptr, (uint)cmd.Length, out uint written);
                    return status == FT_OK && written == (uint)cmd.Length;
                }
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Logs <paramref name="message"/> via <see cref="_error"/> only if it differs from
    /// <paramref name="last"/>. After logging, <paramref name="last"/> is updated so
    /// the same message is suppressed on subsequent calls.
    /// </summary>
    private void LogOnce(ref string? last, string message)
    {
        if (last == message) return;
        last = message;
        _error?.Invoke(message);
    }
}
