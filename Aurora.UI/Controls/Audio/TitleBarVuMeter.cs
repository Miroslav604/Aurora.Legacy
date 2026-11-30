using Aurora.UI.Themes;
using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Aurora.UI.Controls.Audio;

/// <summary>
/// Compact 14-segment VU meter for the title bar.
/// Pure UI component — no audio dependencies.
/// Caller supplies <see cref="Value"/>, <see cref="Peak"/>, <see cref="HasSignal"/>.
/// Manages its own silence fade timer; safe against teardown-time ticks.
/// </summary>
internal sealed partial class TitleBarVuMeter : UserControl
{
    // ── Dependency properties ─────────────────────────────────────────────

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(double),
            typeof(TitleBarVuMeter), new PropertyMetadata(0d, OnAnyPropertyChanged));

    public static readonly DependencyProperty PeakProperty =
        DependencyProperty.Register(nameof(Peak), typeof(double),
            typeof(TitleBarVuMeter), new PropertyMetadata(0d, OnAnyPropertyChanged));

    public static readonly DependencyProperty HasSignalProperty =
        DependencyProperty.Register(nameof(HasSignal), typeof(bool),
            typeof(TitleBarVuMeter), new PropertyMetadata(false, OnAnyPropertyChanged));

    public static readonly DependencyProperty DecayMsProperty =
        DependencyProperty.Register(nameof(DecayMs), typeof(double),
            typeof(TitleBarVuMeter), new PropertyMetadata(650d));

    public double Value     { get => (double)GetValue(ValueProperty);    set => SetValue(ValueProperty,    value); }
    public double Peak      { get => (double)GetValue(PeakProperty);     set => SetValue(PeakProperty,     value); }
    public bool   HasSignal { get => (bool)  GetValue(HasSignalProperty); set => SetValue(HasSignalProperty, value); }
    public double DecayMs   { get => (double)GetValue(DecayMsProperty);  set => SetValue(DecayMsProperty,  value); }

    // ── Segment constants ─────────────────────────────────────────────────

    private const int SegmentCount  = 14;
    private const int GreenCount    = 9;
    private const int YellowCount   = 3;
    private const double PeakHoldMs  = 250;
    private const double PeakDecayMs = 600;

    // ── State ─────────────────────────────────────────────────────────────

    private readonly List<Border> _segments = new();

    private Brush? _off;
    private Brush? _green;
    private Brush? _yellow;
    private Brush? _red;
    private Brush? _peakBrush;

    private float  _displayLevel;
    private float  _displayPeak;
    private double _peakHoldRemainingMs;

    private DispatcherTimer? _fadeTimer;
    private DateTime         _lastTickUtc       = DateTime.UtcNow;
    private DateTime         _lastActiveTickUtc = DateTime.UtcNow;

    private bool _isUnloaded;

    // ── Construction ──────────────────────────────────────────────────────

    public TitleBarVuMeter()
    {
        InitializeComponent();
        Loaded   += OnLoaded;
        Unloaded += OnUnloaded;
    }

    // ── Lifecycle ─────────────────────────────────────────────────────────

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _isUnloaded = false;
        EnsureBuilt();
        UpdateFromState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _isUnloaded = true;
        StopFadeTimer(dispose: true);
    }

    // ── Build ─────────────────────────────────────────────────────────────

    private void EnsureBuilt()
    {
        if (_segments.Count == SegmentCount) return;

        _green    = AuroraTheme.GetBrush("AuroraVu.GreenBrush");
        _yellow   = AuroraTheme.GetBrush("AuroraVu.YellowBrush");
        _red      = AuroraTheme.GetBrush("AuroraVu.RedBrush");
        _off      = AuroraTheme.GetBrush("AuroraVu.OffBrush");
        _peakBrush = AuroraTheme.GetBrush("AuroraVu.PeakBrush");

        VuPanel.Children.Clear();
        _segments.Clear();

        for (int i = 0; i < SegmentCount; i++)
        {
            var seg = new Border
            {
                Width        = 3,
                Height       = 16,
                CornerRadius = new CornerRadius(1),
                Background   = _off,
                Opacity      = 0.9,
            };
            _segments.Add(seg);
            VuPanel.Children.Add(seg);
        }

        _displayLevel        = 0f;
        _displayPeak         = 0f;
        _peakHoldRemainingMs = 0;
        _lastActiveTickUtc   = DateTime.UtcNow;

        Render(_displayLevel, _displayPeak);
    }

    // ── Update ────────────────────────────────────────────────────────────

    private static void OnAnyPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((TitleBarVuMeter)d).UpdateFromState();

    private void UpdateFromState()
    {
        if (_isUnloaded) return;
        if (_segments.Count != SegmentCount) EnsureBuilt();

        if (HasSignal)
        {
            StopFadeTimer(dispose: false);

            var    now  = DateTime.UtcNow;
            double dtMs = (now - _lastActiveTickUtc).TotalMilliseconds;
            _lastActiveTickUtc = now;

            float raw           = (float)Math.Clamp(Value, 0d, 1d);
            float peak          = (float)Math.Clamp(Peak,  0d, 1d);
            _displayLevel       = ToDisplayLevel(raw);
            float incomingPeak  = peak > 0f ? ToDisplayLevel(peak) : _displayLevel;

            if (incomingPeak >= _displayPeak)
            {
                _displayPeak         = incomingPeak;
                _peakHoldRemainingMs = PeakHoldMs;
            }
            else if (_peakHoldRemainingMs > 0)
            {
                _peakHoldRemainingMs -= dtMs;
            }
            else
            {
                float coeff  = (float)Math.Exp(-dtMs / Math.Max(1.0, PeakDecayMs));
                _displayPeak = Math.Max(_displayLevel, _displayPeak * coeff);
            }

            Render(_displayLevel, _displayPeak);
        }
        else
        {
            StartFadeTimerIfNeeded();
        }
    }

    // ── Fade timer ────────────────────────────────────────────────────────

    private void StartFadeTimerIfNeeded()
    {
        if (_fadeTimer is null)
        {
            _fadeTimer          = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _fadeTimer.Tick    += OnFadeTick;
        }
        _lastTickUtc = DateTime.UtcNow;
        if (!_fadeTimer.IsEnabled) _fadeTimer.Start();
    }

    private void StopFadeTimer(bool dispose)
    {
        if (_fadeTimer is null) return;
        try { _fadeTimer.Stop(); } catch { }
        if (dispose)
        {
            try { _fadeTimer.Tick -= OnFadeTick; } catch { }
            _fadeTimer = null;
        }
    }

    private void OnFadeTick(object? sender, object e)
    {
        try
        {
            if (_isUnloaded)               { StopFadeTimer(dispose: true);  return; }
            if (HasSignal)                 { StopFadeTimer(dispose: false); return; }

            var    now  = DateTime.UtcNow;
            double dtMs = (now - _lastTickUtc).TotalMilliseconds;
            _lastTickUtc = now;

            float coeff   = (float)Math.Exp(-dtMs / Math.Max(1.0, DecayMs));
            _displayLevel *= coeff;
            _displayPeak  *= coeff;

            Render(_displayLevel, _displayPeak);
        }
        catch
        {
            StopFadeTimer(dispose: true);
        }
    }

    // ── Render ────────────────────────────────────────────────────────────

    private void Render(float level01, float peak01)
    {
        if (_isUnloaded) return;

        int safeCount = Math.Min(_segments.Count, SegmentCount);
        int lit       = Math.Clamp((int)MathF.Round(level01 * SegmentCount), 0, SegmentCount);
        int peakIndex = Math.Clamp((int)MathF.Round(peak01  * SegmentCount) - 1, -1, SegmentCount - 1);

        for (int i = 0; i < safeCount; i++)
        {
            var seg = _segments[i];
            if (i == peakIndex && peakIndex >= lit)
            {
                seg.Background = _peakBrush;
                seg.Opacity    = 1.0;
            }
            else
            {
                seg.Background = i < lit ? GetZoneBrush(i) : _off;
                seg.Opacity    = 0.9;
            }
        }
    }

    private Brush GetZoneBrush(int index)
    {
        if (index < GreenCount)              return _green!;
        if (index < GreenCount + YellowCount) return _yellow!;
        return _red!;
    }

    // ── Perceptual curve ──────────────────────────────────────────────────

    private static float ToDisplayLevel(float raw01)
    {
        raw01 = Math.Clamp(raw01, 0f, 1f);
        float curved = MathF.Pow(raw01, 0.55f);
        if (curved > 0f && curved < 0.03f) curved = 0.03f;
        return Math.Clamp(curved, 0f, 1f);
    }
}
