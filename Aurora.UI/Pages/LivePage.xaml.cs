using System.Linq;
using Aurora.Rig;
using Aurora.Show;
using Aurora.UI.Controls.Common;
using Aurora.UI.Services;
using Aurora.UI.Shell;
using Aurora.UI.Themes;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace Aurora.UI.Pages;

internal sealed partial class LivePage : Page, IAuroraPage
{
    private readonly AuroraSessionService _session;
    private readonly IShowService         _showService;
    private readonly PhaseVibeSelector    _selector;

    private DispatcherQueueTimer? _pollTimer;

    // Last painted state for Strobe, the only button left wired to LiveEffectType — so the 5 Hz poll
    // only touches brushes when something actually changed. Not the operator's intent — the effect's
    // real state, as reported by ShowStatus. See OnEffectClick for why there is no operator-held
    // state to track. A single bool, not a dictionary keyed by LiveEffectType, now that Laser has
    // followed UV out of this enum (2026-10-02) — Strobe is the one case left.
    private bool _strobeActive;
    private bool _strobeHover;

    // Haze needs its own pair rather than an entry above, because it is not a LiveEffectType and
    // never appears in ShowStatus.ActiveEffects. "Active" here means the show is holding something
    // other than atmosphere.off — there is no burst to be mid-way through.
    private bool _hazeActive;
    private bool _hazeHover;

    // UV left LiveEffectType 2026-10-01 — it is a held, fading target now, the same shape as Haze,
    // so it gets the same kind of pair rather than an entry in the dictionaries above.
    private bool _uvActive;
    private bool _uvHover;

    // Laser followed UV 2026-10-02, retiring its old momentary burst in favour of baseline content
    // picked from EffectsProfiles.All — a held target too, but through SetProfileOverrides rather
    // than a dedicated EffectsEngine field, since baseline laser content was already part of that
    // system (Studio's Effects/Laser tab has always set it the same way).
    private bool _laserActive;
    private bool _laserHover;

    // Guards the picker's SelectionChanged while the constructor fills it, so building the list does
    // not command a preset. Same idiom as Studio's engine controls.
    private bool _loadingHazePresets;
    private bool _loadingUvProfiles;
    private bool _loadingLaserProfiles;

    // Set from PartyPhase.Sunset (PhaseVibeSelector's own default) so the first PollStatus tick
    // does not mistake an unset default for a real phase change if the show also happens to be
    // on Sunset already.
    private PartyPhase _lastPaintedPhase = PartyPhase.Sunset;

    internal LivePage(RigDefinition rig, Func<RigFrame?> getFrame, AuroraSessionService session, Services.AudioUiSampler audioSampler)
    {
        InitializeComponent();
        _session     = session;
        _showService = session.ShowService;

        StageControl.Initialize(rig, getFrame);
        MusicActivity.Initialize(audioSampler);

        // Constructed before the toggles paint: TEST below reads _selector.ActivePhase for their
        // accent, and PhaseVibeSelector's own constructor already calls SyncFromShow(), so this
        // is the real phase from the moment it returns — not a guessed default.
        _selector = new PhaseVibeSelector(_showService, LivePanel, VibeTileHost);
        _selector.HoverChanged += OnVibeHoverChanged;
        _lastPaintedPhase = _selector.ActivePhase;

        WireStrobeHover();
        RepaintStrobe();

        // Off is not in this list either, same reason Haze's excludes it below — it is what the
        // toggle means. Unlike Strobe's, this picker is never locked: UV fades toward whatever is
        // selected rather than sampling once on a press, so re-selecting while lit is the normal way
        // to swap looks, the same reason Haze's picker stays live.
        _loadingUvProfiles = true;
        foreach (var profile in _showService.GetUvProfiles())
            UvProfilePicker.AddProfileItem(profile.DisplayName, profile.Description, profile);
        UvProfilePicker.SelectedIndex = 0;
        SyncUvFromShow();
        _loadingUvProfiles = false;

        WireUvHover();
        RepaintUv();

        // No "off" entry here either, same reason as UV's list — Strobe has no persistent off
        // state to represent; a burst either fires or it does not.
        foreach (var profile in _showService.GetStrobeProfiles())
            StrobeProfilePicker.AddProfileItem(profile.DisplayName, profile.Description, profile);
        StrobeProfilePicker.SelectedIndex = 0;

        // Off is deliberately not in the list: it is what the toggle means, and offering it in both
        // places would give the operator two controls for one state that could disagree on screen.
        _loadingHazePresets = true;
        foreach (var preset in _showService.GetAtmosphereProfiles())
        {
            if (preset.Id == AtmosphereProfile.OffId) continue;
            HazePresetPicker.AddProfileItem(preset.DisplayName, preset.Description, preset);
        }
        HazePresetPicker.SelectedIndex = 0;
        SyncHazeFromShow();      // the selection is Show-owned and survives this page being rebuilt
        _loadingHazePresets = false;

        WireHazeHover();
        RepaintHaze();

        // Standard — "no baseline laser" — is excluded from the list for the same reason Off is
        // excluded from Haze's: it is what the toggle means, not a pick. Identified structurally
        // (authors neither laser) rather than by name, so a catalog reorder cannot silently let it
        // back into the list.
        _loadingLaserProfiles = true;
        foreach (var profile in _showService.GetEffectsProfiles())
        {
            if (IsLaserOff(profile)) continue;
            LaserProfilePicker.AddProfileItem(profile.DisplayName, profile.Description, profile);
        }
        LaserProfilePicker.SelectedIndex = 0;
        SyncLaserFromShow();     // the selection is session-owned and survives this page being rebuilt
        _loadingLaserProfiles = false;

        WireLaserHover();
        RepaintLaser();

        WriteActiveSummary();
    }

    public void OnPageActivated()
    {
        // The Vibes page may have moved the show while this page was not being shown.
        _selector.SyncFromShow();

        var queue = DispatcherQueue.GetForCurrentThread();
        if (queue is null) return;
        _pollTimer = queue.CreateTimer();
        _pollTimer.Interval    = TimeSpan.FromMilliseconds(200);
        _pollTimer.IsRepeating = true;
        _pollTimer.Tick += (_, _) => PollStatus();
        _pollTimer.Start();
    }

    public void OnPageDeactivated()
    {
        _pollTimer?.Stop();
        _pollTimer = null;
    }

    // ── Engine summary ───────────────────────────────────────────────────────

    private void OnVibeHoverChanged(VibeDefinition? vibe)
    {
        if (vibe is null)
            WriteActiveSummary();
        else
            WriteSummary(vibe.Color.DisplayName, vibe.Stage.DisplayName,
                         vibe.Motion.DisplayName, vibe.Transition.DisplayName);
    }

    /// <summary>
    /// Shows what is actually driving the rig — the session's resolved profiles, not the active
    /// vibe's own bindings, so a Studio override is reflected here too. This used to call
    /// <c>GetVibeProfiles()</c>, which returns the vibe's bindings and nothing else: tune anything in
    /// Studio and Live confidently reported the wrong five profiles.
    /// </summary>
    private void WriteActiveSummary()
    {
        var p = _session.AppliedProfiles();
        WriteSummary(p.Color.DisplayName, p.Stage.DisplayName,
                     p.Motion.DisplayName, p.Transition.DisplayName);
    }

    private void WriteSummary(string color, string stage, string motion, string transition)
    {
        SummaryColor.Text      = color;
        SummaryStage.Text      = stage;
        SummaryMotion.Text     = motion;
        SummaryTransition.Text = transition;
    }

    // ── Effect triggers ──────────────────────────────────────────────────────

    /// <summary>
    /// Fires the effect. Momentary, not a toggle: a timed burst that the show layer expires on its
    /// own, with no request that stops it early. Strobe is the only button left wired to this —
    /// UV left this method 2026-10-01 (see <see cref="OnUvToggleClick"/>) and Laser followed
    /// 2026-10-02 (see <see cref="OnLaserToggleClick"/>), both becoming held targets instead of bursts.
    /// </summary>
    /// <remarks>
    /// This did flip a local toggle and paint from it, which meant a second click painted the button
    /// dark *and re-triggered the effect* — extending it — and then <see cref="PollStatus"/> flipped
    /// the lamp back on 200 ms later. The button now paints from <c>ShowStatus.ActiveEffects</c> only,
    /// so what it shows is the effect's real state and never the operator's guess at it: the lamp
    /// goes out when the effect actually expires, not when the operator last clicked.
    /// </remarks>
    private void OnEffectClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        if (!Enum.TryParse<LiveEffectType>(btn.Tag as string, out var effect)) return;

        // Strobe carries the picked burst profile and fires once instead of latching, sampled only
        // on this press — changing the selection while a brief burst is still running does not
        // retroactively change it, which is why PollStatus locks the picker for as long as the
        // engine reports Strobe active.
        _showService.TriggerEffect(effect switch
        {
            LiveEffectType.Strobe => new LiveEffectRequest { Effect = effect, StrobeProfile = StrobeProfilePicker.SelectedProfile<StrobeProfile>() },
            _                     => new LiveEffectRequest { Effect = effect },
        });
    }

    // ── UV ───────────────────────────────────────────────────────────────────

    /// <summary>
    /// Switches between the picked profile and off. Not a trigger: UV is a held target the show
    /// fades toward rather than snapping to, so this changes a selection rather than starting
    /// anything — the same shape as <see cref="OnHazeToggleClick"/>, UV's one real difference being
    /// that it fades over a fixed ~1 s instead of over minutes.
    /// </summary>
    private void OnUvToggleClick(object sender, RoutedEventArgs e)
    {
        bool turningOn = !_uvActive;
        _showService.SetUvProfile(turningOn ? PickedUvProfile() : null);

        // Repaint straight away rather than waiting for the 200 ms poll — SetUvProfile refreshes
        // ShowStatus synchronously, so this is still painting from real state.
        SyncUvFromShow();
        RepaintUv();
    }

    /// <summary>
    /// Applies a new pick immediately when UV is already on, and does nothing when it is off — the
    /// same rule <see cref="OnHazePresetChanged"/> follows, for the same reason: nothing samples a UV
    /// profile once and holds it, the engine fades toward whatever is currently selected, so changing
    /// the selection mid-run is the normal way to swap looks rather than a no-op.
    /// </summary>
    private void OnUvProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingUvProfiles) return;
        if (!_uvActive) return; // off stays off; the pick takes effect when it is switched on

        _showService.SetUvProfile(PickedUvProfile());
    }

    private UvProfile? PickedUvProfile() => UvProfilePicker.SelectedProfile<UvProfile>();

    /// <summary>
    /// Reads the toggle's state back off <see cref="ShowStatus.UvProfileName"/>, which owns it.
    /// Nothing here is cached from a click. Mirrors <see cref="SyncHazeFromShow"/> exactly.
    /// </summary>
    private void SyncUvFromShow()
    {
        string? running = _showService.Status.UvProfileName;
        _uvActive        = running is not null;

        // Only follow the show when it is running something — same reasoning as Haze: on Off there
        // is nothing to point the picker at, and moving it would throw away the look the operator
        // had chosen before switching off.
        if (!_uvActive) return;

        bool wasLoading    = _loadingUvProfiles;
        _loadingUvProfiles = true;

        foreach (var item in UvProfilePicker.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is UvProfile profile && profile.Name == running)
            {
                UvProfilePicker.SelectedItem = item;
                break;
            }
        }

        _loadingUvProfiles = wasLoading;
    }

    private void WireUvHover()
    {
        BtnUV.PointerEntered += (_, _) => { _uvHover = true;  RepaintUv(); };
        BtnUV.PointerExited  += (_, _) => { _uvHover = false; RepaintUv(); };
    }

    private void RepaintUv()
    {
        var accent = PhaseVisuals.For(_selector.ActivePhase).Accent;
        UpdateEffectButtonVisual(UVTrack, UVThumb, accent, _uvActive, _uvHover);
    }

    // ── Haze ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Switches between the picked preset and <c>atmosphere.off</c>. Not a trigger: haze is a
    /// sustained target the show restates every tick, so this changes a selection rather than
    /// starting anything.
    /// </summary>
    /// <remarks>
    /// OFF closes the pump and leaves the machine hot, so coming back costs seconds rather than the
    /// 4.5-minute warm-up — which is the point of having it as a one-click control at all. The
    /// operator reaches for it because a guest is reacting to the air, and it cannot clear what is
    /// already in the room: the visible result is a fade over minutes, not a cut.
    /// </remarks>
    private void OnHazeToggleClick(object sender, RoutedEventArgs e)
    {
        bool turningOn = !_hazeActive;
        _showService.SetAtmosphereProfile(turningOn
            ? PickedHazeProfileId()
            : AtmosphereProfile.OffId);

        // Repaint straight away rather than waiting for the 200 ms poll — SetAtmosphereProfile
        // refreshes ShowStatus synchronously, so this is still painting from real state.
        SyncHazeFromShow();
        RepaintHaze();
    }

    /// <summary>
    /// Applies a new pick immediately when haze is already running, and does nothing when it is off.
    /// </summary>
    /// <remarks>
    /// The opposite of UV's picker, which locks while lit because EffectsEngine samples the profile
    /// once on the press that latches it. Nothing samples a haze profile — EffectsEngine restates the current
    /// selection every tick — so changing it mid-run is the normal way to walk the ladder, and
    /// locking the picker would mean toggling off and on to go from Minimal to Medium.
    /// </remarks>
    private void OnHazePresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingHazePresets) return;
        if (!_hazeActive) return;   // off stays off; the pick takes effect when it is switched on

        _showService.SetAtmosphereProfile(PickedHazeProfileId());
    }

    private string PickedHazeProfileId() =>
        HazePresetPicker.SelectedProfile<AtmosphereProfile>()?.Id ?? AtmosphereProfile.OffId;

    /// <summary>
    /// Reads the toggle's state and the picker's selection back off <see cref="ShowStatus"/>, which
    /// owns both. Nothing here is cached from a click.
    /// </summary>
    private void SyncHazeFromShow()
    {
        string running = _showService.Status.AtmosphereProfileId;
        _hazeActive    = running != AtmosphereProfile.OffId;

        // Only follow the show when it is running something: on Off there is nothing to point at, and
        // moving the picker would throw away the level the operator chose before switching off.
        if (!_hazeActive) return;

        bool wasLoading     = _loadingHazePresets;
        _loadingHazePresets = true;   // following the show must not command it back

        // Deliberately not ProfilePickerExtensions.SelectProfile: its no-match fallback is
        // CustomIndex, and this picker has no custom entry at index 0 — a miss would quietly select
        // Minimal and then read as the running preset. Nothing can miss today (every live rung is in
        // the list, and Off returned above), so a miss would mean the catalog grew an id this list
        // skips; leaving the picker where it is shows that instead of inventing an answer.
        foreach (var item in HazePresetPicker.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is AtmosphereProfile preset && preset.Id == running)
            {
                HazePresetPicker.SelectedItem = item;
                break;
            }
        }

        _loadingHazePresets = wasLoading;
    }

    private void WireHazeHover()
    {
        BtnHaze.PointerEntered += (_, _) => { _hazeHover = true;  RepaintHaze(); };
        BtnHaze.PointerExited  += (_, _) => { _hazeHover = false; RepaintHaze(); };
    }

    private void RepaintHaze()
    {
        var accent = PhaseVisuals.For(_selector.ActivePhase).Accent;
        UpdateEffectButtonVisual(HazeTrack, HazeThumb, accent, _hazeActive, _hazeHover);
    }

    // ── Laser ────────────────────────────────────────────────────────────────

    /// <summary>
    /// A profile that authors neither laser — "no baseline laser," what Standard means in the
    /// catalog today. Checked structurally rather than by name, so this still means the right thing
    /// if the catalog ever grows a second off-shaped entry or renames Standard.
    /// </summary>
    private static bool IsLaserOff(EffectsProfile profile) => profile.FrontLaser is null && profile.BackLaser is null;

    /// <summary>
    /// Switches between the picked profile and no baseline laser. Not a trigger, same shape as
    /// <see cref="OnHazeToggleClick"/>: baseline laser content is a continuous look the show restates
    /// every tick, not a burst, so this changes a selection rather than starting anything. Goes
    /// through <see cref="AuroraSessionService.SetProfileOverrides"/> rather than a dedicated
    /// EffectsEngine target the way UV/Haze do, because baseline laser content was already part of
    /// that system — Studio's Effects/Laser tab has always authored it the same way, and this keeps
    /// Live and Studio sharing one selection instead of inventing a second path to the same field.
    /// </summary>
    private void OnLaserToggleClick(object sender, RoutedEventArgs e)
    {
        bool turningOn = !_laserActive;
        PushLaserOverride(turningOn ? PickedLaserProfile() : StandardLaserProfile());

        SyncLaserFromShow();
        RepaintLaser();
    }

    /// <summary>
    /// Applies a new pick immediately when Laser is already on, and does nothing when it is off — the
    /// same rule <see cref="OnHazePresetChanged"/> follows, for the same reason: nothing samples this
    /// once, EffectsEngine just restates whatever is currently authored.
    /// </summary>
    private void OnLaserProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingLaserProfiles) return;
        if (!_laserActive) return;  // off stays off; the pick takes effect when it is switched on

        PushLaserOverride(PickedLaserProfile());
    }

    private EffectsProfile PickedLaserProfile() =>
        LaserProfilePicker.SelectedProfile<EffectsProfile>() ?? StandardLaserProfile();

    private EffectsProfile StandardLaserProfile() =>
        _showService.GetEffectsProfiles().First(IsLaserOff);

    private void PushLaserOverride(EffectsProfile profile)
        => _session.SetProfileOverrides((_session.CurrentProfileOverrides ?? new ProfileOverrides()) with { Effects = profile });

    /// <summary>
    /// Reads the toggle's state and the picker's selection back off <see cref="AuroraSessionService.AppliedProfiles"/>
    /// — the session's resolved Effects profile, override or Vibe-bound — rather than off ShowStatus:
    /// baseline laser content was never pulled out of the Vibe/override system the way UV and Haze
    /// were, so this is the same read StudioPage's Effects tab already relies on. An uncatalogued
    /// profile (built from Studio's full editor rather than picked from this list) still reads as
    /// "on," the same accepted gap Haze's and UV's read-back already have, just left standing rather
    /// than resolved to a name.
    /// </summary>
    private void SyncLaserFromShow()
    {
        var applied   = _session.AppliedProfiles().Effects;
        _laserActive = !IsLaserOff(applied);

        if (!_laserActive) return;

        bool wasLoading       = _loadingLaserProfiles;
        _loadingLaserProfiles = true;

        foreach (var item in LaserProfilePicker.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is EffectsProfile profile && profile.Name == applied.Name)
            {
                LaserProfilePicker.SelectedItem = item;
                break;
            }
        }

        _loadingLaserProfiles = wasLoading;
    }

    private void WireLaserHover()
    {
        BtnLaser.PointerEntered += (_, _) => { _laserHover = true;  RepaintLaser(); };
        BtnLaser.PointerExited  += (_, _) => { _laserHover = false; RepaintLaser(); };
    }

    private void RepaintLaser()
    {
        var accent = PhaseVisuals.For(_selector.ActivePhase).Accent;
        UpdateEffectButtonVisual(LaserTrack, LaserThumb, accent, _laserActive, _laserHover);
    }

    // Track width 44 minus thumb 16 minus the 3px inset margin on each side.
    private const double ThumbTravel = 22;

    // TEST: toggle-switch look, swapped in for the flat ON/OFF pill to compare against it.
    //
    // TEST 2: accent is now the active Phase's colour (PhaseVisuals), not Solar Gold — matching
    // Vibe tiles, at the operator's request, for visual cohesion as the phase strip changes.
    // Worth weighing against: Solar Gold elsewhere means one specific thing — MANUAL, TUNED, and
    // the Crown's Blackout toggle all use it for "the session is not running the show's own
    // decision." These three toggles are exactly that kind of thing (an operator effect layered
    // on top of the vibe's own look), and until now shared that language. Colouring them by Phase
    // instead visually re-ties them to the Vibe/Phase system this session's own architecture
    // change (removing StrobeAllowed/UVAllowed/LaserAllowed) deliberately decoupled them from —
    // a cosmetic tie, not a functional one, but a real one to be clear-eyed about.
    private static void UpdateEffectButtonVisual(Border track, Ellipse thumb, Color accent, bool active, bool hovering)
    {
        track.Background  = new SolidColorBrush(AccentPill.Background(accent, active, hovering));
        track.BorderBrush = new SolidColorBrush(AccentPill.Border(accent, active, hovering));
        AnimateThumb(thumb, active);
    }

    // HorizontalAlignment is a layout property — WinUI cannot animate a layout pass, only a
    // render transform or a composition property. The thumb sits at its Left-aligned resting spot
    // always; a TranslateTransform.X slides it the rest of the way for "on" instead.
    private static void AnimateThumb(Ellipse thumb, bool active)
    {
        if (thumb.RenderTransform is not TranslateTransform transform) return;

        double to = active ? ThumbTravel : 0;
        if (transform.X == to) return;

        var animation = new DoubleAnimation
        {
            To             = to,
            Duration       = new Duration(TimeSpan.FromMilliseconds(180)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(animation, transform);
        Storyboard.SetTargetProperty(animation, "X");

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Begin();
    }

    private void WireStrobeHover()
    {
        BtnStrobe.PointerEntered += (_, _) => { _strobeHover = true;  RepaintStrobe(); };
        BtnStrobe.PointerExited  += (_, _) => { _strobeHover = false; RepaintStrobe(); };
    }

    private void RepaintStrobe()
    {
        var accent = PhaseVisuals.For(_selector.ActivePhase).Accent;
        UpdateEffectButtonVisual(StrobeTrack, StrobeThumb, accent, _strobeActive, _strobeHover);
    }

    // ── Status polling (~5 Hz) ───────────────────────────────────────────────

    private void PollStatus()
    {
        _selector.SyncFromShow();

        // Profiles can change without the vibe changing — a Studio override, or a transition
        // resolving — so the summary is rewritten every tick rather than on selection.
        if (_selector.HoveredVibeName == "")
            WriteActiveSummary();

        // TEST 2: the Sync* calls below only repaint on an active-state change, which is right
        // for Solar Gold but not for a Phase-driven accent — switching Sunset → Moonlight moves
        // none of the four effects' active state, so that path alone would leave a lit toggle
        // showing yesterday's colour until it next happened to change for an unrelated reason.
        if (_selector.ActivePhase != _lastPaintedPhase)
        {
            _lastPaintedPhase = _selector.ActivePhase;
            RepaintStrobe();
            RepaintLaser();
            RepaintHaze();
            RepaintUv();
        }

        var active = _showService.Status.ActiveEffects;
        SyncStrobe(active);

        // Polled for the same reason as Strobe above — the toggle shows the show's state, not this
        // page's memory of a click — even though this is currently the only surface that can move the
        // Haze/UV selections. Laser and Studio's Effects tab can both move its own. Note what does NOT
        // move any of them: Blackout closes the pump/darkens fixtures downstream rather than by
        // changing a selection (Show's ApplyEffects replaces every fixture; the Crown's darkens the
        // assembled frame in AuroraSessionService), so every toggle here stays lit through a
        // blackout — correct, since nothing was deselected.
        SyncHaze();
        SyncUv();
        SyncLaser();

        // Strobe's picker still locks for as long as the engine reports a burst running — the one
        // picker left that samples a profile once rather than fading toward it. UV's and Laser's used
        // to lock the same way; neither does any more, for the same reason Haze's never did.
        StrobeProfilePicker.IsEnabled = !active.Contains(LiveEffectType.Strobe);
    }

    private void SyncStrobe(IReadOnlySet<LiveEffectType> active)
    {
        bool isActive = active.Contains(LiveEffectType.Strobe);
        if (_strobeActive != isActive)
        {
            _strobeActive = isActive;
            RepaintStrobe();
        }
    }

    private void SyncHaze()
    {
        bool was = _hazeActive;
        SyncHazeFromShow();
        if (_hazeActive != was) RepaintHaze();
    }

    private void SyncUv()
    {
        bool was = _uvActive;
        SyncUvFromShow();
        if (_uvActive != was) RepaintUv();
    }

    private void SyncLaser()
    {
        bool was = _laserActive;
        SyncLaserFromShow();
        if (_laserActive != was) RepaintLaser();
    }
}
