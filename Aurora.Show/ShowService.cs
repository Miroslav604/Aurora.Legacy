namespace Aurora.Show;

/// <summary>
/// Public implementation of <see cref="IShowService"/>. Wraps <see cref="ShowDirector"/> and
/// guards the tick boundary — any internal failure produces an all-dark <see cref="RigIntent"/>
/// for that tick and is reported through <see cref="ShowStatus.IsFaulted"/>; the next tick
/// resumes normally.
/// Called exclusively on the UI thread; no locking required.
/// </summary>
public sealed class ShowService : IShowService
{
    private readonly ShowDirector _director;
    private readonly IReadOnlyDictionary<Guid, FixtureIntent> _allDark;
    private ShowStatus            _status;

    private long    _lastSequence;
    private bool    _isFaulted;
    private int     _faultCount;
    private string? _faultMessage;

    // The audio the last tick carried. Kept so a between-tick refresh reports the same BpmMode the
    // tick did: ResolveBpmMode(null) answers Timer, so refreshing without it made every operator
    // input flash "Timer" on the status until the next tick overwrote it.
    private AudioSnapshot? _lastAudio;

    private ShowService(RigDefinition rig)
    {
        _director = new ShowDirector(rig);
        // The failure intent: every fixture present and explicitly inactive. Immutable, so built once.
        _allDark  = rig.Fixtures.ToDictionary(f => f.Id, _ => new FixtureIntent { IsActive = false });
        _status   = _director.BuildStatus(); // no faults yet; fault fields keep their defaults
    }

    public static ShowService Create(RigDefinition rig) => new(rig);

    public ShowStatus Status => _status;

    public RigIntent Tick(ShowContext context)
    {
        _lastAudio = context.Audio;

        try
        {
            var intent    = _director.Tick(context);
            _lastSequence = intent.Sequence;
            _isFaulted    = false;
            RefreshStatus();
            return intent;
        }
        catch (Exception ex)
        {
            _isFaulted    = true;
            _faultMessage = ex.Message;
            _faultCount++;
            System.Diagnostics.Debug.WriteLine($"[Aurora.Show] Tick error: {ex}");

            // Status is patched from the last good one rather than rebuilt — the director's state
            // is suspect after a throw, and BuildStatus could throw again. Sequence repeats instead
            // of resetting to 0 so the counter never appears to go backwards downstream.
            _status = _status with
            {
                IsFaulted     = true,
                FaultCount    = _faultCount,
                FaultMessage  = _faultMessage,
                ActiveEffects = new HashSet<LiveEffectType>(), // nothing is applied on an all-dark tick
            };

            return new RigIntent
            {
                Sequence   = _lastSequence,
                ProducedAt = context.Now,
                Fixtures   = _allDark,
            };
        }
    }

    public void SetPhase(PartyPhase phase)
    {
        _director.SetPhase(phase);
        RefreshStatus();
    }

    public void SetVibe(string vibeId)
    {
        _director.SetVibe(vibeId);
        RefreshStatus();
    }

    public void SetVibeFromAnyPhase(string vibeId)
    {
        _director.SetVibeFromAnyPhase(vibeId);
        RefreshStatus();
    }

    public void TriggerEffect(LiveEffectRequest request)
        => _director.TriggerEffect(request);

    public void ForceNextLook()
    {
        _director.ForceNextLook();
        RefreshStatus();
    }

    public bool HoldComposition(bool hold)
    {
        bool ok = _director.HoldComposition(hold);
        RefreshStatus();
        return ok;
    }

    public bool NextComposition()
    {
        bool ok = _director.NextComposition();
        RefreshStatus();
        return ok;
    }

    /// <summary>
    /// Rebuilds <see cref="Status"/> from the director. Every operator input that can change what the
    /// status reports calls this, so the answer never waits for the next tick — an override that
    /// starts a blend must not report "not transitioning" for the 33 ms until one arrives.
    /// </summary>
    // Fault fields are owned here, not by the director, so they survive status rebuilds.
    private void RefreshStatus()
        => _status = _director.BuildStatus(_lastAudio) with
        {
            IsFaulted    = _isFaulted,
            FaultCount   = _faultCount,
            FaultMessage = _faultMessage,
        };


    // Refreshes like the other mutators: the Fog/Haze card reads the selection straight back off
    // Status to paint itself, and must not show the previous profile for the 33 ms until a tick lands.
    public void SetAtmosphereProfile(string id)
    {
        _director.SetAtmosphereProfile(id);
        RefreshStatus();
    }

    public void PreviewAtmosphereProfile(AtmosphereProfile profile)
    {
        _director.PreviewAtmosphereProfile(profile);
        RefreshStatus();
    }

    public IReadOnlyList<AtmosphereProfile> GetAtmosphereProfiles()
        => AtmosphereProfiles.All;

    // Refreshes like the other mutators: both Live's and Studio's UV controls read the selection
    // straight back off Status to paint themselves, and must not show the previous target for the
    // 33 ms until a tick lands.
    public void SetUvProfile(UvProfile? profile)
    {
        _director.SetUvProfile(profile);
        RefreshStatus();
    }

    public IReadOnlyList<PhaseDefinition> GetPhases()
        => Phases.All;

    public IReadOnlyList<Character> GetExperimentalCharacters() => ExperimentalCharacters.All;

    public IReadOnlyList<VibeDefinition> GetVibesForPhase(PartyPhase phase)
        => VibeCatalog.GetVibesForPhase(phase);

    public IReadOnlyList<PhaseSlot> GetSlotsForPhase(PartyPhase phase)
        => VibeCatalog.GetSlotsForPhase(phase);

    // Refreshes like the other mutators: every page's own Pause/speed control reads Status.TimeScale
    // back on activation (SessionControl.SyncFromSession), and must not see the previous value for
    // the 33 ms until a tick lands.
    public void SetTimeScale(float scale)
    {
        _director.SetTimeScale(scale);
        RefreshStatus();
    }

    // Both refresh, like SetPhase / SetVibe / ForceNextLook: a changed Color or Stage override
    // starts a blend just as those do, and these two were the only mutators leaving Status behind.
    public void SetProfileOverrides(ProfileOverrides overrides)
    {
        _director.SetProfileOverrides(overrides);
        RefreshStatus();
    }

    public void ClearProfileOverrides()
    {
        _director.ClearProfileOverrides();
        RefreshStatus();
    }

    public VibeProfiles GetVibeProfiles()
        => _director.GetVibeProfiles();

    public (ColorPalette Palette, float SeedHue)? GetCurrentPalette()
        => _director.GetCurrentPalette();

    public IReadOnlyList<ColorPalette> SimulatePalette(float seedHue, ColorProfile profile, int count)
        => ColorEngine.Simulate(seedHue, profile, count);

    public IReadOnlyList<ColorProfile> GetColorProfiles()
        => ColorProfiles.All;

    public IReadOnlyList<StageProfile> GetStageProfiles()
        => StageProfiles.All;

    public IReadOnlyList<MotionProfile> GetMotionProfiles()
        => MotionProfiles.All;

    public IReadOnlyList<TransitionProfile> GetTransitionProfiles()
        => TransitionProfiles.All;

    public IReadOnlyList<EffectsProfile> GetEffectsProfiles()
        => EffectsProfiles.All;

    public IReadOnlyList<UvProfile> GetUvProfiles()
        => UvProfiles.All;

    public IReadOnlyList<StrobeProfile> GetStrobeProfiles()
        => StrobeProfiles.All;
}
