using System.Diagnostics;
using NAudio.Wave;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage1;

/// <summary>A packet source that behaves like the loopback device (10 ms packets stamped 20 ms ahead) without hardware.</summary>
internal sealed class FakeSource : IAudioPacketSource
{
    public const int Fs = 48000;
    private readonly float[]? _signal;
    private readonly bool _failStart;
    private readonly bool _deliver;
    private readonly bool _freezeActivity;
    private Thread? _thread;
    private volatile bool _stop;
    private Action<Exception>? _onFault;
    private IMonotonicClock _clock = SystemMonotonicClock.Instance;
    private long _lastActivity;
    public int StartCalls, StopCalls;

    public FakeSource(float[]? signal = null, bool failStart = false, bool deliver = true, bool freezeActivity = false)
    { _signal = signal; _failStart = failStart; _deliver = deliver; _freezeActivity = freezeActivity; }

    public string DeviceName => "Fake loopback";
    public WaveFormat Format { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Fs, 2);
    public bool ProvidesTimestamps => true;
    public AudioTime LastActivity => new(Interlocked.Read(ref _lastActivity));

    public void Start(PacketQueue queue, IMonotonicClock clock, Action<Exception> onFault)
    {
        StartCalls++;
        if (_failStart) throw new AudioSourceFault("no endpoint");
        _clock = clock; _onFault = onFault;
        Interlocked.Exchange(ref _lastActivity, clock.Now.Ticks);
        var origin = clock.Now;
        _thread = new Thread(() =>
        {
            long pos = 0;
            while (!_stop)
            {
                // wait until the packet's last sample exists, as the real device would
                var due = origin.AddSeconds((pos + 480) / (double)Fs);
                while (!_stop && clock.Now < due) Thread.Sleep(1);
                if (_stop) break;
                if (!_freezeActivity) Interlocked.Exchange(ref _lastActivity, clock.Now.Ticks);
                if (_deliver)
                {
                    var slot = queue.BeginWrite(480 * 8);
                    if (slot != null)
                    {
                        for (int i = 0; i < 480; i++)
                        {
                            float v = _signal == null ? 0f : _signal[(pos + i) % _signal.Length];
                            BitConverter.TryWriteBytes(slot.Data.AsSpan(i * 8, 4), v);
                            BitConverter.TryWriteBytes(slot.Data.AsSpan(i * 8 + 4, 4), v);
                        }
                        slot.Bytes = 480 * 8; slot.Frames = 480; slot.Format = Format; slot.Flags = PacketFlags.None;
                        slot.DevicePosition = pos; slot.HasStamp = true;
                        slot.Stamp = origin.AddSeconds(0.020 + pos / (double)Fs);
                        slot.Arrival = clock.Now;
                        queue.Commit();
                    }
                }
                pos += 480;
            }
        }) { IsBackground = true, Name = "FakeSource" };
        _thread.Start();
    }

    public void Fault() { _stop = true; _onFault?.Invoke(new AudioSourceFault("device removed")); }
    public void Stop() { StopCalls++; _stop = true; _thread?.Join(1000); }
    public void Dispose() => Stop();
}

public class ServiceLifecycleTests
{
    private static readonly AudioServiceOptions Fast = new()
    {
        FirstRetrySeconds = 0.05, MaxFastRetrySeconds = 0.2, FastAttempts = 3, SlowRetrySeconds = 0.4,
        StallSeconds = 1.0, CaptureHangSeconds = 0.4,
        Ingest = new AudioIngestOptions { StartingGraceSeconds = 0.3 },
    };

    private static bool WaitFor(Func<bool> cond, double seconds = 5)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds) { if (cond()) return true; Thread.Sleep(5); }
        return cond();
    }

    private static AudioService Make(Func<IAudioPacketSource> factory, AudioServiceOptions? o = null) =>
        new(factory, SystemMonotonicClock.Instance, o ?? Fast);

    [Fact]
    public async Task StartStop_RepeatedCycles_AreCleanAndEpochsAdvance()
    {
        var created = new List<FakeSource>();
        using var svc = Make(() => { var s = new FakeSource(); created.Add(s); return s; });
        int threadsBefore = 0; int lastEpoch = 0; var epochs = new List<int>();
        for (int i = 0; i < 20; i++)
        {
            await svc.StartAsync();
            svc.Availability.Should().NotBe(AudioAvailability.Stopped);
            WaitFor(() => svc.Latest != null && svc.Latest.Epoch > lastEpoch).Should().BeTrue($"cycle {i}: a snapshot of a new epoch is published");
            lastEpoch = svc.Latest!.Epoch; epochs.Add(lastEpoch);
            await svc.StopAsync();
            svc.Availability.Should().Be(AudioAvailability.Stopped);
            if (i == 2) threadsBefore = Process.GetCurrentProcess().Threads.Count;
        }
        epochs.Should().BeInAscendingOrder().And.OnlyHaveUniqueItems("every start is a new epoch");
        created.Should().OnlyContain(s => s.StartCalls == 1 && s.StopCalls >= 1, "every source is started once and stopped");
        WaitFor(() => Process.GetCurrentProcess().Threads.Count <= threadsBefore + 3, 3).Should().BeTrue("no threads leak across cycles");
        svc.Status.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task StartingTwice_IsHarmless_AndStoppingTwice_IsHarmless()
    {
        using var svc = Make(() => new FakeSource());
        await svc.StartAsync(); await svc.StartAsync();
        await svc.StopAsync(); await svc.StopAsync();
        svc.Availability.Should().Be(AudioAvailability.Stopped);
    }

    [Fact]
    public async Task StartFailure_Throws_LeavesServiceStopped_AndCanStartAgain()
    {
        bool fail = true;
        using var svc = Make(() => new FakeSource(failStart: fail));
        Func<Task> act = () => svc.StartAsync();
        await act.Should().ThrowAsync<AudioSourceFault>();
        svc.Availability.Should().Be(AudioAvailability.Stopped);
        svc.Status.IsRunning.Should().BeFalse();
        fail = false;
        await svc.StartAsync();
        WaitFor(() => svc.Latest != null).Should().BeTrue();
        await svc.StopAsync();
    }

    [Fact]
    public async Task AnIdleDevice_ReportsSilentBeforeItsFirstSnapshot_WhichIsTheFlaggedSyntheticFirstHop()
    {
        using var svc = Make(() => new FakeSource(deliver: false));
        await svc.StartAsync();
        svc.Latest.Should().BeNull("no hop has been processed yet");
        svc.Availability.Should().Be(AudioAvailability.Starting);

        WaitFor(() => svc.Availability == AudioAvailability.Silent || svc.Latest != null, 4).Should().BeTrue();
        WaitFor(() => svc.Latest != null, 2).Should().BeTrue();
        var first = svc.Latest!;
        first.FrameId.Should().BeLessThan(5, "this is among the first hops of the stream");
        first.Availability.Should().Be(AudioAvailability.Silent);
        (first.Flags & FrameFlags.Synthetic).Should().Be(FrameFlags.Synthetic);
        svc.Status.SilenceSource.Should().Be(SilenceSource.NoPackets);
        await svc.StopAsync();
    }

    // The bridge across a fault starts ~90 ms after the last packet (idle-before-fill + fill hold-off). A recovery that
    // opens the new source sooner begins the new epoch first, so the old epoch may carry no synthetic hop at all: that is
    // correct (the gap is discarded with the epoch), it is not something a test may require. What must hold at any retry
    // timing is that synthetic hops never leak into the new epoch.
    [Theory]
    [InlineData(0.05)]   // faster than the bridge: new epoch before any synthetic hop
    [InlineData(0.40)]   // slower than the bridge: the interruption is bridged first
    public async Task ADeviceFault_RecoversIntoANewEpoch_AndBridgeHopsNeverLeakIntoIt(double firstRetrySeconds)
    {
        var sources = new List<FakeSource>();
        using var svc = Make(() => { var s = new FakeSource(); sources.Add(s); return s; },
            Fast with { FirstRetrySeconds = firstRetrySeconds, MaxFastRetrySeconds = Math.Max(Fast.MaxFastRetrySeconds, firstRetrySeconds) });
        await svc.StartAsync();
        WaitFor(() => svc.Latest != null && svc.Latest.Availability is AudioAvailability.Live or AudioAvailability.Silent).Should().BeTrue();
        int epoch0 = svc.Latest!.Epoch;

        long lastId = -1;
        bool Observe(out AudioSnapshot s)
        {
            s = svc.Latest!;
            if (s.FrameId == lastId) return false;
            lastId = s.FrameId; return true;
        }
        sources[0].Fault();
        var sw = Stopwatch.StartNew();
        int bridgeHopsInOldEpoch = 0;
        while (sw.Elapsed.TotalSeconds < 5 && (sources.Count < 2 || svc.Latest!.Epoch <= epoch0))
        {
            if (Observe(out var s) && (s.Flags & FrameFlags.Synthetic) != 0 && s.Epoch == epoch0) bridgeHopsInOldEpoch++;
            Thread.Sleep(1);
        }
        svc.Latest!.Epoch.Should().BeGreaterThan(epoch0, "recovery begins a new epoch");
        // after the epoch change, hops of the new epoch are never the old interruption's synthetic bridge
        var until = Stopwatch.StartNew();
        while (until.Elapsed.TotalSeconds < 0.3)
        {
            if (Observe(out var s) && s.Epoch > epoch0)
                (s.Flags & FrameFlags.Synthetic).Should().Be(FrameFlags.None, "the new epoch starts from genuine audio");
            Thread.Sleep(1);
        }
        if (firstRetrySeconds >= 0.3) bridgeHopsInOldEpoch.Should().BeGreaterThan(0, "a slow recovery is bridged with flagged synthetic hops first");
        await svc.StopAsync();
    }

    [Fact]
    public async Task ADeviceFault_BecomesInterrupted_ThenRecoversIntoANewEpoch()
    {
        var sources = new List<FakeSource>();
        // first retry after 400 ms: later than the ~90 ms before the bridge begins, so the interruption is observably bridged
        using var svc = Make(() => { var s = new FakeSource(); sources.Add(s); return s; },
            Fast with { FirstRetrySeconds = 0.4, MaxFastRetrySeconds = 0.4 });
        await svc.StartAsync();
        WaitFor(() => svc.Latest != null && (svc.Availability == AudioAvailability.Live || svc.Availability == AudioAvailability.Silent)).Should().BeTrue();
        int epoch0 = svc.Latest!.Epoch;

        sources[0].Fault();
        WaitFor(() => svc.Availability == AudioAvailability.Interrupted, 3).Should().BeTrue("the fault is reported");
        svc.Status.IsConnected.Should().BeFalse();
        svc.Status.LastFault.Should().NotBeNull();
        var frozen = svc.Latest!.FrameId;
        WaitFor(() => svc.Latest!.FrameId > frozen, 2).Should().BeTrue("snapshots keep coming while interrupted, Latest is never frozen");
        // hops already in flight when the fault arrives are genuine; once they drain the stream is bridged with flagged synthetic audio
        WaitFor(() => (svc.Latest!.Flags & FrameFlags.Synthetic) != 0, 2).Should().BeTrue("while interrupted the stream is bridged with synthetic audio");

        WaitFor(() => sources.Count == 2 && svc.Availability != AudioAvailability.Interrupted, 5).Should().BeTrue("a new source is opened and capture resumes");
        WaitFor(() => svc.Latest!.Epoch > epoch0, 5).Should().BeTrue("recovery begins a new epoch");
        svc.Status.RecoveryAttempts.Should().BeGreaterThanOrEqualTo(1);
        svc.Status.LastFault.Should().BeNull("a successful recovery clears the fault");
        sources[0].StopCalls.Should().BeGreaterThanOrEqualTo(1, "the dead source is stopped and disposed");
        await svc.StopAsync();
    }

    [Fact]
    public async Task Recovery_RetriesAreBounded_WithBackoffThenASlowSteadyRate()
    {
        var attempts = new List<double>();
        int calls = 0;
        var first = new FakeSource();
        using var svc = Make(() =>
        {
            if (calls++ == 0) return first;
            attempts.Add(SystemMonotonicClock.Instance.Now.Seconds);
            return new FakeSource(failStart: attempts.Count < 7);
        });
        await svc.StartAsync();
        first.Fault();
        WaitFor(() => attempts.Count >= 7, 8).Should().BeTrue("retries continue indefinitely until one succeeds");

        var gaps = attempts.Zip(attempts.Skip(1), (a, b) => b - a).ToList();
        gaps[0].Should().BeInRange(0.05, 0.40, "fast attempts start short");
        gaps.Take(2).Should().BeInAscendingOrder("and back off");
        gaps.Max().Should().BeLessThan(0.9, "bounded: never longer than the configured slow interval plus scheduling slack");
        gaps.Skip(3).Should().OnlyContain(g => g >= 0.3, "after the fast attempts, retries are rate-limited to the slow interval");
        WaitFor(() => svc.Availability != AudioAvailability.Interrupted, 3).Should().BeTrue();
        await svc.StopAsync();
    }

    [Fact]
    public async Task AnIdleDevice_IsSilentWithNoPackets_AndSnapshotsStillAdvance()
    {
        using var svc = Make(() => new FakeSource(deliver: false));
        await svc.StartAsync();
        WaitFor(() => svc.Availability == AudioAvailability.Silent, 4).Should().BeTrue("after the starting grace an idle device is Silent, not Starting forever");
        svc.Status.SilenceSource.Should().Be(SilenceSource.NoPackets);
        // Availability is the stream's health and is reported as soon as the starting grace ends; Latest is null until the first hop
        // is processed (IAudioService.Latest), and an idle device's first (synthetic) hop follows by the fill hold-off (~70 ms).
        WaitFor(() => svc.Latest != null, 2).Should().BeTrue("the first synthetic hop follows the end of the starting grace");
        long id = svc.Latest!.FrameId;
        WaitFor(() => svc.Latest!.FrameId > id + 5, 2).Should().BeTrue("Latest advances; consumers never see a frozen snapshot");
        (svc.Latest!.Flags & FrameFlags.Synthetic).Should().Be(FrameFlags.Synthetic, "the audio is missing, not genuinely silent");
        svc.Latest.Rhythm.Beat.IsBeat.Should().BeFalse();
        // Percussion is null during warmup and whenever the signal is silent (Specs.Reference/Audio/01-Architecture.md), which an idle device always is
        svc.Latest!.Energy.Percussion?.IsKick.Should().NotBe(true, "no percussion is ever detected in missing audio");
        await svc.StopAsync();
    }

    [Fact]
    public async Task AHungCaptureThread_IsDetectedByTheWatchdog_AndReplaced()
    {
        var sources = new List<FakeSource>();
        using var svc = Make(() => { var s = new FakeSource(freezeActivity: sources.Count == 0); sources.Add(s); return s; });
        await svc.StartAsync();
        WaitFor(() => svc.Availability == AudioAvailability.Interrupted, 4).Should().BeTrue("a capture thread that stops reporting activity is treated as a fault");
        WaitFor(() => sources.Count >= 2 && svc.Availability != AudioAvailability.Interrupted, 5).Should().BeTrue("and replaced");
        svc.Status.LastFault.Should().BeNull();
        await svc.StopAsync();
    }

    [Fact]
    public async Task StopWhileInterrupted_ReturnsPromptly()
    {
        var first = new FakeSource();
        int n = 0;
        using var svc = Make(() => n++ == 0 ? first : new FakeSource(failStart: true));
        await svc.StartAsync();
        first.Fault();
        WaitFor(() => svc.Availability == AudioAvailability.Interrupted).Should().BeTrue();
        var sw = Stopwatch.StartNew();
        await svc.StopAsync();
        sw.Elapsed.TotalSeconds.Should().BeLessThan(2.5);
        svc.Availability.Should().Be(AudioAvailability.Stopped);
    }

    [Fact]
    public async Task LegacyEventBusAndLatest_StillWorkForExistingConsumers()
    {
        var music = Scenarios.FourOnFloor(128, full: true, seconds: 12).Samples;
        using var svc = Make(() => new FakeSource(music));
        int kicks = 0, beats = 0;
        svc.Events.Subscribe<KickEvent>(_ => Interlocked.Increment(ref kicks));
        svc.Events.Subscribe<BeatEvent>(_ => Interlocked.Increment(ref beats));
        await svc.StartAsync();
        WaitFor(() => Volatile.Read(ref kicks) >= 3 && Volatile.Read(ref beats) >= 3, 10).Should().BeTrue("legacy KickEvent and BeatEvent are still published");

        svc.Latest.Should().NotBeNull();
        svc.Latest!.Energy.Overall.Should().BeGreaterThan(0);
        svc.Latest.Rhythm.Bpm.Should().NotBeNull();
        svc.Availability.Should().Be(AudioAvailability.Live);
        svc.Status.IsConnected.Should().BeTrue();
        svc.Status.DeviceName.Should().Be("Fake loopback");
        svc.Status.UsesDeviceTimestamps.Should().BeTrue();
        // the fake delivers up to a scheduler tick late, and arrival can only be late, so the observed lead is at most the true 20 ms
        svc.Status.StampLeadSeconds.Should().BeInRange(0.004, 0.021);
        svc.Timeline.Grid.Should().NotBeNull();

        var cur = svc.EventStream.CreateCursorAtOldest();
        var buf = new AudioEvent[512];
        svc.EventStream.Read(ref cur, buf, svc.Now, TimeSpan.FromSeconds(60)).Delivered.Should().BeGreaterThan(0);
        await svc.StopAsync();
    }

    [Fact]
    public async Task TheStreamClock_FollowsTheDeviceTimeline_NotTheWallClock()
    {
        using var svc = Make(() => new FakeSource(Scenarios.FourOnFloor(128, full: true, seconds: 8).Samples));
        await svc.StartAsync();
        WaitFor(() => svc.Latest != null && svc.Latest.FrameId > 100, 6).Should().BeTrue();
        var s = svc.Latest!;
        // hop time is on the device timeline: ≈20 ms ahead of production time, never behind it
        (s.AudioTime.Seconds - s.ProducedAt.Seconds).Should().BeInRange(-0.010, 0.080);
        svc.Status.ClockSource.Should().Be(ClockSource.PacketTimestamps);
        Math.Abs(svc.Status.ClockDriftPpm).Should().BeLessThan(500);
        await svc.StopAsync();
    }
}
