using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;
using Aurora.Audio;
using Aurora.UI.Services;

namespace Aurora.UI.Controls.Audio;

/// <summary>
/// Scrolling energy terrain with lens brightness line overlay.
/// Energy fill (overall or bass) scrolls right-to-left.
/// A bright cyan line shows lens brightness at each moment in time.
/// </summary>
internal sealed partial class EnergyActivityControl : UserControl
{
    // ── Public API ────────────────────────────────────────────────────

    internal enum EnergySource { Overall, Delta }

    private EnergySource _source = EnergySource.Overall;

    internal void SetSource(EnergySource source) => _source = source;

    // Range lines drawn across the terrain — set by page when sliders change
    private float _rangeLo, _rangeHi;
    // Vibe primary color for dot 2 — set each tick from page
    private Color _vibePrimaryColor = Color.FromArgb(0xFF, 0x9B, 0x2F, 0xD4);
    internal void SetVibePrimaryColor(Color c) => _vibePrimaryColor = c;

    internal void SetPulsationModel(float floor, float factor, float centre, float amplitude)
    {
        if (_source == EnergySource.Delta)
        { _rangeLo = floor; _rangeHi = Math.Min(1f, floor + factor); }
        else
        { _rangeLo = Math.Max(0f, centre - amplitude); _rangeHi = Math.Min(1f, centre + amplitude); }
    }

    internal float CurrentLensLevel { get; private set; }

    // ── Constants ─────────────────────────────────────────────────────

    private const double SampleIntervalSec = 1.0 / 30.0;
    private const double WindowSec         = 10.0;
    private const int    SmoothWindow      = 5;

    // ── State ─────────────────────────────────────────────────────────

    private AudioUiSampler? _audioSampler;
    private bool             _resourcesCreated;
    private double           _nextSampleSec;

    private readonly List<EnergySample> _history = new(4096);

    private float _silenceScale = 1f;
    private const float SilenceDecayRate = 1f / (0.800f * 30f);

    // Two-EMA lens model: slow floor prevents dark gaps; faster layer tracks beats
    private float _emaFloor; // alpha 0.008 — long-term ambient baseline
    private float _emaFast;  // alpha 0.18  — beat-tracking layer

    // Rolling peak normalisation — so energy=1.0 means "loudest in recent window"
    // Faster decay (~30s half-life at 30Hz) so the peak tracks recent dynamics
    // rather than the session maximum, giving quieter passages room to show lower.
    private float _rollingPeak = 1e-6f;
    private const float PeakDecay = 0.9990f;

    // ── Construction ──────────────────────────────────────────────────

    internal EnergyActivityControl()
    {
        InitializeComponent();
        Loaded   += (_, _) => { Canvas.Paused = false; _nextSampleSec = 0; _history.Clear(); _rollingPeak = 1e-6f; };
        Unloaded += (_, _) => { Canvas.Paused = true; };
    }

    internal void Initialize(AudioUiSampler audioSampler) => _audioSampler = audioSampler;

    // ── Win2D ─────────────────────────────────────────────────────────

    private void OnCreateResources(CanvasAnimatedControl sender, CanvasCreateResourcesEventArgs args)
        => _resourcesCreated = true;

    private void OnDraw(ICanvasAnimatedControl sender, CanvasAnimatedDrawEventArgs args)
    {
        if (!_resourcesCreated) return;

        double nowSec = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        if (_nextSampleSec == 0) _nextSampleSec = nowSec;

        while (_nextSampleSec <= nowSec)
        {
            RecordSample(_nextSampleSec, nowSec);
            _nextSampleSec += SampleIntervalSec;
        }

        var   ds     = args.DrawingSession;
        float width  = (float)sender.Size.Width;
        float height = (float)sender.Size.Height;

        ds.Clear(Color.FromArgb(0xFF, 0x03, 0x04, 0x05));

        if (_history.Count >= 2)
        {
            DrawEnergyFill(ds, sender, width, height, nowSec);
            DrawLensLine(ds, width, height, nowSec);
        }
    }

    // ── Sampling ──────────────────────────────────────────────────────

    private void RecordSample(double sampleSec, double nowSec)
    {
        var snap = _audioSampler?.Latest;
        bool silent = snap is null || snap.Quiet.IsSilent;

        _silenceScale = silent
            ? Math.Max(0f, _silenceScale - SilenceDecayRate)
            : Math.Min(1f, _silenceScale + SilenceDecayRate * 4f);

        // Delta: rate of change of energy — positive on builds/drops, near zero during
        // sustained loud sections. Clamped positive-only so the canvas only shows rises.
        // Scale by 2× so typical delta values (~0.2) fill a reasonable portion of the canvas.
        float rawEnergy = _source == EnergySource.Delta
            ? Math.Min(1f, Math.Max(0f, snap?.Energy.EnergyDelta ?? 0f) * 2f)
            : snap?.Energy.Overall ?? 0f;

        // Normalise against rolling peak so 1.0 = loudest recent moment.
        // Delta is already a ratio so skip normalisation for that source.
        _rollingPeak = Math.Max(_rollingPeak * PeakDecay, rawEnergy + 1e-6f);
        float energy = _source == EnergySource.Delta
            ? rawEnergy
            : rawEnergy / _rollingPeak;

        float lensLevel;

        if (_source == EnergySource.Delta)
        {
            // Delta model: dimmer = clamp(Floor + max(0, delta) × Factor, 0, 1)
            float delta = Math.Max(0f, energy);
            lensLevel = Math.Clamp(
                _rangeLo + delta * (_rangeHi - _rangeLo),
                _rangeLo, _rangeHi) * _silenceScale;
        }
        else
        {
            // Overall model: dimmer = clamp(Centre + (energy - 0.5) × 2 × Amplitude, 0, 1)
            // Floor EMA keeps a dim ambient baseline.
            // Fast EMA alpha scales with Amplitude — wider range = faster tracking
            // so larger swings are actually achieved, not just specified.
            float amplitude = Math.Max(0.05f, _rangeHi - _rangeLo);
            float fastAlpha = 0.04f + amplitude * 0.80f;   // 0.04 at min, ~0.52 at amplitude=0.6

            _emaFloor = _emaFloor + (energy - _emaFloor) * 0.008f;
            _emaFast  = _emaFast  + (energy - _emaFast)  * fastAlpha;

            float tracked = _emaFloor * 0.3f + _emaFast * 0.7f;
            // Map tracked [0..1] linearly across [_rangeLo.._rangeHi], clamped to that range
            lensLevel = Math.Clamp(
                _rangeLo + tracked * (_rangeHi - _rangeLo),
                _rangeLo, _rangeHi) * _silenceScale;
        }

        CurrentLensLevel = lensLevel;

        _history.Add(new EnergySample(sampleSec, energy * _silenceScale, lensLevel));

        while (_history.Count > 0 && nowSec - _history[0].Time > 120.0)
            _history.RemoveAt(0);
    }

    // ── Energy fill ───────────────────────────────────────────────────

    private void DrawEnergyFill(
        CanvasDrawingSession ds, ICanvasAnimatedControl sender,
        float width, float height, double nowSec)
    {
        // Fill capped at 80% of canvas height — leaves headroom for the lens line zone
        var pts = BuildEdge(width, height, nowSec, s => s.Energy, maxFrac: 0.80f);
        if (pts.Count < 2) return;

        using var path = new CanvasPathBuilder(sender);
        path.BeginFigure(pts[0].X, height);
        path.AddLine(pts[0].X, pts[0].Y);
        for (int i = 1; i < pts.Count; i++) path.AddLine(pts[i].X, pts[i].Y);
        path.AddLine(pts[^1].X, height);
        path.EndFigure(CanvasFigureLoop.Closed);
        using var geometry = CanvasGeometry.CreatePath(path);

        (Color bottom, Color top) = _source == EnergySource.Delta
            ? (Color.FromArgb(0xD0, 0xD4, 0x90, 0x10), Color.FromArgb(0xA0, 0xFF, 0xE0, 0x60))  // amber for delta
            : (Color.FromArgb(0xD0, 0x4A, 0x0A, 0x7A), Color.FromArgb(0xA0, 0x9B, 0x2F, 0xD4)); // violet for overall

        float peakY = pts.Min(p => p.Y);
        var stops = new CanvasGradientStop[]
        {
            new() { Position = 0f,   Color = top },
            new() { Position = 0.6f, Color = bottom },
            new() { Position = 1f,   Color = Color.FromArgb(0, bottom.R, bottom.G, bottom.B) },
        };
        using var brush = new CanvasLinearGradientBrush(sender, stops)
        {
            StartPoint = new Vector2(0f, peakY),
            EndPoint   = new Vector2(0f, height),
        };
        ds.FillGeometry(geometry, brush);

        // Range lines — show where the active pulsation range sits on the energy scale
        if (_rangeHi > _rangeLo)
        {
            float yLo = height - _rangeLo * height * 0.80f;
            float yHi = height - _rangeHi * height * 0.80f;
            var lineColor = Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF);
            ds.DrawLine(0f, yLo, width, yLo, lineColor, 1f);
            ds.DrawLine(0f, yHi, width, yHi, lineColor, 1f);
            // Subtle fill between the two lines
            ds.FillRectangle(0f, yHi, width, yLo - yHi,
                Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
        }
    }

    // ── Lens brightness line ──────────────────────────────────────────
    // Drawn in the same coordinate space as the energy fill (maxFrac 0.80).
    // lensLevel=1.0 → y at top of fill zone; lensLevel=0 → y=height.
    // This places the line directly within the fill, showing where the
    // pulsation output sits relative to the raw energy signal.

    private void DrawLensLine(
        CanvasDrawingSession ds, float width, float height, double nowSec)
    {
        var pts = new List<Vector2>();
        int n = _history.Count;
        for (int i = 0; i < n; i++)
        {
            float x = TimeToX(_history[i].Time, nowSec, width);
            if (x < -4f || x > width + 4f) continue;

            float sum = 0f; int cnt = 0;
            for (int j = Math.Max(0, i - SmoothWindow / 2);
                     j <= Math.Min(n - 1, i + SmoothWindow / 2); j++)
            { sum += _history[j].LensLevel; cnt++; }
            float lvl = cnt > 0 ? sum / cnt : 0f;

            // Same vertical mapping as the energy fill
            float amp = Math.Min(1f, lvl);
            float y   = height - amp * height * 0.80f;
            pts.Add(new Vector2(x, y));
        }
        if (pts.Count < 2) return;

        for (int i = 0; i < pts.Count - 1; i++)
        {
            float lvl = _history.Count > i ? _history[i].LensLevel : 0f;
            byte  a   = (byte)(Math.Min(1f, lvl + 0.2f) * 200f);
            ds.DrawLine(pts[i], pts[i + 1],
                Color.FromArgb(a, 0x00, 0xD4, 0xEE), 2f);
        }
    }

    // ── Shared ────────────────────────────────────────────────────────

    // maxFrac: fraction of canvas height this signal is allowed to reach [0..1]
    private List<Vector2> BuildEdge(
        float width, float height, double nowSec,
        Func<EnergySample, float> selector, float maxFrac = 0.85f)
    {
        var pts = new List<Vector2>();
        int n = _history.Count;
        for (int i = 0; i < n; i++)
        {
            float x = TimeToX(_history[i].Time, nowSec, width);
            if (x < -4f || x > width + 4f) continue;

            float sum = 0f; int cnt = 0;
            for (int j = Math.Max(0, i - SmoothWindow / 2);
                     j <= Math.Min(n - 1, i + SmoothWindow / 2); j++)
            { sum += selector(_history[j]); cnt++; }

            float raw = cnt > 0 ? sum / cnt : 0f;
            // Mild sqrt compression to keep quiet passages visible without
            // pinning loud ones to the ceiling. After rolling-peak normalisation
            // raw is already in [0..1] relative to recent dynamics.
            float amp = Math.Min(1f, (float)Math.Sqrt(Math.Max(0f, raw)) * 0.90f);
            amp = Math.Max(0.008f, amp);
            pts.Add(new Vector2(x, height - amp * height * maxFrac));
        }
        return pts;
    }

    private float TimeToX(double t, double nowSec, float width)
        => width - (float)((nowSec - t) / WindowSec) * width;

    private readonly record struct EnergySample(
        double Time, float Energy, float LensLevel);
}
