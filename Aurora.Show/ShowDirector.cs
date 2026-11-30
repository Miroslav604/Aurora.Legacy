namespace Aurora.Show;

/// <summary>
/// Coordinates five engines to produce <see cref="RigIntent"/> each tick.
/// All mutable show state lives here; engines are stateless except for accumulated
/// motion phase and effects timers.
/// </summary>
internal sealed class ShowDirector
{
    private readonly RigDefinition    _rig;
    private readonly ColorEngine      _colorEngine;
    private readonly StageEngine      _stageEngine;
    private readonly MotionEngine     _motionEngine;
    private readonly TransitionEngine _colorClock;   // Color's blend clock — and Stage's too while the two are linked
    private readonly TransitionEngine _stageClock;   // Stage's own, used only when the profile gives it a cadence
    private readonly EffectsEngine    _effectsEngine = new();

    // The room-brightness budget (M8). Owned by Stage's profile, evaluated here, last, on the final output.
    private readonly RoomBudgetEnforcer _budget = new();
    private readonly HashSet<Guid> _budgetExempt = new();

    private readonly ProfileResolver _profiles;   // the active Vibe and the overrides; every "which profile is in force" question goes through it
    private PartyPhase     _phase     = PartyPhase.Sunset;
    private float          _timeScale = 1f;
    private long           _sequence;
    private int            _streams;
    private readonly int?  _seed;

    // The Conductor (S4a): present only while the active Vibe has a valid Character. The director is its executor — it advances it,
    // publishes its selection to the resolver and its cue to Motion, and never lets it near an engine, an intent or Effects.
    private Conductor?              _conductor;
    private ConductorDiagnostics?   _conductorUnavailable;   // Invalid or Faulted: why the Vibe is running without its Character
    private MotionCue               _cue = MotionCue.Full;
    private int                     _conductorStreams;

    /// <summary>How a Conductor is built. A seam for tests (a Conductor that throws); production never replaces it.</summary>
    internal Func<Character, VibeDefinition, Random, Conductor> ConductorFactory { get; set; } = (c, v, r) => new Conductor(c, v, r);


    // The two layers (M10). Each has its own current/next pair and its own blend clock; ShowDirector merges
    // them into one frame per tick. Linked (the default — every catalog Vibe), Stage shares Color's clock and
    // the two always change together; otherwise Stage runs _stageClock on its own cadence.
    private ColorLook? _currentColor;
    private ColorLook? _nextColor;
    private StageLook? _currentStage;
    private StageLook? _nextStage;

    private bool _linked = true;

    // A forced blend (handover, Next, tuning) is in flight on that layer: Spider arms stay held until every
    // forced blend has settled — see SettleBlends and ReleaseSpiderHold.
    private bool _colorForced;
    private bool _stageForced;
    private bool _blendCompleted;

    // The palette that actually reached the fixtures on the last tick — equal to the current
    // look's palette when settled, and the blended value while a transition runs.
    private ColorPalette? _livePalette;


    // Last tick's effect set, kept as the immutable copy EffectsEngine already builds. BuildStatus
    // must not hand out the engine's own live set: that set is cleared and refilled on the show
    // thread every tick while the operator's status reads it on the UI thread, and every layer
    // boundary in Aurora carries immutable snapshots.
    private IReadOnlySet<LiveEffectType> _activeEffects = EffectsEngine.NoEffects;

    private DateTimeOffset _lastTick = DateTimeOffset.MinValue;

    // The show clock. Every look is stamped from ShowContext.Now so the show layer never reads
    // the wall clock directly; UtcNow appears only before the first tick has supplied a time.
    private DateTimeOffset ShowNow =>
        _lastTick == DateTimeOffset.MinValue ? DateTimeOffset.UtcNow : _lastTick;

    /// <summary>
    /// The transition profile actually in force. Everything that hands a profile to
    /// <see cref="TransitionEngine"/> must go through here rather than reaching for
    /// <c>_vibe.Transition</c>: a tuned transition governs the blend a phase or vibe change starts
    /// just as much as the blends the timer starts. <see cref="SetPhase"/> and <see cref="SetVibe"/>
    /// used the vibe's own, so the first look after either one silently ran the vibe's curve and
    /// timer band while the picker still showed the override — and it left the engine's sampled timer
    /// interval and the per-tick profile disagreeing about which profile they came from.
    /// </summary>
    private TransitionProfile ActiveTransition => _profiles.Transition;

    /// <summary>The clock Stage blends on: Color's own while the layers are linked, otherwise Stage's.</summary>
    private TransitionEngine StageClock => _linked ? _colorClock : _stageClock;

    // Stage's timing fields as a profile, built once per profile instance rather than every tick.
    private TransitionProfile? _stageTimingsOf;
    private TransitionProfile? _stageTimings;

    private TransitionProfile StageTimings(TransitionProfile profile)
    {
        if (!ReferenceEquals(profile, _stageTimingsOf))
        {
            _stageTimings   = profile.StageTimings();
            _stageTimingsOf = profile;
        }
        return _stageTimings!;
    }

    internal ShowDirector(RigDefinition rig) : this(rig, null) { }

    // A seed makes every random draw in the director's engines reproducible (tests). Laser shuffles in
    // EffectsEngine keep their own unseeded draws.
    internal ShowDirector(RigDefinition rig, int? seed)
    {
        Random Stream() => seed is { } s ? new Random(s * 31 + _streams++) : new Random();
        _colorEngine      = new ColorEngine(Stream());
        _stageEngine      = new StageEngine(Stream());
        _motionEngine     = new MotionEngine(Stream());
        _colorClock = new TransitionEngine(Stream());
        _stageClock = new TransitionEngine(Stream());

        _rig  = rig;
        _seed = seed;
        _profiles = new ProfileResolver(VibeCatalog.GetDefault(PartyPhase.Sunset));
        _colorClock.SetProfile(ActiveTransition);

        // The default Vibe may run Stage on its own cadence (Catalog V1 does): start in the state SyncLinkage would reach, so the
        // first override set or cleared is not mistaken for a change of linkage and does not force a spurious blend.
        _linked = ActiveTransition.StageCadence is null;
        if (!_linked) _stageClock.SetProfile(StageTimings(ActiveTransition));

        ActivateConductor();
    }

    internal RigIntent Tick(ShowContext context)
    {
        float delta = _lastTick == DateTimeOffset.MinValue
            ? 0.033f
            : (float)(context.Now - _lastTick).TotalSeconds;
        _lastTick = context.Now;
        delta = Math.Clamp(delta, 0f, 0.2f); // guard against stalls / debugger pauses

        // The Conductor lives on show time (real delta × time scale): paused, it does not move. Motion keeps its own unscaled time.
        AdvanceConductor(delta * _timeScale, context.Audio);

        // Each layer's clock is evaluated once, here, and every read below sees the result — so a frame is
        // composed from one consistent state of both layers, never from one that is half-advanced. Linked,
        // Stage reads Color's clock and has none of its own to evaluate.
        var transition = ActiveTransition;
        _colorClock.Evaluate(transition, context.Audio, delta, _timeScale);
        if (!_linked) _stageClock.Evaluate(StageTimings(transition), context.Audio, delta, _timeScale);

        AdvanceColorLayer(context.Now);
        AdvanceStageLayer(context.Now);
        ReleaseSpiderHold();

        var baseIntent = BuildBlendedIntent(context.Now, delta, context.Audio);
        var effects    = _effectsEngine.Apply(_profiles.Effects, context.Now);
        _activeEffects = effects.ActiveEffects;
        _budgetExempt.Clear();
        var finalIntent = EffectsComposer.Apply(baseIntent, effects, _rig, _budgetExempt, context.Now);

        // Last of all: whatever Stage, Color, Motion and Effects produced is checked against the room budget.
        return _budget.Apply(finalIntent, _rig, _profiles.Stage.Budget, _budgetExempt, delta);
    }

    internal void SetPhase(PartyPhase phase)
    {
        SettleBlends(color: true, stage: true);
        _phase = phase;
        // Keep the current vibe if it exists in the new phase; otherwise fall back to default.
        _profiles.Vibe = VibeCatalog.Find(phase, _profiles.Vibe.Name) ?? VibeCatalog.GetDefault(phase);
        ActivateConductor();
        RestartClocks();
        // Same reason ClearProfileOverrides forces a blend: nulling the next look alone only makes a
        // fresh look for later, and the current look — what actually renders while idle — would sit
        // on the old phase's look until whatever transition the new one happens to schedule on
        // its own. The catalog's Timer profile waits 8–16s, so an operator clicking a phase tile
        // would see nothing happen for up to a quarter of a minute — and longer for a tuned one.
        BeginForcedBlend(color: true, stage: true);
    }

    internal void SetVibe(string vibeId)
    {
        var found = VibeCatalog.Find(_phase, vibeId);
        if (found is null) return;   // unknown vibe must not disturb the running blend

        SettleBlends(color: true, stage: true);
        _profiles.Vibe = found;
        ActivateConductor();
        RestartClocks();
        BeginForcedBlend(color: true, stage: true);
    }

    /// <summary>
    /// Activates a vibe by name or ID, searching across all phases. If the vibe is in a different
    /// phase than the currently active one, both phase and vibe are switched atomically with an
    /// immediate blend. Use this when the operator explicitly selects a vibe from any phase, e.g.
    /// when browsing phases in the UI without activating them until a vibe tile is clicked.
    /// </summary>
    internal void SetVibeFromAnyPhase(string vibeId)
    {
        var found = VibeCatalog.FindAnyPhase(vibeId);
        if (found is null) return;   // unknown vibe must not disturb the running blend

        SettleBlends(color: true, stage: true);
        _phase = found.Value.Phase;
        _profiles.Vibe = found.Value.Vibe;
        ActivateConductor();
        RestartClocks();
        BeginForcedBlend(color: true, stage: true);
    }

    internal void TriggerEffect(LiveEffectRequest request)
        => _effectsEngine.EnqueueRequest(request);

    internal void ForceNextLook()
    {
        SettleBlends(color: true, stage: true);
        BeginForcedBlend(color: true, stage: true);
        _nextColor = GenerateColor(ShowNow);
        _nextStage = GenerateStage(ShowNow);
    }

    internal void SetTimeScale(float scale)
        => _timeScale = Math.Max(0f, scale); // 0 = paused (no transitions fire)


    /// <summary>The profile the Stage look on stage was generated from, and the one pre-generated to follow it. For tests and diagnostics; null before the first tick.</summary>
    internal (StageProfile? Current, StageProfile? Next, bool Blending) StageLooks => (_currentStage?.Profile, _nextStage?.Profile, StageClock.IsTransitioning);

    /// <summary>As <see cref="StageLooks"/> for Color.</summary>
    internal (ColorProfile? Current, ColorProfile? Next, bool Blending) ColorLooks => (_currentColor?.Profile, _nextColor?.Profile, _colorClock.IsTransitioning);
    // ── Conductor ────────────────────────────────────────────────────────

    /// <summary>
    /// Activates an arbitrary Vibe definition exactly as <see cref="SetVibeFromAnyPhase"/> activates a catalogue one. The only way to run a
    /// Vibe that has a Character today, since no catalogue Vibe does; it is what a Studio Character picker will call.
    /// </summary>
    internal void SetVibeDefinition(VibeDefinition vibe)
    {
        SettleBlends(color: true, stage: true);
        _profiles.Vibe = vibe;
        ActivateConductor();
        RestartClocks();
        BeginForcedBlend(color: true, stage: true);
    }

    /// <summary>Freezes (or releases) the current composition's dwell. False when there is no Conductor. See <see cref="Conductor.SetHeld"/>.</summary>
    internal bool HoldComposition(bool hold)
    {
        if (_conductor is null) return false;
        _conductor.SetHeld(hold);
        return true;
    }

    /// <summary>Moves to the next composition now. False when there is no Conductor, it is suspended, or a transition is already in flight. See <see cref="Conductor.RequestNext"/>.</summary>
    internal bool NextComposition()
    {
        if (_conductor is null) return false;
        try { return _conductor.RequestNext(); }
        catch (Exception ex) { FaultConductor(ex); return false; }
    }

    /// <summary>
    /// Builds the Conductor for the Vibe now active — or none. A Vibe with no Character gets none and nothing else here runs (no random
    /// draw, no allocation beyond clearing fields). An invalid Character is not repaired: the Vibe runs as if it had none and says why.
    /// </summary>
    /// <param name="operatorEvent">
    /// True when the operator caused this (choosing or dropping an experimental Character): if that changes the Color or Stage profile in force,
    /// the layers are handed over with a forced blend, exactly as an override would be. A Vibe or Phase change forces its own blend.
    /// </param>
    private void ActivateConductor(bool operatorEvent = false)
    {
        _conductor = null;
        _conductorUnavailable = null;

        var character = _profiles.Character;
        if (character is not null)
        {
            var errors = CharacterValidator.Validate(character, _profiles.Vibe);
            if (errors.Count > 0)
            {
                _conductorUnavailable = new ConductorDiagnostics { State = ConductorState.Invalid, Character = character.Name, Message = string.Join(" ", errors), Executed = Conductor.Executed };
            }
            else
            {
                try
                {
                    var rng = _seed is { } s ? new Random(s * 31 + 1_000_003 + _conductorStreams++) : new Random();
                    _conductor = ConductorFactory(character, _profiles.Vibe, rng);
                    if (_profiles.HasCreativeOverride) _conductor.Suspend();   // overrides survive a Vibe change; the Conductor yields to them
                }
                catch (Exception ex) { FaultConductor(ex); return; }
            }
        }
        PublishConductor(operatorEvent);
    }

    private void AdvanceConductor(float scaledDelta, AudioSnapshot? audio)
    {
        if (_conductor is null) return;
        // A Conductor failure must never take the lights down with it: record it, drop to the Vibe's own profiles at full presence, and
        // carry on. It is surfaced in ShowStatus.Conductor and the debug output, not swallowed silently.
        ConductorEngines lookRequest;
        try
        {
            _conductor.Observe(new LookObservation(
                _currentColor?.Profile, _nextColor?.Profile, _colorClock.IsTransitioning,
                _currentStage?.Profile, _nextStage?.Profile, StageClock.IsTransitioning,
                ColorSecondsToBlend: _colorClock.SecondsToNextBlend(ActiveTransition),
                StageSecondsToBlend: StageClock.SecondsToNextBlend(_linked ? ActiveTransition : StageTimings(ActiveTransition))));
            _conductor.Advance(scaledDelta, audio);
            lookRequest = _conductor.TakeLookRequest();
        }
        catch (Exception ex) { FaultConductor(ex); return; }

        PublishConductor(operatorEvent: false);

        // The Conductor's one last resort: a composition's gesture has waited so long for its look that it asks for one. An ordinary look change on
        // just those layers — the same thing the operator's Next look does — not a cadence of its own.
        if (lookRequest != ConductorEngines.None && _currentColor is not null)
            ForceLayers(lookRequest.HasFlag(ConductorEngines.Color), lookRequest.HasFlag(ConductorEngines.Stage));
    }

    /// <summary>The Conductor yields wholly while any Color, Stage, Motion or Transition override is active, and restarts from Home when it is gone.</summary>
    private void SyncConductorSuspension()
    {
        if (_conductor is null) return;
        bool wantSuspended = _profiles.HasCreativeOverride;
        if (wantSuspended == _conductor.IsSuspended) return;
        try { if (wantSuspended) _conductor.Suspend(); else _conductor.Resume(); }
        catch (Exception ex) { FaultConductor(ex); return; }
        PublishConductor(operatorEvent: true);
    }

    /// <summary>
    /// Hands the Conductor's current selection and cue to the resolver and Motion. When the Color or Stage profile in force changes:
    /// <list type="bullet">
    /// <item>an operator event (a Character chosen or dropped, a suspension or resume, a fault) hands the layer over with a forced blend, as an override
    /// does — otherwise the room would keep the old layout until a blend happened to arrive;</item>
    /// <item>the Conductor's own composition change only replaces the layer's pre-generated next look, if it is idle, so that the layer's <i>next
    /// ordinary blend</i> lands on the new profile. A blend already under way is left alone; the look generated when it completes uses the new
    /// profile. Nothing is forced and nothing visible changes at the moment of the swap.</item>
    /// </list>
    /// </summary>
    private void PublishConductor(bool operatorEvent)
    {
        var before = _profiles.Conductor;
        var after  = _conductor?.Active;
        _profiles.Conductor = after;
        _cue                = _conductor?.Cue ?? MotionCue.Full;

        // Compared as the profile that would be in force, so a Home composition that simply uses the Vibe's own Color/Stage (null here) is no change.
        bool colorChanged = !ReferenceEquals(before?.Color ?? _profiles.Vibe.Color, after?.Color ?? _profiles.Vibe.Color);
        bool stageChanged = !ReferenceEquals(before?.Stage ?? _profiles.Vibe.Stage, after?.Stage ?? _profiles.Vibe.Stage);
        if ((!colorChanged && !stageChanged) || _currentColor is null) return;   // before the first tick the first looks use whatever is in force

        if (operatorEvent) { ForceLayers(colorChanged, stageChanged); return; }

        if (colorChanged && !_colorClock.IsTransitioning) _nextColor = GenerateColor(ShowNow);
        if (stageChanged && !StageClock.IsTransitioning)  _nextStage = GenerateStage(ShowNow);
    }

    private void FaultConductor(Exception ex)
    {
        System.Diagnostics.Debug.WriteLine($"[Aurora.Show] Conductor fault: {ex}");
        _conductor = null;
        _conductorUnavailable = new ConductorDiagnostics { State = ConductorState.Faulted, Character = _profiles.Character?.Name, Message = ex.Message, Executed = Conductor.Executed };
        PublishConductor(operatorEvent: true);   // no partly-applied composition stays: Color and Stage return to the Vibe's
    }

    /// <summary>
    /// The limits Motion must respect: the Stage profile of the look actually on stage — or, while Stage blends toward another look, the stricter of
    /// the two. Only a Conductor that executes Stage needs this (its profile can differ from the look on stage for a while); everything else uses the profile
    /// in force, exactly as before.
    /// </summary>
    internal StageProfile MotionLimits()
    {
        if (_profiles.Conductor?.Stage is null || _currentStage?.Profile is not { } current) return _profiles.Stage;
        if (!StageClock.IsTransitioning || _nextStage?.Profile is not { } next || ReferenceEquals(current, next)) return current;

        if (!ReferenceEquals(_limitsOf1, current) || !ReferenceEquals(_limitsOf2, next))
        {
            _limits = StageLimits.Stricter(current, next);
            _limitsOf1 = current; _limitsOf2 = next;
        }
        return _limits!;
    }

    private StageProfile? _limits, _limitsOf1, _limitsOf2;

    /// <summary>
    /// Forwards the operator's haze selection to <see cref="EffectsEngine"/>, which holds and
    /// restates it — see <c>Specs.Reference/05-Rig.md</c>, "The hazer is an operator instrument, held by
    /// EffectsEngine rather than decided by any engine". Unknown ids are ignored, as
    /// <see cref="SetVibe"/> ignores an unknown vibe — a mistyped id must not silently stop the pump.
    /// </summary>
    /// <remarks>
    /// Unlike every other setter here this forces nothing: no look regeneration, no blend, no
    /// transition. There is nothing to regenerate, because no look and no engine decides this value —
    /// the next tick's assembly restates it directly. Deliberately absent, all three designed and
    /// dropped: a rate limit, a density ceiling, and a per-phase target. Do not add them.
    /// </remarks>
    internal void SetAtmosphereProfile(string id)
        => _effectsEngine.SetAtmosphere(id);

    /// <summary>
    /// UV's held target — both Live's picker-plus-toggle and Studio's preview button call this
    /// directly, same as <see cref="SetAtmosphereProfile"/>'s role for Haze. Null turns UV off.
    /// </summary>
    internal void SetUvProfile(UvProfile? profile)
        => _effectsEngine.SetUvTarget(profile);

    /// <summary>
    /// Studio's tuning path — forwards an arbitrary, possibly not-yet-catalogued profile straight
    /// to <see cref="EffectsEngine.PreviewAtmosphere"/>. See that method for why this is safe
    /// alongside <see cref="SetAtmosphereProfile"/>'s catalog-only restriction.
    /// </summary>
    internal void PreviewAtmosphereProfile(AtmosphereProfile profile)
        => _effectsEngine.PreviewAtmosphere(profile);

    internal void SetProfileOverrides(ProfileOverrides overrides)
    {
        // Only Color and Stage are baked into the layers — Motion/Transition/Effects are
        // applied every tick and take effect immediately without look regeneration.
        //
        // Compared by value, not by reference. The tuning pages rebuild the whole profile record on
        // every slider value change, so a reference comparison reported a changed look on each one
        // and re-seeded the hue mid-drag: nudging Saturation by a pixel repainted the entire
        // palette, tens of times per drag. Same reason EffectsEngine.TrackBehavior compares by value.
        // ProfileValues, not record equality: a profile's lists and dictionaries (Stage's fixture map,
        // a palette list) are fresh instances on every rebuild, which record equality calls different.
        bool colorChanged = !ProfileValues.Equal(_profiles.Overrides.Color, overrides.Color);
        bool stageChanged = !ProfileValues.Equal(LookPart(_profiles.Overrides.Stage), LookPart(overrides.Stage));   // the budget is not part of the look

        // Choosing (or dropping) an experimental Character builds (or discards) the Conductor; any other change only decides whether it yields.
        bool characterChanged = !ReferenceEquals(_profiles.Overrides.Character, overrides.Character);
        _profiles.SetOverrides(overrides);
        if (characterChanged) ActivateConductor(operatorEvent: true); else SyncConductorSuspension();

        SyncLinkage();
        if (colorChanged || stageChanged) ForceLayers(colorChanged, stageChanged);
    }

    internal void ClearProfileOverrides()
    {
        // An override that says what the Vibe already says is not a change to look at — clearing it leaves the look alone.
        var colorOverride = _profiles.Overrides.Color;
        var stageOverride = _profiles.Overrides.Stage;
        bool colorChanged = colorOverride is not null && !ProfileValues.SameSettings(colorOverride, _profiles.Vibe.Color);
        bool stageChanged = stageOverride is not null && !ProfileValues.SameSettings(LookPart(stageOverride), LookPart(_profiles.Vibe.Stage));

        _profiles.ClearOverrides();
        SyncConductorSuspension();

        SyncLinkage();
        // Mirror SetProfileOverrides: nulling the next look alone only makes a fresh look get
        // generated and sit unused — the current look, what BuildBlendedIntent actually renders
        // when idle, only advances on the transition engine's own cadence. Without forcing a
        // blend here, the control panel snaps back to the vibe immediately (it reads Applied()
        // directly) while Stage keeps showing the tuned override until some later, unrelated
        // transition happens to land.
        if (colorChanged || stageChanged) ForceLayers(colorChanged, stageChanged);
    }

    internal VibeProfiles GetVibeProfiles() => _profiles.VibeBound;

    /// <summary>
    /// The palette on air right now, for preview surfaces (swatches, hue wheel).
    /// Null until the first tick has produced one.
    /// </summary>
    /// <remarks>
    /// Palette is the blended value while a transition runs, so previews follow the blend rather
    /// than holding the old look and snapping when it completes. SeedHue deliberately stays the
    /// current look's own seed: consumers simulate future looks forward from it, and the engine's
    /// seed has already advanced to the look being blended toward.
    /// </remarks>
    internal (ColorPalette Palette, float SeedHue)? GetCurrentPalette()
    {
        if (_currentColor is null) return null;
        return (_livePalette ?? _currentColor.Palette, _currentColor.SeedHue);
    }

    /// <summary>
    /// A Stage profile as the look generator sees it. The room budget is configuration read live every tick,
    /// not an input to a look, so changing it must not re-roll Stage's choices or force a blend — tuning the
    /// budget while the room is running would otherwise redo the whole look on every slider tick.
    /// </summary>
    private static StageProfile? LookPart(StageProfile? stage) => stage is null ? null : stage with { Budget = null };

    internal ShowStatus BuildStatus(AudioSnapshot? audio = null) => new()
    {
        ActivePhase        = _phase,
        ActiveVibeName     = _profiles.Vibe.Name,
        IsTransitioning    = _colorClock.IsTransitioning || StageClock.IsTransitioning,
        TransitionProgress = _colorClock.IsTransitioning ? _colorClock.BlendProgress : StageClock.BlendProgress,
        ColorTransitionProgress = _colorClock.BlendProgress,
        StageTransitionProgress = StageClock.BlendProgress,
        HandoverActive          = _colorForced || _stageForced,
        SpiderArmsHeld          = _motionEngine.SpiderMotionHeld,
        ActiveEffects      = _activeEffects,
        BpmMode            = ResolveBpmMode(audio),
        AtmosphereProfileId = _effectsEngine.CurrentAtmosphere.Id,
        UvProfileName       = _effectsEngine.CurrentUvTarget?.Name,
        TimeScale           = _timeScale,
        RoomBrightness      = _budget.Estimate,
        BudgetScale         = _budget.Scale,
        Path                = _motionEngine.PathDiagnostics,
        Conductor           = _conductor?.Diagnose() ?? _conductorUnavailable,
    };

    // -----------------------------------------------------------------------

    /// <summary>
    /// Settles the look an in-flight blend was heading toward, before a forced transition replaces
    /// that blend. Also the single chokepoint every forced-blend caller (<see cref="SetPhase"/>,
    /// <see cref="SetVibe"/>, <see cref="SetVibeFromAnyPhase"/>, <see cref="SetProfileOverrides"/>,
    /// <see cref="ClearProfileOverrides"/>, <see cref="ForceNextLook()"/>) already routes through, so
    /// it is also where Spider arm movement is frozen for the duration of that blend — see
    /// <see cref="MotionEngine.FreezeSpiderMotion"/> and the matching release in <see cref="ReleaseSpiderHold"/>.
    /// </summary>
    /// <remarks>
    /// Specs.Reference/03-Show.md: forcing a look "snaps current transition to completion, then starts a new
    /// transition". Without this the half-finished blend was simply abandoned — the destination look
    /// was dropped and the stage fell back to where the blend had started, so pressing Next mid-blend
    /// showed the look being left rather than the one being arrived at. Must run before the caller
    /// nulls the next look, since that is the look being settled onto. Only the layers being forced are
    /// settled: a layer left alone keeps blending on its own clock.
    /// <para>
    /// The freeze call runs unconditionally: a forced blend started from an idle (non-transitioning)
    /// state is the common case — clicking a new Vibe while nothing was mid-blend — and still changes the
    /// active Motion profile the very next tick, which is exactly the jump this protects against.
    /// </para>
    /// </remarks>
    private void SettleBlends(bool color, bool stage)
    {
        _motionEngine.FreezeSpiderMotion();

        if (color && _colorClock.IsTransitioning)
        {
            _currentColor = _nextColor ?? _currentColor;
            _nextColor    = null;
        }

        if (stage && StageClock.IsTransitioning)
        {
            _currentStage = _nextStage ?? _currentStage;
            _nextStage    = null;
        }
    }

    /// <summary>
    /// Starts a blend now on each named layer. Linked, Color's clock is Stage's too, so naming either starts
    /// the one shared blend (and it is started once — a second start would re-roll the timer).
    /// </summary>
    private void BeginForcedBlend(bool color, bool stage)
    {
        if (_linked) color = stage = color || stage;

        if (color) { _nextColor = null; _colorForced = true; }
        if (stage) { _nextStage = null; _stageForced = true; }

        if (color) _colorClock.ForceNextLook(ActiveTransition);
        if (stage && !_linked) _stageClock.ForceNextLook(StageTimings(ActiveTransition));
    }

    private void ForceLayers(bool color, bool stage)
    {
        if (_linked) color = stage = color || stage;
        SettleBlends(color, stage);
        BeginForcedBlend(color, stage);
    }

    /// <summary>
    /// Points the clocks at the profile now in force, after a Vibe or Phase change: fresh timers, and the
    /// layers linked or separate according to whether that profile gives Stage a cadence of its own.
    /// </summary>
    private void RestartClocks()
    {
        SyncLinkage();
        var transition = ActiveTransition;
        _colorClock.SetProfile(transition);
        if (!_linked) _stageClock.SetProfile(StageTimings(transition));
    }

    /// <summary>
    /// Follows the active profile moving between linked and separate cadences. Stage then changes clock, so
    /// whatever either layer was blending toward is settled and both start a fresh blend — the same as a
    /// handover — rather than leave a half-finished blend with nothing driving it. Nothing happens, and no
    /// random draw is made, while the linkage is unchanged (every catalog Vibe, always).
    /// </summary>
    private void SyncLinkage()
    {
        bool linked = ActiveTransition.StageCadence is null;
        if (linked == _linked) return;

        SettleBlends(color: true, stage: true);

        _linked = linked;
        var transition = ActiveTransition;
        _colorClock.SetProfile(transition);
        if (!_linked) _stageClock.SetProfile(StageTimings(transition));

        BeginForcedBlend(color: true, stage: true);
    }

    private void AdvanceColorLayer(DateTimeOffset now)
    {
        // Prime both on the first tick.
        if (_currentColor is null)
        {
            _currentColor = GenerateColor(now);
            _nextColor    = GenerateColor(now);
        }
        // Blend just completed: settle on the look we blended TO, then prime the next one.
        // Must happen here — before BuildBlendedIntent — so the current look is already correct
        // when we render this frame. Doing it inside BuildBlendedIntent caused a one-frame snap
        // because the next look was overwritten with a fresh one before the current one advanced.
        else if (_colorClock.ShouldGenerateNext)
        {
            _currentColor   = _nextColor ?? _currentColor;
            _nextColor      = GenerateColor(now);
            _colorForced    = false;
            _blendCompleted = true;
        }
        else if (_nextColor is null)
        {
            _nextColor = GenerateColor(now);
        }
    }

    private void AdvanceStageLayer(DateTimeOffset now)
    {
        if (_currentStage is null)
        {
            _currentStage = GenerateStage(now);
            _nextStage    = GenerateStage(now);
        }
        else if (StageClock.ShouldGenerateNext)
        {
            _currentStage   = _nextStage ?? _currentStage;
            _nextStage      = GenerateStage(now);
            _stageForced    = false;
            _blendCompleted = true;
        }
        else if (_nextStage is null)
        {
            _nextStage = GenerateStage(now);
        }
    }

    /// <summary>
    /// Releases the Spider-arm hold a forced blend started, once every forced blend has settled — movement
    /// may then resume from whichever Motion profile is active. A no-op whenever nothing was frozen, which is
    /// the case for every ordinary blend. An ordinary blend finishing on one layer does not release a hold
    /// the other layer's forced blend still needs.
    /// </summary>
    private void ReleaseSpiderHold()
    {
        if (_blendCompleted && !_colorForced && !_stageForced)
            _motionEngine.UnfreezeSpiderMotion();
        _blendCompleted = false;
    }

    private ColorLook GenerateColor(DateTimeOffset now)
    {
        var profile = _profiles.Color;
        var palette = _colorEngine.Generate(profile);
        return new ColorLook { Palette = palette, SeedHue = _colorEngine.SeedHue, GeneratedAt = now, Profile = profile };
    }

    private StageLook GenerateStage(DateTimeOffset now)
        => GenerateStage(_profiles.Stage, now);

    private StageLook GenerateStage(StageProfile profile, DateTimeOffset now)
        => new() { Stage = _stageEngine.Plan(profile, _rig), GeneratedAt = now, Profile = profile };

    /// <summary>
    /// Merges the two layers into one frame. Each layer is read exactly once, as a (from, to, progress)
    /// triple on its own clock, and a fixture's output is a function of those two triples alone — activity
    /// and level from Stage, colour from Stage's role resolved against Color's palette.
    /// </summary>
    private RigIntent BuildBlendedIntent(DateTimeOffset now, float delta, AudioSnapshot? audio)
    {
        bool blendColor = _colorClock.IsTransitioning;
        bool blendStage = StageClock.IsTransitioning;

        var colorFrom = _currentColor!;
        var colorTo   = blendColor ? _nextColor ?? colorFrom : colorFrom;
        var stageFrom = _currentStage!;
        var stageTo   = blendStage ? _nextStage ?? stageFrom : stageFrom;

        float tc = blendColor ? _colorClock.BlendProgress : 0f;
        float ts = blendStage ? StageClock.BlendProgress  : 0f;

        // One blend event driving both layers (linked): LookBlender then blends a fixture's colour between the two looks' own colours
        // directly. Otherwise a Stage blend lands on whatever Color is showing at that moment.
        bool lockstep = blendColor && blendStage && ReferenceEquals(StageClock, _colorClock);

        var (baseFixtures, palette) = LookBlender.Blend(_rig, colorFrom, colorTo, blendColor, tc, stageFrom, stageTo, blendStage, ts, lockstep);
        _livePalette = palette;

        var motionProfile = _profiles.Motion;
        // Stage's profile rides along as Motion's limits (Min/Max/Ceiling per fixture): Motion
        // modulates inside them and never owns them.
        // The Conductor's cue (full presence for any Vibe without a Character, or while it is suspended): how visible Motion's gesture is.
        _motionEngine.Evolve(motionProfile, audio, delta, baseFixtures, _rig, palette, MotionLimits(), _cue);

        return new RigIntent { Sequence = ++_sequence, ProducedAt = now, Fixtures = baseFixtures };
    }

    private static BpmResponseMode ResolveBpmMode(AudioSnapshot? audio)
    {
        if (audio is null) return BpmResponseMode.Timer;
        if (audio.Quiet.IsSilent || audio.Quiet.IsQuiet) return BpmResponseMode.Quiet;
        return audio.Rhythm.Reliability switch
        {
            >= RhythmReliability.Stable      => BpmResponseMode.BeatDriven,
            >= RhythmReliability.Approximate => BpmResponseMode.EnergyDriven,
            _                                => BpmResponseMode.Timer,
        };
    }
}
