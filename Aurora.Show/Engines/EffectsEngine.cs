namespace Aurora.Show;

internal sealed class EffectsEngine
{
    private readonly Queue<LiveEffectRequest> _pendingRequests = new();
    private readonly HashSet<LiveEffectType>  _activeEffects   = [];

    // Expiries only. There are no re-trigger cooldowns: a trigger always takes effect, and one arriving
    // mid-burst restarts that burst rather than being swallowed. See EffectsProfile.
    private DateTimeOffset _strobeExpiry   = DateTimeOffset.MinValue;
    private DateTimeOffset _blackoutExpiry = DateTimeOffset.MinValue;

    // UV is a held target, like Atmosphere — set directly, never queued, replaced wholesale on
    // every call. Unlike Atmosphere it fades toward the target rather than snapping; see UvBlend.
    private UvProfile? _uvTarget;
    private UvProfile? _uvFadeFrom;
    private UvProfile? _uvFadeTo;
    private DateTimeOffset _uvFadeSince = DateTimeOffset.MinValue;

    // Fixed, not borrowed from the active Vibe's TransitionProfile: a UV swap is a quick accent
    // change, not a scene change, and a slow Vibe crossfade (10s+) would make the room visibly lag
    // the operator's click. Operator's choice, 2026-10-01.
    private const float UvFadeDurationSeconds = 1f;

    // Strobe is the opposite shape from UV: a momentary burst, never a toggle, sampled once per
    // trigger and self-expiring. _activeStrobeProfile holds whichever profile was carried by the
    // trigger that is currently burning down _strobeExpiry — stale once expired, but never read
    // then (Apply gates on strobeActive first).
    private StrobeProfile? _activeStrobeProfile;

    // The pre-StrobeProfile placeholder values, used when a caller triggers Strobe without one —
    // Live's button does, until it grows its own picker. Keeps that path working unchanged rather
    // than silently going dark.
    private static readonly StrobeProfile DefaultStrobeProfile = new()
    {
        Name = "__default_strobe__", Speed = 0.5f, Duration = 1.5f, Color = StrobeColorTreatment.CurrentColor,
    };

    // Atmosphere is held directly rather than toggled or queued — SetAtmosphere/PreviewAtmosphere
    // replace the target immediately, and Apply fades Pump/Fan toward it the same way UV fades
    // toward its own target (TrackUvFade). This is cosmetic, not a reopening of "Atmosphere is a
    // sustained target, never an impulse" (Specs.Reference/03-Show.md): the fade is fixed, operator-triggered
    // only, and finishes in ~1s — dwarfed by the minutes the room itself takes to actually catch up,
    // so it changes how the *number* moves, never what the room does. AtmosphereProfile is never
    // null, unlike UvProfile, so there is no off/on case to special-case here — Off is just another
    // catalog entry to fade toward.
    private AtmosphereProfile _atmosphereTarget   = AtmosphereProfiles.Off;
    private AtmosphereProfile _atmosphereFadeFrom = AtmosphereProfiles.Off;
    private AtmosphereProfile _atmosphereFadeTo   = AtmosphereProfiles.Off;
    private DateTimeOffset    _atmosphereFadeSince = DateTimeOffset.MinValue;

    // Same fixed duration as UV's, for the same reason: this is about how the number moves, not
    // about how fast the room responds, so there is nothing Vibe-timescale to borrow from.
    private const float AtmosphereFadeDurationSeconds = 1f;

    // Baseline laser playback is a pure function of how long the current behaviour has been active,
    // so a dropped or long tick cannot desynchronise it. A new behaviour restarts from frame one.
    //
    // One playhead per laser, because the clock is as per-fixture as the content is: two lasers running
    // different clips off one `since` would advance in lockstep, and changing one fixture's content
    // would restart the other one's animation mid-stride.
    private readonly LaserPlayhead _frontLaser = new();
    private readonly LaserPlayhead _backLaser  = new();

    // Shuffle modes pick content at random, so the engine rolls. Unseeded and per-instance, matching
    // TransitionEngine's own _rng — the only other engine that rolls anything. Tests therefore assert
    // properties (the clip came from the pool, it changed after its budget, it never immediately
    // repeats) rather than exact draws.
    private readonly Random _rng = new();

    /// <summary>
    /// What one laser is playing, and when it started. Mutable and private: this is the engine's own
    /// running state, not a snapshot crossing a layer boundary.
    /// </summary>
    private sealed class LaserPlayhead
    {
        internal LaserBehavior? Behavior;
        internal DateTimeOffset Since = DateTimeOffset.MinValue;

        // One per bank, because the two banks shuffle independently — a pool on bank A must not drag
        // bank B's selection along with it.
        internal readonly BankSelection BankA = new();
        internal readonly BankSelection BankB = new();
    }

    /// <summary>
    /// What a shuffling bank has currently rolled, and how long it holds. Unused by the two
    /// non-shuffling modes, which stay a pure function of elapsed time.
    /// </summary>
    /// <remarks>
    /// This is the one piece of laser state that is not derivable from the clock, and it is deliberately
    /// the smallest such piece: a selection, and when it began. Frame position *within* a selection is
    /// still pure elapsed-since-selection, so the documented guarantee survives — a dropped or long tick
    /// cannot desynchronise the animation. It can only delay one re-roll by a tick, which is invisible.
    /// </remarks>
    private sealed class BankSelection
    {
        /// <summary>Rolled clip name or shape name. Null means nothing is rolled yet.</summary>
        internal string?             Content;
        internal LaserColorTreatment Color;

        /// <summary>Frames per second, for a clip shuffle. Unused by a geometry shuffle.</summary>
        internal float               Fps;

        internal DateTimeOffset      Started = DateTimeOffset.MinValue;

        /// <summary>How long this selection holds before the next roll.</summary>
        internal double              HoldSeconds;

        /// <summary>
        /// Authored shape names resolved to patterns, cached because this would otherwise allocate on
        /// the show thread every tick. Rebuilt only when the authored behaviour changes.
        /// </summary>
        internal List<LaserGeometryPattern>? Shapes;

        internal void Reset()
        {
            Content = null;
            Shapes  = null;
        }
    }

    /// <summary>
    /// Shared empty set for the common case. Effects are operator-triggered and brief, so almost
    /// every tick reports none — allocating a fresh set for that is pure churn on the show thread.
    /// </summary>
    internal static readonly IReadOnlySet<LiveEffectType> NoEffects = new HashSet<LiveEffectType>();

    internal void EnqueueRequest(LiveEffectRequest request)
        => _pendingRequests.Enqueue(request);

    /// <summary>
    /// The operator's current Atmosphere <em>target</em>, read live rather than cached per tick —
    /// safe because <see cref="AtmosphereProfile"/> is immutable and <see cref="SetAtmosphere"/> only
    /// ever replaces the reference, never mutates in place. This is the target, not the mid-fade
    /// blend — the same split <see cref="CurrentUvTarget"/> has — so <c>ShowDirector.BuildStatus</c>
    /// reads this directly and the Fog/Haze card's picker/pill reflect the operator's choice the
    /// instant <see cref="SetAtmosphere"/> is called, without waiting for the fade to finish.
    /// </summary>
    internal AtmosphereProfile CurrentAtmosphere => _atmosphereTarget;

    /// <summary>
    /// Replaces Atmosphere's held target immediately — not queued, not gated, not a toggle. The
    /// engine fades Pump/Fan toward it (<see cref="TrackAtmosphereFade"/>) rather than snapping.
    /// Unknown ids are ignored, as SetVibe ignores an unknown vibe: a mistyped id must not silently
    /// stop the pump.
    /// </summary>
    internal void SetAtmosphere(string id)
    {
        if (AtmosphereProfiles.Find(id) is { } profile)
            _atmosphereTarget = profile;
    }

    /// <summary>
    /// The operator's current UV selection, read live rather than cached per tick — safe for the same
    /// reason <see cref="CurrentAtmosphere"/> is: <see cref="UvProfile"/> is immutable and this field is
    /// only ever replaced wholesale, never mutated in place. Null means UV is off (or fading toward off).
    /// </summary>
    internal UvProfile? CurrentUvTarget => _uvTarget;

    /// <summary>
    /// Replaces UV's held target immediately — not queued, not toggled. Both Live's picker-plus-toggle
    /// and Studio's preview button call this directly; the engine fades toward whatever is set here
    /// rather than snapping, so repeated calls (picking a different profile while already on) retarget
    /// the fade in place instead of flashing dark.
    /// </summary>
    internal void SetUvTarget(UvProfile? profile) => _uvTarget = profile;

    /// <summary>
    /// Studio's tuning path — pushes an arbitrary, possibly not-yet-catalogued Pump/Fan pair live,
    /// unlike <see cref="SetAtmosphere"/>, which only ever accepts an id already in the catalog.
    /// Same held state either way; this exists so a human dragging a Studio slider can watch the
    /// room before deciding a number is right — exactly the workflow <c>BACKLOG.md</c>'s "Commission
    /// the hazer" needs. Still only ever reachable by a person editing a slider, never by an engine
    /// or a beat, so this does not reopen the "nothing to rate-limit" guarantee Live's restricted
    /// picker relies on — that guarantee is about Live's surface specifically, not a blanket rule
    /// against ever previewing an uncatalogued value anywhere in the app.
    /// </summary>
    internal void PreviewAtmosphere(AtmosphereProfile profile)
        => _atmosphereTarget = profile;

    internal EffectsOutput Apply(EffectsProfile profile, DateTimeOffset now)
    {
        ProcessRequests(now);
        UpdateActiveSet(now);

        // Both fades tracked unconditionally, before the blackout gate below — same reason the laser
        // playheads track behind blackout: a profile picked while the room is dark must already be
        // the thing fading in once it lifts, not a fade that starts from the moment blackout ends.
        // Atmosphere's fade is never itself suppressed on blackout, unlike UV's below — suppression
        // already happens downstream, in ShowDirector.ApplyEffects's early return, which replaces
        // every fixture including Haze before this value is ever read. That was already true before
        // this fade existed; adding the fade did not move where that guarantee lives.
        TrackAtmosphereFade(now);
        TrackUvFade(now);

        bool blackout     = now < _blackoutExpiry;
        bool strobeActive = !blackout && now < _strobeExpiry;

        return new EffectsOutput
        {
            IsBlackout      = blackout,
            Strobe          = strobeActive ? _activeStrobeProfile : null,

            // Suppressed on blackout the same way Strobe/UV always were, and for the same reason:
            // this method's own return value is read directly by EffectsEngineUvTests, not only
            // through ShowDirector's separate (and later) blackout early-return.
            UvBlend         = blackout ? UvBlend.None : new UvBlend(_uvFadeFrom, _uvFadeTo, UvFadeProgress(now)),

            FrontLaserIntent = BuildLaserIntent(_frontLaser, profile.FrontLaser, now, blocked: blackout),
            BackLaserIntent  = BuildLaserIntent(_backLaser,  profile.BackLaser,  now, blocked: blackout),

            // Not gated on blackout here, unlike the three above: Blackout suppression happens
            // entirely via ShowDirector.ApplyEffects's early return, which replaces every fixture —
            // including this one — before this value is ever read. That is the same guarantee the
            // pre-2026-09-27 WithAtmosphere pre-step relied on; moving the write site did not move
            // where the guarantee lives.
            Atmosphere      = BlendAtmosphere(now),

            // A copy, never _activeEffects itself: this crosses to the operator's status on the UI
            // thread while the show thread keeps clearing and refilling the live set every tick.
            ActiveEffects   = _activeEffects.Count == 0
                ? NoEffects
                : new HashSet<LiveEffectType>(_activeEffects),
        };
    }

    // -----------------------------------------------------------------------

    // Takes no EffectsProfile: with the cooldowns gone, nothing a profile carries has any say over
    // whether a trigger is honoured. Every request in the queue takes effect.
    private void ProcessRequests(DateTimeOffset now)
    {
        while (_pendingRequests.TryDequeue(out var req))
        {
            switch (req.Effect)
            {
                // Restarts unconditionally. A second trigger mid-burst replaces the profile and
                // re-dates the expiry from now, so holding the button reads as a sustained effect
                // rather than as one burst and a dead control.
                case LiveEffectType.Strobe:
                    _activeStrobeProfile = req.StrobeProfile ?? DefaultStrobeProfile;
                    _strobeExpiry        = now.AddSeconds(_activeStrobeProfile.Duration);
                    break;

                case LiveEffectType.Blackout:
                    _blackoutExpiry = now.AddSeconds(5.0);
                    break;
            }
        }
    }

    private void UpdateActiveSet(DateTimeOffset now)
    {
        _activeEffects.Clear();
        if (now < _strobeExpiry)   _activeEffects.Add(LiveEffectType.Strobe);
        if (now < _blackoutExpiry) _activeEffects.Add(LiveEffectType.Blackout);
    }

    /// <summary>
    /// Detects a new UV target the same way <see cref="TrackBehavior"/> detects a new laser
    /// behaviour: by value, not reference, so re-pushing an unchanged target each tick does not
    /// restart its fade. On a change, the fade's new starting point is wherever the <em>previous</em>
    /// fade was heading — not necessarily where it had actually got to — the same simplification
    /// Strobe's "second trigger takes over" already accepts: a rapid re-pick jumps rather than
    /// re-blending from mid-flight, which is the uncommon case, not the one this is tuned for.
    /// </summary>
    private void TrackUvFade(DateTimeOffset now)
    {
        if (_uvTarget == _uvFadeTo) return;

        _uvFadeFrom  = _uvFadeTo;
        _uvFadeTo    = _uvTarget;
        _uvFadeSince = now;
    }

    private float UvFadeProgress(DateTimeOffset now)
        => _uvFadeSince == DateTimeOffset.MinValue
            ? 1f
            : (float)Math.Clamp((now - _uvFadeSince).TotalSeconds / UvFadeDurationSeconds, 0.0, 1.0);

    /// <summary>Detects a new Atmosphere target the same way <see cref="TrackUvFade"/> detects a new UV one.</summary>
    private void TrackAtmosphereFade(DateTimeOffset now)
    {
        if (_atmosphereTarget == _atmosphereFadeTo) return;

        _atmosphereFadeFrom  = _atmosphereFadeTo;
        _atmosphereFadeTo    = _atmosphereTarget;
        _atmosphereFadeSince = now;
    }

    private float AtmosphereFadeProgress(DateTimeOffset now)
        => _atmosphereFadeSince == DateTimeOffset.MinValue
            ? 1f
            : (float)Math.Clamp((now - _atmosphereFadeSince).TotalSeconds / AtmosphereFadeDurationSeconds, 0.0, 1.0);

    /// <summary>
    /// Pump and Fan lerp independently toward <see cref="_atmosphereFadeTo"/>; everything else
    /// (Id/DisplayName/Description) carries over from it unchanged — mid-fade, the selection reads
    /// as "becoming" the target, not as some third, nameless profile.
    /// </summary>
    private AtmosphereProfile BlendAtmosphere(DateTimeOffset now)
    {
        float t    = AtmosphereFadeProgress(now);
        var   from = _atmosphereFadeFrom;
        var   to   = _atmosphereFadeTo;
        return to with
        {
            Pump = from.Pump + (to.Pump - from.Pump) * t,
            Fan  = from.Fan  + (to.Fan  - from.Fan)  * t,
        };
    }

    // Tracking runs before the blackout gate, and for both lasers every tick, so that a behaviour
    // authored while the room is dark is still the thing that resumes afterwards — and resumes from
    // where its own clock says, not from frame one.
    private LaserIntent? BuildLaserIntent(
        LaserPlayhead head, LaserBehavior? authored, DateTimeOffset now, bool blocked)
    {
        TrackBehavior(head, authored, now);

        if (blocked) return null;
        if (head.Behavior is null) return null;
        return Render(head.Behavior, Elapsed(now, head.Since), now, head);
    }

    // Restart playback whenever the authored behaviour changes — a new vibe or profile override
    // begins its content from the first frame rather than resuming mid-animation. Compared by value,
    // not reference: re-pushing an identical behaviour each tick must not pin playback to frame one.
    // Per playhead, so re-authoring one laser leaves the other one's playback position alone.
    private static void TrackBehavior(LaserPlayhead head, LaserBehavior? behavior, DateTimeOffset now)
    {
        if (behavior == head.Behavior) return;

        head.Behavior = behavior;
        head.Since    = now;

        // A new behaviour rolls fresh rather than finishing the old pool's selection, for the same
        // reason it restarts a clip from frame one: the operator asked for different content.
        head.BankA.Reset();
        head.BankB.Reset();
    }

    private static double Elapsed(DateTimeOffset now, DateTimeOffset since)
        => since == DateTimeOffset.MinValue ? 0.0 : Math.Max(0.0, (now - since).TotalSeconds);

    /// <summary>
    /// Composes both banks from their own authored behaviour. Null only when bank A produces nothing —
    /// a fixture whose primary bank is dark has no laser output worth sending, whatever bank B says.
    /// </summary>
    private LaserIntent? Render(LaserBehavior behavior, double elapsed, DateTimeOffset now, LaserPlayhead head)
    {
        var bankA = RenderBank(behavior.BankA, elapsed, now, head.BankA);
        if (bankA is null) return null;

        // A bank that cannot render its content goes dark on its own, without taking bank A with it —
        // the same graceful-degradation shape a failed fixture has everywhere else.
        var bankB = behavior.BankB is { } b
            ? RenderBank(b, elapsed, now, head.BankB) ?? Disabled
            : Disabled;

        return new LaserIntent { BankA = bankA, BankB = bankB };
    }

    private static readonly LaserProjectionBankIntent Disabled = new() { Enabled = false };

    /// <summary>
    /// Clamped rather than rejected: a hand-edited profile with a value above 127 should lose the
    /// overrun, not the whole bank, the same reasoning <c>FrameSelect</c> already applies to a clip's
    /// frame position.
    /// </summary>
    private static byte ClampStaticZoom(byte value) => (byte)Math.Min(value, (byte)127);

    /// <summary>
    /// CH5/CH22's one byte serves both a static size (0–127) and an autonomous zoom speed (128+); Off
    /// hands the channel to the authored static value instead of hardcoding it to 0 (native/full) the
    /// way it always has been. Geometry-only: a clip has no autonomous zoom speed to compete with static
    /// size for the byte, so <see cref="RenderClipBank"/>/<see cref="RenderClipShuffle"/> apply
    /// <see cref="ClampStaticZoom"/> unconditionally instead of going through this gate.
    /// </summary>
    private static byte ZoomChannelByte(LaserBankBehavior bank)
        => bank.Zoom == LaserMotion.Off
            ? ClampStaticZoom(bank.StaticZoom)
            : LaserContentCatalog.ZoomByte(bank.Zoom);

    // The two non-shuffling modes ignore `now` and the selection entirely: they stay a pure function of
    // elapsed time, exactly as before. Only the shuffles carry state.
    private LaserProjectionBankIntent? RenderBank(
        LaserBankBehavior bank, double elapsed, DateTimeOffset now, BankSelection selection)
        => bank.Mode switch
        {
            LaserContentMode.Clip            => RenderClipBank(bank, elapsed),
            LaserContentMode.Geometry        => RenderGeometryBank(bank, elapsed),
            LaserContentMode.ClipShuffle     => RenderClipShuffle(bank, now, selection),
            LaserContentMode.GeometryShuffle => RenderGeometryShuffle(bank, now, selection),
            _                                => null,
        };

    /// <summary>
    /// A clip is a short, authored piece the crowd watches, not a shape the show manipulates — there is
    /// no runtime reason to rotate or resize one, only an up-front "make it fit the curtain" size set
    /// once. So unlike <see cref="RenderGeometryBank"/>, <see cref="LaserBankBehavior.Rotation"/>/
    /// <see cref="LaserBankBehavior.Drift"/> are never read here, and Zoom always means the static band.
    /// </summary>
    private static LaserProjectionBankIntent? RenderClipBank(LaserBankBehavior bank, double elapsed)
    {
        var clip = LaserContentCatalog.FindClip(bank.ClipName);
        if (clip is null) return null; // unknown clip = dark bank, never a guessed pattern

        int step = bank.FramesPerSecond <= 0f ? 0 : (int)(elapsed * bank.FramesPerSecond);

        return new LaserProjectionBankIntent
        {
            Enabled   = true,
            Pattern   = new LaserPatternIntent
            {
                Group  = clip.Group,
                Select = LaserContentCatalog.FrameSelect(clip, FramePosition(bank.Playback, step, clip.FrameCount)),
            },
            Color     = new LaserColorIntent { ColorAnimation = LaserContentCatalog.ColorByte(bank.Color) },
            Transform = new LaserTransformIntent { Zoom = ClampStaticZoom(bank.StaticZoom) },
        };
    }

    private static LaserProjectionBankIntent RenderGeometryBank(LaserBankBehavior bank, double elapsed)
    {
        var patterns = LaserContentCatalog.GeometryPatterns;
        int index    = bank.ShapeHoldSeconds <= 0f
            ? 0
            : (int)(elapsed / bank.ShapeHoldSeconds) % patterns.Count;

        return new LaserProjectionBankIntent
        {
            Enabled   = true,
            Pattern   = new LaserPatternIntent { Group = LaserContentCatalog.GeometryGroup, Select = patterns[index].Select },
            Color     = new LaserColorIntent   { ColorAnimation = LaserContentCatalog.ColorByte(bank.Color) },
            Transform = new LaserTransformIntent
            {
                Rotation       = LaserContentCatalog.RotationByte(bank.Rotation),
                Zoom           = ZoomChannelByte(bank),
                X              = LaserContentCatalog.DriftByte(bank.Drift),
                ZoomDepthLimit = 255, // autonomous zoom must not shrink the pattern to a dot
            },
        };
    }

    // ── Shuffle modes ───────────────────────────────────────────────────────
    //
    // Clip, frame rate and colour are rolled together as one selection on one clock, rather than each
    // drifting on a timer of its own: one landing then reads as a deliberate look — this clip, at this
    // speed, in this colour, for this long — where three independent clocks cross and read as churn.
    // Operator's choice, 2026-09-30. Playback style is never rolled; it comes from the clip's own
    // Recommended, which is what makes a mixed pool safe.

    private LaserProjectionBankIntent? RenderClipShuffle(
        LaserBankBehavior bank, DateTimeOffset now, BankSelection selection)
    {
        if (bank.ClipShuffle is not { } shuffle) return null;

        var pool = ClipPool(shuffle.Pool);
        if (pool.Count == 0) return null;

        if (Expired(selection, now)) RollClip(shuffle, pool, now, selection);

        // Unknown content leaves the bank dark rather than guessing a clip, the same rule Clip mode
        // follows. Only reachable if the catalog changes under a running selection.
        if (LaserContentCatalog.FindClip(selection.Content!) is not { } clip) return null;

        int step = (int)(Math.Max(0.0, (now - selection.Started).TotalSeconds) * selection.Fps);

        return new LaserProjectionBankIntent
        {
            Enabled = true,
            Pattern = new LaserPatternIntent
            {
                Group  = clip.Group,
                Select = LaserContentCatalog.FrameSelect(
                    clip, FramePosition(clip.Recommended, step, clip.FrameCount)),
            },
            Color     = new LaserColorIntent { ColorAnimation = LaserContentCatalog.ColorByte(selection.Color) },
            Transform = new LaserTransformIntent { Zoom = ClampStaticZoom(bank.StaticZoom) },
        };
    }

    private void RollClip(
        LaserClipShuffle shuffle, IReadOnlyList<LaserClip> pool, DateTimeOffset now, BankSelection selection)
    {
        var  clip  = PickNext(pool, selection.Content, c => c.Name);
        int  loops = RollInt(shuffle.MinLoops, shuffle.MaxLoops);

        // A zero or negative authored rate would freeze the clip *and* give the selection no end, so the
        // pool would stop advancing entirely. Clamped rather than rejected: one bad number in a pasted
        // catalog record should cost variety, not the whole bank.
        float fps = Math.Max(0.1f, RollFloat(shuffle.MinFps, shuffle.MaxFps));

        selection.Content     = clip.Name;
        selection.Color       = RollColor(shuffle.Colors);
        selection.Fps         = fps;
        selection.Started     = now;
        selection.HoldSeconds = loops * LaserContentCatalog.StepsPerLoop(clip) / (double)fps;
    }

    private LaserProjectionBankIntent? RenderGeometryShuffle(
        LaserBankBehavior bank, DateTimeOffset now, BankSelection selection)
    {
        if (bank.GeometryShuffle is not { } shuffle) return null;

        selection.Shapes ??= ResolveShapes(shuffle.Shapes);
        if (selection.Shapes.Count == 0) return null;

        if (Expired(selection, now))
        {
            var shape = PickNext(selection.Shapes, selection.Content, p => p.Name);

            selection.Content = shape.Name;
            selection.Color   = RollColor(shuffle.Colors);
            selection.Started = now;

            // Floored so a zero or negative authored range cannot re-roll on every tick.
            selection.HoldSeconds = Math.Max(
                0.1, RollFloat(shuffle.MinHoldSeconds, shuffle.MaxHoldSeconds));
        }

        if (LaserContentCatalog.FindGeometryPattern(selection.Content!) is not { } pattern) return null;

        return new LaserProjectionBankIntent
        {
            Enabled   = true,
            Pattern   = new LaserPatternIntent { Group = LaserContentCatalog.GeometryGroup, Select = pattern.Select },
            Color     = new LaserColorIntent   { ColorAnimation = LaserContentCatalog.ColorByte(selection.Color) },

            // Motion is authored, never rolled — see LaserBankBehavior.Rotation.
            Transform = new LaserTransformIntent
            {
                Rotation       = LaserContentCatalog.RotationByte(bank.Rotation),
                Zoom           = ZoomChannelByte(bank),
                X              = LaserContentCatalog.DriftByte(bank.Drift),
                ZoomDepthLimit = 255,
            },
        };
    }

    private static bool Expired(BankSelection selection, DateTimeOffset now)
        => selection.Content is null || now >= selection.Started.AddSeconds(selection.HoldSeconds);

    private static IReadOnlyList<LaserClip> ClipPool(LaserClipPool pool) => pool switch
    {
        LaserClipPool.Everything => LaserContentCatalog.SelectableClips,
        _                        => LaserContentCatalog.AnimatedClips,
    };

    /// <summary>
    /// Authored shape names to patterns, skipping any the catalog does not know. A pool with nothing
    /// resolvable leaves the bank dark rather than substituting a shape nobody asked for.
    /// </summary>
    private static List<LaserGeometryPattern> ResolveShapes(IReadOnlyList<string> names)
    {
        var shapes = new List<LaserGeometryPattern>(names.Count);
        foreach (var name in names)
        {
            if (LaserContentCatalog.FindGeometryPattern(name) is { } pattern) shapes.Add(pattern);
        }
        return shapes;
    }

    /// <summary>
    /// A random item that is not the one currently showing. Landing on the same content twice running
    /// reads as a stall rather than as a choice, which is the one draw worth excluding.
    /// </summary>
    /// <remarks>
    /// Drawn from the remaining items directly rather than by re-rolling until the draw differs, so this
    /// cannot spin. Colour is not filtered this way: a repeated colour under a changed clip is a new
    /// look, not a stall.
    /// </remarks>
    private T PickNext<T>(IReadOnlyList<T> pool, string? current, Func<T, string> nameOf)
    {
        if (pool.Count == 1 || current is null) return pool[_rng.Next(pool.Count)];

        var others = new List<T>(pool.Count - 1);
        foreach (var item in pool)
        {
            if (!string.Equals(nameOf(item), current, StringComparison.OrdinalIgnoreCase)) others.Add(item);
        }

        return others.Count == 0 ? pool[0] : others[_rng.Next(others.Count)];
    }

    /// <summary>Empty means every clip keeps its own authored palette.</summary>
    private LaserColorTreatment RollColor(IReadOnlyList<LaserColorTreatment> colors)
        => colors.Count == 0 ? LaserColorTreatment.Native : colors[_rng.Next(colors.Count)];

    // Both tolerate a reversed range, unlike TransitionEngine.SampleTimer, because these are hand-typed
    // into catalog records where Min and Max are adjacent lines and easy to transpose.
    private int RollInt(int min, int max)
    {
        int lo = Math.Max(1, Math.Min(min, max));
        int hi = Math.Max(lo, Math.Max(min, max));
        return _rng.Next(lo, hi + 1);   // inclusive, so MinLoops == MaxLoops pins the count
    }

    private float RollFloat(float min, float max)
    {
        float lo = Math.Min(min, max);
        return lo + (float)_rng.NextDouble() * (Math.Max(min, max) - lo);
    }

    private static int FramePosition(LaserClipPlayback playback, int step, int frameCount)
    {
        if (frameCount <= 1) return 0;

        return playback switch
        {
            LaserClipPlayback.ForwardLoop => step % frameCount,
            LaserClipPlayback.OnceAndHold => Math.Min(step, frameCount - 1),
            // Triangle wave over 2n-2 steps: 0..n-1 then back down, without repeating the endpoints.
            LaserClipPlayback.PingPong    => PingPongPosition(step, frameCount),
            _                             => step % frameCount,
        };
    }

    private static int PingPongPosition(int step, int frameCount)
    {
        int period = (frameCount - 1) * 2;
        int phase  = step % period;
        return phase < frameCount ? phase : period - phase;
    }
}

/// <summary>
/// UV's fade in progress: blending from <see cref="From"/> toward <see cref="To"/>, linearly, at
/// <see cref="Progress"/> — 0 just started, 1 settled. Either end may be null, meaning off; blending
/// null against a real profile is exactly how "off → on" and "on → off" fade the same way "profile →
/// profile" does, with no special case for either.
/// </summary>
internal sealed record UvBlend(UvProfile? From, UvProfile? To, float Progress)
{
    internal static readonly UvBlend None = new(null, null, 1f);
}

internal sealed record EffectsOutput
{
    public bool                         IsBlackout      { get; init; }
    public StrobeProfile?               Strobe          { get; init; }
    public UvBlend                      UvBlend         { get; init; } = UvBlend.None;

    // One per laser. Null means that fixture goes dark, which is not the same as the other one's
    // state — a profile authoring only the front laser leaves the back one off, deliberately.
    public LaserIntent?                 FrontLaserIntent { get; init; }
    public LaserIntent?                 BackLaserIntent  { get; init; }

    public AtmosphereProfile            Atmosphere      { get; init; } = AtmosphereProfiles.Off;
    public IReadOnlySet<LiveEffectType> ActiveEffects   { get; init; } = EffectsEngine.NoEffects;
}
