using Aurora.Audio.Internal;
using NAudio.Wave;

namespace Aurora.Audio;

/// <summary>Timing and recovery parameters. Production uses the defaults; tests shrink them.</summary>
internal sealed record AudioServiceOptions
{
    public AudioIngestOptions Ingest { get; init; } = new();
    public int PumpMilliseconds { get; init; } = 5;
    /// <summary>No snapshot published for this long means the analysis thread is stalled.</summary>
    public double StallSeconds { get; init; } = 1.0;
    /// <summary>The capture thread wakes at least every 100 ms; silence from it for this long means it is hung.</summary>
    public double CaptureHangSeconds { get; init; } = 1.0;
    public double FirstRetrySeconds { get; init; } = 0.25;
    public double MaxFastRetrySeconds { get; init; } = 5.0;
    public int FastAttempts { get; init; } = 8;
    /// <summary>After the fast attempts, one try per this interval (rate-bounded, indefinitely, until Stop).</summary>
    public double SlowRetrySeconds { get; init; } = 30.0;
    public int PacketQueueCapacity { get; init; } = 256;
    public int JournalCapacity { get; init; } = 1024;
}

/// <summary>
/// Concrete implementation of <see cref="IAudioService"/>.
/// </summary>
/// <remarks>
/// <para><b>Threads.</b> Three, with strictly separated roles. The <i>capture thread</i> (inside the packet source) only
/// copies device packets into a preallocated queue. The <i>analysis thread</i> owns all DSP state: it decodes, bridges gaps,
/// runs the pipeline and publishes. The <i>supervisor thread</i> watches for capture faults and re-establishes the capture
/// with bounded retries. Consumers read lock-free: <see cref="Latest"/>, <see cref="Timeline"/> and <see cref="EventStream"/>.</para>
/// <para><b>Time.</b> Musical timing is derived from sample positions and device packet timestamps through the
/// <see cref="AudioClock"/>; no event time is read from a wall clock. See <c>Specs.Reference/Audio/09-Stage1-Foundation.md</c>.</para>
/// </remarks>
public sealed class AudioService : IAudioService, IDisposable
{
    private readonly AudioSnapshotStore _store = new();
    private readonly AudioEventBus _bus = new();                // legacy subscription bus, kept for existing consumers
    private readonly AudioEventJournal _journal;
    private readonly BeatTimeline _timeline = new();
    private readonly IMonotonicClock _clock;
    private readonly Func<IAudioPacketSource> _sourceFactory;
    private readonly AudioServiceOptions _opt;

    private readonly object _lifecycle = new();
    private bool _running;
    private PacketQueue _queue = null!;
    private AudioIngest? _ingest;
    private IAudioPacketSource? _source;
    private Thread? _analysis, _supervisor;
    private volatile bool _stop;
    private readonly ManualResetEventSlim _faultSignal = new(false);
    private Exception? _fault;
    private long _lastPublishTicks;
    private int _recoveryAttempts;
    private string? _lastFault;
    private int _lastEpoch;
    private int _lastGridEpoch;

    // legacy event-bus state
    private MusicEnergyState _prevSection = MusicEnergyState.Unknown;
    private bool _prevSilent;
    private float _prevBpm;

    public AudioService() : this(() => new WasapiLoopbackSource(), SystemMonotonicClock.Instance, new AudioServiceOptions()) { }

    internal AudioService(Func<IAudioPacketSource> sourceFactory, IMonotonicClock clock, AudioServiceOptions options)
    {
        _sourceFactory = sourceFactory;
        _clock = clock;
        _opt = options;
        _journal = new AudioEventJournal(options.JournalCapacity);
    }

    public AudioSnapshot? Latest => _store.Latest;
    public IAudioEventBus Events => _bus;
    public IAudioEventStream EventStream => _journal;
    public IAudioTimeline Timeline => _timeline;
    public AudioTime Now => _clock.Now;

    public AudioAvailability Availability
    {
        get
        {
            if (!_running) return AudioAvailability.Stopped;
            var ing = _ingest;
            if (ing == null) return AudioAvailability.Starting;
            // A stalled analysis thread cannot report its own stall; the reader does.
            if (_clock.Now.SecondsSince(new AudioTime(Volatile.Read(ref _lastPublishTicks))) > _opt.StallSeconds && Volatile.Read(ref _lastPublishTicks) != 0)
                return AudioAvailability.Interrupted;
            return ing.Availability;
        }
    }

    public AudioStatus Status
    {
        get
        {
            var ing = _ingest;
            var snap = _store.Latest;
            return new AudioStatus
            {
                IsRunning = _running,
                IsConnected = _running && Availability is not (AudioAvailability.Interrupted or AudioAvailability.Stopped),
                DeviceName = _source?.DeviceName,
                CurrentBpm = snap?.Rhythm.Bpm.Bpm ?? 0f,
                SignalQuality = snap?.Quality.SignalQuality ?? 0f,
                DroppedEventCount = _bus.DroppedEventCount,
                Availability = Availability,
                SilenceSource = ing?.SilenceSource ?? SilenceSource.None,
                Epoch = ing?.Epoch ?? _lastEpoch,
                SampleRate = ing?.SampleRate ?? 0,
                RecoveryAttempts = Volatile.Read(ref _recoveryAttempts),
                LastFault = _lastFault,
                PacketsAccepted = ing?.Stats.PacketsAccepted ?? 0,
                PacketsDropped = _queue?.Dropped ?? 0,
                SyntheticSeconds = ing == null ? 0 : (double)ing.Stats.SyntheticSamples / Math.Max(1, ing.SampleRate),
                OverlapSamplesTrimmed = ing?.Stats.OverlapSamplesTrimmed ?? 0,
                ClockSource = ing?.Clock.Source ?? ClockSource.None,
                ClockDriftPpm = ing?.Clock.DriftPpm ?? 0,
                ClockResidualMicros = ing?.Clock.ResidualRmsMicros ?? 0,
                StampLeadSeconds = ing?.Stats.StampLeadSeconds ?? 0,
                UsesDeviceTimestamps = _source?.ProvidesTimestamps ?? false,
            };
        }
    }

    // ── lifecycle ──────────────────────────────────────────────────────────

    public Task StartAsync()
    {
        lock (_lifecycle)
        {
            if (_running) return Task.CompletedTask;

            _queue = new PacketQueue(_opt.PacketQueueCapacity);
            _stop = false;
            _fault = null;
            _faultSignal.Reset();
            _recoveryAttempts = 0;
            _lastFault = null;
            _prevSection = MusicEnergyState.Unknown; _prevSilent = false; _prevBpm = 0f;

            // The first open is synchronous: a machine with no usable output fails loudly, as before.
            var source = _sourceFactory();
            try { source.Start(_queue, _clock, OnSourceFault); }
            catch { source.Dispose(); throw; }
            _source = source;

            _ingest = CreateIngest(source.Format.SampleRate);
            Volatile.Write(ref _lastPublishTicks, _clock.Now.Ticks);
            _running = true;

            _analysis = new Thread(AnalysisLoop) { IsBackground = true, Name = "Aurora.Audio.Analysis", Priority = ThreadPriority.AboveNormal };
            _supervisor = new Thread(SupervisorLoop) { IsBackground = true, Name = "Aurora.Audio.Supervisor" };
            _analysis.Start();
            _supervisor.Start();
        }
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        lock (_lifecycle) StopCore();
        return Task.CompletedTask;
    }

    private void StopCore()
    {
        if (!_running) return;
        _stop = true;
        _faultSignal.Set();
        _queue.Poke();
        try { _source?.Stop(); } catch { }
        _analysis?.Join(2000);
        _supervisor?.Join(2000);
        try { _source?.Dispose(); } catch { }
        _source = null;

        var ing = _ingest;
        if (ing != null) { _lastEpoch = ing.Epoch; _lastGridEpoch = _timeline.Grid.GridEpoch; ing.SetStopped(); ing.Pump(_clock.Now); }
        _running = false;
        _analysis = _supervisor = null;
    }

    public void Dispose()
    {
        lock (_lifecycle) StopCore();
        _bus.Dispose();
    }

    private AudioIngest CreateIngest(int sampleRate) =>
        new(sampleRate, _clock, _journal, _timeline, OnSnapshot, _opt.Ingest, startEpoch: _lastEpoch, startGridEpoch: _lastGridEpoch);

    // ── analysis thread ────────────────────────────────────────────────────

    private void AnalysisLoop()
    {
        var queue = _queue;
        while (!_stop)
        {
            queue.Wait(_opt.PumpMilliseconds);
            var ing = _ingest!;
            AudioPacket? p;
            while ((p = queue.Peek()) != null)
            {
                try
                {
                    if (p.Format.SampleRate != ing.SampleRate)
                    {
                        _lastEpoch = ing.Epoch; _lastGridEpoch = _timeline.Grid.GridEpoch;
                        ing = _ingest = CreateIngest(p.Format.SampleRate);      // a different device with a different rate: a new epoch on a new pipeline
                    }
                    ing.Accept(p);
                }
                catch (Exception ex) { _lastFault = $"Analysis error: {ex.Message}"; }
                finally { queue.Release(); }
            }
            try { ing.Pump(_clock.Now); } catch (Exception ex) { _lastFault = $"Analysis error: {ex.Message}"; }
        }
    }

    private void OnSnapshot(AudioSnapshot snapshot)
    {
        _store.Write(snapshot);
        Volatile.Write(ref _lastPublishTicks, snapshot.ProducedAt.Ticks);
        DispatchEvents(snapshot, snapshot.Rhythm.Beat, snapshot.Energy.Percussion);
    }

    // ── supervisor: bounded-retry recovery ─────────────────────────────────

    private void OnSourceFault(Exception ex)
    {
        _fault = ex;
        _faultSignal.Set();
    }

    private void SupervisorLoop()
    {
        while (!_stop)
        {
            // Wait for a reported fault, or notice a hung capture thread.
            bool faulted = _faultSignal.Wait(250);
            if (_stop) break;
            if (!faulted)
            {
                var src = _source;
                if (src != null && _clock.Now.SecondsSince(src.LastActivity) > _opt.CaptureHangSeconds)
                    _fault = new AudioSourceFault("The capture thread stopped responding.");
                else continue;
            }
            _faultSignal.Reset();

            var ing = _ingest!;
            ing.SetInterrupted(true);
            _lastFault = _fault?.Message ?? "capture fault";
            try { _source?.Stop(); _source?.Dispose(); } catch { }
            _source = null;

            int attempt = 0;
            while (!_stop)
            {
                double delay = attempt < _opt.FastAttempts
                    ? Math.Min(_opt.MaxFastRetrySeconds, _opt.FirstRetrySeconds * Math.Pow(2, attempt))
                    : _opt.SlowRetrySeconds;
                if (_faultSignal.Wait(TimeSpan.FromSeconds(delay)) && _stop) break;
                _faultSignal.Reset();
                if (_stop) break;

                attempt++;
                Interlocked.Increment(ref _recoveryAttempts);
                IAudioPacketSource? next = null;
                try
                {
                    next = _sourceFactory();
                    next.Start(_queue, _clock, OnSourceFault);
                    _source = next;
                    ing.RequestRestartEpoch();           // consumed on the analysis thread before the first new packet
                    ing.SetInterrupted(false);
                    _lastFault = null;
                    break;
                }
                catch (Exception ex)
                {
                    _lastFault = $"Recovery attempt {attempt} failed: {ex.Message}";
                    try { next?.Dispose(); } catch { }
                }
            }
        }
    }

    // ── legacy event bus (unchanged semantics) ─────────────────────────────

    private void DispatchEvents(AudioSnapshot snap, BeatState beat, PercussionState? perc)
    {
        if (beat.IsBeat)
            _bus.Publish(new BeatEvent(snap.CapturedAt, snap.Rhythm.Bpm.Bpm,
                beat.Confidence, beat.Phase, beat.BeatInBar, beat.IsBarBoundary));

        if (beat.IsBarBoundary)
            _bus.Publish(new BarEvent(snap.CapturedAt, (int)(beat.BeatCount / 4)));

        float newBpm = snap.Rhythm.Bpm.Bpm;
        if (Math.Abs(newBpm - _prevBpm) > 2f && _prevBpm > 0)
            _bus.Publish(new BpmChangedEvent(snap.CapturedAt, _prevBpm, newBpm));
        _prevBpm = newBpm;

        bool nowSilent = snap.Quiet.IsSilent;
        if (nowSilent && !_prevSilent)
            _bus.Publish(new SilenceStartedEvent(snap.CapturedAt));
        else if (!nowSilent && _prevSilent)
            _bus.Publish(new SilenceEndedEvent(snap.CapturedAt, snap.Quiet.Duration));
        _prevSilent = nowSilent;

        if (snap.Energy.Section != _prevSection && _prevSection != MusicEnergyState.Unknown)
            _bus.Publish(new EnergyStateChangedEvent(snap.CapturedAt,
                _prevSection, snap.Energy.Section, snap.Energy.SectionConfidence));
        _prevSection = snap.Energy.Section;

        if (perc != null)
        {
            if (perc.Value.IsKick)   _bus.Publish(new KickEvent(snap.CapturedAt, perc.Value.KickStrength));
            if (perc.Value.IsSnare)  _bus.Publish(new SnareEvent(snap.CapturedAt, perc.Value.SnareStrength));
            if (perc.Value.IsHiHat)  _bus.Publish(new HatEvent(snap.CapturedAt, perc.Value.HiHatStrength));
            if (perc.Value.IsImpact) _bus.Publish(new ImpactEvent(snap.CapturedAt, perc.Value.ImpactStrength));
        }
    }

    /// <summary>Mono conversion of one capture buffer (float32 or PCM). Retained for existing callers and replay tooling.</summary>
    internal static float[] ConvertToMono(byte[] buffer, int bytesRecorded, WaveFormat fmt)
    {
        var norm = PcmDecoder.Normalise(fmt);
        int frames = bytesRecorded / norm.BlockAlign;
        var result = new float[frames];
        PcmDecoder.ToMono(buffer.AsSpan(0, frames * norm.BlockAlign), frames, norm, result);
        return result;
    }
}
