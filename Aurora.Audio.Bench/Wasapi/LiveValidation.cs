using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Bench.Wasapi;

/// <summary>
/// Hardware validation of the Stage 1 capture path on the machine it runs on: (1) packet-stamp semantics against the
/// render stream's own clock, (2) the real <see cref="AudioService"/> through idle → music → stop, (3) Start/Stop cycles.
/// Plays quiet synthetic audio (clicks / a 128 BPM groove at low level) through the default output.
/// </summary>
public static class LiveValidation
{
    // ── a minimal shared-mode event-driven render stream that exposes its own device clock ──

    private sealed class RenderStream : IDisposable
    {
        private readonly MMDevice _device;
        private readonly AudioClient _client;
        private readonly AudioRenderClient _render;
        private readonly AudioClockClient _clock;
        private readonly EventWaitHandle _event = new(false, EventResetMode.AutoReset);
        private readonly Func<long, float> _gen;
        private readonly int _channels, _buffer;
        private Thread? _thread;
        private volatile bool _stop;
        public readonly int SampleRate;
        public long Written;
        public readonly List<(double Frames, double Seconds)> ClockSamples = new();

        public RenderStream(Func<long, float> gen)
        {
            _gen = gen;
            _device = new MMDeviceEnumerator().GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            _client = _device.AudioClient;
            var fmt = _client.MixFormat;
            if (fmt.Encoding != WaveFormatEncoding.IeeeFloat && fmt is not WaveFormatExtensible) throw new NotSupportedException("mix format is not float");
            SampleRate = fmt.SampleRate; _channels = fmt.Channels;
            _client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback, 2_000_000, 0, fmt, Guid.Empty);
            _client.SetEventHandle(_event.SafeWaitHandle.DangerousGetHandle());
            _buffer = _client.BufferSize;
            _render = _client.AudioRenderClient;
            _clock = _client.AudioClockClient;
        }

        public void Start()
        {
            Fill(_buffer);
            _client.Start();
            _thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        private void Fill(int frames)
        {
            IntPtr p = _render.GetBuffer(frames);
            var data = new float[frames * _channels];
            for (int i = 0; i < frames; i++) { float v = _gen(Written + i); for (int c = 0; c < _channels; c++) data[i * _channels + c] = v; }
            Marshal.Copy(data, 0, p, data.Length);
            _render.ReleaseBuffer(frames, AudioClientBufferFlags.None);
            Written += frames;
        }

        private void Loop()
        {
            double freq = _clock.Frequency;
            while (!_stop)
            {
                _event.WaitOne(50);
                if (_stop) break;
                int avail = _buffer - _client.CurrentPadding;
                if (avail > 0) Fill(avail);
                _clock.GetPosition(out ulong pos, out ulong qpc);
                lock (ClockSamples) ClockSamples.Add((pos / freq * SampleRate, (double)new AudioTime(0).Ticks + WasapiLoopbackSource.FromQpc100ns((long)qpc).Seconds));
            }
        }

        /// <summary>Time (AudioTime seconds) at which the device played render frame <paramref name="frame"/>, interpolated from the device clock.</summary>
        public double PlayTimeOf(double frame)
        {
            lock (ClockSamples)
            {
                int i = ClockSamples.FindIndex(s => s.Frames >= frame);
                if (i <= 0 || i >= ClockSamples.Count) return double.NaN;
                var a = ClockSamples[i - 1]; var b = ClockSamples[i];
                if (b.Frames - a.Frames < 1) return double.NaN;
                return a.Seconds + (frame - a.Frames) / (b.Frames - a.Frames) * (b.Seconds - a.Seconds);
            }
        }

        public void Dispose()
        {
            _stop = true; _event.Set(); _thread?.Join(1000);
            try { _client.Stop(); } catch { }
            _client.Dispose(); _device.Dispose(); _event.Dispose();
        }
    }

    // ── (1) packet-stamp semantics ─────────────────────────────────────────

    public static string StampSemantics(int clicks = 20)
    {
        var sb = new StringBuilder();
        sb.AppendLine("### Loopback packet-stamp semantics (render device clock vs loopback stamps)");
        const double period = 0.4;
        RenderStream? render = null;
        try
        {
            var rng = new Prng(3);
            var noise = new float[480];
            for (int i = 0; i < noise.Length; i++) noise[i] = (float)(rng.NextGaussian() * 0.12);
            // render stream is created first so its sample rate is known; clicks every 400 ms starting at 1 s
            int fs = 48000;
            long ClickFrame(int k) => (long)((1.0 + k * period) * fs);
            render = new RenderStream(frame =>
            {
                long rel = frame - ClickFrame(0);
                if (rel < 0) return 0f;
                long inPeriod = rel % (long)(period * fs);
                return inPeriod < noise.Length ? noise[inPeriod] : 0f;
            });
            fs = render.SampleRate;
            sb.AppendLine($"Render format {fs} Hz; {clicks} clicks, one every {period * 1000:0} ms, ≈ −18 dBFS.");

            var queue = new PacketQueue(512);
            using var src = new WasapiLoopbackSource();
            string? fault = null;
            src.Start(queue, SystemMonotonicClock.Instance, ex => fault = ex.Message);
            sb.AppendLine($"Capture: {src.DeviceName}, event-driven={src.EventDriven}, {src.Format.SampleRate} Hz {src.Format.Channels} ch.");
            render.Start();
            var t0 = Stopwatch.StartNew();

            var onsetsStamp = new List<double>(); var onsetsArrival = new List<double>();
            double lastOnset = -1; long globalIdx = 0;
            var mono = new float[4096];
            var packetStats = new List<double>();
            while (t0.Elapsed.TotalSeconds < 1.0 + clicks * period + 0.8 && fault == null)
            {
                queue.Wait(20);
                AudioPacket? p;
                while ((p = queue.Peek()) != null)
                {
                    if (p.HasStamp && (p.Flags & PacketFlags.Silent) == 0)
                    {
                        if (mono.Length < p.Frames) mono = new float[p.Frames];
                        PcmDecoder.ToMono(p.Data.AsSpan(0, p.Frames * p.Format.BlockAlign), p.Frames, p.Format, mono);
                        packetStats.Add(p.Arrival.SecondsSince(p.Stamp));
                        for (int i = 0; i < p.Frames; i++)
                        {
                            double ts = p.Stamp.Seconds + i / (double)p.Format.SampleRate;
                            if (Math.Abs(mono[i]) > 0.03 && ts - lastOnset > 0.2)
                            {
                                lastOnset = ts;
                                onsetsStamp.Add(ts);
                                onsetsArrival.Add(p.Arrival.Seconds - (p.Frames - i) / (double)p.Format.SampleRate);
                            }
                        }
                    }
                    globalIdx += p.Frames;
                    queue.Release();
                }
            }
            src.Stop();
            if (fault != null) sb.AppendLine("Capture faulted: " + fault);

            var dStamp = new List<double>(); var dArrival = new List<double>();
            for (int k = 0; k < clicks; k++)
            {
                double tr = render.PlayTimeOf(ClickFrame(k));
                if (double.IsNaN(tr)) continue;
                int j = onsetsStamp.FindIndex(o => Math.Abs(o - tr) < 0.15);
                if (j < 0) continue;
                dStamp.Add((onsetsStamp[j] - tr) * 1000);
                dArrival.Add((onsetsArrival[j] - tr) * 1000);
            }
            sb.AppendLine($"Clicks matched: {dStamp.Count}/{clicks}; onsets detected: {onsetsStamp.Count}; packets seen: {packetStats.Count}");
            if (dStamp.Count >= 5)
            {
                dStamp.Sort(); dArrival.Sort();
                sb.AppendLine($"Click time by loopback packet STAMP minus render-device play time:  median {Stats.Median(dStamp):0.00} ms, p05 {Stats.Percentile(dStamp, .05):0.00}, p95 {Stats.Percentile(dStamp, .95):0.00}");
                sb.AppendLine($"Click time by loopback packet ARRIVAL (end-of-packet, sample-corrected) minus render play time: median {Stats.Median(dArrival):0.00} ms, p05 {Stats.Percentile(dArrival, .05):0.00}, p95 {Stats.Percentile(dArrival, .95):0.00}");
                sb.AppendLine($"Packet arrival minus its own stamp (all packets): median {Stats.Median(packetStats.OrderBy(x => x).ToList()) * 1000:0.00} ms");
                double med = Stats.Median(dStamp);
                sb.AppendLine(Math.Abs(med) < 3
                    ? "**Reading:** the loopback stamp agrees with the render device's own clock within ~3 ms: the stamp is the time the device plays the audio (presentation time)."
                    : $"**Reading:** the stamp differs from the render device's clock by {med:0.0} ms; semantics are NOT simply the render play time. Do not rely on it as presentation time without further study.");
            }
            else sb.AppendLine("Too few clicks matched to conclude (another application may be playing, or the output is muted).");
        }
        catch (Exception ex) { sb.AppendLine("Experiment failed: " + ex.GetType().Name + ": " + ex.Message); }
        finally { render?.Dispose(); }
        return sb.ToString();
    }

    // ── (2) the real service ───────────────────────────────────────────────

    public static string Service(int musicSeconds = 12)
    {
        var sb = new StringBuilder();
        sb.AppendLine("### AudioService on live loopback");
        var music = Scenarios.FourOnFloor(128, full: true, seconds: musicSeconds + 2).Samples;
        RenderStream? render = null;
        using var svc = new AudioService();
        try
        {
            svc.StartAsync().GetAwaiter().GetResult();
            sb.AppendLine($"Device: {svc.Status.DeviceName}");
            var proc = Process.GetCurrentProcess();
            var sw = Stopwatch.StartNew();
            var beatCursor = svc.Timeline.CreateCursor(); var evCursor = svc.EventStream.CreateCursor();
            var beats = new List<BeatCrossing>(); int kickEvents = 0, stale = 0, missed = 0;
            var avBuf = new AudioEvent[256]; var bBuf = new BeatCrossing[64];
            var seen = new List<string>();
            AudioAvailability last = AudioAvailability.Stopped;
            void Poll()
            {
                BeatPollResult r;
                do { r = svc.Timeline.Poll(ref beatCursor, svc.Now, bBuf, TimeSpan.FromSeconds(0.25)); for (int i = 0; i < r.Count; i++) beats.Add(bBuf[i]); stale += r.Stale; } while (r.DestinationFull);
                AudioEventReadResult er;
                do { er = svc.EventStream.Read(ref evCursor, avBuf, svc.Now, TimeSpan.FromMilliseconds(250)); for (int i = 0; i < er.Delivered; i++) if (avBuf[i].Kind == AudioEventKind.Kick) kickEvents++; missed += er.Missed; } while (er.DestinationFull);
                var a = svc.Availability;
                if (a != last) { seen.Add($"{a}@{sw.Elapsed.TotalSeconds:0.0}s({svc.Status.SilenceSource})"); last = a; }
            }
            void Run(double seconds, string label, bool print)
            {
                double end = sw.Elapsed.TotalSeconds + seconds, nextPrint = sw.Elapsed.TotalSeconds;
                while (sw.Elapsed.TotalSeconds < end)
                {
                    Poll();
                    if (print && sw.Elapsed.TotalSeconds >= nextPrint)
                    {
                        var st = svc.Status; var g = svc.Timeline.Grid;
                        sb.AppendLine($"  t={sw.Elapsed.TotalSeconds,5:0.0}s {label,-8} {st.Availability,-11} src={st.SilenceSource,-12} clk={st.ClockSource} drift={st.ClockDriftPpm,6:0.0}ppm resid={st.ClockResidualMicros,5:0}us lead={st.StampLeadSeconds * 1000,5:0.0}ms pkts={st.PacketsAccepted} dropped={st.PacketsDropped} synth={st.SyntheticSeconds:0.00}s grid={g.State} {g.Bpm:0.0}bpm");
                        nextPrint += 1;
                    }
                    Thread.Sleep(1000 / 30);
                }
            }

            sb.AppendLine("Phase A: nothing playing (idle endpoint delivers no packets)");
            Run(2.5, "idle", true);

            sb.AppendLine($"Phase B: 128 BPM groove for {musicSeconds} s");
            var cpu0 = proc.TotalProcessorTime; long alloc0 = GC.GetTotalAllocatedBytes(); var wall0 = Stopwatch.StartNew();
            render = new RenderStream(f => f < music.Length ? music[f % music.Length] * 0.35f : 0f);
            if (render.SampleRate != 48000) sb.AppendLine($"(render rate {render.SampleRate} Hz differs from the 48 kHz test signal; tempo will be scaled)");
            render.Start();
            Run(musicSeconds, "music", true);
            double cpu = (proc.TotalProcessorTime - cpu0).TotalSeconds / wall0.Elapsed.TotalSeconds * 100;
            double allocMb = (GC.GetTotalAllocatedBytes() - alloc0) / 1e6;
            render.Dispose(); render = null;

            sb.AppendLine("Phase C: playback stopped");
            Run(5, "stopped", true);

            int expected = (int)(musicSeconds * 128 / 60.0);
            var live = beats.Where(b => !b.IsStale).ToList();
            sb.AppendLine($"Availability sequence: {string.Join(" → ", seen)}");
            sb.AppendLine($"Beats delivered to a 30 Hz consumer: {live.Count} (music ≈ {expected} beats; grid follows the detector's pulses); stale {stale}; duplicate beat ids: {live.GroupBy(b => (b.GridEpoch, b.Beat)).Count(g => g.Count() > 1)}; kick events {kickEvents}; journal events missed {missed}");
            sb.AppendLine($"Process during music: CPU {cpu:0.0}% of one core (includes the bench's own render thread and polling), allocated {allocMb:0.0} MB in {musicSeconds} s");
            var fin = svc.Status;
            sb.AppendLine($"Final clock: source={fin.ClockSource}, drift {fin.ClockDriftPpm:0.0} ppm, residual {fin.ClockResidualMicros:0} µs, stamp lead {fin.StampLeadSeconds * 1000:0.0} ms, epoch {fin.Epoch}, recoveries {fin.RecoveryAttempts}");
        }
        catch (Exception ex) { sb.AppendLine("Service validation failed: " + ex.GetType().Name + ": " + ex.Message); }
        finally { render?.Dispose(); }
        return sb.ToString();
    }

    // ── (3) start/stop cycles ──────────────────────────────────────────────

    public static string Cycles(int count = 15)
    {
        var sb = new StringBuilder();
        sb.AppendLine("### Repeated Start/Stop on the real device");
        var times = new List<double>(); int threads0 = 0, epochOk = 0, last = 0;
        try
        {
            using var svc = new AudioService();
            for (int i = 0; i < count; i++)
            {
                var sw = Stopwatch.StartNew();
                svc.StartAsync().GetAwaiter().GetResult();
                var deadline = Stopwatch.StartNew();
                while ((svc.Latest == null || svc.Latest.Epoch <= last) && deadline.Elapsed.TotalSeconds < 3) Thread.Sleep(2);
                double up = sw.Elapsed.TotalMilliseconds;
                if (svc.Latest != null && svc.Latest.Epoch > last) { epochOk++; last = svc.Latest.Epoch; }
                sw.Restart();
                svc.StopAsync().GetAwaiter().GetResult();
                times.Add(sw.Elapsed.TotalMilliseconds);
                if (i == 2) threads0 = Process.GetCurrentProcess().Threads.Count;
                sb.AppendLine($"  cycle {i + 1,2}: first snapshot after {up,6:0} ms, stop {times[^1],6:0} ms");
            }
            sb.AppendLine($"Epoch advanced on {epochOk}/{count} cycles; threads after cycle 3: {threads0}, after cycle {count}: {Process.GetCurrentProcess().Threads.Count}");
        }
        catch (Exception ex) { sb.AppendLine("Cycle test failed: " + ex.GetType().Name + ": " + ex.Message); }
        return sb.ToString();
    }

    // ── (4) what the device stamps while a stream goes quiet ───────────────

    public static string TailBehaviour()
    {
        var sb = new StringBuilder();
        sb.AppendLine("### Packet stamps around the end of playback");
        RenderStream? render = null;
        try
        {
            var rng = new Prng(5);
            render = new RenderStream(f => (float)(rng.NextGaussian() * 0.05));
            var queue = new PacketQueue(1024);
            using var src = new WasapiLoopbackSource();
            string? fault = null;
            src.Start(queue, SystemMonotonicClock.Instance, ex => fault = ex.Message);
            render.Start();
            var sw = Stopwatch.StartNew();
            bool stopped = false; double stoppedAt = 0;
            long prevPos = -1; double prevStamp = 0; int prevFrames = 0;
            var lines = new List<string>();
            while (sw.Elapsed.TotalSeconds < 5 && fault == null)
            {
                if (!stopped && sw.Elapsed.TotalSeconds > 2) { render!.Dispose(); render = null; stopped = true; stoppedAt = sw.Elapsed.TotalSeconds; }
                queue.Wait(20);
                AudioPacket? p;
                while ((p = queue.Peek()) != null)
                {
                    double lead = p.Stamp.SecondsSince(p.Arrival) + p.Frames / (double)p.Format.SampleRate;
                    double dStamp = prevPos < 0 ? 0 : (p.Stamp.Seconds - prevStamp) - prevFrames / (double)p.Format.SampleRate;
                    long dPos = prevPos < 0 ? 0 : p.DevicePosition - prevPos - prevFrames;
                    if (stopped || p.Flags != PacketFlags.None)
                        lines.Add($"  t={sw.Elapsed.TotalSeconds,6:0.000} flags={p.Flags,-8} frames={p.Frames} posJump={dPos} stampJump={dStamp * 1000,8:0.00}ms lead={lead * 1000,7:0.00}ms");
                    prevPos = p.DevicePosition; prevStamp = p.Stamp.Seconds; prevFrames = p.Frames;
                    queue.Release();
                }
            }
            src.Stop();
            sb.AppendLine($"Playback stopped at t={stoppedAt:0.00}s. Packets after that (first 60 shown; jumps are relative to the previous packet's expected continuation):");
            foreach (var l in lines.Take(60)) sb.AppendLine(l);
            sb.AppendLine($"... {lines.Count} lines total");
            if (fault != null) sb.AppendLine("fault: " + fault);
        }
        catch (Exception ex) { sb.AppendLine("failed: " + ex.GetType().Name + ": " + ex.Message); }
        finally { render?.Dispose(); }
        return sb.ToString();
    }
}
