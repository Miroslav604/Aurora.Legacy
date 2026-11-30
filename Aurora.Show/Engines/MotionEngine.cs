namespace Aurora.Show;

internal sealed class MotionEngine
{
    // The one musical clock every subsystem below reads. Beat detection happens here once per
    // tick; chase, lens animation and intensity modulation each keep only their own StepCounter.
    private readonly MusicalClock _clock = new();

    // Spider L/R multi-stage choreography (M6). The machine counts steps; this engine decides when a
    // step has happened, from the shared clock.
    private readonly SpiderChoreographyMachine _choreography;
    private readonly StepClock _choreographyClock = new();

    internal MotionEngine() : this(new Random()) { }

    // Seedable so tests can pin every generated choice; production uses an unseeded Random.
    internal MotionEngine(Random rng)
    {
        _choreography = new SpiderChoreographyMachine(rng);
        _rng          = rng;
        _pixelBar     = new PixelBarRunner(PixelBarRandom);
    }

    private readonly Random _rng;
    private readonly PixelBarRunner _pixelBar;
    private float _pixelBarPhase; // [0,1) drift position of the Pixel Bar base
    private Random? _pixelBarRng;

    // Seeded from the engine's stream the first time a stochastic order asks, not at construction: a profile
    // that never uses one then draws nothing, so the Spider choreography's seeded sequence is unchanged.
    private Random PixelBarRandom() => _pixelBarRng ??= new Random(_rng.Next());

    internal SpiderChoreographyMachine Choreography => _choreography;


    // Intensity-modulation state — one per rule, by list position, so a rule keeps its phase when
    // the profile is retuned in place.
    private readonly List<ModulationState> _modulation = new();

    private sealed class ModulationState
    {
        public readonly StepCounter Counter = new();
        public float Phase;   // [0,1) position in the rule's cycle
        public float BeatEnv; // MusicReactive/Beat: 1 on a beat, decaying to 0 over one beat
    }

    // Spider movement state — one Sweep-mode phase clock per animation scope (FixtureGroup.Spiders
    // or FixtureGroup.Curtain), so Spider C's own oscillation (if ever authored) runs independently
    // of SL/SR's.
    private readonly Dictionary<string, float> _movementSweepPhase = new(StringComparer.Ordinal);

    // Last arm target actually written per fixture, and whether that target is currently held.
    // ShowDirector freezes this across a forced blend (Vibe switch, Studio override) so a Spider
    // arm does not snap to the incoming Motion profile's target mid-fade — see FreezeSpiderMotion.
    private readonly Dictionary<Guid, SpiderMotionIntent> _lastSpiderMotion = new();
    private bool _spiderMotionFrozen;
    private bool _spiderMotionFrozenPrevTick;

    // Release-ease: once a freeze lifts, a fixture eases from the position it was held at toward
    // the (continuously re-evaluated) incoming target over SpiderReleaseDurationSeconds, rather
    // than snapping to it in one tick. See the "release" section of ApplySpiderMovement.
    private const float SpiderReleaseDurationSeconds = 0.4f;
    private readonly Dictionary<Guid, SpiderReleaseState> _spiderRelease = new();

    private sealed class SpiderReleaseState
    {
        public SpiderMotionIntent From;
        public float Elapsed;
    }

    // Spider lens-animation state — one stepping clock per animation scope.
    private readonly Dictionary<string, LensAnimState> _lensState = new(StringComparer.Ordinal);

    private sealed class LensAnimState
    {
        public float Phase;                // [0,1) position fed to SpiderPatternGenerator
        public int   Direction = 1;        // +1 forward, -1 reverse — PingPong flips this at the ends
        public readonly StepCounter Counter = new();
    }

    /// <param name="stage">
    /// The Stage profile the intents were composed from. Motion reads each fixture's Min/Max/Ceiling
    /// from it as the hard limits for intensity modulation — Motion never owns those numbers. Null
    /// (or a fixture it has no entry for) leaves that fixture's level unmodulated: without Stage's
    /// limits there is nothing safe to modulate within.
    /// </param>
    /// <param name="cue">
    /// How visible the profile's gestures are (S3). Omitted, it is full presence and the result is exactly what it was before cues
    /// existed. Applies to the Pixel Bar animation, the path, the wash choreography and intensity modulation; Spiders ignore it. A
    /// lowered cue hides a gesture without stopping it: every runner, clock and random stream advances as if the cue were full.
    /// </param>
    internal void Evolve(
        MotionProfile? profile,
        AudioSnapshot? audio,
        float deltaSeconds,
        Dictionary<Guid, FixtureIntent> intents,
        RigDefinition rig,
        ColorPalette? palette,
        StageProfile? stage = null,
        MotionCue cue = default)
    {
        // Edge-detected once per tick (not per scope — ApplySpiderMovement runs twice below) so a
        // release-ease starts exactly once, from wherever the hold left each fixture.
        bool spiderJustReleased = _spiderMotionFrozenPrevTick && !_spiderMotionFrozen;
        _spiderMotionFrozenPrevTick = _spiderMotionFrozen;

        // Updated even when the profile authors nothing, so the beat tracker never goes stale
        // across a profile switch and misreads the first beat after it.
        _clock.Update(audio, deltaSeconds);

        // What the path did on the previous tick, for a Spider choreography waiting on it. Taken once and cleared, so an event is
        // seen exactly once and only by this tick.
        _triggerPathEvents = _pendingPathEvents;
        _pendingPathEvents = PathEvents.None;

        if (profile is null) { _pixelBar.Reset(); _path.Reset(); PathDiagnostics = null; return; }

        // The path wave owns the washes it names: the wash choreography runs over the rest.
        var path = profile.PathChoreography;
        if (path is null) { _path.Reset(); PathDiagnostics = null; }   // a wave that comes back later starts clean
        _pathWaitable = path is not null && (PathDiagnostics is null || PathDiagnostics.Present.Contains(true));

        if (profile.WashChoreography is { } washes)
            ApplyWashChoreography(path is null ? washes : WithoutClaimed(washes, path), intents, rig, palette, stage, cue);

        // A choreography takes over the Spiders scope — lenses and arms — and leaves Spider C's
        // (the Curtain scope) entirely to its own settings.
        if (profile.SpiderChoreography is { } choreography)
        {
            StepChoreography(choreography, deltaSeconds);

            var plan = _choreography.Plan!;
            ApplySpiderMovement(FixtureGroup.Spiders, null, audio, deltaSeconds, intents, rig, spiderJustReleased,
                driven: fixture => SpiderArmGroups.Tilt(
                    FixtureIndex(fixture), plan.Grouping, _choreography.Position0, _choreography.Position1));
            ApplyChoreographyLens(rig, intents, palette);
        }
        else
        {
            _choreography.Reset();
            _startArmed = _spiderHolding = false;
            ApplySpiderMovement(FixtureGroup.Spiders, profile.SpiderMovement, audio, deltaSeconds, intents, rig, spiderJustReleased);
            ApplySpiderLensAnimation(FixtureGroup.Spiders, profile.SpiderLensAnimation, deltaSeconds, intents, rig, palette);
        }

        ApplySpiderMovement(FixtureGroup.Curtain, profile.SpiderMovement, audio, deltaSeconds, intents, rig, spiderJustReleased);
        ApplySpiderLensAnimation(FixtureGroup.Curtain, profile.SpiderLensAnimation, deltaSeconds, intents, rig, palette);

        // While a path names the bar's zones its Base still draws but its Animation does not run (one writer per zone);
        // the path then lays the wave over that Base.
        bool pathOwnsBar = path is not null && path.Path.Nodes.Any(IsBarNode);
        ApplyPixelBar(pathOwnsBar && profile.PixelBar is { } bar ? bar with { Animation = null } : profile.PixelBar, intents, rig, palette, cue);
        if (path is not null) ApplyPath(path, intents, rig, palette, stage, cue);

        // Intensity modulation runs last and only ever writes Dimmer or IsActive — never
        // Color/SegmentColors — so it composes with whatever the chase, movement and lens
        // animation wrote above without erasing any of it.
        ApplyModulation(profile.Modulation, audio, intents, rig, stage, cue);
    }

    /// <summary>
    /// Holds every Spider fixture's last-written arm target until <see cref="UnfreezeSpiderMotion"/>
    /// is called, so a forced blend does not reposition an arm before the blend settles. Called once
    /// per forced blend from <see cref="ShowDirector.SnapBlendToCompletion"/>, regardless of whether
    /// the incoming Motion profile authors movement for the same scope at all.
    /// </summary>
    /// <remarks>
    /// Clears any in-progress release-ease: a second forced blend arriving before the previous
    /// release finished (an "interruption") must re-hold exactly wherever that release had gotten
    /// to, not resume or restart it later — the next release instead eases fresh from that paused
    /// position toward whatever profile is active when it, in turn, lifts.
    /// </remarks>
    internal void FreezeSpiderMotion()
    {
        _spiderMotionFrozen = true;
        _spiderRelease.Clear();
    }

    /// <summary>
    /// Releases the hold <see cref="FreezeSpiderMotion"/> started. Called once the forced blend that
    /// started it has settled. Movement does not snap back to the now-active Motion profile on this
    /// same tick — <see cref="ApplySpiderMovement"/> detects the freeze→unfrozen edge and eases each
    /// held fixture toward it over <see cref="SpiderReleaseDurationSeconds"/> instead.
    /// </summary>
    internal void UnfreezeSpiderMotion() => _spiderMotionFrozen = false;

    /// <summary>True while Spider arm targets are held for a forced blend. Read-only, for status.</summary>
    internal bool SpiderMotionHeld => _spiderMotionFrozen;

    // -----------------------------------------------------------------------
    // Suppression — the one way Motion takes a fixture dark
    // -----------------------------------------------------------------------

    /// <summary>
    /// The one way Motion deliberately takes a fixture dark. It is a different code path from level
    /// modulation on purpose — a suppressed fixture is never a below-Min modulation result, so it can
    /// never be mistaken for a Stage-floor violation. The wash chase's non-runners and
    /// <see cref="ModulationKind.Suppression"/> both use it. Can only darken: it never activates a fixture.
    /// </summary>
    /// <remarks>
    /// Two kinds of dark, deliberately different. A fixture <i>Stage disabled</i> is inactive, and an
    /// inactive Spider is rendered dark with its tilt parked at centre (<c>SpiderDmxMapper</c>). A fixture
    /// <i>Motion suppressed</i> must stay dark without letting go of its arms, so a Spider is kept active
    /// with every lens black and its dimmer at zero, and its tilt stays whatever Motion set; every other
    /// family has no mechanics to lose and is simply switched off.
    /// </remarks>
    private static void Suppress(Dictionary<Guid, FixtureIntent> intents, FixtureInstance fixture)
    {
        if (!intents.TryGetValue(fixture.Id, out var intent)) return;

        intents[fixture.Id] = fixture.ProfileId == FixtureProfileStore.SpiderProfileId
            ? intent with { Dimmer = 0f, SegmentColors = DarkLenses }
            : intent with { IsActive = false, Dimmer = 0f };
    }

    private static readonly RgbColor[] DarkLenses = Enumerable.Repeat(RgbColor.Black, SpiderLensLayout.CellCount).ToArray();

    // -----------------------------------------------------------------------
    // Wash choreography (M7)
    // -----------------------------------------------------------------------
    //
    // Stage decides which washes may ever light; this decides which of them, at which instant. The
    // participants are the listed washes, in the listed order, that Stage actually lit — a listed
    // fixture Stage left off is skipped and can never be activated here, and an unlisted one is left
    // exactly as Stage composed it. The patterns see positions only (WashPatterns); fixture names are
    // keys into the authored list and nothing else.

    private readonly StepClock _washClock = new();
    private long _washStep;

    private void ApplyWashChoreography(
        WashChoreographySettings s,
        Dictionary<Guid, FixtureIntent> intents,
        RigDefinition rig,
        ColorPalette? palette,
        StageProfile? stage,
        MotionCue cue)
    {
        var participants = ResolveWashes(s.Fixtures, rig)
            .Where(f => intents.TryGetValue(f.Id, out var fi) && fi.IsActive)
            .ToList();
        if (participants.Count == 0) return;

        if (_washClock.Due(_clock, s.Timing, s.StepBeats, s.StepBars, s.StepSeconds))
            _washStep++;

        var frame = WashPatterns.Frame(s.Pattern, participants.Count, _washStep, s.Size, s.Levels, s.Direction);

        for (int i = 0; i < participants.Count; i++)
        {
            var fixture = participants[i];
            var intent  = intents[fixture.Id];
            // Presence moves the factor toward 1 ("no choreography"), which is Stage's composed level, not its Min floor.
            float factor = cue.TowardNeutralOne(frame.Factor[i]);

            // Complete darkness is a choice a pattern may make; it is the same primitive M4 uses.
            if (factor <= 0f)
            {
                Suppress(intents, fixture);
                continue;
            }

            var colour = palette is null ? intent.Color : WashColor(s, i, frame.Lead, _washStep, palette);
            intents[fixture.Id] = intent with
            {
                IsActive = true,
                Dimmer   = WashLevel(fixture, intent.Dimmer, factor, stage),
                Color    = cue.IsFull ? colour : RgbColor.Lerp(intent.Color, colour, cue.Presence),
            };
        }
    }

    /// <summary>
    /// A lit wash sits between Stage's floor (its Min) and the level Stage composed (which is already within the
    /// ceiling): full is exactly what Stage gave it, never more, and a dimmer step never goes below the floor. Fewer
    /// lit washes do not raise anyone's level. Shared by the wash choreography and the path wave.
    /// </summary>
    private static float WashLevel(FixtureInstance fixture, float composed, float factor, StageProfile? stage)
    {
        if (factor >= 1f) return composed;

        float floor = stage is not null && stage.Fixtures.TryGetValue(fixture.Name, out var rules)
            ? Math.Min(rules.MinIntensity, composed)
            : 0f;
        return floor + factor * (composed - floor);
    }

    /// <summary>The listed washes, in order, skipping unknown names, non-washes and repeats.</summary>
    private static IEnumerable<FixtureInstance> ResolveWashes(IReadOnlyList<string> names, RigDefinition rig)
    {
        var seen = new HashSet<Guid>();
        foreach (var name in names)
        {
            var fixture = rig.Fixtures.FirstOrDefault(f => f.Name == name && f.ProfileId == FixtureProfileStore.WashProfileId);
            if (fixture is not null && seen.Add(fixture.Id)) yield return fixture;
        }
    }

    /// <summary>
    /// Deals one of the palette's three colours to a lit wash. Motion only ever picks among Primary,
    /// Secondary and Accent — it generates no hue — so a three-colour arrangement can travel along the
    /// order without a single intermediate colour being invented here.
    /// </summary>
    private static RgbColor WashColor(WashChoreographySettings s, int position, int lead, long step, ColorPalette palette)
    {
        int role = s.Colors switch
        {
            WashColorMode.Dual      => position == lead ? 0 : 1,
            WashColorMode.Spread    => position % 3,
            WashColorMode.Traveling => (((position + (s.Direction == ProgressionMode.Reverse ? -1 : 1) * (int)(step % 3)) % 3) + 3) % 3,
            _                       => 0,
        };
        return role switch { 1 => palette.Secondary, 2 => palette.Accent, _ => palette.Primary };
    }

    // -----------------------------------------------------------------------
    // Spider movement (scoped: FixtureGroup.Spiders vs FixtureGroup.Curtain)
    // -----------------------------------------------------------------------

    private void ApplySpiderMovement(
        string scope,
        IReadOnlyDictionary<string, SpiderMovementSettings>? movement,
        AudioSnapshot? audio,
        float deltaSeconds,
        Dictionary<Guid, FixtureIntent> intents,
        RigDefinition rig,
        bool justReleased,
        Func<FixtureInstance, SpiderMotionIntent>? driven = null)
    {
        var fixtures = ScopeSpiders(scope, rig);
        if (fixtures.Count == 0) return;

        // Hold through a forced blend regardless of what the incoming profile says — including
        // authoring nothing for this scope at all — the arm must not reposition before the blend
        // settles. See FreezeSpiderMotion. A fixture with no prior target to hold (frozen before
        // this engine ever computed one for it — e.g. a Vibe switched again before the first tick
        // landed) has nothing to protect, so it falls through to computing fresh below instead of
        // being left unset; once that establishes a cached target, later frozen ticks hold it.
        if (_spiderMotionFrozen)
        {
            List<FixtureInstance>? pending = null;
            foreach (var fixture in fixtures)
            {
                if (!intents.TryGetValue(fixture.Id, out var intent) || !intent.IsActive) continue;
                if (_lastSpiderMotion.TryGetValue(fixture.Id, out var held))
                    intents[fixture.Id] = intent with { SpiderMotion = held };
                else
                    (pending ??= new List<FixtureInstance>()).Add(fixture);
            }
            if (pending is null) return;
            fixtures = pending; // only fixtures still lacking a cached target proceed below
        }

        SpiderMovementSettings? settings =
            movement is not null && movement.TryGetValue(scope, out var found) ? found : null;

        // Stepping is a Spiders-scope behavior. Spider C's arms are commissioned at a fixed position
        // (Arm A is mechanically damaged and must never move; Arm B is fixed by design), so a stepped
        // profile authored for the Curtain scope falls back to its Fixed target rather than moving them.
        if (settings is { Mode: SpiderMovementMode.BeatStepped } && scope != FixtureGroup.Spiders)
            settings = settings with { Mode = SpiderMovementMode.Fixed };

        var stepped = settings is { Mode: SpiderMovementMode.BeatStepped }
            ? AdvanceStepped(scope, settings)
            : default;

        // Sweep's scope-level phase clock, and Fixed's single shared target, are computed once per
        // scope per tick — never per fixture — exactly as before this method grew release-ease
        // support. Per-fixture divergence (Mirror) still happens only in the loop below.
        SpiderMotionIntent fixedTarget = default;
        float sweepOsc = 0f, sweepSwing = 0f;

        if (settings is { Mode: SpiderMovementMode.Fixed })
        {
            fixedTarget = new SpiderMotionIntent
            {
                TiltA = Math.Clamp(settings.FixedTiltA, -1f, 1f),
                TiltB = Math.Clamp(settings.FixedTiltB, -1f, 1f),
            };
        }
        else if (settings is { Mode: SpiderMovementMode.Sweep }) // Sweep mode — same oscillation math the old rig-wide
                               // ApplySpiderSweep used, now against this scope's own phase clock
                               // so e.g. Spider C's sweep (if ever authored) cannot drift in or
                               // out of sync with SL/SR's.
        {
            float phase = _movementSweepPhase.GetValueOrDefault(scope);

            float beatModulation = 1f;
            if (audio?.Rhythm is { Reliability: >= RhythmReliability.Approximate } rhythm)
                beatModulation = 0.7f + rhythm.Beat.Confidence * 0.3f;

            float sweepHz = SpeedToHz(settings.Speed) * beatModulation;
            phase = (phase + sweepHz * deltaSeconds) % 1f;
            _movementSweepPhase[scope] = phase;

            sweepOsc   = MathF.Sin(phase * MathF.PI * 2f);
            sweepSwing = settings.SweepRange * (1f - MathF.Abs(settings.BaseAngle));
        }

        foreach (var fixture in fixtures)
        {
            if (!intents.TryGetValue(fixture.Id, out var intent) || !intent.IsActive) continue;

            bool hasPriorTarget = _lastSpiderMotion.ContainsKey(fixture.Id);
            if (settings is null && driven is null && !hasPriorTarget) continue; // never configured — nothing to preserve

            SpiderMotionIntent live;
            if (driven is not null)
            {
                live = driven(fixture);   // the choreography computed this fixture's tilt; hold/release below still applies
            }
            else if (settings is { Mode: SpiderMovementMode.Fixed })
            {
                live = fixedTarget;
            }
            else if (settings is { Mode: SpiderMovementMode.BeatStepped })
            {
                live = SteppedTilt(fixture, settings, stepped);
            }
            else if (settings is not null) // Sweep
            {
                bool  isRight    = fixture.GroupIds.Contains(FixtureGroup.TBarRight);
                float fixtureOsc = settings.Mirror && isRight ? -sweepOsc : sweepOsc;

                float tiltA, tiltB;
                if (settings.Mirror)
                {
                    // Scissors: arms open/close in opposition within each fixture.
                    tiltA = settings.BaseAngle + sweepSwing * fixtureOsc;
                    tiltB = settings.BaseAngle - sweepSwing * fixtureOsc;
                }
                else
                {
                    // Pendulum: both arms sweep as a unit.
                    tiltA = settings.BaseAngle + sweepSwing * fixtureOsc;
                    tiltB = settings.BaseAngle + sweepSwing * fixtureOsc;
                }
                live = new SpiderMotionIntent { TiltA = tiltA, TiltB = tiltB };
            }
            else
            {
                // Nothing authored for this scope, but this fixture has a valid prior target —
                // preserve it rather than resetting to zero (M0 refinement).
                live = _lastSpiderMotion[fixture.Id];
            }

            var written = live;

            if (justReleased && _lastSpiderMotion.TryGetValue(fixture.Id, out var heldBefore))
                _spiderRelease[fixture.Id] = new SpiderReleaseState { From = heldBefore, Elapsed = 0f };

            if (_spiderRelease.TryGetValue(fixture.Id, out var release))
            {
                release.Elapsed += deltaSeconds;
                if (release.Elapsed >= SpiderReleaseDurationSeconds)
                {
                    _spiderRelease.Remove(fixture.Id);
                }
                else
                {
                    // Continuously re-targets "live" (recomputed fresh above every tick) rather
                    // than a one-time snapshot of it, so a moving incoming target (Sweep) is
                    // converged onto smoothly — the gap closes to exactly zero at
                    // Elapsed == SpiderReleaseDurationSeconds with no second jump, rather than
                    // easing toward a stale point the live target has since moved on from.
                    float t = release.Elapsed / SpiderReleaseDurationSeconds;
                    written = new SpiderMotionIntent
                    {
                        TiltA = release.From.TiltA + (live.TiltA - release.From.TiltA) * t,
                        TiltB = release.From.TiltB + (live.TiltB - release.From.TiltB) * t,
                    };
                }
            }

            intents[fixture.Id] = intent with { SpiderMotion = written };
            _lastSpiderMotion[fixture.Id] = written;
        }
    }

    // -----------------------------------------------------------------------
    // Beat-stepped movement (M5)
    // -----------------------------------------------------------------------

    private readonly Dictionary<string, SteppedMovementState> _stepped = new(StringComparer.Ordinal);

    private sealed class SteppedMovementState
    {
        public readonly StepCounter Counter = new();
        public float Position;
        public int   Direction = 1;
        public bool  Started;
    }

    private readonly record struct SteppedPosition(float Position, float Min, float Max);

    /// <summary>
    /// Advances one scope's shared stepped position by at most one step: on the musical clock's step
    /// boundary (beats, or the timer fallback at the last-heard tempo), it moves StepSize and bounces
    /// at the band's ends. Runs once per scope per tick, after the freeze check, so a held arm does
    /// not accumulate steps it is not allowed to take.
    /// </summary>
    private SteppedPosition AdvanceStepped(string scope, SpiderMovementSettings s)
    {
        // The hardware range is the hard limit; StepMin/StepMax can only narrow it.
        float lo = Math.Clamp(Math.Min(s.StepMin, s.StepMax), -1f, 1f);
        float hi = Math.Clamp(Math.Max(s.StepMin, s.StepMax), -1f, 1f);

        if (!_stepped.TryGetValue(scope, out var state))
        {
            state = new SteppedMovementState();
            _stepped[scope] = state;
        }

        if (!state.Started)
        {
            state.Position = (lo + hi) / 2f;
            state.Started  = true;
        }

        if (state.Counter.Advance(_clock, StepUnit.Beats, (int)s.StepBeats, MusicalClock.DefaultBeatSeconds))
        {
            var (offset, dir) = TriangleWalk.Step(state.Position - lo, state.Direction, Math.Max(0f, s.StepSize), hi - lo);
            state.Position  = lo + offset;
            state.Direction = dir;
        }

        // The band may have been retuned underneath a running position.
        state.Position = Math.Clamp(state.Position, lo, hi);
        return new SteppedPosition(state.Position, lo, hi);
    }

    /// <summary>
    /// The tilt pair for one fixture: each of its two arms joins a group (by <see cref="SpiderMovementSettings.Grouping"/>),
    /// the first group sits at the stepped position, and the second follows it by the group relationship.
    /// </summary>
    private static SpiderMotionIntent SteppedTilt(FixtureInstance fixture, SpiderMovementSettings s, SteppedPosition p) =>
        SpiderArmGroups.Tilt(FixtureIndex(fixture), s.Grouping, p.Position,
            SpiderArmGroups.Follow(s.Relationship, p.Position, p.Min, p.Max));

    // -----------------------------------------------------------------------
    // Multi-stage choreography (M6)
    // -----------------------------------------------------------------------

    /// <summary>
    /// Turns the shared musical clock into choreography steps. A forced blend that holds the arms holds
    /// the choreography with them: nothing steps — and so no lens lights — behind a hold the arms cannot
    /// follow, and neither the clock's counter nor the timer accumulates while held.
    /// </summary>
    private void StepChoreography(SpiderChoreographySettings s, float deltaSeconds)
    {
        _choreography.Prepare(s);
        _spiderHolding = false;
        if (_spiderMotionFrozen) return;

        bool due = _choreographyClock.Due(_clock, s.Timing, s.StepBeats, s.StepBars, s.StepSeconds);

        // An execution that is planned but not begun may be held until an event. The clock above is still read every tick (its counters
        // stay in step); a step that falls due while waiting is dropped, and the first one after the event begins the execution.
        // With StartOn = Immediately (the default) none of this applies and the line below is the original behaviour.
        if (s.StartOn != ChoreographyStart.Immediately && _choreography.AwaitingStart && StartIsAwaited(s.StartOn))
        {
            if (StartTriggered(s.StartOn)) _startArmed = true;
            if (!(due && _startArmed)) { _spiderHolding = true; return; }
        }

        _startArmed = false;
        if (due) _choreography.Step(s);
    }

    private PathEvents _triggerPathEvents;
    private bool _startArmed, _spiderHolding;
    private bool _pathWaitable;   // a path is set and can still produce events (some node is present)

    /// <summary>Whether the event can come at all. A path event waits only while a path is playing with something to light; otherwise the Spiders are not left dark forever.</summary>
    private bool StartIsAwaited(ChoreographyStart start) => start == ChoreographyStart.PhraseBoundary || _pathWaitable;

    private bool StartTriggered(ChoreographyStart start) => start switch
    {
        ChoreographyStart.PhraseBoundary     => _clock.Phrase4Fired,
        ChoreographyStart.PathWrapped        => (_triggerPathEvents & PathEvents.Wrapped) != 0,
        ChoreographyStart.PathReversed       => (_triggerPathEvents & PathEvents.Reversed) != 0,
        ChoreographyStart.PathSegmentStarted => (_triggerPathEvents & PathEvents.SegmentStarted) != 0,
        _                                    => true,
    };

    /// <summary>
    /// Writes the choreography's lenses through the same consumer M5's producers use. Lenses are plain
    /// colours here — a dark repositioning is every lens black on a fixture that stays active, because
    /// an inactive Spider is rendered dark with its tilt parked at centre (SpiderDmxMapper), which would
    /// pull the arms home instead of letting them travel.
    /// </summary>
    private void ApplyChoreographyLens(RigDefinition rig, Dictionary<Guid, FixtureIntent> intents, ColorPalette? palette)
    {
        var fixtures = ScopeSpiders(FixtureGroup.Spiders, rig);
        if (fixtures.Count == 0) return;

        // Held for an event: dark, with the arms where they are (nothing steps, so nothing moves).
        var colors = _spiderHolding
            ? new RgbColor[SpiderTopology.CellCount]
            : _choreography.Field().ToColors(source => ResolveLensColor(source, palette), SpiderLensColorSource.Off);
        WriteLensColors(colors, pair: true, fixtures, intents);
    }

    /// <summary>Splits a lens-colour array (16 for the Spider L/R pair, 8 for Spider C) into each fixture's own eight.</summary>
    private static void WriteLensColors(RgbColor[] colors, bool pair, List<FixtureInstance> fixtures, Dictionary<Guid, FixtureIntent> intents)
    {
        foreach (var fixture in fixtures)
        {
            // Never reactivate or color a fixture Stage/transition left inactive — the same guard
            // ApplySpiderMovement and the existing Wash chase already use.
            if (!intents.TryGetValue(fixture.Id, out var intent) || !intent.IsActive) continue;

            int offset = pair ? FixtureIndex(fixture) * SpiderTopology.CellsPerFixture : 0;
            var own    = new RgbColor[SpiderLensLayout.CellCount];
            Array.Copy(colors, offset, own, 0, own.Length);
            intents[fixture.Id] = intent with { SegmentColors = own };
        }
    }

    private static List<FixtureInstance> ScopeSpiders(string scope, RigDefinition rig) =>
        rig.Fixtures
           .Where(f => f.ProfileId == FixtureProfileStore.SpiderProfileId && f.GroupIds.Contains(scope))
           .ToList();

    // -----------------------------------------------------------------------
    // Spider lens animation (scoped: FixtureGroup.Spiders vs FixtureGroup.Curtain)
    // -----------------------------------------------------------------------

    private void ApplySpiderLensAnimation(
        string scope,
        IReadOnlyDictionary<string, SpiderLensAnimationSettings>? animations,
        float deltaSeconds,
        Dictionary<Guid, FixtureIntent> intents,
        RigDefinition rig,
        ColorPalette? palette)
    {
        if (animations is null || !animations.TryGetValue(scope, out var settings)) return;

        var fixtures = ScopeSpiders(scope, rig);
        if (fixtures.Count == 0) return;

        if (!_lensState.TryGetValue(scope, out var state))
        {
            state = new LensAnimState();
            _lensState[scope] = state;
        }

        // Spider L/R share one 16-lens topology; Spider C is a lone fixture with its own eight and
        // takes none of the pair-only settings (relationships, global choreography).
        bool pair = scope == FixtureGroup.Spiders;
        var global = pair && settings.Global is { } g ? SpiderTopology.Sanitize(g) : default;
        bool isGlobal = pair && settings.Global is not null;

        AdvanceLensPhase(settings, _clock, deltaSeconds, state,
            isGlobal ? Math.Max(1, global.Cells.Length) : SpiderLensLayout.CellCount);

        // Two producers, one field: nothing below this line knows which one ran.
        var field = isGlobal
            ? ProduceGlobalField(settings, state.Phase, global.Cells, global.Roles)
            : ProduceRelationshipField(settings, state.Phase, pair);

        ShapeHeat(field.Heat, settings.Intensity, state.Phase);
        var colors = field.ToColors(source => ResolveLensColor(source, palette), settings.Background);

        WriteLensColors(colors, pair, fixtures, intents);
    }

    // -----------------------------------------------------------------------
    // Pixel Bar: a base with at most one animation over it
    // -----------------------------------------------------------------------

    private void ApplyPixelBar(
        PixelBarSettings? settings,
        Dictionary<Guid, FixtureIntent> intents,
        RigDefinition rig,
        ColorPalette? palette,
        MotionCue cue)
    {
        if (settings?.Animation is null) _pixelBar.Reset();   // an animation that comes back later starts clean
        if (settings is null) return;

        // Base drift is wall-clock, deliberately not beat-locked: a 30-second colour drift should not hiccup
        // when the beat tracker loses lock.
        _pixelBarPhase = PixelBarPatterns.AdvancePhase(_pixelBarPhase, settings.Base.DriftSeconds, _clock.DeltaSeconds);

        float[]? heat = settings.Animation is { } animation ? _pixelBar.Advance(animation, _clock) : null;

        foreach (var fixture in rig.Fixtures)
        {
            if (fixture.ProfileId != FixtureProfileStore.PixelBarProfileId) continue;

            // Never reactivate or colour a fixture Stage left inactive.
            if (!intents.TryGetValue(fixture.Id, out var intent) || !intent.IsActive) continue;

            var colors = PixelBarPatterns.BaseColors(settings.Base, palette, intent.Color, _pixelBarPhase);
            if (heat is not null)
                colors = PixelBarPatterns.Compose(
                    colors, heat,
                    PixelBarPatterns.AnimationColor(settings.Animation!.Colour, palette),
                    // Presence scales how far the animation lays over the base; the base itself is never faded.
                    // The animation advanced above regardless, so a low cue hides it without stopping it.
                    settings.Animation.Strength * cue.Presence);

            intents[fixture.Id] = intent with { SegmentColors = colors };
        }
    }

    // -----------------------------------------------------------------------
    // Path choreography: one wave across washes and the Pixel Bar
    // -----------------------------------------------------------------------
    //
    // One PathRunner, one cursor: every node's brightness below is read from the same head, so the wash endpoints and
    // the bar's zones cannot drift apart. Stage decides which fixtures may light and how bright (this reads the same
    // floor and composed level the wash chase does); the palette decides colour (roles only). A node whose fixture Stage
    // left inactive is absent and the wave closes up around it; nothing here activates a fixture.

    private readonly PathRunner _path = new();

    // What the path did on the tick just composed. The Spider choreography reads it on the next tick (one tick, deterministic, no bus);
    // cleared at the top of every Evolve once taken.
    private PathEvents _pendingPathEvents;

    /// <summary>What the path wave gave each node on the last tick; null while no path is playing. Read-only, for Studio.</summary>
    internal PathDiagnostics? PathDiagnostics { get; private set; }

    private static bool IsBarNode(PathNode node) => node.Zone is not null;

    private static WashChoreographySettings WithoutClaimed(WashChoreographySettings washes, PathChoreographySettings path)
    {
        var claimed = path.Path.Nodes.Where(n => !IsBarNode(n)).Select(n => n.Fixture).ToHashSet(StringComparer.Ordinal);
        return claimed.Count == 0
            ? washes
            : washes with { Fixtures = [.. washes.Fixtures.Where(name => !claimed.Contains(name))] };
    }

    private void ApplyPath(
        PathChoreographySettings authored,
        Dictionary<Guid, FixtureIntent> intents,
        RigDefinition rig,
        ColorPalette? palette,
        StageProfile? stage,
        MotionCue cue)
    {
        var s     = PathPatterns.Normalize(authored);
        var nodes = s.Path.Nodes;
        var bar   = rig.Fixtures.FirstOrDefault(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);

        // Resolve every node to a live fixture. A wash is named; a bar zone must be on the bar and in range.
        var fixtures = new FixtureInstance?[nodes.Count];
        var present  = new bool[nodes.Count];
        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            fixtures[i] = IsBarNode(node)
                ? (bar is not null && node.Fixture == bar.Name && node.Zone is >= 0 and < PixelBarPayload.PixelCount ? bar : null)
                : rig.Fixtures.FirstOrDefault(f => f.Name == node.Fixture && f.ProfileId == FixtureProfileStore.WashProfileId);
            present[i] = fixtures[i] is { } f && intents.TryGetValue(f.Id, out var fi) && fi.IsActive;
        }

        var heat = _path.Advance(s, present, _clock);
        _pendingPathEvents = _path.Events;

        // Colour is laid over the nodes that are present, so the gradient spans the wave the room can see.
        var roles = new List<PaletteRole> { s.ColourA };
        if (s.ColourMode == PathColourMode.Gradient)
        {
            roles.Add(s.ColourB);
            if (s.ColourC is { } c) roles.Add(c);
        }
        var callRoles     = new List<PaletteRole> { s.CallRole };
        var responseRoles = new List<PaletteRole> { s.ResponseRole };

        int present0 = present.Count(p => p);
        int rings    = PathPatterns.Rings(present0);
        bool callResponse = s.Gesture == PathGesture.CallResponse;
        bool reversedCr   = s.Direction == ProgressionMode.Reverse;
        var waveColour = new RgbColor[nodes.Count];

        RgbColor[]? zones = null;   // the bar's eight zones, built up as the bar's nodes are visited
        int j = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            if (!present[i]) continue;
            var fixture = fixtures[i]!;
            var intent  = intents[fixture.Id];

            // Which colours this node chooses among, and where on them. Call and response gives each region its own role;
            // the other gestures lay a gradient along the gesture's own axis (nodes for a wave, rings for the symmetric ones).
            List<PaletteRole> nodeRoles;
            float position;
            if (callResponse)
            {
                nodeRoles = PathPatterns.IsResponse(j, present0, reversedCr) ? responseRoles : callRoles;
                position  = 0f;
            }
            else
            {
                nodeRoles = roles;
                (int coord, int span) = s.Gesture switch
                {
                    PathGesture.Converge => (PathPatterns.RingOf(j, present0), rings),
                    PathGesture.Diverge  => (rings - 1 - PathPatterns.RingOf(j, present0), rings),
                    _                    => (j, present0),
                };
                position = PathPatterns.GradientPosition(coord, span, _path.Head, s.ColourRate, roles.Count);
            }
            j++;

            if (!IsBarNode(nodes[i]))
            {
                // A wash can show only a whole palette role: the nearest one.
                var washColour = palette is null ? intent.Color : RoleColor(nodeRoles[PathPatterns.NearestAnchor(position, nodeRoles.Count)], palette);
                waveColour[i] = washColour;

                // Presence moves the node's factor toward 1 — the level Stage composed, not its Min floor — so a path fading out
                // returns the washes to Stage rather than sinking them. A Dark-background cut applies only once the factor is truly 0.
                float factor = cue.TowardNeutralOne(heat[i]);
                if (factor <= 0f && s.Background == PathBackground.Dark)
                {
                    Suppress(intents, fixture);
                    continue;
                }

                intents[fixture.Id] = intent with
                {
                    IsActive = true,
                    Dimmer   = WashLevel(fixture, intent.Dimmer, factor, stage),
                    Color    = cue.IsFull ? washColour : RgbColor.Lerp(intent.Color, washColour, cue.Presence),
                };
                continue;
            }

            // A bar zone mixes from where it rests toward the wave colour, by the wave's brightness there. The bar's
            // Base (already drawn by ApplyPixelBar) is the floor; Dark replaces it with black under path zones only.
            if (zones is null)
            {
                zones = new RgbColor[PixelBarPayload.PixelCount];
                for (int z = 0; z < zones.Length; z++)
                    zones[z] = intent.SegmentColors is { } baseColors && z < baseColors.Count ? baseColors[z] : RgbColor.Black;
            }

            int zone = nodes[i].Zone!.Value;
            var rest = s.Background == PathBackground.Dark ? RgbColor.Black : zones[zone];
            waveColour[i] = BarWaveColour(nodeRoles, position, palette, s.ColourBlend);
            zones[zone]   = RgbColor.Lerp(rest, waveColour[i], heat[i]);
        }

        if (zones is not null && bar is not null && cue.Presence > 0f)
        {
            if (!cue.IsFull)
            {
                // Each zone mixes from the bar as the Base left it — or Stage's solid colour when there is no Base — toward the wave's
                // result. That includes a Dark background's black under the path and zones the path does not name, so at presence 0
                // the bar is exactly what it would be with no path at all.
                var before = intents[bar.Id];
                for (int z = 0; z < zones.Length; z++)
                {
                    var neutral = before.SegmentColors is { } b ? (z < b.Count ? b[z] : RgbColor.Black) : before.Color;
                    zones[z] = RgbColor.Lerp(neutral, zones[z], cue.Presence);
                }
            }
            intents[bar.Id] = intents[bar.Id] with { SegmentColors = zones };
        }

        // The wave's own output, kept for Studio's path strip.
        var presentIndex = new List<int>(present0);
        for (int i = 0; i < nodes.Count; i++)
            if (present[i]) presentIndex.Add(i);

        var markers = new int[nodes.Count];
        int headNode = -1;
        if (present0 > 0)
        {
            switch (s.Gesture)
            {
                case PathGesture.Converge:
                case PathGesture.Diverge:
                {
                    // The ring the head is on: its two nodes point the way the pair is travelling (toward the middle for converge).
                    int axis = Math.Clamp((int)MathF.Round(_path.Head, MidpointRounding.AwayFromZero), 0, rings - 1);
                    bool inward = s.Gesture == PathGesture.Converge;
                    int ring = inward ? axis : rings - 1 - axis;
                    bool towardMiddle = (_path.Sign > 0) == inward;
                    int left = ring, right = present0 - 1 - ring;
                    markers[presentIndex[left]] = towardMiddle ? +1 : -1;
                    if (right != left) markers[presentIndex[right]] = towardMiddle ? -1 : +1;
                    headNode = presentIndex[left];
                    break;
                }

                case PathGesture.CallResponse:
                {
                    // The loudest node of each region, pointing the way the conversation runs.
                    for (int region = 0; region < 2; region++)
                    {
                        int best = -1; float top = 0.05f;
                        for (int k = 0; k < present0; k++)
                        {
                            bool inRegion = PathPatterns.IsResponse(k, present0, reversedCr) == (region == 1);
                            if (inRegion && heat[presentIndex[k]] > top) { top = heat[presentIndex[k]]; best = k; }
                        }
                        if (best >= 0) markers[presentIndex[best]] = reversedCr ? -1 : +1;
                    }
                    int loudest = presentIndex.OrderByDescending(x => heat[x]).FirstOrDefault(-1);
                    headNode = loudest >= 0 && heat[loudest] > 0f ? loudest : -1;
                    break;
                }

                default:
                {
                    int nearest = Math.Clamp((int)MathF.Round(_path.Head, MidpointRounding.AwayFromZero), 0, present0 - 1);
                    headNode = presentIndex[nearest];
                    markers[headNode] = _path.Sign;
                    break;
                }
            }
        }

        PathDiagnostics = new PathDiagnostics
        {
            Gesture  = s.Gesture,
            Nodes    = nodes,
            Present  = present,
            Heat     = [.. heat],
            Colour   = waveColour,
            Travel   = _path.Sign,
            HeadNode = headNode,
            Marker   = markers,
        };
    }

    /// <summary>A bar zone's wave colour: a blend of the two palette roles the gradient position falls between. Never a colour outside them.</summary>
    private static RgbColor BarWaveColour(List<PaletteRole> roles, float position, ColorPalette? palette, PixelBarBlend blend)
    {
        if (palette is null) return RgbColor.Black;

        int k   = roles.Count;
        int seg = Math.Min((int)position, k - 1);
        var a   = RoleColor(roles[seg], palette);
        var b   = RoleColor(roles[(seg + 1) % k], palette);
        float t = position - seg;
        return blend == PixelBarBlend.Rgb ? RgbColor.Lerp(a, b, t) : RgbColor.LerpHsv(a, b, t);
    }

    private static RgbColor RoleColor(PaletteRole role, ColorPalette palette) => role switch
    {
        PaletteRole.Secondary => palette.Secondary,
        PaletteRole.Accent    => palette.Accent,
        _                     => palette.Primary,
    };

    /// <summary>0 for Spider L, 1 for Spider R — by T-bar membership, the same test the Mirror sweep uses.</summary>
    private static int FixtureIndex(FixtureInstance fixture) =>
        fixture.GroupIds.Contains(FixtureGroup.TBarRight) ? 1 : 0;

    private static int PatternWidth(SpiderLensAnimationSettings settings, int max) =>
        Math.Clamp(settings.Intensity == SpiderLensIntensityMode.Trail ? settings.TrailLength : settings.RunnerSize, 1, max);

    /// <summary>
    /// Relationship-based generation: one pattern on Spider L's eight lenses, with Spider R's derived
    /// from it by the activation and colour relationships (independently). Identical on both is
    /// exactly what every pre-M5 profile did. Spider C (<paramref name="pair"/> false) is just the
    /// base eight.
    /// </summary>
    private static SpiderLensField ProduceRelationshipField(SpiderLensAnimationSettings s, float phase, bool pair)
    {
        int  width = PatternWidth(s, SpiderLensLayout.CellCount);
        bool trail = s.Intensity == SpiderLensIntensityMode.Trail;

        var heatL = SpiderPatternGenerator.Heat(s.Pattern, phase, width, trail);

        var armB    = s.ArmBForeground ?? s.Foreground;
        var sourceL = new SpiderLensColorSource[SpiderLensLayout.CellCount];
        for (int i = 0; i < sourceL.Length; i++)
            sourceL[i] = SpiderLensLayout.CoordOf(i).Row == 0 ? s.Foreground : armB;

        if (!pair) return new SpiderLensField(heatL, sourceL);

        var heatR = SpiderLensRelationships.Activation(
            s.ActivationRelationship, heatL,
            offsetHeat:      () => SpiderPatternGenerator.Heat(s.Pattern, phase + s.RelationshipOffset, width, trail),
            independentHeat: () => SpiderPatternGenerator.Heat(s.IndependentPattern, phase, width, trail));

        var independent = Enumerable.Repeat(s.IndependentForeground ?? s.Foreground, SpiderLensLayout.CellCount).ToArray();
        var sourceR = SpiderLensRelationships.Colors(s.ColorRelationship, sourceL, s.ColorOffsetSteps, independent);

        return new SpiderLensField([.. heatL, .. heatR], [.. sourceL, .. sourceR]);
    }

    /// <summary>
    /// Global choreography: a runner along an explicit order over all 16 lenses, regardless of which
    /// fixture or arm each cell belongs to. An entry whose role is Off stays dark when the runner
    /// reaches it; an entry with no role takes the profile's foreground.
    /// </summary>
    private static SpiderLensField ProduceGlobalField(
        SpiderLensAnimationSettings s, float phase, int[] cells, LensRole?[] roles)
    {
        int width = PatternWidth(s, SpiderTopology.CellCount);
        var heat  = SpiderPatternGenerator.PathChase(cells, SpiderTopology.CellCount, phase, width,
                        s.Intensity == SpiderLensIntensityMode.Trail);

        var field = new SpiderLensField(SpiderTopology.CellCount, s.Foreground);
        Array.Copy(heat, field.Heat, heat.Length);

        for (int i = 0; i < cells.Length; i++)
        {
            switch (roles[i])
            {
                case LensRole.Off:
                    field.Heat[cells[i]] = 0f;
                    break;
                case { } role:
                    field.Source[cells[i]] = SpiderLensColorSource.FromRole(role switch
                    {
                        LensRole.Secondary => PaletteRole.Secondary,
                        LensRole.Accent    => PaletteRole.Accent,
                        _                  => PaletteRole.Primary,
                    });
                    break;
            }
        }
        return field;
    }

    /// <summary>How hot becomes how bright, for whichever producer made the heat.</summary>
    private static void ShapeHeat(float[] heat, SpiderLensIntensityMode mode, float phase)
    {
        if (mode == SpiderLensIntensityMode.OnOff)
        {
            for (int i = 0; i < heat.Length; i++) heat[i] = heat[i] >= 0.5f ? 1f : 0f;
        }
        else if (mode == SpiderLensIntensityMode.Breathing)
        {
            // The pattern's own binary core (ignores soft falloff) multiplied by a slow sine
            // envelope — the spatial shape stays crisp; the room-visible effect is the whole
            // arrangement breathing together.
            float breath = 0.5f + 0.5f * MathF.Sin(phase * MathF.PI * 2f);
            for (int i = 0; i < heat.Length; i++) heat[i] = (heat[i] >= 0.5f ? 1f : 0f) * breath;
        }
        // Fade and Trail use the generator's own continuous falloff as-is.
    }

    private static RgbColor ResolveLensColor(SpiderLensColorSource source, ColorPalette? palette) =>
        source.Kind switch
        {
            SpiderLensColorSourceKind.Explicit => source.Color,
            SpiderLensColorSourceKind.Off      => RgbColor.Black,
            _ => palette is null
                ? RgbColor.Black
                : source.Role switch
                {
                    PaletteRole.Secondary => palette.Secondary,
                    PaletteRole.Accent    => palette.Accent,
                    _                     => palette.Primary,
                },
        };

    /// <summary>
    /// Advances one scope's lens-animation phase for this tick. One step = 1/8 of a full pattern
    /// cycle (the layout's own grain) in Beat/BarSync mode; Timer mode advances continuously
    /// rather than in discrete steps, since "seconds per full cycle" has no natural step size.
    /// Beat and BarSync steps come from the same <see cref="StepCounter"/> the wash chase and the
    /// intensity modulation use, so all of Motion shares one beat detection and one fallback.
    /// </summary>
    private static void AdvanceLensPhase(
        SpiderLensAnimationSettings settings,
        MusicalClock clock,
        float deltaSeconds,
        LensAnimState state,
        int cellsPerCycle)
    {
        float StepFraction = 1f / cellsPerCycle;   // one step = one cell of the cycle (8 per fixture, or the global order's length)
        float stepDelta = 0f;

        if (settings.Timing == MotionTimingMode.Timer)
        {
            float cycleSeconds = Math.Max(0.1f, settings.StepSeconds);
            stepDelta = deltaSeconds / cycleSeconds;
        }
        else
        {
            bool bars  = settings.Timing == MotionTimingMode.BarSync;
            int  count = bars ? settings.StepBars : (int)settings.StepBeats;

            if (state.Counter.Advance(clock, bars ? StepUnit.Bars : StepUnit.Beats, count, MusicalClock.DefaultBeatSeconds))
                stepDelta = StepFraction;
        }

        if (stepDelta == 0f) return;

        switch (settings.Progression)
        {
            case ProgressionMode.Reverse:
                state.Phase -= stepDelta;
                state.Phase -= MathF.Floor(state.Phase);
                break;

            case ProgressionMode.PingPong:
                state.Phase += stepDelta * state.Direction;
                if (state.Phase > 1f)      { state.Phase = 2f - state.Phase; state.Direction = -1; }
                else if (state.Phase < 0f) { state.Phase = -state.Phase;     state.Direction = 1;  }
                break;

            default: // Forward
                state.Phase += stepDelta;
                state.Phase -= MathF.Floor(state.Phase);
                break;
        }
    }

    // -----------------------------------------------------------------------
    // Intensity modulation
    // -----------------------------------------------------------------------
    //
    // The composition contract, in order:
    //   1. Stage composed each fixture's level (intent.Dimmer — its baseline, or a blend of two
    //      looks' baselines) and its limits (Min, Max, Ceiling).
    //   2. A level rule moves that level around itself by Depth × w × half the available swing,
    //      where w ∈ [-1,1] is the behavior's waveform, and the result is clamped to the band
    //      [Min, min(Max, Ceiling)] — widened only to include the composed level itself, so a
    //      mid-blend level outside the new band is never snapped by the clamp.
    //   3. Suppression instead switches the fixture off outright, bypassing the band (and so the
    //      Min floor). It is a separate path and can only darken.
    //   4. Motion never activates a fixture: an inactive intent is skipped by every rule.
    // The future combined-brightness budget runs after this pass and sees suppressed fixtures
    // as zero.

    private void ApplyModulation(
        IReadOnlyList<IntensityModulation>? rules,
        AudioSnapshot? audio,
        Dictionary<Guid, FixtureIntent> intents,
        RigDefinition rig,
        StageProfile? stage,
        MotionCue cue)
    {
        if (rules is null || rules.Count == 0)
        {
            _modulation.Clear();
            return;
        }

        while (_modulation.Count < rules.Count) _modulation.Add(new ModulationState());
        if (_modulation.Count > rules.Count) _modulation.RemoveRange(rules.Count, _modulation.Count - rules.Count);

        // Every rule's clock advances every tick, whether or not it currently claims a lit
        // fixture, so a rule's phase stays continuous.
        for (int i = 0; i < rules.Count; i++)
            AdvanceModulation(rules[i], _modulation[i], audio);

        // One rule per fixture: the first that names it. This is what stops two music-reactive
        // effects from stacking on the same fixture.
        var claimedBy = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var fixture in rig.Fixtures)
        {
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].FixtureNames.Count == 0 || rules[i].FixtureNames.Contains(fixture.Name))
                {
                    claimedBy[fixture.Name] = i;
                    break;
                }
            }
        }

        foreach (var fixture in rig.Fixtures)
        {
            if (!claimedBy.TryGetValue(fixture.Name, out int ruleIndex)) continue;
            if (!intents.TryGetValue(fixture.Id, out var intent) || !intent.IsActive) continue;

            var rule  = rules[ruleIndex];
            var state = _modulation[ruleIndex];

            StageFixtureRules? limits = null;
            stage?.Fixtures.TryGetValue(fixture.Name, out limits);

            bool opposed = IsOpposed(fixture.Name, limits, stage, claimedBy, ruleIndex);

            if (rule.Kind == ModulationKind.Suppression)
            {
                bool dark = state.Phase < Math.Clamp(rule.DarkFraction, 0f, 1f) || rule.DarkFraction >= 1f;
                if (opposed) dark = !dark;
                if (dark)
                {
                    // Suppression is on/off, so presence fades the dark phase in rather than scaling a depth: the level falls by
                    // `presence` of the way to off, and only full presence switches the fixture off outright.
                    if (cue.IsFull) Suppress(intents, fixture);
                    else if (cue.Presence > 0f) intents[fixture.Id] = intent with { Dimmer = intent.Dimmer * (1f - cue.Presence) };
                }
                continue;
            }

            if (limits is null) continue; // no Stage limits to modulate within

            float w = Waveform(rule, state, audio);
            if (opposed) w = -w;

            float level = intent.Dimmer;
            float lo    = Math.Min(limits.MinIntensity, level);
            float hi    = Math.Max(Math.Min(limits.MaxIntensity, limits.Ceiling), level);
            float half  = (hi - lo) * 0.5f;

            // Presence scales the depth; the waveform and its phase are untouched, so a gesture fading back in is mid-cycle.
            float modulated = Math.Clamp(level + Math.Clamp(rule.Depth, 0f, 1f) * cue.Presence * w * half, lo, hi);
            intents[fixture.Id] = intent with { Dimmer = modulated };
        }
    }

    /// <summary>
    /// Stage's Opposing relationship, carried into Motion: a fixture that Stage declares Opposing to
    /// a partner runs its waveform inverted, provided that partner is governed by the same rule (so
    /// the pair really is running one behavior). Synchronized and Independent need nothing — the
    /// shared rule clock already moves a rule's fixtures together. If each of a pair declares
    /// Opposing the other, only one is inverted, or the two inversions would cancel.
    /// </summary>
    private static bool IsOpposed(
        string name, StageFixtureRules? limits, StageProfile? stage,
        Dictionary<string, int> claimedBy, int ruleIndex)
    {
        if (limits is not { Coordination: StageCoordination.Opposing, CoordinatesWith: { Length: > 0 } partner })
            return false;
        if (stage is null || !stage.Fixtures.TryGetValue(partner, out var partnerRules) || !partnerRules.Enabled)
            return false;
        if (!claimedBy.TryGetValue(partner, out int partnerRule) || partnerRule != ruleIndex)
            return false;

        bool mutual = partnerRules is { Coordination: StageCoordination.Opposing } &&
                      string.Equals(partnerRules.CoordinatesWith, name, StringComparison.Ordinal);
        return !mutual || string.CompareOrdinal(name, partner) > 0;
    }

    private void AdvanceModulation(IntensityModulation rule, ModulationState state, AudioSnapshot? audio)
    {
        if (rule.Kind == ModulationKind.MusicReactive)
        {
            // Beat envelope: jumps to 1 on a beat and falls to 0 over one beat's length.
            float beatSeconds = _clock.BeatSeconds > 0f ? _clock.BeatSeconds : MusicalClock.DefaultBeatSeconds;
            state.BeatEnv = _clock.BeatFired
                ? 1f
                : Math.Max(0f, state.BeatEnv - _clock.DeltaSeconds / beatSeconds);
            return;
        }

        float fallbackBeat = 60f / Math.Max(20f, rule.FallbackBpm);
        float beat = _clock.BeatSeconds > 0f ? _clock.BeatSeconds : fallbackBeat;

        float cycleSeconds = rule.Timing switch
        {
            MotionTimingMode.Timer   => Math.Max(0.1f, rule.CycleSeconds),
            MotionTimingMode.BarSync => beat * 4f * Math.Max(1, rule.StepBars),
            _                        => beat * (int)rule.StepBeats,
        };

        // Free-running at the current tempo, so the phase is continuous through any loss or return
        // of rhythm lock — nothing ever jumps. While locked, each musical step boundary pulls the
        // phase part of the way toward zero, which is what keeps it on the beat.
        state.Phase += _clock.DeltaSeconds / cycleSeconds;
        state.Phase -= MathF.Floor(state.Phase);

        if (rule.Timing != MotionTimingMode.Timer)
        {
            bool bars    = rule.Timing == MotionTimingMode.BarSync;
            int  count   = bars ? rule.StepBars : (int)rule.StepBeats;
            bool stepped = state.Counter.Advance(_clock, bars ? StepUnit.Bars : StepUnit.Beats, count, fallbackBeat);

            if (stepped && _clock.Locked)
            {
                float error = state.Phase < 0.5f ? -state.Phase : 1f - state.Phase;
                state.Phase += error * PhaseLockGain;
                state.Phase -= MathF.Floor(state.Phase);
            }
        }
    }

    private const float PhaseLockGain = 0.35f;

    /// <summary>The behavior's waveform at this tick, in [-1, 1] (Delta and Beat sources: [0, 1]).</summary>
    private static float Waveform(IntensityModulation rule, ModulationState state, AudioSnapshot? audio)
    {
        float p = state.Phase;

        switch (rule.Kind)
        {
            case ModulationKind.Oscillate:
                return MathF.Sin(p * MathF.PI * 2f);

            case ModulationKind.Pulsation:
            {
                // Top of the swing at the cycle start, decaying quickly: a kick, not a sine.
                float decay = 1f - p;
                return 2f * decay * decay - 1f;
            }

            case ModulationKind.RiseAndHold:
            {
                float rise = Math.Clamp(rule.RiseFraction, 0.01f, 0.98f);
                float hold = Math.Clamp(rule.HoldFraction, 0f, 0.99f - rise);
                float fall = Math.Max(0.01f, 1f - rise - hold);

                if (p < rise)        return -1f + 2f * (p / rise);
                if (p < rise + hold) return 1f;
                return 1f - 2f * Math.Clamp((p - rise - hold) / fall, 0f, 1f);
            }

            case ModulationKind.MusicReactive:
                return rule.Source switch
                {
                    MusicReactiveSource.Delta   => Math.Clamp(Math.Max(0f, audio?.Energy.EnergyDelta ?? 0f) * 4f, 0f, 1f),
                    MusicReactiveSource.Beat    => state.BeatEnv,
                    _                           => Math.Clamp(audio?.Energy.Overall ?? 0f, 0f, 1f) * 2f - 1f,
                };

            default:
                return 0f;
        }
    }

    // -----------------------------------------------------------------------

    private static float SpeedToHz(MotionSpeed speed) => speed switch
    {
        MotionSpeed.Slow   => 0.15f,
        MotionSpeed.Medium => 0.35f,
        MotionSpeed.Fast   => 0.7f,
        _                  => 0.35f,
    };
}
