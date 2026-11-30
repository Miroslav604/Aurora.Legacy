using Aurora.UI.Services;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI;

namespace Aurora.UI.Controls.Session;

/// <summary>
/// Which composition the session footer shows. Rig and the two tuning pages need *different*
/// controls, not the same controls with something hidden — time speed is useless on Rig, and
/// Manual is meaningless on Studio and Vibes.
/// </summary>
internal enum SessionFooterMode
{
    /// <summary>Studio and Vibes: Pause, speed selector, Next, TUNED. Always in edit mode — no Manual gate.</summary>
    Tuning,

    /// <summary>
    /// Rig: Manual and Pause. No speed selector — Manual is a per-fixture merge, so the show keeps
    /// driving every unselected fixture; Pause stills that background, but speeding it up serves
    /// nothing when the subject is one fixture's response.
    /// </summary>
    Fixture,
}

internal sealed partial class SessionControl : UserControl
{
    // ── State ─────────────────────────────────────────────────────────
    private AuroraSessionService? _session;

    private float _timeScale    = 1f;   // 0 = paused, 1/10/50 = running
    private bool  _manualActive = false;
    // Whether ManualModeChanged has ever been raised with a confirmed value. SyncFromSession
    // below skips re-notifying when nothing changed, which is correct for repeat calls — but
    // _manualActive's false default happens to equal the session's own typical startup value
    // (Live mode), so without this guard the very first sync on page activation looks like "no
    // change" and never fires at all. Downstream (FixtureEditor.SetManualMode, and therefore
    // every editor's IsEnabled) is then left at construction-time defaults — WinUI's own default
    // of enabled — until the operator's first real Manual click. That is the "Channels controls
    // look enabled in Live mode until the first toggle" bug.
    private bool  _manualSynced = false;

    // Same reason as _manualSynced: _timeScale's false-equivalent default (1f, running) happens to
    // match the session's own typical startup value, so without this guard the first sync on page
    // activation looks like "no change" and never applies — leaving this instance's buttons showing
    // whatever construction-time default they started with instead of the shared session's real rate.
    private bool  _timeScaleSynced = false;

    private SessionFooterMode _mode = SessionFooterMode.Tuning;

    private bool IsPaused => _timeScale == 0f;

    // Raised when Reset is clicked — page handles page-specific cleanup.
    internal event Action? ResetRequested;

    // Raised when the per-engine reset is clicked (Studio only; see ConfigureEngineReset).
    internal event Action? EngineResetRequested;

    /// <summary>
    /// Turns on the per-engine reset for pages that edit one engine at a time (Studio). With a label the
    /// footer offers "Reset &lt;engine&gt;" beside the whole-Vibe reset, which is then labelled "Reset Vibe" so the
    /// two cannot be mistaken for each other; with null it is hidden and Reset is just "Reset". The engine
    /// reset is disabled while that engine has nothing to reset.
    /// </summary>
    internal void ConfigureEngineReset(string? label, bool enabled)
    {
        BtnResetEngine.Visibility = label is null ? Visibility.Collapsed : Visibility.Visible;
        BtnResetEngine.Content    = label;
        BtnResetEngine.IsEnabled  = enabled;
        BtnReset.Content          = label is null ? "Reset" : "Reset Vibe";
    }

    private void OnResetEngineClick(object sender, RoutedEventArgs e) => EngineResetRequested?.Invoke();

    // Raised when Manual toggle changes — page wires editor mode.
    internal event Action<bool>? ManualModeChanged;

    /// <summary>
    /// Supplies the C# source that <c>TUNED</c> copies. Set by the page, because the unit of
    /// authorship differs: Studio emits the active engine tab's profile record, Vibes emits a
    /// <c>VibeDefinition</c> with its five current bindings. The clipboard handling itself stays
    /// here so there is one implementation of it.
    /// </summary>
    internal Func<string?>? TunedSourceProvider { get; set; }

    internal SessionControl()
    {
        InitializeComponent();
    }

    // ── Mode ──────────────────────────────────────────────────────────

    /// <summary>Which composition to show. Set once by the page, before or after Initialize.</summary>
    internal SessionFooterMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            ApplyMode();
        }
    }

    private void ApplyMode()
    {
        bool tuning = _mode == SessionFooterMode.Tuning;

        BtnManual.Visibility = tuning ? Visibility.Collapsed : Visibility.Visible;
        SpeedGroup.Visibility = tuning ? Visibility.Visible : Visibility.Collapsed;

        UpdateTuned();
        UpdateStatus();
    }

    // ── Initialisation ────────────────────────────────────────────────

    internal void Initialize(AuroraSessionService session)
    {
        _session = session;

        // TUNED is derived from the session's override state, so it follows the session's own
        // change notification rather than each page remembering to refresh the footer after an edit.
        _session.OverridesChanged += UpdateTuned;

        ApplyMode();
        ApplyTimeHighlight();
        ApplyManualHighlight();
        UpdateStatus();
    }

    // ── Time scale + Pause ────────────────────────────────────────────

    private void OnPauseClick(object sender, RoutedEventArgs e)
    {
        _timeScale = IsPaused ? 1f : 0f;
        _session?.SetTimeScale(_timeScale);
        ApplyTimeHighlight();
        UpdateStatus();
    }

    private void OnScaleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        if (!float.TryParse(btn.Tag as string, out float scale)) return;

        _timeScale = scale;
        _session?.SetTimeScale(_timeScale);
        ApplyTimeHighlight();
        UpdateStatus();
    }

    private void ApplyTimeHighlight()
    {
        BtnPause.Opacity    = IsPaused                                          ? 1.0f : 0.40f;
        BtnScale1x.Opacity  = !IsPaused && MathF.Abs(_timeScale - 1f)  < 0.01f ? 1.0f : 0.40f;
        BtnScale10x.Opacity = !IsPaused && MathF.Abs(_timeScale - 10f) < 0.01f ? 1.0f : 0.40f;
        BtnScale50x.Opacity = !IsPaused && MathF.Abs(_timeScale - 50f) < 0.01f ? 1.0f : 0.40f;
        // Next is a momentary action — always full opacity, not part of the exclusive state group.
        BtnNext.Opacity = 1.0f;
    }

    // ── Next ──────────────────────────────────────────────────────────

    private void OnNextClick(object sender, RoutedEventArgs e)
        => _session?.ShowService.ForceNextLook();

    // ── Manual ────────────────────────────────────────────────────────

    private void OnManualClick(object sender, RoutedEventArgs e)
    {
        _manualActive = !_manualActive;
        _manualSynced = true;
        _session?.SetManualOverrideActive(_manualActive);
        ApplyManualHighlight();
        UpdateStatus();
        ManualModeChanged?.Invoke(_manualActive);
    }

    internal void ClearManual()
    {
        if (!_manualActive) return;
        _manualActive = false;
        _manualSynced = true;
        _session?.SetManualOverrideActive(false);
        ApplyManualHighlight();
        UpdateStatus();
        ManualModeChanged?.Invoke(false);
    }

    /// <summary>
    /// Re-reads Manual and time-scale state from the shared session. Both are session-wide — they
    /// can be changed from any page's own <see cref="SessionControl"/> instance, including the
    /// Pause/speed buttons this same mode exposes on Studio/Vibes/Rig — so every page must call this
    /// on activation to pick up changes made elsewhere rather than sitting stuck on this instance's
    /// last-known (construction-time) state. Without the time-scale half of this, pausing from one
    /// page's footer left every other page's footer showing 1x/running while the shared
    /// <c>ShowDirector</c> was actually frozen — the engine stopped firing new looks, but nothing
    /// anywhere said so.
    /// </summary>
    internal void SyncFromSession()
    {
        if (_session is null) return;

        bool active = _session.IsManualOverrideActive;
        if (!_manualSynced || active != _manualActive)
        {
            _manualSynced = true;
            _manualActive = active;
            ApplyManualHighlight();
            ManualModeChanged?.Invoke(_manualActive);
        }

        float scale = _session.ShowService.Status.TimeScale;
        if (!_timeScaleSynced || MathF.Abs(scale - _timeScale) > 0.01f)
        {
            _timeScaleSynced = true;
            _timeScale       = scale;
            ApplyTimeHighlight();
        }

        UpdateStatus();
    }

    private void ApplyManualHighlight()
    {
        BtnManual.Opacity    = _manualActive ? 1.0 : 0.40;
        BtnManual.Foreground = _manualActive
            ? AuroraTheme.GetBrush("AuroraBrush.Warning")
            : AuroraTheme.GetBrush("AuroraBrush.TextMuted");
    }

    // ── TUNED ─────────────────────────────────────────────────────────

    /// <summary>
    /// Shows TUNED exactly when the session holds profile overrides. Derived, never a flag —
    /// nothing sets it, so it cannot disagree with what the session is applying.
    /// </summary>
    private void UpdateTuned()
    {
        bool tuned = _mode == SessionFooterMode.Tuning
                  && _session?.HasTuning == true;

        BtnTuned.Visibility = tuned ? Visibility.Visible : Visibility.Collapsed;
        BtnTuned.Foreground = AuroraTheme.GetBrush("AuroraBrush.Warning");
    }

    /// <summary>
    /// Copies the page's current work to the clipboard as compilable C#. The compiled catalog is
    /// the only persistence mechanism, so this is the whole promote path.
    /// </summary>
    private void OnTunedClick(object sender, RoutedEventArgs e)
    {
        if (TunedSourceProvider?.Invoke() is not { Length: > 0 } source) return;

        var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        package.SetText(source);
        Clipboard.SetContent(package);

        FlashTunedLabel();
    }

    /// <summary>
    /// A clipboard copy is otherwise invisible — without this the operator cannot tell the click
    /// landed. Reverts on a one-shot timer.
    /// </summary>
    private void FlashTunedLabel()
    {
        BtnTuned.Content = "COPIED";

        var revert = DispatcherQueue.CreateTimer();
        revert.Interval    = TimeSpan.FromMilliseconds(1200);
        revert.IsRepeating = false;
        revert.Tick += (_, _) => BtnTuned.Content = "TUNED";
        revert.Start();
    }

    // ── Reset ─────────────────────────────────────────────────────────

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        // Return to 1× running — session ignores overrides, rig reverts to vibe.
        _timeScale = 1f;
        _session?.SetTimeScale(1f);
        ApplyTimeHighlight();

        // Fixture mode only. Manual is session-wide, so clearing it from a tuning page's Reset
        // would silently disarm the Rig page the operator left it armed on.
        if (_mode == SessionFooterMode.Fixture)
            ClearManual();   // raises ManualModeChanged if active

        UpdateStatus();
        ResetRequested?.Invoke();
    }

    // ── Status pill ───────────────────────────────────────────────────

    private void UpdateStatus()
    {
        // Priority: Manual > Paused > accelerated > Live
        if (_manualActive && _mode == SessionFooterMode.Fixture)
        {
            SetStatus("MANUAL",
                dotColor:  AuroraTheme.GetColor("AuroraBrush.Warning"),
                pillColor: AuroraTheme.GetColor("AuroraBrush.Warning", 0x18));
        }
        else if (IsPaused)
        {
            SetStatus("PAUSE",
                dotColor:  Color.FromArgb(0xFF, 0x70, 0x80, 0x90),
                pillColor: Color.FromArgb(0x12, 0x70, 0x80, 0x90));
        }
        else if (MathF.Abs(_timeScale - 10f) < 0.01f)
        {
            SetStatus("10×",
                dotColor:  AuroraTheme.GetColor("AuroraBrush.Accent"),
                pillColor: AuroraTheme.GetColor("AuroraBrush.Accent", 0x10));
        }
        else if (MathF.Abs(_timeScale - 50f) < 0.01f)
        {
            SetStatus("50×",
                dotColor:  AuroraTheme.GetColor("AuroraBrush.Accent"),
                pillColor: AuroraTheme.GetColor("AuroraBrush.Accent", 0x10));
        }
        else
        {
            SetStatus("LIVE",
                dotColor:  AuroraTheme.GetColor("AuroraBrush.Accent"),
                pillColor: AuroraTheme.GetColor("AuroraBrush.Accent", 0x14));
        }
    }

    private void SetStatus(string label, Color dotColor, Color pillColor)
    {
        StatusLabel.Text       = label;
        StatusDot.Fill         = new SolidColorBrush(dotColor);
        StatusLabel.Foreground = new SolidColorBrush(dotColor);
        StatusPill.Background  = new SolidColorBrush(pillColor);
    }
}
