using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Aurora.Audio;

/// <summary>Where the capture thread puts what the device delivers.</summary>
internal interface IAudioPacketSource : IDisposable
{
    string DeviceName { get; }
    WaveFormat Format { get; }
    /// <summary>True if packets carry device timestamps (the clock is then driven by them, not by arrival).</summary>
    bool ProvidesTimestamps { get; }
    /// <summary>Last time the capture thread was known to be alive (it wakes at least every 100 ms). For the watchdog.</summary>
    AudioTime LastActivity { get; }

    /// <summary>Opens the device and starts delivering into <paramref name="queue"/>; throws if it cannot. <paramref name="onFault"/> is called once, from any thread, if capture later fails.</summary>
    void Start(PacketQueue queue, IMonotonicClock clock, Action<Exception> onFault);
    void Stop();
}

internal sealed class AudioSourceFault : Exception
{
    public AudioSourceFault(string message) : base(message) { }
}

/// <summary>
/// WASAPI shared-mode loopback capture of the default render endpoint using NAudio's low-level
/// <see cref="AudioClient"/>/<see cref="AudioCaptureClient"/>: event-driven where the system allows it, with
/// per-packet device position, QPC timestamp and buffer flags.
/// </summary>
/// <remarks>
/// <para>The capture thread does only this: wait for the engine's event (or poll), take each packet's pointer,
/// timestamp and flags, copy the bytes into a preallocated <see cref="PacketQueue"/> slot, and release the device
/// buffer. No decoding, no analysis, no allocation in steady state, no locks.</para>
/// <para><b>Timestamps.</b> <c>qpcPosition</c> (100 ns units, the QPC domain) is converted to <see cref="AudioTime"/>.
/// On the reference machine (Stage 0 and Stage 1 measurements) a loopback packet's stamp lies ≈20 ms after the moment
/// it reaches the application: it is the endpoint's <i>presentation</i> time for the packet, not its capture time.
/// Nothing here adds or subtracts that lead.</para>
/// <para><b>Fallback.</b> If the event-driven initialisation is refused, the same loop runs polled every 5 ms (packets
/// still carry device timestamps, measured identical in precision). There is no fallback to callback-arrival timing.</para>
/// <para><b>Faults.</b> Any exception from the device (including device invalidation), and a change of default render
/// endpoint or removal/disabling of the captured one, ends the capture and is reported once through the fault callback;
/// the supervisor in <c>AudioService</c> decides what happens next.</para>
/// </remarks>
internal sealed class WasapiLoopbackSource : IAudioPacketSource, IMMNotificationClient
{
    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _device;
    private AudioClient? _client;
    private AudioCaptureClient? _capture;
    private EventWaitHandle? _event;
    private Thread? _thread;
    private volatile bool _stop;
    private long _lastActivityTicks;
    private int _faulted;
    private Action<Exception>? _onFault;
    private WaveFormat _format = null!;
    private string _deviceId = "";

    public string DeviceName { get; private set; } = "Default Loopback";
    public WaveFormat Format => _format;
    public bool ProvidesTimestamps => true;
    public bool EventDriven { get; private set; }
    public AudioTime LastActivity => new(Volatile.Read(ref _lastActivityTicks));

    public void Start(PacketQueue queue, IMonotonicClock clock, Action<Exception> onFault)
    {
        _onFault = onFault;
        _stop = false;
        _enumerator = new MMDeviceEnumerator();
        _device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        _deviceId = _device.ID;
        DeviceName = _device.FriendlyName;

        // A mix format the decoder cannot read is a fault here, not garbage later.
        WaveFormat mix;
        using (var probe = _device.AudioClient) mix = probe.MixFormat;
        _format = PcmDecoder.Normalise(mix);

        EventDriven = true;
        try { OpenClient(mix, eventDriven: true); }
        catch (Exception)
        {
            // refused (older systems do not allow event-driven loopback): same loop, polled
            _client?.Dispose(); _event?.Dispose(); _client = null; _event = null;
            EventDriven = false;
            OpenClient(mix, eventDriven: false);
        }

        _capture = _client!.AudioCaptureClient;
        Volatile.Write(ref _lastActivityTicks, clock.Now.Ticks);
        _enumerator.RegisterEndpointNotificationCallback(this);
        _client.Start();
        _thread = new Thread(() => Loop(queue, clock)) { IsBackground = true, Name = "Aurora.Audio.Capture", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    private void OpenClient(WaveFormat mix, bool eventDriven)
    {
        _client = _device!.AudioClient;
        var flags = AudioClientStreamFlags.Loopback | (eventDriven ? AudioClientStreamFlags.EventCallback : AudioClientStreamFlags.None);
        _client.Initialize(AudioClientShareMode.Shared, flags, 1_000_000, 0, mix, Guid.Empty);
        if (eventDriven)
        {
            _event = new EventWaitHandle(false, EventResetMode.AutoReset);
            _client.SetEventHandle(_event.SafeWaitHandle.DangerousGetHandle());
        }
    }

    private void Loop(PacketQueue queue, IMonotonicClock clock)
    {
        try
        {
            int blockAlign = _format.BlockAlign;
            while (!_stop)
            {
                if (_event != null) _event.WaitOne(100); else Thread.Sleep(5);
                var arrival = clock.Now;
                Volatile.Write(ref _lastActivityTicks, arrival.Ticks);
                if (_stop) break;

                while (_capture!.GetNextPacketSize() > 0)
                {
                    IntPtr data = _capture.GetBuffer(out int frames, out AudioClientBufferFlags bf, out long devicePos, out long qpc100ns);
                    try
                    {
                        int bytes = frames * blockAlign;
                        var slot = queue.BeginWrite(bytes);
                        if (slot == null) continue;                       // queue full: counted by the queue; the consumer will see a gap
                        bool silent = (bf & AudioClientBufferFlags.Silent) != 0;
                        if (!silent) Marshal.Copy(data, slot.Data, 0, bytes);
                        slot.Bytes = bytes; slot.Frames = frames; slot.DevicePosition = devicePos;
                        slot.Flags = (silent ? PacketFlags.Silent : 0)
                                   | ((bf & AudioClientBufferFlags.DataDiscontinuity) != 0 ? PacketFlags.Discontinuity : 0)
                                   | ((bf & AudioClientBufferFlags.TimestampError) != 0 ? PacketFlags.TimestampError : 0);
                        slot.HasStamp = qpc100ns > 0;
                        slot.Stamp = FromQpc100ns(qpc100ns);
                        slot.Arrival = arrival;
                        slot.Format = _format;
                        queue.Commit();
                    }
                    finally { _capture.ReleaseBuffer(frames); }
                }
            }
        }
        catch (Exception ex) { Fault(ex); }
    }

    /// <summary>QPC position (100 ns units) → <see cref="AudioTime"/> ticks, without overflow.</summary>
    internal static AudioTime FromQpc100ns(long qpc)
    {
        long f = AudioTime.TicksPerSecond;
        if (f == 10_000_000) return new AudioTime(qpc);
        return new AudioTime(qpc / 10_000_000 * f + qpc % 10_000_000 * f / 10_000_000);
    }

    private void Fault(Exception ex)
    {
        if (_stop) return;
        if (Interlocked.Exchange(ref _faulted, 1) == 0) _onFault?.Invoke(ex);
    }

    public void Stop()
    {
        _stop = true;
        _event?.Set();
        if (_thread != null && Thread.CurrentThread != _thread) _thread.Join(2000);
        try { _client?.Stop(); } catch { /* device may already be gone */ }
        try { _enumerator?.UnregisterEndpointNotificationCallback(this); } catch { }
    }

    public void Dispose()
    {
        Stop();
        _event?.Dispose(); _client?.Dispose(); _device?.Dispose(); _enumerator?.Dispose();
        _event = null; _client = null; _device = null; _enumerator = null;
    }

    // ── endpoint notifications: follow the default device, notice loss ─────

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia && defaultDeviceId != _deviceId)
            Fault(new AudioSourceFault("The default output device changed."));
    }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState)
    {
        if (deviceId == _deviceId && newState != DeviceState.Active)
            Fault(new AudioSourceFault($"The capture device became {newState}."));
    }

    public void OnDeviceRemoved(string deviceId)
    {
        if (deviceId == _deviceId) Fault(new AudioSourceFault("The capture device was removed."));
    }

    public void OnDeviceAdded(string pwstrDeviceId) { }
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
}
