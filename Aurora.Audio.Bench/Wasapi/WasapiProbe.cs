using System.Diagnostics;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Aurora.Audio.Bench.Measure;
using static Aurora.Audio.Bench.Measure.Stats;

namespace Aurora.Audio.Bench.Wasapi;

/// <summary>
/// Stage 0 feasibility probe for loopback capture on THIS machine. Isolated tooling: it does not touch
/// <c>AudioService</c> and the application never runs it. It opens the default render endpoint in loopback with
/// NAudio's low-level <see cref="AudioClient"/>/<see cref="AudioCaptureClient"/> and records, per packet: size,
/// flags, device position and QPC timestamp, plus when the thread woke. It plays only digital silence or a
/// −50 dBFS tone (practically inaudible) and never changes any device setting.
/// </summary>
public static class WasapiProbe
{
    private sealed record Packet(double WakeMs, int Frames, bool Silent, bool Discontinuity, bool TimestampError, long DevicePos, double PacketQpcMs);

    private sealed class Phase
    {
        public string Name = "";
        public bool EventDriven;
        public string Error = "";
        public int Wakes, Timeouts;
        public List<Packet> Packets = new();
        public int SampleRate;
    }

    public static string Run(int seconds = 3)
    {
        var sb = new StringBuilder();
        using var enumerator = new MMDeviceEnumerator();
        MMDevice device;
        try { device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); }
        catch (Exception ex) { return $"No default render endpoint: {ex.Message}\n"; }

        using var probeClient = device.AudioClient;
        var mix = probeClient.MixFormat;
        sb.AppendLine("#### Endpoint\n");
        sb.AppendLine($"- Device: {device.FriendlyName}");
        sb.AppendLine($"- Mix format: {mix.SampleRate} Hz, {mix.Channels} ch, {mix.BitsPerSample}-bit, `{mix.Encoding}`");
        sb.AppendLine($"- Engine period: default {probeClient.DefaultDevicePeriod / 10000.0:0.0} ms, minimum {probeClient.MinimumDevicePeriod / 10000.0:0.0} ms");
        sb.AppendLine($"- Render endpoints present: {string.Join("; ", enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).Select(d => d.FriendlyName))}\n");

        var phases = new List<Phase>
        {
            Capture(device, "A. idle (no stream from this probe)", true, seconds, null),
            Capture(device, "B. −50 dBFS 440 Hz tone playing", true, seconds, Render(device, seconds + 1, tone: true)),
            Capture(device, "C. digital-silence stream playing", true, seconds, Render(device, seconds + 1, tone: false)),
            Capture(device, "D. tone for 1.5 s, then the stream stops", true, seconds + 2, Render(device, 1.5, tone: true)),
            Capture(device, "E. same as B but polled (no event handle)", false, seconds, Render(device, seconds + 1, tone: true)),
        };

        sb.AppendLine("#### Event-driven / polled loopback with per-packet timestamps (our own loop)\n");
        sb.AppendLine(Table(phases));
        sb.AppendLine(DefaultNaudio(device, seconds));
        return sb.ToString();
    }

    // ── our own loop ───────────────────────────────────────────────────────

    private static Phase Capture(MMDevice device, string name, bool eventDriven, double seconds, Action? startRender)
    {
        var p = new Phase { Name = name, EventDriven = eventDriven };
        AudioClient? client = null;
        EventWaitHandle? evt = null;
        try
        {
            client = device.AudioClient;
            var fmt = client.MixFormat;
            p.SampleRate = fmt.SampleRate;
            var flags = AudioClientStreamFlags.Loopback | (eventDriven ? AudioClientStreamFlags.EventCallback : AudioClientStreamFlags.None);
            client.Initialize(AudioClientShareMode.Shared, flags, 1_000_000, 0, fmt, Guid.Empty);
            if (eventDriven)
            {
                evt = new EventWaitHandle(false, EventResetMode.AutoReset);
                client.SetEventHandle(evt.SafeWaitHandle.DangerousGetHandle());
            }
            var cap = client.AudioCaptureClient;
            client.Start();
            startRender?.Invoke();

            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                bool signalled = evt is null ? Sleep(5) : evt.WaitOne(200);
                double wakeMs = Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
                p.Wakes++;
                if (!signalled) p.Timeouts++;
                while (cap.GetNextPacketSize() > 0)
                {
                    cap.GetBuffer(out int frames, out AudioClientBufferFlags bf, out long devPos, out long qpc);
                    cap.ReleaseBuffer(frames);
                    p.Packets.Add(new Packet(wakeMs, frames,
                        (bf & AudioClientBufferFlags.Silent) != 0, (bf & AudioClientBufferFlags.DataDiscontinuity) != 0,
                        (bf & AudioClientBufferFlags.TimestampError) != 0, devPos, qpc / 10000.0));
                }
            }
            client.Stop();
        }
        catch (Exception ex) { p.Error = $"{ex.GetType().Name}: {ex.Message}"; }
        finally { evt?.Dispose(); client?.Dispose(); }
        Thread.Sleep(300);
        return p;

        static bool Sleep(int ms) { Thread.Sleep(ms); return true; }
    }

    private static Action Render(MMDevice device, double seconds, bool tone)
    {
        return () =>
        {
            var t = new Thread(() =>
            {
                try
                {
                    var gen = new SignalGenerator(48000, 2) { Type = SignalGeneratorType.Sin, Frequency = 440, Gain = tone ? 0.00316 : 0.0 };
                    using var outp = new WasapiOut(device, AudioClientShareMode.Shared, true, 50);
                    outp.Init(gen);
                    outp.Play();
                    Thread.Sleep(TimeSpan.FromSeconds(seconds));
                    outp.Stop();
                }
                catch { /* render failure is reported by the absence of packets */ }
            }) { IsBackground = true };
            t.Start();
        };
    }

    private static string Table(List<Phase> phases)
    {
        var rows = new List<string[]>();
        foreach (var p in phases)
        {
            if (p.Error.Length > 0) { rows.Add(new[] { p.Name, p.EventDriven ? "event" : "poll", $"**failed: {p.Error}**", "", "", "", "", "", "", "", "" }); continue; }
            var pk = p.Packets;
            if (pk.Count == 0) { rows.Add(new[] { p.Name, p.EventDriven ? "event" : "poll", "0", "0", "–", "–", "–", "–", "–", "–", $"{p.Wakes} wakes, {p.Timeouts} timeouts" }); continue; }
            double fs = p.SampleRate;
            var frames = pk.Select(x => (double)x.Frames).OrderBy(x => x).ToList();
            var intervals = new List<double>();
            for (int i = 1; i < pk.Count; i++) intervals.Add(pk[i].PacketQpcMs - pk[i - 1].PacketQpcMs);
            intervals.Sort();
            int gaps = 0;
            for (int i = 1; i < pk.Count; i++) if (pk[i].DevicePos != pk[i - 1].DevicePos + pk[i - 1].Frames) gaps++;
            // QPC vs sample clock: regress packet QPC against cumulative frames
            var cum = new List<double>(); var q = new List<double>(); double acc = 0;
            foreach (var x in pk) { cum.Add(acc / fs * 1000.0); q.Add(x.PacketQpcMs); acc += x.Frames; }
            double slope = Slope(cum, q);
            double off = q.Average() - slope * cum.Average();
            var resid = cum.Select((c, i) => Math.Abs(q[i] - (off + slope * c)) * 1000).OrderBy(x => x).ToList();   // µs
            var delivery = pk.Select(x => x.WakeMs - (x.PacketQpcMs + x.Frames / fs * 1000.0)).OrderBy(x => x).ToList();
            rows.Add(new[]
            {
                p.Name, p.EventDriven ? "event" : "poll", pk.Count.ToString(), $"{pk.Sum(x => (long)x.Frames)}",
                $"{S(frames[0], "0")}/{S(Percentile(frames, .5), "0")}/{S(frames[^1], "0")}",
                $"{S(Percentile(intervals, .5))}/{S(Percentile(intervals, .95))}/{S(intervals.Count > 0 ? intervals[^1] : double.NaN)}",
                $"{pk.Count(x => x.Silent)}/{pk.Count(x => x.Discontinuity)}/{pk.Count(x => x.TimestampError)}", gaps.ToString(),
                $"{slope:0.00000} / {S(Percentile(resid, .95), "0")} µs",
                $"{S(Percentile(delivery, .5))}/{S(Percentile(delivery, .95))}/{S(delivery[^1])}",
                $"{p.Wakes} wakes, {p.Timeouts} timeouts",
            });
        }
        return BenchReport.Table(new[] { "Phase", "Mode", "Packets", "Frames", "Frames/packet min/med/max", "Packet interval ms med/p95/max", "Silent/Discont./TsErr flags", "Position gaps", "QPC÷sample clock slope / jitter p95", "Delivery delay ms med/p95/max", "Wakes" }, rows);
    }

    // ── what production uses today ─────────────────────────────────────────

    private static string DefaultNaudio(MMDevice device, double seconds)
    {
        var sb = new StringBuilder();
        sb.AppendLine("\n#### NAudio `WasapiLoopbackCapture()` as production constructs it (default settings), −50 dBFS tone playing\n");
        try
        {
            using var cap = new WasapiLoopbackCapture();
            var times = new List<double>(); var bytes = new List<int>();
            cap.DataAvailable += (_, e) =>
            {
                lock (times) { times.Add(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency); bytes.Add(e.BytesRecorded); }
            };
            var done = new ManualResetEventSlim();
            cap.RecordingStopped += (_, _) => done.Set();
            cap.StartRecording();
            Render(device, seconds + 1, tone: true)();
            Thread.Sleep(TimeSpan.FromSeconds(seconds));
            cap.StopRecording();
            done.Wait(2000);
            var fmt = cap.WaveFormat;
            lock (times)
            {
                var data = bytes.Select((b, i) => (b, t: times[i])).Where(x => x.b > 0).ToList();
                var iv = new List<double>();
                for (int i = 1; i < data.Count; i++) iv.Add(data[i].t - data[i - 1].t);
                iv.Sort();
                var frames = data.Select(x => (double)x.b / (fmt.BitsPerSample / 8) / fmt.Channels).OrderBy(x => x).ToList();
                sb.AppendLine($"- Format: {fmt.SampleRate} Hz, {fmt.Channels} ch, {fmt.BitsPerSample}-bit `{fmt.Encoding}`");
                sb.AppendLine($"- Data callbacks in {seconds:0} s: **{data.Count}**; frames per callback min/median/max: {S(frames.FirstOrDefault(), "0")} / {S(Percentile(frames, .5), "0")} / {S(frames.LastOrDefault(), "0")}");
                sb.AppendLine($"- Callback interval ms median/p95/max: {S(Percentile(iv, .5))} / {S(Percentile(iv, .95))} / {S(iv.Count > 0 ? iv[^1] : double.NaN)}");
                sb.AppendLine($"- Hops (512 samples) per callback if the same: median {S(Percentile(frames, .5) / 512, "0.0")}");
            }
        }
        catch (Exception ex) { sb.AppendLine($"- failed: {ex.GetType().Name}: {ex.Message}"); }
        return sb.ToString();
    }

    // ── manual: device change watching ─────────────────────────────────────

    private sealed class Notifications : IMMNotificationClient
    {
        public readonly List<string> Log = new();
        private void L(string s) { lock (Log) Log.Add($"{DateTime.Now:HH:mm:ss.fff}  {s}"); }
        public void OnDeviceStateChanged(string deviceId, DeviceState newState) => L($"state changed: {deviceId} → {newState}");
        public void OnDeviceAdded(string pwstrDeviceId) => L($"added: {pwstrDeviceId}");
        public void OnDeviceRemoved(string deviceId) => L($"removed: {deviceId}");
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) => L($"default changed: {flow}/{role} → {defaultDeviceId}");
        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
    }

    /// <summary>
    /// Interactive: captures for <paramref name="seconds"/> and logs endpoint notifications and any exception raised by
    /// the capture loop, so a person can unplug the device or change the default output while it runs.
    /// </summary>
    public static string Watch(int seconds)
    {
        var sb = new StringBuilder();
        using var enumerator = new MMDeviceEnumerator();
        var n = new Notifications();
        enumerator.RegisterEndpointNotificationCallback(n);
        var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        sb.AppendLine($"Watching '{device.FriendlyName}' for {seconds} s — unplug it or change the default output now.");
        Console.WriteLine(sb.ToString());
        var p = new Phase { Name = "watch", EventDriven = true };
        try
        {
            using var client = device.AudioClient;
            var fmt = client.MixFormat;
            client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.Loopback | AudioClientStreamFlags.EventCallback, 1_000_000, 0, fmt, Guid.Empty);
            using var evt = new EventWaitHandle(false, EventResetMode.AutoReset);
            client.SetEventHandle(evt.SafeWaitHandle.DangerousGetHandle());
            var cap = client.AudioCaptureClient;
            client.Start();
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                evt.WaitOne(200);
                while (cap.GetNextPacketSize() > 0)
                {
                    cap.GetBuffer(out int frames, out var flags, out _, out _);
                    cap.ReleaseBuffer(frames);
                    p.Packets.Add(new Packet(sw.Elapsed.TotalMilliseconds, frames, false, (flags & AudioClientBufferFlags.DataDiscontinuity) != 0, false, 0, 0));
                }
            }
        }
        catch (Exception ex) { sb.AppendLine($"Capture loop raised {ex.GetType().Name} (HRESULT 0x{ex.HResult:X8}): {ex.Message} after {p.Packets.Count} packets."); }
        enumerator.UnregisterEndpointNotificationCallback(n);
        lock (n.Log) foreach (var l in n.Log) sb.AppendLine(l);
        sb.AppendLine($"Packets: {p.Packets.Count}, discontinuity-flagged: {p.Packets.Count(x => x.Discontinuity)}");
        return sb.ToString();
    }
}
