using Aurora.Rig;
using Aurora.Show;
using Aurora.UI.Controls.Session;
using Aurora.UI.Controls.Show;
using Aurora.UI.Services;
using Aurora.UI.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Pages;

internal sealed partial class StudioPage : Page, IAuroraPage
{
    private enum EngineTab { Color, Stage, Motion, Transition, Effects }

    private EngineTab _activeTab = EngineTab.Color;

    // Each engine's profile header, hosted above the scrolling workspace.
    private readonly Dictionary<EngineTab, Aurora.UI.Controls.Common.ProfileHeader> _headers = new();

    // Each engine's Level 3 navigation.
    private readonly Dictionary<EngineTab, Aurora.UI.Controls.Common.NavStrip> _strips = new();

    private readonly ColorEngineControl      _colorControl      = new();
    private readonly StageEngineControl      _stageControl      = new();
    private readonly MotionEngineControl     _motionControl     = new();
    private readonly TransitionEngineControl _transitionControl = new();
    private readonly EffectsEngineControl    _effectsControl    = new();

    private readonly AuroraSessionService _session;

    private DispatcherQueueTimer? _previewTimer;

    internal StudioPage(RigDefinition rig, Func<RigFrame?> getFrame, IShowService showService, AuroraSessionService session)
    {
        InitializeComponent();
        _session = session;

        StageControl.Initialize(rig, getFrame);

        SessionCtrl.Mode = SessionFooterMode.Tuning;
        SessionCtrl.Initialize(session);
        SessionCtrl.ResetRequested     += OnSessionReset;
        SessionCtrl.EngineResetRequested += OnEngineReset;
        session.OverridesChanged       += UpdateEngineReset;
        SessionCtrl.TunedSourceProvider = EmitActiveTabSource;

        ConductorCtrl.Initialize(session);
        ConductorCtrl.ResumeRequested += OnConductorResume;
        session.OverridesChanged      += ConductorCtrl.Refresh;

        // Studio is always in edit mode: every change goes to the session immediately, and the rig
        // reflects it on the next tick. There is no Manual gate and so no pending-edit state to
        // reconcile with what is applied.
        _colorControl.Initialize(showService);
        _colorControl.ProfileChanged += p => PushOverride(o => o with { Color = p });

        _stageControl.Initialize(rig, showService);
        _stageControl.ProfileChanged += p => PushOverride(o => o with { Stage = p });

        _motionControl.Initialize(rig, showService);
        _motionControl.ProfileChanged += p => PushOverride(o => o with { Motion = p });

        _transitionControl.Initialize(showService);
        _transitionControl.ProfileChanged += p => PushOverride(o => o with { Transition = p });

        _effectsControl.Initialize(showService);
        _effectsControl.ProfileChanged += p => PushOverride(o => o with { Effects = p });

        // Each engine declares its profile header (and Motion its capability strip) inside its own control; the page
        // lifts them out so they sit in the persistent region above the scrolling workspace.
        _headers[EngineTab.Color]      = _colorControl.TakeHeader();
        _headers[EngineTab.Stage]      = _stageControl.TakeHeader();
        _headers[EngineTab.Motion]     = _motionControl.TakeHeader();
        _headers[EngineTab.Transition] = _transitionControl.TakeHeader();
        _headers[EngineTab.Effects]    = _effectsControl.TakeHeader();

        _strips[EngineTab.Color]      = _colorControl.CapabilityStrip;
        _strips[EngineTab.Stage]      = _stageControl.CapabilityStrip;
        _strips[EngineTab.Motion]     = _motionControl.CapabilityStrip;
        _strips[EngineTab.Transition] = _transitionControl.CapabilityStrip;
        _strips[EngineTab.Effects]    = _effectsControl.CapabilityStrip;

        StudioPanel.NavigationItems = ["Color", "Stage", "Motion", "Transition", "Effects"];
        SelectTab(EngineTab.Color);
    }

    public void OnPageActivated()
    {
        // Pause/speed is session-wide, same as Manual on Rig — see SessionControl.SyncFromSession.
        SessionCtrl.SyncFromSession();
        ConductorCtrl.Refresh();
        PopulateControls();
        StartPreviewTimer();
    }

    public void OnPageDeactivated()
    {
        StopPreviewTimer();
    }

    // ── Session events ───────────────────────────────────────────────────────

    private void OnSessionReset()
    {
        _session.ClearProfileOverrides();
        // UV, Haze and Strobe are never part of ProfileOverrides, so ClearProfileOverrides above
        // does not touch any of them — without these, Reset would silently leave an active preview
        // lit (UV/Haze) or a stale draft loaded (Strobe).
        _effectsControl.ResetUvPreview();
        _effectsControl.ResetHazePreview();
        _effectsControl.ResetStrobePreview();
        PopulateControls();
    }

    /// <summary>
    /// Restores the selected tab's engine to the active Vibe's own profile and leaves the other four exactly
    /// as tuned. The whole-Vibe Reset (<see cref="OnSessionReset"/>) is the footer's other button; the profile
    /// picker can also pick the Vibe's profile, but only by knowing which catalog entry that is.
    /// </summary>
    private void OnEngineReset()
    {
        var current = _session.CurrentProfileOverrides;
        if (current is null) return;

        var next = _activeTab switch
        {
            EngineTab.Stage      => current with { Stage = null },
            EngineTab.Motion     => current with { Motion = null },
            EngineTab.Transition => current with { Transition = null },
            EngineTab.Effects    => current with { Effects = null },
            _                    => current with { Color = null },
        };

        if (next.HasAny) _session.SetProfileOverrides(next);
        else             _session.ClearProfileOverrides();

        PopulateControls();
    }

    private void UpdateEngineReset()
    {
        var o = _session.CurrentProfileOverrides;
        bool overridden = o is not null && _activeTab switch
        {
            EngineTab.Stage      => o.Stage != null,
            EngineTab.Motion     => o.Motion != null,
            EngineTab.Transition => o.Transition != null,
            EngineTab.Effects    => o.Effects != null,
            _                    => o.Color != null,
        };

        SessionCtrl.ConfigureEngineReset($"Reset {_activeTab}", overridden);
    }

    /// <summary>
    /// The strip's "Resume": an explicit request to clear the tuning that is suspending the Conductor. Only the creative overrides go (Effects
    /// and the Character stay), and the engine editors reload so they show the Vibe's profiles again rather than the tuning that was cleared.
    /// </summary>
    private void OnConductorResume()
    {
        _session.ClearCreativeOverrides();
        PopulateControls();
    }

    // ── Profile change → session override ───────────────────────────────────

    /// <summary>Applies one engine's edit to the session, leaving the other four alone.</summary>
    private void PushOverride(Func<ProfileOverrides, ProfileOverrides> apply)
        => _session.SetProfileOverrides(apply(_session.CurrentProfileOverrides ?? new ProfileOverrides()));

    /// <summary>
    /// The five profiles the session is currently running. With no Manual gate there is no third
    /// possibility, and that is the point: the page used to also carry a pending edit per engine,
    /// which meant "what the controls show" and "what the session applies" were resolved separately
    /// and could disagree — leaving Studio and coming back reloaded the controls from the vibe while
    /// the pending edits stayed in place, so the sliders showed one value and arming Manual applied
    /// another.
    /// </summary>
    private VibeProfiles Applied() => _session.AppliedProfiles();

    // ── TUNED → clipboard ────────────────────────────────────────────────────

    /// <summary>
    /// Studio edits parameter values within one profile, so it emits that profile's record — the
    /// active engine tab's, since that is what the operator is looking at. Effects is the one
    /// exception: it holds three chips rather than one profile (UV, Strobe, Laser — see
    /// EffectsEngineControl), so which record to emit depends on which of those is on screen, and
    /// that decision stays with the control that owns the chip state.
    /// </summary>
    private string EmitActiveTabSource()
    {
        var applied = Applied();

        return _activeTab switch
        {
            EngineTab.Stage      => ProfileSource.Emit(applied.Stage),
            EngineTab.Motion     => ProfileSource.Emit(applied.Motion),
            EngineTab.Transition => ProfileSource.Emit(applied.Transition),
            EngineTab.Effects    => _effectsControl.EmitTunedSource(),
            _                    => ProfileSource.Emit(applied.Color),
        };
    }

    // ── Navigate-in populate ─────────────────────────────────────────────────

    private void PopulateControls()
    {
        var applied = Applied();

        _colorControl.LoadProfile(applied.Color);
        _stageControl.LoadProfile(applied.Stage);
        _motionControl.LoadProfile(applied.Motion);
        _transitionControl.LoadProfile(applied.Transition);
        _effectsControl.LoadProfile(applied.Effects);

        // UV and Haze are not part of applied (ProfileOverrides) — they are Live's held targets, not
        // Vibe-authored profiles — so loading applied.Effects above never touches their panels. This
        // is the read-back the other four get for free from AppliedProfiles(); UV/Haze need their own.
        _effectsControl.SyncUvAndHazeFromShow();
    }

    // ── Preview timer (~10 Hz while on this page) ────────────────────────────

    private void StartPreviewTimer()
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        if (queue is null) return;

        _previewTimer = queue.CreateTimer();
        _previewTimer.Interval    = TimeSpan.FromMilliseconds(100);
        _previewTimer.IsRepeating = true;
        _previewTimer.Tick += (_, _) => TickPreview();
        _previewTimer.Start();
    }

    private void StopPreviewTimer()
    {
        _previewTimer?.Stop();
        _previewTimer = null;
    }

    private void TickPreview()
    {
        ConductorCtrl.Refresh();   // the Show's own status, at the rate this page already polls it

        var result = _session.ShowService.GetCurrentPalette();
        if (result is null) return;

        var (palette, seedHue) = result.Value;

        StudioPanel.PaletteColors = new Aurora.UI.Controls.Common.PaletteSwatchColors(
            ToWindowsColor(palette.Primary),
            ToWindowsColor(palette.Secondary),
            ToWindowsColor(palette.Accent));

        if (_activeTab == EngineTab.Stage)
        {
            var status = _session.ShowService.Status;
            _stageControl.UpdateBudgetReadout(status.RoomBrightness, status.BudgetScale);
        }

        if (_activeTab == EngineTab.Transition)
            _transitionControl.UpdateHandoverState(_session.ShowService.Status);

        // The Spatial Path strip draws what the engine's path wave actually produced on its last tick.
        if (_activeTab == EngineTab.Motion)
            _motionControl.UpdatePathPreview(_session.ShowService.Status.Path);

        if (_activeTab == EngineTab.Color)
            _colorControl.UpdatePreview(palette, Applied().Color, seedHue);

        // UV, Haze and Strobe have no session override to read back (see EmitActiveTabSource) —
        // this is the only way their Preview controls find out whether the real, session-wide
        // effect is lit.
        if (_activeTab == EngineTab.Effects)
        {
            _effectsControl.SyncUvPreviewState();
            _effectsControl.SyncHazePreviewState();
            _effectsControl.SyncStrobePreviewState();
        }
    }

    private static Windows.UI.Color ToWindowsColor(Aurora.Rig.RgbColor c) =>
        Windows.UI.Color.FromArgb(0xFF,
            (byte)(c.R * 255f),
            (byte)(c.G * 255f),
            (byte)(c.B * 255f));

    // ── Engine tab selection ─────────────────────────────────────────────────

    private void OnPanelNavChanged(object sender, int index)
        => SelectTab((EngineTab)index);

    private void SelectTab(EngineTab tab)
    {
        _activeTab = tab;
        StudioPanel.SelectedNavigationIndex = (int)tab;
        UpdateEngineReset();

        ProfileHeaderHost.Content = _headers[tab];
        CapabilityNavHost.Content     = _strips[tab];

        // Color lays itself out in fixed regions (configuration above, visualization pinned below), so it is hosted
        // directly in the workspace row; every other engine scrolls as before.
        bool fixedLayout = tab == EngineTab.Color;
        EngineScroll.Visibility    = fixedLayout ? Visibility.Collapsed : Visibility.Visible;
        FixedWorkspaceHost.Content = fixedLayout ? _colorControl : null;
        EngineControlHost.Content  = tab switch
        {
            EngineTab.Stage      => _stageControl,
            EngineTab.Motion     => _motionControl,
            EngineTab.Transition => _transitionControl,
            EngineTab.Effects    => _effectsControl,
            _                    => null,
        };
    }
}
