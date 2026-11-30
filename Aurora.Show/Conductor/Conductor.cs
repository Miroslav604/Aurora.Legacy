namespace Aurora.Show;

/// <summary>
/// The profiles the Conductor puts in force. Anything it does not execute is null, so the resolver falls through to the Vibe.
/// </summary>
internal sealed record ConductorSelection
{
    internal ColorProfile?      Color      { get; init; }
    internal StageProfile?      Stage      { get; init; }
    internal MotionProfile?     Motion     { get; init; }
    internal TransitionProfile? Transition { get; init; }
}

/// <summary>
/// Develops one Vibe through the compositions its <see cref="Character"/> permits, and decides how visible its Motion gesture is.
/// It decides; it does not execute. It reads no intents, palettes or fixtures, touches no engine and has no path to Effects: its whole
/// output is a <see cref="ConductorSelection"/> and a <see cref="MotionCue"/>, which <see cref="ShowDirector"/> hands to the resolver
/// and to <see cref="MotionEngine"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Lifecycle.</b> The Vibe starts developing Home. When a dwell is over (and, if the Character asks, a musical boundary arrives) the
/// next composition is selected and the gesture fades out (<i>Exit</i>); at presence 0 the pending composition's profiles are swapped in
/// and it <i>Rests</i> unseen; it then fades in (<i>Enter</i>) and develops. Profiles change only while presence is 0, which is what
/// makes the swap smooth (S3).
/// </para>
/// <para>
/// <b>Randomness.</b> Its own stream, drawn only at selection and always exactly three numbers (pick, dwell, rest) so consumption does not
/// depend on how many candidates there were; one at start for Home's dwell. Never on a tick. Nothing here touches another engine's stream.
/// </para>
/// <para>
/// <b>Time.</b> <see cref="Advance"/> takes time-scaled seconds. Zero (paused) advances nothing; Motion's runners keep their own, unscaled
/// time, so a paused show holds the gesture where it is. Its <see cref="MusicalClock"/> is its own and is fed only when time moves.
/// </para>
/// <para>
/// <b>Executed engines.</b> Every composition is resolved on all four engines (the plan), but only the engines in <see cref="Executed"/> are
/// put in force. Motion applies immediately, at presence 0. Color and Stage are generated a look ahead, and Transition applies at its
/// schedule boundaries; none is enabled until a milestone gives each its own activation timing.
/// </para>
/// </remarks>
internal class Conductor
{
    /// <summary>What a Character executes unless it says otherwise: Motion only (see <see cref="Character.Executes"/>).</summary>
    internal const ConductorEngines Executed = ConductorEngines.Motion;

    private sealed class Plan
    {
        internal required Composition C { get; init; }
        internal required ConductorSelection Active { get; init; }
        internal required ConductorPlanSummary Summary { get; init; }
        internal required MotionProfile Motion { get; init; }
        internal required ColorProfile Color { get; init; }
        internal required StageProfile Stage { get; init; }
    }

    private readonly ConductorPreferences _prefs;
    private readonly string _characterName;
    private readonly ConductorEngines _executes;
    private readonly Random _rng;
    private readonly MusicalClock _clock = new();
    private readonly Dictionary<string, Plan> _plans = new(StringComparer.Ordinal);
    private readonly Plan _home;
    private readonly List<Plan> _all = new();

    private Plan _current;
    private Plan? _previous, _pending;
    private ConductorState _phase;
    private bool _suspended, _held, _dwellDone, _swapPending;
    private float _elapsed, _duration, _presence, _restDuration, _developDuration, _alignWait;
    private int _awayCount;

    // What the Show says about the Color and Stage looks, read each tick before Advance. Only a Character that executes those engines looks at it.
    private LookObservation _looks;
    private float _lookWait;
    private bool _lookRequestedThisComposition;
    private ConductorEngines _lookRequest;
    private int _lookInterventions;
    private string[] _history = [];
    private SelectionReason _reason;
    private bool _byOperator;

    internal Conductor(Character character, VibeDefinition vibe, Random rng)
    {
        _prefs     = character.Preferences;
        _characterName = character.Name;
        _rng       = rng;

        _executes = character.Executes | ConductorEngines.Motion;
        _home = Resolve(character.Home, character.Home, vibe, _executes);
        _plans[_home.C.Id] = _home;
        _all.Add(_home);
        foreach (var c in character.Compositions)
        {
            var plan = Resolve(c, character.Home, vibe, _executes);
            _plans[c.Id] = plan;
            _all.Add(plan);
        }

        _current = _home;
        // A Character that changes Color or Stage must not show its Home gesture until Home's looks are the ones on stage; one that only changes Motion has
        // nothing to wait for and starts visible, as in S4a.
        StartAtHome(visible: !NeedsLooks);
    }

    /// <summary>A composition resolved on every engine: its own profile, else Home's, else the Vibe's.</summary>
    private static Plan Resolve(Composition c, Composition home, VibeDefinition vibe, ConductorEngines executes)
    {
        var color      = c.Color      ?? home.Color      ?? vibe.Color;
        var stage      = c.Stage      ?? home.Stage      ?? vibe.Stage;
        var motion     = c.Motion     ?? home.Motion     ?? vibe.Motion;
        var transition = c.Transition ?? home.Transition ?? vibe.Transition;
        return new Plan
        {
            C       = c,
            Motion  = motion,
            Color   = color,
            Stage   = stage,
            Summary = new ConductorPlanSummary(color.Name, stage.Name, motion.Name, transition.Name),
            Active  = new ConductorSelection
            {
                Color      = executes.HasFlag(ConductorEngines.Color)      ? color      : null,
                Stage      = executes.HasFlag(ConductorEngines.Stage)      ? stage      : null,
                Motion     = executes.HasFlag(ConductorEngines.Motion)     ? motion     : null,
                Transition = executes.HasFlag(ConductorEngines.Transition) ? transition : null,
            },
        };
    }

    // ── What the director reads ──────────────────────────────────────────

    internal bool IsSuspended => _suspended;

    /// <summary>The profiles in force, or null while suspended.</summary>
    internal ConductorSelection? Active => _suspended ? null : _current.Active;

    /// <summary>How visible Motion's gesture should be; full while suspended.</summary>
    internal MotionCue Cue => _suspended ? MotionCue.Full : new MotionCue(_presence);

    private bool NeedsLooks => _executes.HasFlag(ConductorEngines.Stage) || _executes.HasFlag(ConductorEngines.Color);

    /// <summary>What the Show reports about its Color and Stage looks this tick. Called by the director before <see cref="Advance"/>.</summary>
    internal void Observe(LookObservation looks) => _looks = looks;

    /// <summary>The executed engines whose look is not yet the one generated from the current composition's plan — what its gesture is waiting for.</summary>
    private ConductorEngines AwaitingLooks()
    {
        var waiting = ConductorEngines.None;
        if (_executes.HasFlag(ConductorEngines.Stage) && !ReferenceEquals(_looks.StageCurrent, _current.Stage)) waiting |= ConductorEngines.Stage;
        if (_executes.HasFlag(ConductorEngines.Color) && !ReferenceEquals(_looks.ColorCurrent, _current.Color)) waiting |= ConductorEngines.Color;
        return waiting;
    }

    /// <summary>
    /// If a composition's looks have not arrived within the Character's patience, the one-off request to have them brought in: returned once per
    /// composition and then None. The director answers it with an ordinary look change on those layers; it is counted as an intervention.
    /// </summary>
    internal ConductorEngines TakeLookRequest()
    {
        var r = _lookRequest;
        _lookRequest = ConductorEngines.None;
        return r;
    }

    /// <summary>
    /// The scheduling policy for a composition whose Color or Stage look has to change. Once the layer has generated the look and is idle, ask how far
    /// away its next ordinary blend is: if it is within <see cref="ConductorPreferences.NaturalWaitSeconds"/>, wait for it — natural pacing is the
    /// default; if it is further, ask for <b>one</b> controlled look transition on that layer now, so the gesture's wait is bounded. A layer that is still
    /// blending toward an older look is left alone (its completion generates the new look and the question is asked again), and an unknown estimate waits,
    /// bounded by <see cref="ConductorPreferences.LookWaitSeconds"/> as a last resort. At most one request per composition.
    /// </summary>
    private void EvaluateLookPolicy()
    {
        if (_lookRequestedThisComposition) return;

        var ask = ConductorEngines.None;
        float limit = _prefs.NaturalWaitSeconds;
        if (_executes.HasFlag(ConductorEngines.Stage)
            && !ReferenceEquals(_looks.StageCurrent, _current.Stage) && ReferenceEquals(_looks.StageNext, _current.Stage)
            && !_looks.StageBlending && _looks.StageSecondsToBlend is { } stageIn && stageIn > limit)
            ask |= ConductorEngines.Stage;
        if (_executes.HasFlag(ConductorEngines.Color)
            && !ReferenceEquals(_looks.ColorCurrent, _current.Color) && ReferenceEquals(_looks.ColorNext, _current.Color)
            && !_looks.ColorBlending && _looks.ColorSecondsToBlend is { } colorIn && colorIn > limit)
            ask |= ConductorEngines.Color;

        if (ask == ConductorEngines.None) return;
        _lookRequest = ask;
        _lookRequestedThisComposition = true;
        _lookInterventions++;
    }

    /// <summary>For the engines the gesture is waiting on, the longest known estimate of when their natural blend starts; null when none is known.</summary>
    private float? LookEstimate(ConductorEngines awaiting)
    {
        float? best = null;
        if (awaiting.HasFlag(ConductorEngines.Stage) && _looks.StageSecondsToBlend is { } s) best = s;
        if (awaiting.HasFlag(ConductorEngines.Color) && _looks.ColorSecondsToBlend is { } c) best = best is { } b ? Math.Max(b, c) : c;
        return best;
    }

    // ── Operator and lifecycle events ────────────────────────────────────

    /// <summary>
    /// Freezes the current composition's dwell. A transition already in flight completes first (a gesture is never held half-faded);
    /// the hold then takes effect in Develop. Hold does not stop <see cref="RequestNext"/>.
    /// </summary>
    internal void SetHeld(bool held) => _held = held;

    /// <summary>
    /// Begins moving to the next composition now, selected like any other. Honoured in Develop only — held or not, dwell over or not.
    /// Ignored (false) during Exit, Rest or Enter, so a transition is never interrupted, and while suspended. A Hold stays in force
    /// afterwards: the new composition is held once it has arrived.
    /// </summary>
    internal bool RequestNext()
    {
        if (_suspended || _phase != ConductorState.Develop) return false;
        BeginExit(byOperator: true);
        return true;
    }

    /// <summary>An operator override of Color, Stage, Motion or Transition is active: yield completely (no profile, full cue, no progress).</summary>
    internal void Suspend() => _suspended = true;

    /// <summary>
    /// The override is gone. Rather than restoring a mid-gesture composition, restart from Home at presence 0 (resting, then fading in) —
    /// so the swap from the operator's profile to Home's happens while no gesture is visible.
    /// </summary>
    internal void Resume()
    {
        if (!_suspended) return;
        _suspended = false;
        StartAtHome(visible: false);
    }

    // ── Time ─────────────────────────────────────────────────────────────

    /// <param name="scaledDeltaSeconds">Seconds of show time (real time × time scale). Zero or less advances nothing.</param>
    internal virtual void Advance(float scaledDeltaSeconds, AudioSnapshot? audio)
    {
        if (_suspended || !(scaledDeltaSeconds > 0f)) return;
        _clock.Update(audio, scaledDeltaSeconds);
        if (_swapPending) SwapToPending();

        if (_phase == ConductorState.Rest && !_swapPending && NeedsLooks) EvaluateLookPolicy();

        float remaining = scaledDeltaSeconds;
        for (int guard = 0; guard < 16; guard++)
        {
            switch (_phase)
            {
                case ConductorState.Develop:
                    if (_held) return;
                    if (!_dwellDone)
                    {
                        float need = _duration - _elapsed;
                        if (remaining < need) { _elapsed += remaining; return; }
                        remaining -= need;
                        _elapsed = _duration;
                        _dwellDone = true;
                        _alignWait = 0f;
                    }
                    if (_prefs.Alignment != MusicAlignment.None)
                    {
                        bool boundary = _prefs.Alignment == MusicAlignment.Bar ? _clock.BarFired : _clock.Phrase4Fired;
                        if (!boundary)
                        {
                            _alignWait += remaining;
                            if (_alignWait < _prefs.AlignmentGraceSeconds) return;
                        }
                    }
                    BeginExit(byOperator: false);
                    break;

                case ConductorState.Exit:
                {
                    float need = _duration - _elapsed;
                    if (remaining < need) { _elapsed += remaining; _presence = _duration > 0f ? 1f - _elapsed / _duration : 0f; return; }
                    remaining -= need;
                    // Presence is now 0, but the outgoing profile is still in force: the next tick renders it once at 0, and only then are
                    // profiles swapped (at the top of the next Advance). That is the S3 sequence — exit to neutral, swap, enter from neutral.
                    _presence = 0f;
                    _swapPending = true;
                    _phase = ConductorState.Rest; _elapsed = 0f; _duration = _restDuration;
                    return;
                }

                case ConductorState.Rest:
                {
                    float need = _duration - _elapsed;
                    if (remaining < need) { _elapsed += remaining; return; }
                    remaining -= need;
                    _elapsed = _duration;

                    // The rest is over, but the gesture may only enter once every look it depends on is the one on stage. A Motion gesture
                    // must not appear against a Stage or Color that has not yet changed.
                    var waiting = AwaitingLooks();
                    if (waiting != ConductorEngines.None)
                    {
                        _lookWait += remaining;
                        if (_lookWait >= _prefs.LookWaitSeconds && !_lookRequestedThisComposition)
                        {
                            _lookRequestedThisComposition = true;
                            _lookRequest = waiting;
                            _lookInterventions++;
                        }
                        return;
                    }
                    _lookWait = 0f;
                    _phase = ConductorState.Enter; _elapsed = 0f; _duration = _current.C.EntrySeconds;
                    break;
                }

                default: // Enter
                {
                    float need = _duration - _elapsed;
                    if (remaining < need) { _elapsed += remaining; _presence = _duration > 0f ? _elapsed / _duration : 1f; return; }
                    remaining -= need;
                    _presence = 1f;
                    _phase = ConductorState.Develop; _elapsed = 0f; _duration = _developDuration; _dwellDone = false;
                    break;
                }
            }
        }
    }

    private void SwapToPending()
    {
        _swapPending = false;
        _lookWait = 0f; _lookRequestedThisComposition = false;
        _previous  = _current;
        _current   = _pending!;
        _pending   = null;
        _awayCount = ReferenceEquals(_current, _home) ? 0 : _awayCount + 1;
        PushHistory(_current);
    }

    // ── Selection ────────────────────────────────────────────────────────

    private void StartAtHome(bool visible)
    {
        _current = _home; _previous = null; _pending = null; _swapPending = false;
        _lookWait = 0f; _lookRequestedThisComposition = false; _lookRequest = ConductorEngines.None;
        _awayCount = 0; _history = []; PushHistory(_home);
        _reason = SelectionReason.Initial; _byOperator = false;
        _developDuration = Lerp(_home.C.Dwell.MinSeconds, _home.C.Dwell.MaxSeconds, _rng.NextSingle());
        _alignWait = 0f; _dwellDone = false;

        if (visible)
        {
            _phase = ConductorState.Develop; _presence = 1f; _elapsed = 0f; _duration = _developDuration;
        }
        else
        {
            // Resting at Home, unseen: the swap to Home's profiles happens here, at presence 0.
            _phase = ConductorState.Rest; _presence = 0f; _elapsed = 0f; _duration = _prefs.RestMinSeconds;
        }
    }

    private void BeginExit(bool byOperator)
    {
        // Always three draws, in this order, however many candidates there are.
        double pick = _rng.NextDouble();
        float dwellDraw = _rng.NextSingle(), restDraw = _rng.NextSingle();

        var chosen = Select(pick, out var reason);
        _pending         = chosen;
        _reason          = reason;
        _byOperator      = byOperator;
        _developDuration = Lerp(chosen.C.Dwell.MinSeconds, chosen.C.Dwell.MaxSeconds, dwellDraw);
        _restDuration    = Lerp(_prefs.RestMinSeconds, _prefs.RestMaxSeconds, restDraw);

        _phase = ConductorState.Exit; _elapsed = 0f; _duration = _current.C.ExitSeconds;
        if (_duration <= 0f) _presence = 0f;
    }

    /// <summary>
    /// 1. the compositions the current one allows to follow it; 2. not the current one, unless nothing else can be chosen;
    /// 3. Home, if too many have been spent away from it; 4. otherwise weight × Home's boost × the recency penalty for each recent
    /// appearance; 5. one draw. A candidate with weight 0 is never chosen by weight.
    /// </summary>
    private Plan Select(double pick, out SelectionReason reason)
    {
        var allowed = _current.C.Successors is null
            ? _all
            : _current.C.Successors.Select(id => _plans[id]).ToList();

        var candidates = allowed.Where(p => p.C.Weight > 0f && !ReferenceEquals(p, _current)).ToList();
        if (candidates.Count == 0) candidates = allowed.Where(p => p.C.Weight > 0f).ToList();   // only itself can follow: stay
        if (candidates.Count == 0) candidates = [_current];                                      // unreachable after validation; stay rather than throw

        if (candidates.Count == 1) { reason = SelectionReason.OnlyOption; return candidates[0]; }

        if (_prefs.MaxAwayCompositions > 0 && _awayCount >= _prefs.MaxAwayCompositions && !ReferenceEquals(_current, _home) && candidates.Contains(_home))
        {
            reason = SelectionReason.HomeReturn;
            return _home;
        }

        double total = 0.0;
        var weights = new double[candidates.Count];
        for (int i = 0; i < weights.Length; i++)
        {
            var p = candidates[i];
            double w = p.C.Weight * (ReferenceEquals(p, _home) ? 1.0 + _prefs.HomeWeightBoost : 1.0);
            foreach (var id in _history)
                if (id == p.C.Id) w *= 1.0 - _prefs.RecencyPenalty;
            weights[i] = w; total += w;
        }

        if (!(total > 0.0))
        {
            reason = SelectionReason.UniformFallback;
            return candidates[Math.Min((int)(pick * candidates.Count), candidates.Count - 1)];
        }

        reason = SelectionReason.Weighted;
        double target = pick * total, acc = 0.0;
        for (int i = 0; i < weights.Length; i++)
        {
            acc += weights[i];
            if (target < acc) return candidates[i];
        }
        return candidates[^1];
    }

    private void PushHistory(Plan p)
    {
        int keep = Math.Max(1, _prefs.HistoryDepth);
        int n = Math.Min(keep, _history.Length + 1);
        var h = new string[n];
        for (int i = 0; i < n - 1; i++) h[i] = _history[_history.Length - (n - 1) + i];
        h[n - 1] = p.C.Id;
        _history = h;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;


    /// <summary>Where the composition being brought in has got, from the lifecycle state and what the Show reports about the looks.</summary>
    private CompositionEstablishment Establish()
    {
        switch (_phase)
        {
            case ConductorState.Exit:    return CompositionEstablishment.Selected;
            case ConductorState.Enter:   return CompositionEstablishment.MotionEntering;
            case ConductorState.Develop: return CompositionEstablishment.Established;
        }

        // Rest: the profiles are (about to be) in force; how far have the layers that look ahead got?
        if (_swapPending) return CompositionEstablishment.Planned;
        var stage = CompositionEstablishment.LooksActive;
        void Layer(bool executed, object? current, object? next, bool blending, object planned)
        {
            if (!executed) return;
            var s = ReferenceEquals(current, planned) ? CompositionEstablishment.LooksActive
                  : ReferenceEquals(next, planned) ? (blending ? CompositionEstablishment.LooksBecomingActive : CompositionEstablishment.LooksGenerated)
                  : CompositionEstablishment.Planned;
            if (s < stage) stage = s;
        }
        Layer(_executes.HasFlag(ConductorEngines.Stage), _looks.StageCurrent, _looks.StageNext, _looks.StageBlending, _current.Stage);
        Layer(_executes.HasFlag(ConductorEngines.Color), _looks.ColorCurrent, _looks.ColorNext, _looks.ColorBlending, _current.Color);
        return stage;
    }
    // ── Read-only diagnostics ────────────────────────────────────────────

    internal ConductorDiagnostics Diagnose() => new()
    {
        State                 = _suspended ? ConductorState.Suspended : _phase,
        Character             = _characterName,
        ActiveComposition     = _current.C.Id,
        PendingComposition    = _pending?.C.Id,
        PreviousComposition   = _previous?.C.Id,
        AtHome                = ReferenceEquals(_current, _home),
        Presence              = _suspended ? 1f : _presence,
        ElapsedDwellSeconds   = _phase == ConductorState.Develop ? _elapsed : 0f,
        RemainingDwellSeconds = _phase == ConductorState.Develop && !_dwellDone ? Math.Max(0f, _duration - _elapsed) : 0f,
        PhaseElapsedSeconds   = _elapsed,
        PhaseDurationSeconds  = _duration,
        AwaitingBoundary      = _phase == ConductorState.Develop && _dwellDone && !_suspended,
        Held                  = _held,
        History               = _history,
        LastReason            = _reason,
        LastByOperator        = _byOperator,
        Executed              = _executes,
        Planned               = _current.Summary,
        Establishment         = Establish(),
        AwaitingLooks         = _suspended ? ConductorEngines.None : AwaitingLooks(),
        LookWaitSeconds       = _lookWait,
        LookInterventions     = _lookInterventions,
        LookRequested         = _lookRequestedThisComposition,
        OnStage               = _looks.ColorCurrent is null && _looks.StageCurrent is null ? null : new ConductorLooksOnStage(_looks.ColorCurrent?.Name, _looks.StageCurrent?.Name),
        LookEstimateSeconds   = _suspended ? null : LookEstimate(AwaitingLooks()),
    };
}

/// <summary>
/// What the Show reports about the two layers that generate looks ahead, as the profiles those looks were generated from. Compared by
/// reference with a composition's planned profiles: equal Current means that composition's look is on stage; equal Next means it has been generated
/// and is waiting for the layer's next blend (Blending says that blend has begun).
/// </summary>
internal readonly record struct LookObservation(
    ColorProfile? ColorCurrent, ColorProfile? ColorNext, bool ColorBlending,
    StageProfile? StageCurrent, StageProfile? StageNext, bool StageBlending,
    float? ColorSecondsToBlend = null, float? StageSecondsToBlend = null);
