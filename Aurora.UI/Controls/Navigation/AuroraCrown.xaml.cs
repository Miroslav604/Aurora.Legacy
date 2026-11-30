using Aurora.UI.Themes;
using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Aurora.Dmx;
using Aurora.UI.Shell;
using Aurora.UI.Services;

namespace Aurora.UI.Controls.Navigation;

internal sealed partial class AuroraCrown : UserControl
{
    private static readonly Uri WatermarkUri =
        new("ms-appx:///Assets/Branding/AuroraWatermark.svg");

    private AudioUiSampler?        _audioSampler;
    private IDmxService?           _dmxService;
    private AuroraSessionService?  _sessionService;
    private DispatcherTimer?       _vuTimer;

    private Brush? _brushText;
    private Brush? _brushMuted;
    private Brush? _brushAccent;
    private Brush? _brushDanger;
    private Brush? _brushWarning;

    private Brush? _glowAccent;
    private Brush? _glowText;
    private Brush? _glowWarning;
    private Brush? _glowDanger;
    private Brush? _glowMuted;

    public event EventHandler<AuroraPage>? NavigationRequested;

    internal AuroraCrown()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    /// <summary>
    /// Connects live data sources and starts the ~30 Hz timer. Called by AuroraWindow after construction.
    /// </summary>
    internal void Initialize(
        AudioUiSampler audioSampler,
        IDmxService dmxService,
        AuroraSessionService sessionService)
    {
        _audioSampler   = audioSampler;
        _dmxService     = dmxService;
        _sessionService = sessionService;

        _vuTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _vuTimer.Tick += OnVuTick;
        _vuTimer.Start();
    }

    /// <summary>
    /// Stops all timers. Called by AuroraWindow.Closed before services are torn down.
    /// </summary>
    internal void Shutdown()
    {
        _vuTimer?.Stop();
        _vuTimer        = null;
        _audioSampler   = null;
        _dmxService     = null;
        _sessionService = null;
    }

    /// <summary>
    /// Sets <see cref="CrownNavButton.IsActive"/> on all five buttons
    /// to reflect <paramref name="page"/>. Called by AuroraWindow after every navigation.
    /// </summary>
    internal void SetCurrentPage(AuroraPage page)
    {
        BtnLive.IsActive   = page == AuroraPage.Live;
        BtnVibes.IsActive  = page == AuroraPage.Vibes;
        BtnStudio.IsActive = page == AuroraPage.Studio;
        BtnRig.IsActive    = page == AuroraPage.Rig;
        BtnAudio.IsActive  = page == AuroraPage.Audio;
    }

    /// <summary>
    /// Reserves space for the system caption buttons. Called by AuroraWindow with
    /// <c>AppWindow.TitleBar.RightInset</c> after the window activates.
    /// </summary>
    internal void SetCaptionButtonsWidth(double width) =>
        CaptionButtonSpace.Width = Math.Max(0.0, width);

    /// <summary>
    /// Returns the drag surface bounds in window coordinates for
    /// <c>AppWindowTitleBar.SetDragRectangles</c>.
    /// Returns <see cref="Rect.Empty"/> if layout is not yet complete.
    /// </summary>
    internal Rect GetDragSurfaceBoundsInWindow()
    {
        if (DragSurface.ActualWidth == 0 || DragSurface.ActualHeight == 0)
            return Rect.Empty;

        var transform = DragSurface.TransformToVisual(this);
        var origin    = transform.TransformPoint(new Windows.Foundation.Point(0, 0));
        return new Rect(origin.X, origin.Y, DragSurface.ActualWidth, DragSurface.ActualHeight);
    }

    /// <summary>
    /// Returns the DMX indicator's bounds in window coordinates, so <see cref="AuroraWindow"/> can
    /// register it as a non-client passthrough region — otherwise it sits under the drag surface
    /// and never receives the pointer-entered that opens its tooltip. Returns <see cref="Rect.Empty"/>
    /// if layout is not yet complete.
    /// </summary>
    internal Rect GetDmxIndicatorBoundsInWindow()
    {
        if (DmxIndicatorRegion.ActualWidth == 0 || DmxIndicatorRegion.ActualHeight == 0)
            return Rect.Empty;

        var transform = DmxIndicatorRegion.TransformToVisual(this);
        var origin    = transform.TransformPoint(new Windows.Foundation.Point(0, 0));
        return new Rect(origin.X, origin.Y, DmxIndicatorRegion.ActualWidth, DmxIndicatorRegion.ActualHeight);
    }

    // ── Event handlers ────────────────────────────────────────────

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        WatermarkImage.Source = new SvgImageSource(WatermarkUri);
        ResolveBrushes();
        ApplyDmxState(_dmxService?.State ?? DmxServiceState.Stopped);
        UpdateOverrideBadge();
        UpdateBlackoutButton(_sessionService?.IsBlackoutActive ?? false);
    }

    private void OnBlackoutClick(object sender, RoutedEventArgs e)
    {
        bool next = !(_sessionService?.IsBlackoutActive ?? false);
        _sessionService?.SetBlackoutActive(next);
        UpdateBlackoutButton(next);
    }

    private void NavButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CrownNavButton btn)
            NavigationRequested?.Invoke(this, btn.Page);
    }

    private void OnVuTick(object? sender, object e)
    {
        // VU meter
        var snap = _audioSampler?.Latest;
        if (snap is null)
        {
            VuMeter.HasSignal = false;
        }
        else
        {
            const float SignalFloorDb = -80f;
            VuMeter.HasSignal = snap.Level.RmsDb > SignalFloorDb;

            const float DbFloor = -50f;
            VuMeter.Value = Math.Clamp((snap.Level.RmsDb  - DbFloor) / (-DbFloor), 0f, 1f);
            VuMeter.Peak  = Math.Clamp((snap.Level.PeakDb - DbFloor) / (-DbFloor), 0f, 1f);
        }

        // DMX state
        ApplyDmxState(_dmxService?.State ?? DmxServiceState.Stopped);

        // Override badge
        UpdateOverrideBadge();

        // Blackout — polled rather than event-driven, like the two above; cheap, and correct if
        // anything other than this button ever comes to toggle it.
        UpdateBlackoutButton(_sessionService?.IsBlackoutActive ?? false);
    }

    /// <summary>
    /// Labels the badge by cause, or hides it when the session is autonomous. Derived from session
    /// state on every tick — nothing sets it, so it cannot claim an override that is not there.
    /// </summary>
    /// <remarks>
    /// <c>MANUAL</c> outranks <c>TUNED</c>: bypassing the show for selected fixtures is a bigger
    /// departure from autonomous behaviour than swapping a profile the show still runs.
    /// </remarks>
    private void UpdateOverrideBadge()
    {
        string? label =
            (_sessionService?.IsManualOverrideActive ?? false) ? "MANUAL"
          : _sessionService?.HasTuning == true ? "TUNED"
          : null;

        OverrideBadge.Text       = label ?? "";
        OverrideBadge.Visibility = label is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Solar Gold when engaged — the same accent Manual and TUNED use for "the session is not
    /// running the show's own decision," which Blackout is the most complete instance of. Danger
    /// Red is reserved for fault states and stays unused here: this is a deliberate operator action,
    /// not a failure.
    /// </summary>
    private void UpdateBlackoutButton(bool active)
    {
        BlackoutIcon.Stroke = active ? _brushWarning : _brushMuted;
        BlackoutGlow.Fill   = active ? _glowWarning  : _glowMuted;
        BlackoutToolTip.Content = active
            ? "Blackout engaged — every fixture is forced dark, overriding the show and any Manual override. Click to resume."
            : "Blackout — forces every fixture dark immediately, overriding the show and any Manual override.";
    }

    private void ApplyDmxState(DmxServiceState state)
    {
        DmxDot.Fill = state switch
        {
            DmxServiceState.Connected  => _brushAccent,
            DmxServiceState.Preview    => _brushText,
            DmxServiceState.Connecting => _brushWarning,
            DmxServiceState.Faulted    => _brushDanger,
            _                          => _brushMuted,
        };
        DmxGlow.Fill = state switch
        {
            DmxServiceState.Connected  => _glowAccent,
            DmxServiceState.Preview    => _glowText,
            DmxServiceState.Connecting => _glowWarning,
            DmxServiceState.Faulted    => _glowDanger,
            _                          => _glowMuted,
        };
        DmxToolTip.Content = state switch
        {
            DmxServiceState.Connected  => "DMX Connected — hardware open, frames reaching fixtures.",
            DmxServiceState.Preview    => "DMX Preview — no ENTTEC hardware connected this session. Frames render but aren't sent. Normal on a dev machine; check the USB connection if you expected hardware.",
            DmxServiceState.Connecting => "DMX Connecting — retrying hardware connection.",
            DmxServiceState.Faulted    => "DMX Faulted — hardware was connected but the connection was lost. Retrying.",
            _                          => "DMX Stopped — service not running.",
        };
    }

    private void ResolveBrushes()
    {
        _brushText    = AuroraTheme.GetBrush("AuroraBrush.Text");
        _brushMuted   = AuroraTheme.GetBrush("AuroraBrush.TextMuted");
        _brushAccent  = AuroraTheme.GetBrush("AuroraBrush.Accent");
        _brushDanger  = AuroraTheme.GetBrush("AuroraBrush.Danger");
        _brushWarning = AuroraTheme.GetBrush("AuroraBrush.Warning");

        _glowAccent  = MakeGlow(Microsoft.UI.ColorHelper.FromArgb(0xFF, 0x00, 0xD4, 0xEE));
        _glowText    = MakeGlow(Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xD8, 0xDD, 0xE6));
        _glowWarning = MakeGlow(Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xF5, 0xA6, 0x23));
        _glowDanger  = MakeGlow(Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xE5, 0x3E, 0x3E));
        _glowMuted   = MakeGlow(Microsoft.UI.ColorHelper.FromArgb(0xFF, 0x38, 0x42, 0x50));
    }

    private static RadialGradientBrush MakeGlow(Windows.UI.Color color)
    {
        var inner = color; inner.A = 0xCC;
        var outer = color; outer.A = 0x00;
        var brush = new RadialGradientBrush();
        brush.GradientStops.Add(new GradientStop { Color = inner, Offset = 0.0 });
        brush.GradientStops.Add(new GradientStop { Color = outer, Offset = 1.0 });
        return brush;
    }
}
