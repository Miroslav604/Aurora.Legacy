namespace Aurora.Show;

/// <summary>
/// The path wave's state: the one clock, the one cursor, and the brightness each node holds between ticks. One per
/// engine. It owns what has to be remembered — the step count, the time into the step, the trail — and nothing else;
/// the geometry is <see cref="PathPatterns"/>. Timing comes from the shared <see cref="MusicalClock"/> through this
/// runner's own <see cref="StepClock"/>, so it falls back to the last-heard tempo as every Motion consumer does.
/// </summary>
/// <remarks>
/// Every gesture (wave, converge, diverge, call and response) is read from the same step count and the same trail; they differ
/// only in which nodes the cursor covers when. The trail is remembered per <i>node</i> (an index into the authored path), not per
/// position among the nodes that are present, so a node dropping out and back in when Stage changes does not lose or invent
/// brightness elsewhere.
/// </remarks>
internal sealed class PathRunner
{
    private StepClock _clock = new();
    private bool      _started;
    private long      _step;
    private float     _elapsed;       // seconds since the last step boundary
    private float[]   _heat = [];

    // For event detection: where the cursor was on the previous tick.
    private bool  _hasPrev;
    private float _prevHead;
    private int   _prevSign = 1, _prevCount;

    /// <summary>Whole steps taken since the wave started (or was last reset).</summary>
    internal long Step => _step;

    /// <summary>
    /// The cursor's position on the gesture's own axis, in that axis' units: nodes for a wave, rings for converge and diverge,
    /// steps into the cycle for call and response. Over the nodes present at the last tick.
    /// </summary>
    internal float Head { get; private set; }

    /// <summary>+1 while the head travels toward the last present node (toward the middle, for the symmetric gestures), -1 the other way.</summary>
    internal int Sign { get; private set; } = 1;

    /// <summary>What the cursor did on the last tick: wrapped, turned round, began a gesture cycle. Valid until the next call.</summary>
    internal PathEvents Events { get; private set; }

    /// <summary>Forgets the wave: step, clock, trail. Called whenever the profile stops authoring one, so one that returns starts clean.</summary>
    internal void Reset()
    {
        _clock   = new StepClock();
        _started = false;
        _step    = 0;
        _elapsed = 0f;
        _heat    = [];
        Head     = 0f;
        Sign     = 1;
        Events   = PathEvents.None;
        _hasPrev = false;
    }

    /// <summary>
    /// Advances one tick and returns each authored node's brightness in [0,1] (valid until the next call). A node that
    /// is not <paramref name="present"/> is 0 and the wave closes up around it: the cursor moves over the present nodes only.
    /// </summary>
    internal float[] Advance(PathChoreographySettings authored, bool[] present, MusicalClock clock)
    {
        var s  = PathPatterns.Normalize(authored);
        int count = present.Length;
        if (_heat.Length != count) _heat = new float[count];

        float dt       = clock.DeltaSeconds;
        float interval = IntervalSeconds(s, clock);
        bool  due      = _clock.Due(clock, s.Timing, s.StepBeats, s.StepBars, s.StepSeconds, s.BarAligned);
        bool  boundary = due && _started;     // the first tick shows step 0

        if (boundary)  { _step++; _elapsed = 0f; }
        else           { _elapsed += dt; }
        _started = true;

        Events = PathEvents.None;

        var index = new List<int>(count);
        for (int i = 0; i < count; i++)
            if (present[i]) index.Add(i);

        int n = index.Count;
        if (n == 0)
        {
            Array.Clear(_heat);
            _hasPrev = false;
            return _heat;
        }

        bool smooth = s.Motion == PixelBarMotion.Smooth;
        float progress = smooth && interval > 0f ? Math.Min(1f, _elapsed / interval) : 0f;
        float phase = _step + progress;

        float[] kernel;
        float head;
        int sign = 1;
        switch (s.Gesture)
        {
            case PathGesture.Converge:
            case PathGesture.Diverge:
                (head, sign) = PathPatterns.Head(phase, PathPatterns.Rings(n), s.Direction);
                kernel = PathPatterns.SymmetricHeat(n, head, sign, s.Width, inward: s.Gesture == PathGesture.Converge);
                break;

            case PathGesture.CallResponse:
            {
                int cycle = PathPatterns.CallResponseCycle(n, s.Width, s.ResponseDelay, s.ResponseOrder);
                head   = phase - cycle * MathF.Floor(phase / cycle);
                kernel = PathPatterns.CallResponseHeat(n, phase, s.Width, s.ResponseDelay, s.ResponseOrder, s.ResponseLevel, s.Direction == ProgressionMode.Reverse);
                break;
            }

            default:
                (head, sign) = PathPatterns.Head(phase, n, s.Direction);
                kernel = PathPatterns.Heat(n, head, sign, s.Width, s.Wrap);
                break;
        }

        Events = DetectEvents(s, head, sign, n);
        Head = head;
        Sign = sign;

        // Fade what the head has passed. Stepped drops a trail one notch per step and holds it between; Smooth fades
        // continuously at the same rate per step. No tail: the kernel is the whole picture.
        float fade = s.Tail <= 0
            ? 1f
            : smooth
                ? (interval > 0f ? dt / interval / (s.Tail + 1) : 1f)
                : (boundary ? 1f / (s.Tail + 1) : 0f);

        for (int i = 0; i < count; i++)
            if (!present[i]) _heat[i] = 0f;

        for (int j = 0; j < n; j++)
        {
            int i = index[j];
            _heat[i] = Math.Max(kernel[j], Math.Max(0f, _heat[i] - fade));
        }
        return _heat;
    }

    /// <summary>
    /// Compares this tick's cursor with the last one. A Forward head that is now behind where it was has wrapped (a Reverse head,
    /// ahead of); a Ping-Pong head whose direction flipped has turned; a call-and-response cycle that is now earlier has begun again.
    /// A change in how many nodes are present is a relocation, not a gesture, and raises nothing.
    /// </summary>
    private PathEvents DetectEvents(PathChoreographySettings s, float head, int sign, int count)
    {
        var events = PathEvents.None;

        if (_hasPrev && count == _prevCount)
        {
            const float eps = 1e-4f;
            if (s.Gesture == PathGesture.CallResponse)
            {
                if (head < _prevHead - eps) events |= PathEvents.Wrapped | PathEvents.SegmentStarted;
            }
            else if (s.Direction == ProgressionMode.PingPong)
            {
                if (sign != _prevSign)
                {
                    events |= PathEvents.Reversed;
                    if (sign > 0) events |= PathEvents.SegmentStarted;   // back at the start: a new out-and-back begins
                }
            }
            else if (s.Direction == ProgressionMode.Reverse ? head > _prevHead + eps : head < _prevHead - eps)
            {
                events |= PathEvents.Wrapped | PathEvents.SegmentStarted;
            }
        }

        _hasPrev   = true;
        _prevHead  = head;
        _prevSign  = sign;
        _prevCount = count;
        return events;
    }

    /// <summary>Seconds one node-step lasts: exact for Timer, the current (or default) tempo for Beat and Bar.</summary>
    private static float IntervalSeconds(PathChoreographySettings s, MusicalClock clock)
    {
        float beat = clock.BeatSeconds > 0f ? clock.BeatSeconds : MusicalClock.DefaultBeatSeconds;
        return s.Timing switch
        {
            MotionTimingMode.Timer   => Math.Max(0.05f, s.StepSeconds),
            MotionTimingMode.BarSync => beat * 4f * Math.Max(1, s.StepBars),
            _                        => beat * (int)s.StepBeats,
        };
    }
}
