namespace Aurora.Audio.Bench.Signals;

/// <summary>
/// The synthetic reference catalogue. Every scenario is built from a score (tempo map + patterns), so the ground
/// truth is exact and independent of any detector. All are mono at <see cref="DefaultSampleRate"/> unless a
/// sample rate is passed; durations are chosen to be whole bars.
/// </summary>
public static class Scenarios
{
    public const int DefaultSampleRate = 48000;
    private const float Master = 0.7f;

    private static readonly Pattern Full = Pattern.FourFloorKick.Plus(Pattern.Backbeat).Plus(Pattern.OffbeatHats);

    private static int BarsFor(double bpm, double seconds) => Math.Max(1, (int)Math.Floor(seconds * bpm / 60.0 / 4.0));

    private static Layer Constant(double bpm, int bars, double start = 0, Func<double, float>? env = null) =>
        new() { Tempo = new TempoMap().Constant(bpm, bars * 4 + 8), StartSeconds = start, Envelope = env ?? (_ => 1f) };

    // ── steady rhythms ─────────────────────────────────────────────────────

    public static Scenario Steady(string id, string desc, double bpm, Pattern pattern, double seconds = 40, int fs = DefaultSampleRate, float master = Master)
    {
        int bars = BarsFor(bpm, seconds);
        var sb = new ScoreBuilder(fs, bars * 4 * 60.0 / bpm);
        var layer = Constant(bpm, bars);
        sb.Bars(layer, 0, bars, pattern);
        sb.Grid(layer, 0, bars * 4 - 1);
        return sb.Finish(id, "steady", desc, master);
    }

    public static Scenario FourOnFloor(double bpm, bool full, double seconds = 40, int fs = DefaultSampleRate) =>
        Steady(full ? $"full-{bpm:0}" : $"kick-{bpm:0}",
               full ? $"Kick + backbeat snare + offbeat hats at {bpm:0} BPM" : $"Kick only, four on the floor, {bpm:0} BPM",
               bpm, full ? Full : Pattern.FourFloorKick, seconds, fs);

    /// <summary>Full pattern over a continuous low pad: real mixes are never silent between hits, drum-only synthetics are.</summary>
    public static Scenario FullWithBed(double bpm = 128, double seconds = 40, int fs = DefaultSampleRate)
    {
        int bars = BarsFor(bpm, seconds);
        var sb = new ScoreBuilder(fs, bars * 4 * 60.0 / bpm);
        var layer = Constant(bpm, bars);
        sb.Bars(layer, 0, bars, Full);
        sb.Pad(0, sb.Mix.Length / (double)fs, 0.15f);
        sb.Grid(layer, 0, bars * 4 - 1);
        return sb.Finish($"full-{bpm:0}-bed", "steady", $"Full pattern at {bpm:0} BPM over a continuous pad (no true silence between hits)", Master);
    }

    public static Scenario SnareBackbeat(double bpm = 128) =>
        Steady($"snare-backbeat-{bpm:0}", "Snare on beats 2 and 4 only (no kick)", bpm, Pattern.Backbeat);

    public static Scenario HatsOnly(double bpm = 128) =>
        Steady($"hats-8ths-{bpm:0}", "Hi-hat on every eighth only", bpm, Pattern.EighthHats);

    public static Scenario Breakbeat(double bpm = 130) =>
        Steady($"breakbeat-{bpm:0}", "Syncopated kick (1, a-of-2, and-of-3), backbeat snare, eighth hats", bpm,
               Pattern.BreakKick.Plus(Pattern.Backbeat).Plus(Pattern.EighthHats));

    public static Scenario HalfTime(double bpm = 140) =>
        Steady($"half-time-{bpm:0}", $"Half-time feel: kick on 1 and a-of-3, snare on 3, eighth hats; grid {bpm:0}, felt {bpm / 2:0}", bpm,
               Pattern.HalfTimeKick.Plus(Pattern.HalfTimeSnare).Plus(Pattern.EighthHats));

    public static Scenario DoubleTime(double bpm = 85) =>
        Steady($"double-time-{bpm:0}", $"Double-time feel: four-floor kick, backbeat snare, sixteenth hats; grid {bpm:0}, felt {bpm * 2:0}", bpm,
               Pattern.FourFloorKick.Plus(Pattern.Backbeat).Plus(Pattern.SixteenthHats));

    /// <summary>Four-floor kick with hat density that changes every 8 bars: offbeat 8ths → 16ths → none → 16ths.</summary>
    public static Scenario HatDensity(double bpm = 128, int fs = DefaultSampleRate)
    {
        int bars = 32;
        var sb = new ScoreBuilder(fs, bars * 4 * 60.0 / bpm);
        var layer = Constant(bpm, bars);
        sb.Bars(layer, 0, bars, Pattern.FourFloorKick);
        sb.Bars(layer, 0, 8, Pattern.OffbeatHats);
        sb.Bars(layer, 8, 8, Pattern.SixteenthHats);
        sb.Bars(layer, 24, 8, Pattern.SixteenthHats);
        sb.Grid(layer, 0, bars * 4 - 1);
        return sb.Finish($"hat-density-{bpm:0}", "density", "Kick steady; hats 8ths → 16ths → none → 16ths (8 bars each)", Master);
    }

    // ── tempo changes ──────────────────────────────────────────────────────

    public static Scenario Ramp(double from, double to, int holdBarsBefore = 8, int rampBars = 16, int holdBarsAfter = 8, int fs = DefaultSampleRate)
    {
        var map = new TempoMap().Constant(from, holdBarsBefore * 4).Ramp(from, to, rampBars * 4).Constant(to, holdBarsAfter * 4 + 8);
        int bars = holdBarsBefore + rampBars + holdBarsAfter;
        var layer = new Layer { Tempo = map };
        var sb = new ScoreBuilder(fs, map.TimeOfBeat(bars * 4));
        sb.Bars(layer, 0, bars, Full);
        sb.Grid(layer, 0, bars * 4 - 1);
        return sb.Finish($"ramp-{from:0}-{to:0}", "tempo-change", $"Tempo ramps {from:0} → {to:0} BPM over {rampBars} bars (holds before/after)", Master);
    }

    public static Scenario Step(double from, double to, int barsBefore = 16, int barsAfter = 16, int fs = DefaultSampleRate)
    {
        var map = new TempoMap().Constant(from, barsBefore * 4).Constant(to, barsAfter * 4 + 8);
        int bars = barsBefore + barsAfter;
        var layer = new Layer { Tempo = map };
        var sb = new ScoreBuilder(fs, map.TimeOfBeat(bars * 4));
        sb.Bars(layer, 0, bars, Full);
        sb.Grid(layer, 0, bars * 4 - 1);
        sb.Truth.TempoSteps.Add(new TempoStep(sb.ToSample(map.TimeOfBeat(barsBefore * 4)), from, to));
        return sb.Finish($"step-{from:0}-{to:0}", "tempo-change", $"Abrupt change {from:0} → {to:0} BPM after {barsBefore} bars (phase-continuous at the bar line)", Master);
    }

    // ── breakdown and silence ──────────────────────────────────────────────

    public static Scenario Breakdown(bool hatsContinue, double bpm = 128, int grooveBars = 8, int breakBars = 8, int fs = DefaultSampleRate)
    {
        int bars = grooveBars + breakBars + grooveBars;
        var sb = new ScoreBuilder(fs, bars * 4 * 60.0 / bpm);
        var layer = Constant(bpm, bars);
        sb.Bars(layer, 0, grooveBars, Full);
        if (hatsContinue) sb.Bars(layer, grooveBars, breakBars, Pattern.OffbeatHats);
        sb.Bars(layer, grooveBars + breakBars, grooveBars, Full);
        double bs = layer.Tempo.TimeOfBeat(grooveBars * 4), be = layer.Tempo.TimeOfBeat((grooveBars + breakBars) * 4);
        sb.Pad(bs - 0.2, be + 0.2, 0.25f);
        sb.Grid(layer, 0, bars * 4 - 1);
        sb.Truth.KicklessSpans.Add(new Interval(sb.ToSample(bs), sb.ToSample(be)));
        return sb.Finish(hatsContinue ? $"breakdown-hats-{bpm:0}" : $"breakdown-{bpm:0}", "breakdown",
            $"{grooveBars} bars groove, {breakBars} bars {(hatsContinue ? "pad + offbeat hats" : "pad only (no drums)")}, {grooveBars} bars groove", Master);
    }

    public static Scenario DigitalSilence(double seconds = 20, int fs = DefaultSampleRate)
    {
        var sb = new ScoreBuilder(fs, seconds);
        sb.Truth.Silence.Add(new Interval(0, sb.Mix.Length));
        return sb.Finish("silence-digital", "silence", "Digital silence (all zeros)", 1f, noRhythm: true);
    }

    public static Scenario LowVolume(double bpm = 128) =>
        Steady($"low-volume-{bpm:0}", $"Full pattern at {bpm:0} BPM, master −40 dB", bpm, Full, 40, DefaultSampleRate, master: 0.01f);

    public static Scenario Noise(double seconds = 30, int fs = DefaultSampleRate)
    {
        var sb = new ScoreBuilder(fs, seconds);
        sb.WhiteNoise(0, seconds, 0.2f, 0xA0A0_0001);
        return sb.Finish("noise-white", "noise", "Stationary white noise (no rhythm)", 1f, noRhythm: true);
    }

    public static Scenario PadOnly(double seconds = 30, int fs = DefaultSampleRate)
    {
        var sb = new ScoreBuilder(fs, seconds);
        sb.Pad(0, seconds, 0.4f);
        return sb.Finish("pad-only", "noise", "Sustained chord with slow tremolo (no onsets, no rhythm)", 1f, noRhythm: true);
    }

    // ── DJ transition ──────────────────────────────────────────────────────

    /// <summary>Two layers at different tempos, cross-faded over 16 s. The reference grid switches at the mid-point.</summary>
    public static Scenario DjTransition(double fromBpm, double toBpm, int fs = DefaultSampleRate)
    {
        const double fadeStart = 15, fadeLen = 16, total = 55;
        float OutEnv(double t) => (float)Math.Clamp(1 - (t - fadeStart) / fadeLen, 0, 1);
        float InEnv(double t)  => (float)Math.Clamp((t - fadeStart) / fadeLen, 0, 1);

        var sb = new ScoreBuilder(fs, total);
        int barsA = BarsFor(fromBpm, fadeStart + fadeLen), barsB = BarsFor(toBpm, total - fadeStart);
        var a = Constant(fromBpm, barsA, 0, OutEnv);
        var b = Constant(toBpm, barsB, fadeStart, InEnv);
        sb.Bars(a, 0, barsA, Full);
        sb.Bars(b, 0, barsB, Full);
        double mid = fadeStart + fadeLen / 2;
        sb.Grid(a, 0, barsA * 4, untilSeconds: mid);
        sb.Grid(b, 0, barsB * 4, fromSeconds: mid);
        sb.Truth.Transitions.Add(new Interval(sb.ToSample(fadeStart), sb.ToSample(fadeStart + fadeLen)));
        sb.Truth.TempoSteps.Add(new TempoStep(sb.ToSample(mid), fromBpm, toBpm));
        return sb.Finish($"dj-{fromBpm:0}-{toBpm:0}", "dj-transition",
            $"DJ cross-fade {fromBpm:0} → {toBpm:0} BPM over {fadeLen:0} s (both decks audible; reference grid switches at the mid-point)", Master);
    }

    // ── catalogues ─────────────────────────────────────────────────────────

    /// <summary>The full regression catalogue used for the baseline report.</summary>
    public static IReadOnlyList<Scenario> Catalogue()
    {
        var list = new List<Scenario> { FourOnFloor(128, full: false), SnareBackbeat(), HatsOnly() };
        foreach (var bpm in new[] { 100.0, 120, 128, 140, 150, 174 }) list.Add(FourOnFloor(bpm, full: true));
        list.Add(FullWithBed());
        list.Add(Breakbeat());
        list.Add(HatDensity());
        list.Add(HalfTime());
        list.Add(DoubleTime());
        list.Add(Ramp(120, 140));
        list.Add(Step(120, 150));
        list.Add(Step(128, 174));
        list.Add(Step(128, 100));
        list.Add(Breakdown(hatsContinue: false));
        list.Add(Breakdown(hatsContinue: true));
        list.Add(DjTransition(126, 132));
        list.Add(DjTransition(124, 140));
        list.Add(LowVolume());
        list.Add(DigitalSilence());
        list.Add(Noise());
        list.Add(PadOnly());
        return list;
    }

    /// <summary>A short subset for quick runs and unit tests.</summary>
    public static IReadOnlyList<Scenario> Quick() => new[]
    {
        FourOnFloor(128, full: false, seconds: 25), FourOnFloor(128, full: true, seconds: 25), Step(120, 150, 8, 8), DigitalSilence(8),
    };
}
