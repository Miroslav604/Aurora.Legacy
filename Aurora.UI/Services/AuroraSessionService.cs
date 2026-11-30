using Aurora.Audio;
using Aurora.Rig;
using Aurora.Show;
using Microsoft.UI.Dispatching;

namespace Aurora.UI.Services;

/// <summary>
/// Owns the 30 Hz runtime tick and coordinates Audio → Show → Rig → DMX.
/// Also owns laser playback state (animation frame clock, geometry shape cycling)
/// so it persists across page navigation and runs regardless of which page is active.
/// </summary>
internal sealed class AuroraSessionService
{
    private readonly IAudioService _audioService;
    private readonly IShowService  _showService;
    private readonly IRigService   _rigService;

    private DispatcherQueueTimer? _timer;
    private RigFrame?             _latestFrame;
    private RigIntent?            _latestIntent;
    // One slot per editor that writes overrides, rather than one shared dictionary. Every writer
    // *replaces* only its own slot; the tick merges all of them. With a single dictionary the
    // disciplines collided: BeamEditor replaced the whole thing (so touching a wash slider wiped
    // live laser overrides, and releasing the beams wiped them with an empty set), while
    // PushLaserIntent merged into it (so a deselected laser's intent was never removed and froze
    // on its last frame). Replacing per slot keeps the release semantics that make a deselected
    // fixture return to the show, without one editor's release being able to retract another's
    // work. AtmosphereEditor needs no slot — haze is not a Manual override at all.
    //
    // ChannelsEditor needed the same split BeamEditor/LaserEditor already had, and originally
    // didn't get it: it shared BeamEditor's slot via FixtureEditor's single IntentChanged event.
    // Color and Channels are two mutually-exclusive views of the same Wash selection — whichever
    // one isn't currently shown holds an empty (released) selection, and both editors push on
    // every SetManualMode/SetSelection call, including a release's empty dictionary. With one
    // shared slot, entering Manual while Color was active (the default) ran BeamEditor's correct
    // push first and ChannelsEditor's empty release push second, and the empty push — landing in
    // the same slot — overwrote the fixture's just-restored output back to nothing. That is the
    // "Manual shuts the fixture off" regression; separating the slot fixes it the same way the
    // Laser split already did.
    private IReadOnlyDictionary<Guid, FixtureIntent>? _beamOverrides;
    private IReadOnlyDictionary<Guid, FixtureIntent>? _channelsOverrides;
    private IReadOnlyDictionary<Guid, FixtureIntent>? _laserOverrides;
    private bool                  _manualOverrideActive;
    private ProfileOverrides?     _profileOverrides;
    private bool                  _blackoutActive;

    // ── Laser playback state ──────────────────────────────────────────
    // Persists across page navigation — same principle as _latestFrame.

    internal LaserPlaybackState LaserPlayback { get; private set; } = new();

    internal void SetLaserPlayback(LaserPlaybackState state)
    {
        var prev = LaserPlayback;
        // Reset animation counter when the animation or mode changes.
        bool animChanged = state.AnimIndex != prev.AnimIndex || state.Mode != prev.Mode;
        // Restart the interval when cycle speed changes. This used to reset GeoShapeIndex to 0 as well,
        // which made a shape picker impossible: stepping a shape sets CycleSpeed = Off in the same push
        // (LaserEditor.StepShape), so the index the operator had just chosen was stomped back to the
        // first pattern. Changing speed mid-cycle is no reason to jump back to the start either — the
        // interval is what the new speed redefines, not the position in the catalog.
        bool geoChanged  = state.CycleSpeed != prev.CycleSpeed;

        if (animChanged)
            state = state with { AnimFrame = 0, AnimForward = true, AnimAccum = 0 };
        if (geoChanged)
            state = state with { GeoShapeTimer = 0 };

        LaserPlayback = state;

        // Push immediately so static geometry and dark mode take effect without waiting for the next
        // frame advance. Deliberately not guarded on a non-empty selection: an empty one is a release,
        // and PushLaserIntent rebuilds the slot, so it has to run in order to clear it.
        if (_manualOverrideActive)
            PushLaserIntent(state);
    }

    // ── Standard session API ──────────────────────────────────────────

    internal AuroraSessionService(IAudioService audioService, IShowService showService, IRigService rigService)
    {
        _audioService = audioService;
        _showService  = showService;
        _rigService   = rigService;
    }

    internal RigFrame?        LatestFrame            => Volatile.Read(ref _latestFrame);
    internal bool             IsManualOverrideActive => _manualOverrideActive;
    internal IShowService     ShowService            => _showService;
    internal Func<RigFrame?>  GetFrameDelegate()     => () => Volatile.Read(ref _latestFrame);
    internal Func<RigIntent?> GetIntentDelegate()    => () => Volatile.Read(ref _latestIntent);

    /// <summary>
    /// Raised whenever session override state changes — Manual arming, or the profile-override set.
    /// </summary>
    /// <remarks>
    /// The footer's <c>TUNED</c> indicator and the Crown's override badge are *derived* from this
    /// state, so they subscribe here instead of every page remembering to refresh them after each
    /// edit. A page that forgot that call is exactly how a badge comes to disagree with what the
    /// session is actually applying.
    /// </remarks>
    internal event Action? OverridesChanged;

    /// <summary>
    /// Replaces the beam (Color) editor's override contribution. An empty or null set is a
    /// release — every beam it previously held returns to the show. Touches only this slot.
    /// </summary>
    internal void SetManualOverrides(IReadOnlyDictionary<Guid, FixtureIntent>? overrides)
        => _beamOverrides = overrides;

    /// <summary>
    /// Replaces the Channels editor's override contribution. Same release discipline as
    /// <see cref="SetManualOverrides"/>, kept in its own slot for the reason documented on the
    /// override fields above — Color and Channels must not be able to retract each other's work.
    /// </summary>
    internal void SetChannelsOverrides(IReadOnlyDictionary<Guid, FixtureIntent>? overrides)
        => _channelsOverrides = overrides;

    internal void SetManualOverrideActive(bool active)
    {
        _manualOverrideActive = active;
        if (!active) { _beamOverrides = null; _channelsOverrides = null; _laserOverrides = null; }
        OverridesChanged?.Invoke();
    }

    /// <summary>True while the Crown's Blackout toggle is engaged.</summary>
    internal bool IsBlackoutActive => _blackoutActive;

    /// <summary>
    /// Global safety cutoff, reachable from every page. Unlike Manual, which merges into the
    /// tick for selected fixtures only, this replaces the merged intent outright — enforced last,
    /// after the Manual merge, so it wins over a fixture a Rig-page Manual override left lit.
    /// Session-only, like every other override here: not persisted, cleared by app restart.
    /// </summary>
    internal void SetBlackoutActive(bool active) => _blackoutActive = active;

    internal void SetTimeScale(float scale) => _showService.SetTimeScale(scale);

    internal ProfileOverrides? CurrentProfileOverrides => _profileOverrides;

    internal void SetProfileOverrides(ProfileOverrides overrides)
    {
        _profileOverrides = overrides.HasAny || overrides.Character is not null ? overrides : null;
        _showService.SetProfileOverrides(overrides);
        OverridesChanged?.Invoke();
    }

    /// <summary>True while any of the five engine profiles is overridden — what TUNED means. An experimental Character selection alone is not a tuning.</summary>
    internal bool HasTuning => _profileOverrides?.HasAny == true;

    /// <summary>The experimental Character the operator has put on trial, or null.</summary>
    internal Character? ExperimentalCharacter => _profileOverrides?.Character;

    /// <summary>
    /// Puts a Character on trial on the current Vibe (null removes it). Goes through the same override path as every other session choice, so it
    /// survives Vibe and Phase changes and Reset, never suspends the Conductor, and is not a Vibe: no slot, no catalogue entry.
    /// </summary>
    internal void SetExperimentalCharacter(Character? character)
        => SetProfileOverrides((_profileOverrides ?? new ProfileOverrides()) with { Character = character });

    /// <summary>
    /// The explicit "Resume": drops the Color, Stage, Motion and Transition overrides that suspend the Conductor, and keeps the Effects override and the
    /// Character. Never called implicitly — the operator's tuning is only cleared when they ask.
    /// </summary>
    internal void ClearCreativeOverrides()
    {
        if (_profileOverrides is not { } o) return;
        SetProfileOverrides(o with { Color = null, Stage = null, Motion = null, Transition = null });
    }

    internal void ClearProfileOverrides()
    {
        // The experimental Character is a selection, not a tuning: Reset keeps it (the Show keeps it too).
        _profileOverrides = _profileOverrides?.Character is { } character ? new ProfileOverrides { Character = character } : null;
        _showService.ClearProfileOverrides();
        OverridesChanged?.Invoke();
    }

    /// <summary>
    /// The five profiles the session is actually running: the override where one exists, otherwise
    /// the active vibe's own binding.
    /// </summary>
    /// <remarks>
    /// Lives here because this is where <see cref="CurrentProfileOverrides"/> lives, and because
    /// every page that shows "what is driving the rig" used to resolve it for itself. Live's copy
    /// read <c>GetVibeProfiles()</c> alone — the vibe's bindings, with overrides invisible — while
    /// its own comment claimed otherwise. One implementation, one answer. Returns
    /// <see cref="VibeProfiles"/> only because it is already the type for "a full set of five
    /// profiles" with no nullable members.
    /// </remarks>
    internal VibeProfiles AppliedProfiles() => Resolve(_showService.GetVibeProfiles());

    /// <summary>
    /// As <see cref="AppliedProfiles()"/>, but resolved against one specific vibe's bindings instead
    /// of the running vibe's — Vibes resolves against the tile it has selected.
    /// </summary>
    internal VibeProfiles AppliedProfiles(VibeDefinition vibe) => Resolve(new VibeProfiles
    {
        Color      = vibe.Color,
        Stage      = vibe.Stage,
        Motion     = vibe.Motion,
        Transition = vibe.Transition,
        Effects    = vibe.Effects,
    });

    private VibeProfiles Resolve(VibeProfiles defaults)
    {
        if (_profileOverrides is not { } o) return defaults;

        return new VibeProfiles
        {
            Color      = o.Color      ?? defaults.Color,
            Stage      = o.Stage      ?? defaults.Stage,
            Motion     = o.Motion     ?? defaults.Motion,
            Transition = o.Transition ?? defaults.Transition,
            Effects    = o.Effects    ?? defaults.Effects,
        };
    }

    internal void Start()
    {
        var queue = DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException(
                "AuroraSessionService.Start must be called on a DispatcherQueue thread.");

        _timer = queue.CreateTimer();
        _timer.Interval    = TimeSpan.FromMilliseconds(33);
        _timer.IsRepeating = true;
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
    }

    internal void Stop()
    {
        _timer?.Stop();
        _timer = null;
    }

    // ── Tick ──────────────────────────────────────────────────────────

    private void OnTick()
    {
        AdvanceLaserPlayback();

        var context = new ShowContext { Now = DateTimeOffset.UtcNow, Audio = _audioService.Latest };
        var intent  = _showService.Tick(context);

        // Beams, Channels, then lasers. All three slots are disjoint in practice — Color and
        // Channels are mutually exclusive views of the same Beams selection, and lasers are a
        // separate family entirely — so the order is not a precedence rule, just a fixed walk.
        if (_manualOverrideActive &&
            (_beamOverrides is { Count: > 0 } || _channelsOverrides is { Count: > 0 } || _laserOverrides is { Count: > 0 }))
        {
            var merged = new Dictionary<Guid, FixtureIntent>(intent.Fixtures);
            if (_beamOverrides is not null)
                foreach (var (id, fi) in _beamOverrides) merged[id] = fi;
            if (_channelsOverrides is not null)
                foreach (var (id, fi) in _channelsOverrides) merged[id] = fi;
            if (_laserOverrides is not null)
                foreach (var (id, fi) in _laserOverrides) merged[id] = fi;
            intent = intent with { Fixtures = merged };
        }

        // Last word, after Manual: a fixture the operator left lit under a Rig-page override must
        // still go dark, or Blackout would not mean "all fixtures off."
        if (_blackoutActive)
        {
            var dark = intent.Fixtures.Keys.ToDictionary(id => id, _ => new FixtureIntent { IsActive = false });
            intent = intent with { Fixtures = dark };
        }

        Volatile.Write(ref _latestIntent, intent);
        var frame = _rigService.Render(intent);
        Volatile.Write(ref _latestFrame, frame);
    }

    private void AdvanceLaserPlayback()
    {
        var s = LaserPlayback;
        bool frameChanged = false;

        if (s.Mode == LaserPlaybackMode.Animation)
        {
            double accum = s.AnimAccum + 0.033;
            if (accum >= 0.10) // ~10fps
            {
                accum -= 0.10;
                var (frame, forward) = AdvanceFrame(s.AnimFrame, s.FrameCount, s.Playback, s.AnimForward);
                s = s with { AnimFrame = frame, AnimForward = forward, AnimAccum = accum };
                frameChanged = true;
            }
            else
            {
                s = s with { AnimAccum = accum };
            }
        }
        else if (s.Mode == LaserPlaybackMode.Geometry && s.CycleSpeed != LaserCycleSpeed.Off)
        {
            double timer = s.GeoShapeTimer + 0.033;
            if (timer >= s.CycleInterval)
            {
                // Advancing the catalog position has to write GeoSelect as well, since that is the byte
                // bank A emits. GeoGroup goes back to the geometry bank at the same time: the operator's
                // selector slider can have walked it into the movie range, where a geometry selector
                // addresses unrelated content.
                int next = (s.GeoShapeIndex + 1) % LaserPlaybackState.GeoCatalogLength;
                s = s with
                {
                    GeoShapeIndex = next,
                    GeoSelect     = LaserPlaybackState.GeoCatalog[next].Select,
                    GeoGroup      = LaserContentCatalog.GeometryGroup,
                    GeoShapeTimer = 0,
                };
                frameChanged = true;
            }
            else
            {
                s = s with { GeoShapeTimer = timer };
            }
        }

        LaserPlayback = s;

        // Push intent when a frame advanced — static geometry and dark are handled in SetLaserPlayback.
        if (frameChanged && _manualOverrideActive)
            PushLaserIntent(s);
    }

    /// <summary>
    /// Rebuilds the laser slot from scratch, so the set always describes exactly the lasers currently
    /// selected. An empty <c>LaserFixtureIds</c> therefore releases every laser — which is what
    /// <c>LaserEditor.ReleaseSelection</c> relies on, and what used to be impossible when this merged
    /// into a shared dictionary with no way to remove specific ids.
    /// </summary>
    private void PushLaserIntent(LaserPlaybackState s)
    {
        var laserIntent = s.BuildIntent();
        if (laserIntent is null) { _laserOverrides = null; return; }

        var next = new Dictionary<Guid, FixtureIntent>();
        foreach (var id in s.LaserFixtureIds)
            next[id] = laserIntent;
        _laserOverrides = next;
    }

    private static (double frame, bool forward) AdvanceFrame(
        double frame, int count, LaserPlaybackEnum playback, bool forward)
    {
        if (count <= 1) return (0, true);

        return playback switch
        {
            LaserPlaybackEnum.Loop => ((frame + 1) % count, true),
            LaserPlaybackEnum.OneShot => (Math.Min(frame + 1, count - 1), true),
            LaserPlaybackEnum.PingPong => forward
                ? (frame + 1 >= count - 1 ? (frame + 1, false) : (frame + 1, true))
                : (frame - 1 <= 0        ? (frame - 1, true)  : (frame - 1, false)),
            _ => (frame, forward),
        };
    }
}
