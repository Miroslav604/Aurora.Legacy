using Aurora.Rig;
using Aurora.Show;
using Aurora.UI.Controls.Common;
using Aurora.UI.Controls.Session;
using Aurora.UI.Services;
using Aurora.UI.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace Aurora.UI.Pages;

internal sealed partial class VibesPage : Page, IAuroraPage
{
    private readonly AuroraSessionService _session;
    private readonly IShowService         _showService;
    private readonly PhaseVibeSelector    _selector;

    private bool _loading;

    private DispatcherQueueTimer? _paletteTimer;

    internal VibesPage(RigDefinition rig, Func<RigFrame?> getFrame, AuroraSessionService session)
    {
        _loading = true;
        InitializeComponent();
        _loading = false;

        _session     = session;
        _showService = session.ShowService;

        StageControl.Initialize(rig, getFrame);

        SessionCtrl.Mode = SessionFooterMode.Tuning;
        SessionCtrl.Initialize(session);
        SessionCtrl.ResetRequested     += OnReset;
        SessionCtrl.TunedSourceProvider = EmitVibeSource;

        PopulateAllPickers();

        _selector = new PhaseVibeSelector(_showService, VibesPanel, VibeTileHost);
        _selector.SelectionChanged += OnVibeSelectionChanged;
        _selector.HoverChanged     += OnVibeHoverChanged;

        // The selector's first sync happened inside its constructor, before there was anything to
        // subscribe with, so the initial picker state is set here.
        ShowApplied();
    }

    // ── Page lifetime ────────────────────────────────────────────────────────

    public void OnPageActivated()
    {
        // Pause/speed is session-wide, same as Manual on Rig — see SessionControl.SyncFromSession.
        SessionCtrl.SyncFromSession();

        // The Live page may have moved the show while this page was not being shown.
        _selector.SyncFromShow();
        ShowApplied();

        var queue = DispatcherQueue.GetForCurrentThread();
        if (queue is null) return;

        _paletteTimer = queue.CreateTimer();
        _paletteTimer.Interval    = TimeSpan.FromMilliseconds(100);
        _paletteTimer.IsRepeating = true;
        _paletteTimer.Tick += (_, _) => TickPalette();
        _paletteTimer.Start();
    }

    public void OnPageDeactivated()
    {
        _paletteTimer?.Stop();
        _paletteTimer = null;
    }

    private void TickPalette()
    {
        var result = _showService.GetCurrentPalette();
        if (result is null) return;

        var (palette, _) = result.Value;
        VibesPanel.PaletteColors = new PaletteSwatchColors(
            ToWindowsColor(palette.Primary),
            ToWindowsColor(palette.Secondary),
            ToWindowsColor(palette.Accent));
    }

    private static Color ToWindowsColor(RgbColor c) =>
        Color.FromArgb(0xFF,
            (byte)(c.R * 255f),
            (byte)(c.G * 255f),
            (byte)(c.B * 255f));

    // ── Vibe selection ───────────────────────────────────────────────────────

    private void OnVibeSelectionChanged(VibeDefinition? vibe) => ShowApplied();

    /// <summary>
    /// Hovering a tile previews that vibe's own bindings; leaving the tile restores what the session
    /// is actually running, which is not the same thing once an override is in place.
    /// </summary>
    private void OnVibeHoverChanged(VibeDefinition? vibe)
    {
        if (vibe is null) ShowApplied();
        else              ShowProfiles(vibe.Color, vibe.Stage, vibe.Motion, vibe.Transition, vibe.Effects);
    }

    // ── Profile pickers ──────────────────────────────────────────────────────

    /// <summary>
    /// Fills the five pickers. <c>_loading</c> covers the whole run because filling a picker moves
    /// its selection, which raises <c>SelectionChanged</c> — unguarded, construction pushes five
    /// overrides before the operator has touched anything, and the app launches showing TUNED.
    /// </summary>
    private void PopulateAllPickers()
    {
        _loading = true;

        ColorPicker.FillProfiles(_showService.GetColorProfiles(),           p => (p.DisplayName, p.Description));
        StagePicker.FillProfiles(_showService.GetStageProfiles(),           p => (p.DisplayName, p.Description));
        MotionPicker.FillProfiles(_showService.GetMotionProfiles(),         p => (p.DisplayName, p.Description));
        TransitionPicker.FillProfiles(_showService.GetTransitionProfiles(), p => (p.DisplayName, p.Description));
        EffectsPicker.FillProfiles(_showService.GetEffectsProfiles(),       p => (p.DisplayName, p.Description));

        _loading = false;
    }

    /// <summary>
    /// Points the five pickers at what the session is actually running. Selection, hover-out and
    /// Reset all need this, because an override outlives the vibe it was made on.
    /// </summary>
    private void ShowApplied()
    {
        if (_selector.ActiveVibe is not { } vibe) return;

        var applied = Applied(vibe);
        ShowProfiles(applied.Color, applied.Stage, applied.Motion, applied.Transition, applied.Effects);
    }

    /// <summary>
    /// Moves the five pickers to the given profiles. <c>_loading</c> is set throughout, because
    /// moving a picker to display something is not the operator editing it.
    /// </summary>
    private void ShowProfiles(
        ColorProfile color, StageProfile stage, MotionProfile motion,
        TransitionProfile transition, EffectsProfile effects)
    {
        _loading = true;
        ColorPicker.SelectProfile<ColorProfile>(          p => p.Name == color.Name);
        StagePicker.SelectProfile<StageProfile>(          p => p.Name == stage.Name);
        MotionPicker.SelectProfile<MotionProfile>(        p => p.Name == motion.Name);
        TransitionPicker.SelectProfile<TransitionProfile>(p => p.Name == transition.Name);
        EffectsPicker.SelectProfile<EffectsProfile>(      p => p.Name == effects.Name);
        _loading = false;
    }

    /// <summary>
    /// The five profiles the session is running for this vibe. Overrides survive vibe selection, so
    /// this and the vibe's own bindings differ.
    /// </summary>
    private VibeProfiles Applied(VibeDefinition vibe) => _session.AppliedProfiles(vibe);

    // ── Picker change handlers ───────────────────────────────────────────────
    //
    // Vibes is always in edit mode: a picker change goes to the session immediately. It used to be
    // gated on Manual, and that gate was broken — a change made with Manual off was simply dropped,
    // then arming Manual pushed the *vibe's* profile while the picker still showed the operator's
    // choice, with nothing on screen to reveal the difference.

    private void OnColorPickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ColorPicker.SelectedProfile<ColorProfile>() is { } p)
            PushOverride(current => current with { Color = p });
    }

    private void OnStagePickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (StagePicker.SelectedProfile<StageProfile>() is { } p)
            PushOverride(current => current with { Stage = p });
    }

    private void OnMotionPickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (MotionPicker.SelectedProfile<MotionProfile>() is { } p)
            PushOverride(current => current with { Motion = p });
    }

    private void OnTransitionPickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (TransitionPicker.SelectedProfile<TransitionProfile>() is { } p)
            PushOverride(current => current with { Transition = p });
    }

    private void OnEffectsPickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (EffectsPicker.SelectedProfile<EffectsProfile>() is { } p)
            PushOverride(current => current with { Effects = p });
    }

    // ── TUNED → clipboard ────────────────────────────────────────────────────

    /// <summary>
    /// Vibes swaps which profiles a vibe binds, so it emits the whole <see cref="VibeDefinition"/> —
    /// the active vibe's identity with the five bindings the session is currently running.
    /// </summary>
    private string? EmitVibeSource()
    {
        if (_selector.ActiveVibe is not { } vibe) return null;

        var applied = Applied(vibe);
        return ProfileSource.Emit(vibe with
        {
            Color      = applied.Color,
            Stage      = applied.Stage,
            Motion     = applied.Motion,
            Transition = applied.Transition,
            Effects    = applied.Effects,
        });
    }

    // ── Reset ────────────────────────────────────────────────────────────────

    private void OnReset()
    {
        _session.ClearProfileOverrides();
        ShowApplied();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private void PushOverride(Func<ProfileOverrides, ProfileOverrides> update)
    {
        var current = _session.CurrentProfileOverrides ?? new ProfileOverrides();
        _session.SetProfileOverrides(update(current));
    }

}
