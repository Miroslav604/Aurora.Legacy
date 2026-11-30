namespace Aurora.Show;

internal sealed class TransitionEngine
{
    private float          _timerIntervalSeconds;
    private float          _timerAccumulator;
    private float          _blendProgress;         // [0,1]; 0 = not transitioning
    private bool           _isBlending;
    private float          _blendDuration;

    private float          _musicCooldownRemaining;
    private float          _fallbackAccumulator;

    private bool           _quietSuppressed;
    private float          _quietDuration;

    // Bar/phrase quantization arm state.
    // When armed, a qualifying event has fired; we wait for the next musical boundary.
    private bool           _armed;
    private float          _armedTimeoutAccumulator;
    private int            _lastArmedBarIndex;
    private int            _lastArmedPhrase4Index;
    private int            _lastArmedPhrase8Index;

    private readonly Random _rng;

    internal TransitionEngine() : this(new Random()) { }

    // Seedable so a whole ShowDirector run can be made reproducible; production uses the parameterless one.
    internal TransitionEngine(Random rng) => _rng = rng;

    internal float  BlendProgress       => _blendProgress;
    internal bool   IsTransitioning     => _isBlending;
    internal bool   ShouldGenerateNext  { get; private set; }

    internal void SetProfile(TransitionProfile profile)
    {
        _blendDuration          = profile.BlendDuration;
        _timerIntervalSeconds   = SampleTimer(profile.Timer);
        _timerAccumulator       = 0f;
        _fallbackAccumulator    = 0f;
        _musicCooldownRemaining = 0f;
        ShouldGenerateNext      = false;
        ClearArmed();
    }

    internal void Evaluate(TransitionProfile profile, AudioSnapshot? audio, float deltaSeconds, float timeScale)
    {
        ShouldGenerateNext = false;
        float delta = deltaSeconds * timeScale;

        // Advance ongoing blend.
        if (_isBlending)
        {
            _blendProgress = _blendDuration > 0f
                ? _blendProgress + delta / _blendDuration
                : 1f; // zero duration = instant cut
            if (_blendProgress >= 1f)
            {
                _blendProgress     = 0f;
                _isBlending        = false;
                ShouldGenerateNext = true;
                ResetTimer(profile);
            }
            return;
        }

        // Quiet suppression holds the look when the music stops, so it belongs to Music mode alone. A Timer
        // profile is the mode that needs no music: an ambient Vibe in a quiet room must keep moving, and a quiet
        // room is the normal state of Sunset. (Otherwise a silent input froze every Timer profile after
        // QuietSuppressionMinDuration, until a forced blend such as a Vibe change.)
        // Folding the mode into `quiet` also clears a hold left by a previous Music profile on the next Timer tick.
        bool quiet = profile.Mode == TransitionTriggerMode.Music && IsQuiet(audio);
        if (quiet)
        {
            _quietDuration += delta;
            if (_quietDuration >= profile.QuietSuppressionMinDuration)
            {
                _quietSuppressed = true;
                _timerAccumulator = 0f;
                ClearArmed();
                return;
            }
        }
        else
        {
            _quietDuration   = 0f;
            _quietSuppressed = false;
        }

        if (_quietSuppressed) return;

        _musicCooldownRemaining  = Math.Max(0f, _musicCooldownRemaining - delta);

        switch (profile.Mode)
        {
            case TransitionTriggerMode.Timer:
                AdvanceTimer(profile, delta);
                break;

            case TransitionTriggerMode.Music:
                EvaluateMusic(profile, audio, delta);
                break;

            case TransitionTriggerMode.Manual:
                // Only ForceNextLook() triggers — nothing to do here.
                break;
        }
    }


    /// <summary>
    /// A read-only estimate, in show-time seconds, of when this clock will next <i>start</i> a blend if nothing intervenes — or null when that cannot be
    /// known. Changes no state and draws no random number.
    /// </summary>
    /// <remarks>
    /// Timer: the interval already sampled minus what has elapsed (exact). Music: the fallback window minus its accumulator — an upper bound, since a
    /// musical trigger may come sooner; null when the profile has no fallback. Manual and a quiet-suppressed clock never start one: null. While a blend is
    /// under way the next one cannot start before it ends, so the answer is the rest of this blend plus a full timer interval (Timer) or fallback window (Music).
    /// </remarks>
    internal float? SecondsToNextBlend(TransitionProfile profile)
    {
        float remainingBlend = _isBlending
            ? (_blendDuration > 0f ? Math.Max(0f, 1f - _blendProgress) * _blendDuration : 0f)
            : 0f;

        switch (profile.Mode)
        {
            case TransitionTriggerMode.Timer:
                return _isBlending
                    ? remainingBlend + _timerIntervalSeconds
                    : Math.Max(0f, _timerIntervalSeconds - _timerAccumulator);

            case TransitionTriggerMode.Music:
                if (_quietSuppressed || profile.Music is not { FallbackWindowSeconds: > 0f } music) return null;
                return _isBlending
                    ? remainingBlend + music.FallbackWindowSeconds
                    : Math.Max(0f, music.FallbackWindowSeconds - _fallbackAccumulator);

            default:
                return null;
        }
    }
    /// <summary>
    /// Starts a blend immediately, whatever the trigger mode.
    /// </summary>
    /// <remarks>
    /// Any in-flight blend is replaced: its timeline is discarded here, so the caller settles the
    /// look it was heading toward first — see <c>ShowDirector.SnapBlendToCompletion</c>. This engine
    /// owns the blend clock; which looks a blend runs between belongs to the director, so the
    /// "snap to completion" half of the contract cannot live here. It also cannot be signalled with
    /// <see cref="ShouldGenerateNext"/>: this runs outside the tick, and <see cref="Evaluate"/>
    /// clears that flag before the director next reads it.
    /// </remarks>
    internal void ForceNextLook(TransitionProfile profile)
    {
        ClearArmed();
        BeginBlend(profile);
    }

    // -----------------------------------------------------------------------

    private void AdvanceTimer(TransitionProfile profile, float delta)
    {
        _timerAccumulator += delta;
        if (_timerAccumulator >= _timerIntervalSeconds)
            BeginBlend(profile);
    }

    private void EvaluateMusic(TransitionProfile profile, AudioSnapshot? audio, float delta)
    {
        var music = profile.Music;
        if (music is null) return;

        bool fired = false;

        // ── Step 1: Check if an armed transition should fire at a boundary ──────
        if (_armed && audio is not null)
        {
            bool tempoOk = audio.Rhythm.Tempo == TempoState.Locked;
            if (!tempoOk)
            {
                // Tempo lost while armed — cancel arm; fallback timer will pick it up.
                ClearArmed();
            }
            else
            {
                var beat = audio.Rhythm.Beat;
                bool boundaryReached = music.Quantization switch
                {
                    TransitionQuantization.Bar     => beat.BarIndex     > _lastArmedBarIndex,
                    TransitionQuantization.Phrase4 => beat.Phrase4Index > _lastArmedPhrase4Index,
                    TransitionQuantization.Phrase8 => beat.Phrase8Index > _lastArmedPhrase8Index,
                    _                              => false,
                };

                if (boundaryReached)
                {
                    fired = true;
                    ClearArmed();
                }
                else
                {
                    // Check arm timeout (fallback fires if no boundary arrives in time).
                    _armedTimeoutAccumulator += delta;
                    if (music.FallbackWindowSeconds > 0f
                        && _armedTimeoutAccumulator >= music.FallbackWindowSeconds)
                    {
                        fired = true;
                        ClearArmed();
                        _fallbackAccumulator = 0f;
                    }
                }
            }
        }

        // ── Step 2: Qualify new trigger events (only when not already armed) ────
        if (!fired && !_armed && _musicCooldownRemaining <= 0f && audio is not null)
        {
            bool reliabilityOk = audio.Rhythm.Reliability >= music.MinReliability;
            bool beatTrigger   = music.Triggers.HasFlag(MusicTriggerType.Beat)
                                 && reliabilityOk
                                 && audio.Rhythm.Beat.IsBeat;
            bool energyTrigger = music.Triggers.HasFlag(MusicTriggerType.EnergyRise)
                                 && reliabilityOk
                                 && audio.Energy.EnergyDelta > music.MinStrength;
            bool bassTrigger   = music.Triggers.HasFlag(MusicTriggerType.BassHit)
                                 && reliabilityOk
                                 && audio.Energy.BassRatio > music.MinStrength;
            bool transientTrigger = music.Triggers.HasFlag(MusicTriggerType.Transient)
                                    && reliabilityOk
                                    && audio.Energy.Transient.IsHit;

            bool qualified = beatTrigger || energyTrigger || bassTrigger || transientTrigger;

            if (qualified)
            {
                _musicCooldownRemaining = music.Cooldown;
                _fallbackAccumulator    = 0f;

                // Decide: arm for boundary or fire immediately.
                bool canQuantize = music.Quantization != TransitionQuantization.Immediate
                                   && audio.Rhythm.Tempo == TempoState.Locked;

                if (canQuantize)
                {
                    // Arm — record the current phrase indices so we fire on the NEXT boundary.
                    _armed                   = true;
                    _armedTimeoutAccumulator = 0f;
                    _lastArmedBarIndex       = audio.Rhythm.Beat.BarIndex;
                    _lastArmedPhrase4Index   = audio.Rhythm.Beat.Phrase4Index;
                    _lastArmedPhrase8Index   = audio.Rhythm.Beat.Phrase8Index;
                }
                else
                {
                    fired = true;
                }
            }
        }

        // ── Step 3: Fallback timer (when not armed and no music trigger recent) ─
        if (!fired && !_armed && music.FallbackWindowSeconds > 0f)
        {
            _fallbackAccumulator += delta;
            if (_fallbackAccumulator >= music.FallbackWindowSeconds)
            {
                fired = true;
                _fallbackAccumulator = 0f;
            }
        }

        if (fired)
            BeginBlend(profile);
    }

    private void ClearArmed()
    {
        _armed                   = false;
        _armedTimeoutAccumulator = 0f;
        _lastArmedBarIndex       = 0;
        _lastArmedPhrase4Index   = 0;
        _lastArmedPhrase8Index   = 0;
    }

    private void BeginBlend(TransitionProfile profile)
    {
        _isBlending    = true;
        _blendProgress = 0f;
        _blendDuration = profile.BlendDuration;
        ResetTimer(profile);
    }

    private void ResetTimer(TransitionProfile profile)
    {
        _timerIntervalSeconds = SampleTimer(profile.Timer);
        _timerAccumulator     = 0f;
    }

    private float SampleTimer(TimerSettings? settings)
    {
        if (settings is null) return 16f; // safe default when no timer configured
        if (settings.MaxSeconds <= settings.MinSeconds) return settings.MinSeconds;
        return settings.MinSeconds + (float)_rng.NextDouble() * (settings.MaxSeconds - settings.MinSeconds);
    }

    private static bool IsQuiet(AudioSnapshot? audio)
    {
        if (audio is null) return false;
        return audio.Quiet.IsSilent || audio.Quiet.IsQuiet;
    }
}
