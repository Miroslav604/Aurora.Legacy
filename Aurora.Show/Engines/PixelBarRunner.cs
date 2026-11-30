namespace Aurora.Show;

/// <summary>
/// The Pixel Bar animation's state: where its cursors are, the step it is on, and the heat each zone holds.
/// One per engine. It owns everything that has to be remembered between ticks — the step count, the sets for
/// this step and the next, the random choices — and nothing else; the geometry itself is
/// <see cref="PixelBarPatterns"/>. Timing comes from the shared <see cref="MusicalClock"/> through this
/// runner's own <see cref="StepClock"/>, so it falls back to the last-heard tempo exactly as every other
/// Motion consumer does.
/// </summary>
internal sealed class PixelBarRunner
{
    private StepClock _clock = new();
    private readonly Func<Random> _rng;

    private readonly record struct Shape(
        int Heads, int Width, PixelBarOrder Order, ProgressionMode Direction,
        bool Mirror, bool Opposed, PixelBarOccupancy Occupancy);

    private Shape?  _shape;
    private long    _step;
    private float   _elapsed;           // seconds since the last step boundary
    private float[] _current = new float[PixelBarPatterns.Zones];
    private float[] _next    = new float[PixelBarPatterns.Zones];
    private float[] _heat    = new float[PixelBarPatterns.Zones];

    // Random / RandomWalk / Shuffle cursors.
    private int[]       _headPos = [];
    private List<int>   _bag     = [];
    // Shuffle build: the permutation for the cycle the latest set belongs to.
    private int[]?      _permutation;
    private long        _permutationCycle = -1;

    /// <param name="rng">Resolved lazily, only when a stochastic order is first used, so profiles that never use one
    /// draw nothing from the engine's seeded stream.</param>
    internal PixelBarRunner(Func<Random> rng) => _rng = rng;

    internal long Step => _step;

    /// <summary>
    /// Forgets the animation entirely: step, cursors, heat and the step clock. Called whenever the profile stops
    /// authoring an animation, so one that comes back later starts clean at step 0 instead of resuming a trail
    /// and a cursor from before the gap. Draws nothing from the random stream.
    /// </summary>
    internal void Reset()
    {
        _shape   = null;
        _step    = 0;
        _elapsed = 0f;
        _clock   = new StepClock();
        _current = new float[PixelBarPatterns.Zones];
        _next    = new float[PixelBarPatterns.Zones];
        _heat    = new float[PixelBarPatterns.Zones];
        ResetStochastic();
    }

    /// <summary>
    /// Advances one tick and returns the per-zone heat in [0,1] (valid until the next call). The animation is
    /// normalised here, so a caller can hand it the authored record as it is.
    /// </summary>
    internal float[] Advance(PixelBarAnimation authored, MusicalClock clock)
    {
        var a = PixelBarPatterns.Normalize(authored);
        var shape = new Shape(a.Heads, a.Width, a.Order, a.Direction, a.Mirror, a.Opposed, a.Occupancy);
        float dt = clock.DeltaSeconds;
        float interval = IntervalSeconds(a, clock);

        bool due = _clock.Due(clock, a.Timing, a.StepBeats, a.StepBars, a.StepSeconds);
        bool boundary = false;

        if (_shape != shape)
        {
            // First tick, or the shape was retuned: restart the cursors but keep the step count and the
            // heat, so editing a parameter mid-run does not jump the pattern back to zone 0 or cut its trail.
            // A step that falls on the retune tick still counts, except on the very first tick, which shows step 0.
            bool stepped = due && _shape is not null;
            if (stepped) _step++;
            _shape = shape;
            ResetStochastic();
            _current = Produce(a, _step);
            _next    = Produce(a, _step + 1);
            // The clock above has already counted this tick, so the time into the step is dt, not zero.
            _elapsed = stepped ? 0f : dt;
            boundary = true;
        }
        else if (due)
        {
            _step++;
            _current = _next;
            _next    = Produce(a, _step + 1);
            _elapsed = 0f;
            boundary = true;
        }
        else
        {
            _elapsed += dt;
        }

        bool smooth = a.Motion == PixelBarMotion.Smooth;
        float progress = interval > 0f ? Math.Min(1f, _elapsed / interval) : 0f;
        var kernel = PixelBarPatterns.Kernel(_current, _next, progress, smooth);

        if (a.Decay <= 0f)
        {
            _heat = kernel;
        }
        else if (!smooth)
        {
            // Stepped lights a zone when the cursor lands on it and then lets it fade. A decay of a step or
            // more holds its trail between steps and drops it one notch per step; a shorter one fades in
            // continuous time, so a pulse can breathe inside a single step instead of staying lit.
            float fade = a.Decay >= 1f
                ? (boundary ? 1f / a.Decay : 0f)
                : (interval > 0f ? dt / interval / a.Decay : 1f);

            for (int z = 0; z < _heat.Length; z++)
            {
                float h = Math.Max(0f, _heat[z] - fade);
                _heat[z] = boundary ? Math.Max(h, kernel[z]) : h;
            }
        }
        else
        {
            // Smooth: the cursor glides, and what it has passed fades at a constant rate per step.
            float fade = interval > 0f ? dt / interval / a.Decay : 1f;
            for (int z = 0; z < _heat.Length; z++)
                _heat[z] = Math.Max(kernel[z], _heat[z] - fade);
        }

        return _heat;
    }

    /// <summary>Seconds one step lasts: exact for Timer, the current (or default) tempo for Beat and Bar.</summary>
    private static float IntervalSeconds(PixelBarAnimation a, MusicalClock clock)
    {
        float beat = clock.BeatSeconds > 0f ? clock.BeatSeconds : MusicalClock.DefaultBeatSeconds;
        return a.Timing switch
        {
            MotionTimingMode.Timer   => Math.Max(0.05f, a.StepSeconds),
            MotionTimingMode.BarSync => beat * 4f * Math.Max(1, a.StepBars),
            _                        => beat * (int)a.StepBeats,
        };
    }

    // -----------------------------------------------------------------------
    // The set for one step
    // -----------------------------------------------------------------------

    private float[] Produce(PixelBarAnimation a, long step)
    {
        if (a.Occupancy != PixelBarOccupancy.Head)
            return PixelBarPatterns.BuildSet(a, step, BuildOrder(a, step));

        return a.Order is PixelBarOrder.Sequential or PixelBarOrder.AlternatingEnds
            ? PixelBarPatterns.HeadSet(a, step)
            : Draw(a);
    }

    private int[] BuildOrder(PixelBarAnimation a, long step)
    {
        int m = PixelBarPatterns.Positions(a.Mirror);
        if (a.Order != PixelBarOrder.Shuffle) return PixelBarPatterns.Sequence(a.Order, m);

        // One permutation per build cycle, redrawn when the step crosses into the next.
        long cycle = step / PixelBarPatterns.BuildCycle(a);
        if (_permutation is null || cycle != _permutationCycle)
        {
            _permutation      = Permutation(m);
            _permutationCycle = cycle;
        }
        return _permutation;
    }

    /// <summary>Draws the stochastic cursors' next positions and lights their windows.</summary>
    private float[] Draw(PixelBarAnimation a)
    {
        int m = PixelBarPatterns.Positions(a.Mirror);
        if (_headPos.Length != a.Heads)
        {
            _headPos = new int[a.Heads];
            Array.Fill(_headPos, -1);
        }

        var set = new float[PixelBarPatterns.Zones];
        for (int h = 0; h < a.Heads; h++)
        {
            int last = _headPos[h];
            int pos = a.Order switch
            {
                PixelBarOrder.Random     => NextRandom(m, last),
                PixelBarOrder.RandomWalk => NextWalk(m, last),
                _                        => NextShuffled(m, last),
            };
            _headPos[h] = pos;
            PixelBarPatterns.LightWindow(set, pos, a.Width, a.Mirror);
        }
        return set;
    }

    /// <summary>Uniform over the other m − 1 positions, so a cursor never lands where it just was.</summary>
    private int NextRandom(int m, int last)
    {
        if (m <= 1) return 0;
        if (last < 0) return _rng().Next(m);
        int p = _rng().Next(m - 1);
        return p >= last ? p + 1 : p;
    }

    /// <summary>One position either way, turning back at the ends.</summary>
    private int NextWalk(int m, int last)
    {
        if (m <= 1) return 0;
        if (last < 0) return _rng().Next(m);
        int p = last + (_rng().Next(2) == 0 ? -1 : 1);
        if (p < 0) p = 1;
        if (p >= m) p = m - 2;
        return p;
    }

    /// <summary>Takes the next position from a shuffled bag of all of them, refilling it when it runs out.</summary>
    private int NextShuffled(int m, int last)
    {
        if (_bag.Count == 0)
        {
            _bag = [.. Permutation(m)];
            // Do not open a new bag on the position the previous one ended on.
            if (m > 1 && _bag[0] == last)
                (_bag[0], _bag[1]) = (_bag[1], _bag[0]);
        }

        int p = _bag[0];
        _bag.RemoveAt(0);
        return p;
    }

    private int[] Permutation(int m)
    {
        var p = new int[m];
        for (int i = 0; i < m; i++) p[i] = i;
        var rng = _rng();
        for (int i = m - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (p[i], p[j]) = (p[j], p[i]);
        }
        return p;
    }

    private void ResetStochastic()
    {
        _headPos          = [];
        _bag              = [];
        _permutation      = null;
        _permutationCycle = -1;
    }
}
