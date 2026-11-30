namespace Aurora.Audio.Bench.Signals;

/// <summary>
/// Maps a beat position to time for a score whose tempo changes. Each segment spans a number of beats; tempo moves
/// linearly <i>per beat</i> from <c>FromBpm</c> to <c>ToBpm</c> across it, so an abrupt change is a pair of
/// constant segments and a ramp is one segment. Closed form, no numerical stepping.
/// </summary>
public sealed class TempoMap
{
    public readonly record struct Segment(double Beats, double FromBpm, double ToBpm);

    private readonly List<Segment> _segments = new();
    private readonly List<double> _startBeat = new();
    private readonly List<double> _startTime = new();
    private double _beats, _time;

    public TempoMap Constant(double bpm, double beats) => Add(new Segment(beats, bpm, bpm));
    public TempoMap Ramp(double fromBpm, double toBpm, double beats) => Add(new Segment(beats, fromBpm, toBpm));

    private TempoMap Add(Segment seg)
    {
        _segments.Add(seg);
        _startBeat.Add(_beats);
        _startTime.Add(_time);
        _beats += seg.Beats;
        _time  += SegmentTime(seg, seg.Beats);
        return this;
    }

    public double TotalBeats => _beats;
    public double TotalSeconds => _time;

    private static double SegmentTime(Segment s, double x)
    {
        if (Math.Abs(s.ToBpm - s.FromBpm) < 1e-9) return 60.0 * x / s.FromBpm;
        double bpmX = s.FromBpm + (s.ToBpm - s.FromBpm) * x / s.Beats;
        return 60.0 * s.Beats / (s.ToBpm - s.FromBpm) * Math.Log(bpmX / s.FromBpm);
    }

    private int SegmentOf(double beat)
    {
        for (int i = _segments.Count - 1; i >= 0; i--)
            if (beat >= _startBeat[i]) return i;
        return 0;
    }

    /// <summary>Seconds at which <paramref name="beat"/> occurs (extrapolated at the last tempo beyond the map).</summary>
    public double TimeOfBeat(double beat)
    {
        if (_segments.Count == 0) throw new InvalidOperationException("Empty tempo map.");
        int i = SegmentOf(beat);
        var s = _segments[i];
        double x = beat - _startBeat[i];
        if (x > s.Beats && i == _segments.Count - 1)
            return _startTime[i] + SegmentTime(s, s.Beats) + 60.0 * (x - s.Beats) / s.ToBpm;
        return _startTime[i] + SegmentTime(s, Math.Max(0, x));
    }

    /// <summary>Instantaneous tempo at <paramref name="beat"/>.</summary>
    public double BpmAtBeat(double beat)
    {
        int i = SegmentOf(beat);
        var s = _segments[i];
        double x = Math.Clamp(beat - _startBeat[i], 0, s.Beats);
        return s.FromBpm + (s.ToBpm - s.FromBpm) * x / s.Beats;
    }
}
