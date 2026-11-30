namespace Aurora.Show;

internal enum StepUnit { Beats, Bars }

/// <summary>
/// The musical clock Motion reads, updated once per tick. Beat-wrap detection lives here and
/// nowhere else, so every Motion subsystem (wash chase, Spider lens animation, intensity
/// modulation) sees the same beat on the same tick instead of each re-deriving it from the
/// audio snapshot. Adds no music analysis: it only reads the rhythm state Aurora.Audio already
/// publishes.
/// </summary>
internal sealed class MusicalClock
{
    /// <summary>~120 BPM — the tempo assumed when no beat has ever been heard.</summary>
    internal const float DefaultBeatSeconds = 0.5f;

    private float _lastPhase = -1f;
    private float _beatSeconds;

    /// <summary>True while rhythm reliability is good enough to beat-sync (Approximate or better).</summary>
    internal bool Locked { get; private set; }

    /// <summary>True on the single tick a beat boundary (Beat.Phase wrap) was crossed. Never true while unlocked.</summary>
    internal bool BeatFired { get; private set; }

    internal int BarIndex { get; private set; }

    // ── Shared references for coordinated layers (M2). Additive: nothing above changed. ──

    /// <summary>Beat position within the bar, 1–4; 0 until the tracker has confirmed a beat (or while unlocked).</summary>
    internal int BeatInBar { get; private set; }

    /// <summary>True on the single tick the bar index changed while locked.</summary>
    internal bool BarFired { get; private set; }

    /// <summary>True on the single tick a four-bar phrase boundary was crossed. Locked: the published phrase index changed. Unlocked: a timer of 16 beats at the last tempo heard, so a lost beat still produces phrases.</summary>
    internal bool Phrase4Fired { get; private set; }

    /// <summary>As <see cref="Phrase4Fired"/> for eight-bar phrases (32 beats when unlocked).</summary>
    internal bool Phrase8Fired { get; private set; }

    private int   _lastBar = -1, _lastPhrase4 = -1, _lastPhrase8 = -1;
    private float _phrase4Accum, _phrase8Accum;

    internal float DeltaSeconds { get; private set; }

    /// <summary>
    /// The last tempo heard, as seconds per beat — kept across a loss of lock so timer fallback
    /// continues at the tempo the room was just playing. Zero until a tempo has been heard.
    /// </summary>
    internal float BeatSeconds => _beatSeconds;

    internal void Update(AudioSnapshot? audio, float deltaSeconds)
    {
        DeltaSeconds = deltaSeconds;

        if (audio?.Rhythm is { Reliability: >= RhythmReliability.Approximate } rhythm)
        {
            Locked = true;
            if (rhythm.Bpm.Bpm > 0f)
                _beatSeconds = 60f / rhythm.Bpm.Bpm;

            // Beat.Phase is a continuous [0,1) sawtooth driven by the PLL that resets on every
            // beat regardless of onset detection — the same signal the Audio page's rhythm
            // indicator draws, so steps land with the visible beat.
            float phase = rhythm.Beat.Phase;
            BeatFired = _lastPhase >= 0f && phase < _lastPhase;
            _lastPhase = phase;
            BarIndex   = rhythm.Beat.BarIndex;
            BeatInBar  = rhythm.Beat.BeatInBar;

            // Boundaries are changes of the published index; the first locked tick after an outage only records it.
            int p4 = rhythm.Beat.Phrase4Index, p8 = rhythm.Beat.Phrase8Index;
            BarFired     = _lastBar     >= 0 && BarIndex != _lastBar;
            Phrase4Fired = _lastPhrase4 >= 0 && p4 != _lastPhrase4;
            Phrase8Fired = _lastPhrase8 >= 0 && p8 != _lastPhrase8;
            _lastBar = BarIndex; _lastPhrase4 = p4; _lastPhrase8 = p8;
            _phrase4Accum = _phrase8Accum = 0f;
        }
        else
        {
            Locked    = false;
            BeatFired = false;
            _lastPhase = -1f; // re-entry must not read the first locked phase as a wrap
            BeatInBar = 0;
            BarFired  = false;
            _lastBar = _lastPhrase4 = _lastPhrase8 = -1;

            // No lock: phrases keep coming on a timer at the last tempo heard, so a layer waiting for one is never stranded.
            float beat = _beatSeconds > 0f ? _beatSeconds : DefaultBeatSeconds;
            _phrase4Accum += deltaSeconds; _phrase8Accum += deltaSeconds;
            Phrase4Fired = _phrase4Accum >= beat * 16f;
            Phrase8Fired = _phrase8Accum >= beat * 32f;
            if (Phrase4Fired) _phrase4Accum -= beat * 16f;
            if (Phrase8Fired) _phrase8Accum -= beat * 32f;
        }
    }
}

/// <summary>
/// One consumer's position on the musical grid: counts beats or bars from a shared
/// <see cref="MusicalClock"/> and reports when a step boundary is crossed. Locked, it steps on
/// the music; unlocked, it falls back to a timer at the last-known tempo, so a lost beat never
/// stalls the consumer. State is per consumer so two consumers with different intervals stay
/// independent while sharing one beat detection.
/// </summary>
internal sealed class StepCounter
{
    private int   _beatsSinceStep;
    private int   _lastBar = -1;
    private float _fallbackAccum;
    private bool  _wasLocked;

    /// <summary>True on the tick an interval of <paramref name="count"/> beats/bars completes.</summary>
    /// <param name="defaultBeatSeconds">Tempo assumed for the timer fallback until the clock has heard one.</param>
    internal bool Advance(MusicalClock clock, StepUnit unit, int count, float defaultBeatSeconds)
    {
        count = Math.Max(1, count);
        bool stepped = false;

        if (clock.Locked)
        {
            if (!_wasLocked)
            {
                // Sync returned: restart the count from here rather than carrying a half-counted
                // interval across the outage, so the first locked step lands on a whole interval.
                _beatsSinceStep = 0;
                _fallbackAccum  = 0f;
            }

            if (unit == StepUnit.Bars)
            {
                if (_lastBar < 0) _lastBar = clock.BarIndex;
                if (clock.BarIndex - _lastBar >= count)
                {
                    _lastBar = clock.BarIndex;
                    stepped  = true;
                }
            }
            else if (clock.BeatFired && ++_beatsSinceStep >= count)
            {
                _beatsSinceStep = 0;
                stepped = true;
            }
        }
        else
        {
            _lastBar = -1;

            float beatSeconds = clock.BeatSeconds > 0f ? clock.BeatSeconds : defaultBeatSeconds;
            float interval    = beatSeconds * (unit == StepUnit.Bars ? 4f * count : count);

            _fallbackAccum += clock.DeltaSeconds;
            if (_fallbackAccum >= interval)
            {
                _fallbackAccum -= interval;
                stepped = true;
            }
        }

        _wasLocked = clock.Locked;
        return stepped;
    }
}

/// <summary>
/// Turns the shared <see cref="MusicalClock"/> into "a step is due" for one consumer whose step is a
/// beat count, a bar count or a number of seconds. Beat and bar steps use a <see cref="StepCounter"/>
/// (and so keep going at the last-heard tempo without a lock); a seconds step ignores the music. One
/// per consumer, so each keeps its own position in its own interval.
/// </summary>
internal sealed class StepClock
{
    private readonly StepCounter _counter = new();
    private readonly AlignedStepCounter _aligned = new();
    private float _seconds;

    /// <param name="barAligned">Beat timing only: step on the bar line (see <see cref="AlignedStepCounter"/>). False is the original behaviour.</param>
    internal bool Due(MusicalClock clock, MotionTimingMode timing, ChaseStepBeats beats, int bars, float seconds, bool barAligned = false)
    {
        if (timing == MotionTimingMode.Timer)
        {
            float length = Math.Max(0.05f, seconds);
            _seconds += clock.DeltaSeconds;
            if (_seconds < length) return false;
            _seconds -= length;
            return true;
        }

        if (barAligned && timing == MotionTimingMode.Beat)
            return _aligned.Advance(clock, (int)beats, MusicalClock.DefaultBeatSeconds);

        bool bar = timing == MotionTimingMode.BarSync;
        return _counter.Advance(clock, bar ? StepUnit.Bars : StepUnit.Beats, bar ? bars : (int)beats, MusicalClock.DefaultBeatSeconds);
    }
}

/// <summary>
/// A beat counter that lands on the bar line: it steps on beat 1 of the bar and then every <c>count</c> beats from there, so a
/// layer on "every 4 beats" and a layer on "every bar" step together. <see cref="StepCounter"/> counts from wherever it started
/// and is unchanged; this is the additive alternative a coordinated layer opts into. Without a lock it falls back to a timer at the
/// last tempo heard, exactly as <see cref="StepCounter"/> does; with a lock that publishes no beat position (BeatInBar 0) it
/// counts plain beats rather than never stepping.
/// </summary>
internal sealed class AlignedStepCounter
{
    private readonly StepCounter _plain = new();
    private float _fallbackAccum;
    private bool  _wasLocked;

    internal bool Advance(MusicalClock clock, int count, float defaultBeatSeconds)
    {
        count = Math.Max(1, count);

        if (clock.Locked)
        {
            if (!_wasLocked) _fallbackAccum = 0f;
            _wasLocked = true;

            if (clock.BeatInBar < 1) return _plain.Advance(clock, StepUnit.Beats, count, defaultBeatSeconds);
            return clock.BeatFired && (clock.BeatInBar - 1) % count == 0;
        }

        _wasLocked = false;
        float interval = (clock.BeatSeconds > 0f ? clock.BeatSeconds : defaultBeatSeconds) * count;
        _fallbackAccum += clock.DeltaSeconds;
        if (_fallbackAccum < interval) return false;
        _fallbackAccum -= interval;
        return true;
    }
}
