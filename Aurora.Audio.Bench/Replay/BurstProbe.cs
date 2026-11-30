using Aurora.Audio.Bench.Signals;
using NAudio.Wave;

namespace Aurora.Audio.Bench.Replay;

/// <summary>Feeds the ingest the delivery pattern measured on the reference device after playback stops: bursts of Silent packets with contiguous stamps, one packet missing between bursts.</summary>
public static class BurstProbe
{
    public static string Run(bool silentFlag = true, double playSeconds = 6, double tailSeconds = 4)
    {
        var clock = new ManualClock(); double b = clock.Now.Seconds;
        var journal = new AudioEventJournal(4096); var tl = new BeatTimeline(); var snaps = new List<AudioSnapshot>();
        var ing = new AudioIngest(48000, clock, journal, tl, snaps.Add);
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var rng = new Prng(1);
        long n = 0; double pumped = 0;
        void Pump(double to) { for (double t = pumped + 0.005; t <= to; t += 0.005) { clock.SetSeconds(b + t); ing.Pump(clock.Now); pumped = t; } }
        AudioPacket Pk(long start, bool silent)
        {
            var bytes = new byte[480 * 8];
            if (!silent) for (int i = 0; i < 480; i++) { float v = (float)(rng.NextGaussian() * 0.05); BitConverter.TryWriteBytes(bytes.AsSpan(i * 8, 4), v); BitConverter.TryWriteBytes(bytes.AsSpan(i * 8 + 4, 4), v); }
            return new AudioPacket { Data = bytes, Bytes = bytes.Length, Frames = 480, Format = fmt, HasStamp = true, Flags = silent && silentFlag ? PacketFlags.Silent : PacketFlags.None, Stamp = AudioTime.FromSeconds(b + 0.020 + start / 48000.0) };
        }
        // playback: ordinary 10 ms packets
        for (; n < (long)(playSeconds * 48000); n += 480) { var p = Pk(n, false); p.Arrival = AudioTime.FromSeconds(b + (n + 480) / 48000.0); Pump(p.Arrival.Seconds - b); clock.Set(p.Arrival); ing.Accept(p); }
        string before = $"before stop: drift {ing.Clock.DriftPpm:0.0} ppm resid {ing.Clock.ResidualRmsMicros:0} us lead {ing.Stats.StampLeadSeconds * 1000:0.0} ms";
        // tail: every 110 ms a burst of 10 packets (arrival = burst time), then one packet missing
        double tEnd = playSeconds + tailSeconds;
        while (n / 48000.0 < tEnd)
        {
            double arrive = n / 48000.0 + 0.100 - 0.02;                  // burst arrives a little after its last sample exists
            Pump(arrive);
            for (int i = 0; i < 10; i++) { var p = Pk(n, true); p.Arrival = AudioTime.FromSeconds(b + arrive); clock.Set(p.Arrival); ing.Accept(p); n += 480; }
            n += 480;                                                     // the missing packet
        }
        Pump(tEnd + 0.5);
        var ck = ing.Clock; var tp = typeof(AudioClock); var P = (long[])tp.GetField("_pos", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(ck)!; var S = (double[])tp.GetField("_sec", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(ck)!; int cnt = ck.Observations; var dbg = new System.Text.StringBuilder(); for (int i = 0; i < Math.Min(cnt, 400); i += 7) dbg.Append($"{P[i]}:{(S[i] - b - P[i] / 48000.0) * 1000:0.00} "); Console.WriteLine("obs (pos:stamp-offset ms): " + dbg);
        return before + Environment.NewLine + $"after tail:  drift {ing.Clock.DriftPpm:0.0} ppm resid {ing.Clock.ResidualRmsMicros:0} us lead {ing.Stats.StampLeadSeconds * 1000:0.0} ms, synthetic {ing.Stats.SyntheticSamples / 48000.0:0.00}s, overlap trimmed {ing.Stats.OverlapSamplesTrimmed}, epochs {ing.Stats.Epochs}, hops {snaps.Count}, availability {ing.Availability}";
    }
}
