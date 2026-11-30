using System;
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
/// Scrolling two-layer terrain: Overall energy (cyan, behind) + Bass (violet, front).
/// Beat grid, Now-edge glow with beat/bar pulse, and trigger markers (Beat, Kick, Energy Rise).
/// </summary>
internal sealed partial class MusicActivityControl : UserControl
{
    // ── Constants ─────────────────────────────────────────────────────

    private const double SampleIntervalSec = 1.0 / 30.0;
    private const double WindowSec         = 10.0;  // matches EnergyActivityControl — constant scroll speed
    private const int    HistoryCapacity   = 4096;
    private const int    SmoothWindow      = 5;     // MA window for layer heights

    // Signal strip height at bottom of canvas
    private const float StripH = 32f;

    // Layer max heights as fraction of terrain area (canvas minus strip)
    private const float OverallMaxH = 0.80f;
    private const float BassMaxH    = 0.80f;

    // Layer base opacities
    private const byte OverallAlpha = (byte)(255 * 0.45f);  // muted — sits behind bass
    private const byte BassAlpha    = (byte)(255 * 0.90f);

    // Rolling peak normalization — same approach as EnergyActivityControl
    private const float PeakDecay = 0.9990f;

    // Beat grid
    private const float BeatGridAlpha = 0.07f;
    private const float BarGridAlpha  = 0.16f;

    // Now-edge pulse (drives beat grid brightness only — no glow drawn)
    private const float NowPulseBeatDecay = 1f / (0.120f * 60f);  // decay over ~120ms at 60fps
    private const float NowPulseBarDecay  = 1f / (0.200f * 60f);


    // ── State ─────────────────────────────────────────────────────────

    private AudioUiSampler? _audioSampler;
    private bool            _resourcesCreated;
    private double          _nextSampleSec;

    private readonly List<TerrainSample>  _history    = new(HistoryCapacity);
    private readonly List<TriggerMarker>  _markers    = new(512);

    // Rolling peak normalization — keeps terrain filled regardless of volume level
    private float _overallPeak = 1e-6f;
    private float _bassPeak    = 1e-6f;

    // Clock ticks from the UI phrase timer — thread-safe queue
    private readonly System.Collections.Concurrent.ConcurrentQueue<(double timeSec, bool isBar, bool isPhrase)>
        _pendingTicks = new();

    // Now-edge pulse state (updated on render thread)
    private float _beatPulse;   // [0,1] decays after each beat
    private float _barPulse;    // [0,1] decays after each bar boundary

    // ── Construction ──────────────────────────────────────────────────

    internal MusicActivityControl()
    {
        InitializeComponent();
        Loaded   += (_, _) => { Canvas.Paused = false; ResetState(); };
        Unloaded += (_, _) => { Canvas.Paused = true; };
    }

    private void ResetState()
    {
        _nextSampleSec = 0;
        _history.Clear();
        _markers.Clear();
        _overallPeak   = 1e-6f;
        _bassPeak      = 1e-6f;
        while (_pendingTicks.TryDequeue(out _)) { }
    }

    /// <summary>
    /// Called from the UI phrase-dot timer each time the clock advances one beat.
    /// Enqueues a marker for the terrain render thread.
    /// </summary>
    internal void RecordClockTick(bool isBar, bool isPhrase)
    {
        double timeSec = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        _pendingTicks.Enqueue((timeSec, isBar, isPhrase));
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
            RecordSample(_nextSampleSec);
            _nextSampleSec += SampleIntervalSec;
        }

        var   ds     = args.DrawingSession;
        float width  = (float)sender.Size.Width;
        float height = (float)sender.Size.Height;

        ds.Clear(Color.FromArgb(0xFF, 0x03, 0x04, 0x05));

        // Decay Now-edge pulse
        _beatPulse = Math.Max(0f, _beatPulse - NowPulseBeatDecay);
        _barPulse  = Math.Max(0f, _barPulse  - NowPulseBarDecay);

        float terrainH = Math.Max(1f, height - StripH);

        if (_history.Count >= 2)
        {
            DrawBeatGrid(ds, width, terrainH, nowSec);
            DrawLayer(ds, sender, width, terrainH, nowSec, Layer.Overall);
            DrawLayer(ds, sender, width, terrainH, nowSec, Layer.Bass);
            DrawSignalStrip(ds, sender, width, terrainH, height, nowSec);
        }
    }

    // ── Sampling ──────────────────────────────────────────────────────

    private void RecordSample(double sampleSec)
    {
        var snap = _audioSampler?.Latest;
        bool silent = snap is null || snap.Quiet.IsSilent;

        float rawOverall = snap?.Energy.Overall ?? 0f;
        float rawBass    = (snap?.Energy.Bass ?? 0f) + (snap?.Energy.SubBass ?? 0f);

        // Normalize against rolling peak so the terrain fills the canvas at any volume level
        _overallPeak = Math.Max(_overallPeak * PeakDecay, rawOverall + 1e-6f);
        _bassPeak    = Math.Max(_bassPeak    * PeakDecay, rawBass    + 1e-6f);

        float overall = rawOverall / _overallPeak;
        float bass    = rawBass    / _bassPeak;

        // Signal strip: beat phase sweep (cyan)
        float triggerLevel = snap?.Rhythm.Beat.Phase ?? 0f;

        _history.Add(new TerrainSample(sampleSec, overall, bass, triggerLevel));

        // Drain clock ticks from the UI phrase timer
        while (_pendingTicks.TryDequeue(out var tick))
        {
            _beatPulse = 1f;
            if (tick.isBar) _barPulse = 1f;
            var kind = tick.isPhrase ? TriggerKind.PhraseBeat
                     : tick.isBar   ? TriggerKind.BarBeat
                                    : TriggerKind.Beat;
            _markers.Add(new TriggerMarker(tick.timeSec, kind));
        }


        PruneOlderThan(sampleSec, 60.0);
    }

    private void PruneOlderThan(double nowSec, double maxSec)
    {
        while (_history.Count  > 0 && nowSec - _history[0].Time  > maxSec) _history.RemoveAt(0);
        while (_markers.Count  > 0 && nowSec - _markers[0].Time  > maxSec) _markers.RemoveAt(0);
    }

    // ── Beat grid ─────────────────────────────────────────────────────

    private void DrawBeatGrid(CanvasDrawingSession ds, float width, float height, double nowSec)
    {
        foreach (var m in _markers)
        {
            if (m.Kind != TriggerKind.Beat && m.Kind != TriggerKind.BarBeat && m.Kind != TriggerKind.PhraseBeat)
                continue;
            float x = TimeToX(m.Time, nowSec, width);
            if (x < 0f || x > width) continue;
            float fade = x / width;

            (byte r, byte g, byte b, float alpha, float stroke) = m.Kind switch
            {
                TriggerKind.PhraseBeat => ((byte)0xFF, (byte)0xD4, (byte)0x4A, BarGridAlpha * 2.5f, 2f),
                TriggerKind.BarBeat   => ((byte)0xFF, (byte)0xFF, (byte)0xFF, BarGridAlpha * 1.5f, 1.5f),
                _                     => ((byte)0xFF, (byte)0xFF, (byte)0xFF, BeatGridAlpha,        1f),
            };
            ds.DrawLine(x, 0f, x, height,
                Color.FromArgb((byte)(255 * alpha * fade), r, g, b), stroke);
        }
    }

    // ── Layer terrain ─────────────────────────────────────────────────

    private enum Layer { Overall, Bass }

    private void DrawLayer(
        CanvasDrawingSession ds, ICanvasAnimatedControl sender,
        float width, float height, double nowSec, Layer layer)
    {
        float maxH  = layer == Layer.Bass ? BassMaxH  : OverallMaxH;
        byte  alpha = layer == Layer.Bass ? BassAlpha : OverallAlpha;

        var pts = new List<Vector2>();
        int n = _history.Count;
        for (int i = 0; i < n; i++)
        {
            float x = TimeToX(_history[i].Time, nowSec, width);
            if (x < -4f || x > width + 4f) continue;

            float sum = 0f;
            int   cnt = 0;
            for (int j = Math.Max(0, i - SmoothWindow / 2);
                     j <= Math.Min(n - 1, i + SmoothWindow / 2); j++)
            {
                sum += layer == Layer.Bass ? _history[j].Bass : _history[j].Overall;
                cnt++;
            }
            float raw = cnt > 0 ? sum / cnt : 0f;

            // Same mild sqrt compression as EnergyActivityControl
            float amp = Math.Min(1f, (float)Math.Sqrt(Math.Max(0f, raw)) * 0.90f);
            amp = Math.Max(0.008f, amp);
            float y = height - amp * maxH * height;
            pts.Add(new Vector2(x, y));
        }
        if (pts.Count < 2) return;

        using var path = new CanvasPathBuilder(sender);
        path.BeginFigure(pts[0].X, height);
        path.AddLine(pts[0].X, pts[0].Y);
        for (int i = 1; i < pts.Count; i++)
            path.AddLine(pts[i].X, pts[i].Y);
        path.AddLine(pts[^1].X, height);
        path.EndFigure(CanvasFigureLoop.Closed);
        using var geometry = CanvasGeometry.CreatePath(path);

        // Overall = violet (exact match to EnergyActivityControl), Bass = cyan
        (Color top, Color bottom) = layer switch
        {
            Layer.Bass => (Color.FromArgb(alpha,  0x00, 0xD4, 0xEE),
                           Color.FromArgb(alpha,  0x00, 0x88, 0xAA)),
            _          => (Color.FromArgb(0xA0, 0x9B, 0x2F, 0xD4),
                           Color.FromArgb(0xD0, 0x4A, 0x0A, 0x7A)),
        };

        // Gradient: bright at terrain top, fades to transparent at bottom — same as energy canvas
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
    }

    private float GetTerrainTop(float x, float width, double nowSec, float terrainH)
    {
        if (_history.Count == 0) return terrainH;
        double sampleTime = nowSec - (1f - x / width) * WindowSec;
        int idx = _history.Count - 1;
        for (int i = 0; i < _history.Count; i++)
        {
            if (_history[i].Time >= sampleTime) { idx = i; break; }
        }
        float raw = _history[idx].Overall;
        float amp = Math.Min(1f, (float)Math.Sqrt(Math.Max(0f, raw)) * 0.90f);
        amp = Math.Max(0.008f, amp);
        return terrainH - amp * OverallMaxH * terrainH;
    }

    // ── Signal strip ─────────────────────────────────────────────────

    private void DrawSignalStrip(
        CanvasDrawingSession ds, ICanvasAnimatedControl sender,
        float width, float terrainBottom, float canvasHeight,
        double nowSec)
    {
        float stripTop = terrainBottom + 1f;
        float stripH   = canvasHeight - stripTop;
        if (stripH < 2f) return;

        // Thin separator line
        ds.DrawLine(0f, stripTop, width, stripTop,
            Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 1f);

        // Fill each x column with a color derived from TriggerLevel at that time position
        float stepX = Math.Max(1f, width / _history.Count);
        for (int i = 0; i < _history.Count; i++)
        {
            float x     = TimeToX(_history[i].Time, nowSec, width);
            if (x < 0f || x > width) continue;

            float level = _history[i].TriggerLevel;
            if (level <= 0f) continue;

            byte  alpha = (byte)(Math.Min(1f, level) * 200f);
            Color col   = Color.FromArgb(alpha, 0x00, 0xD4, 0xEE); // cyan — beat phase
            ds.FillRectangle(x, stripTop + 2f, stepX, stripH - 2f, col);
        }

    }

    // ── Helpers ───────────────────────────────────────────────────────

    private static float TimeToX(double sampleSec, double nowSec, float width)
        => width - (float)((nowSec - sampleSec) / WindowSec) * width;

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    // ── Inner types ───────────────────────────────────────────────────

    private enum TriggerKind { Beat, BarBeat, PhraseBeat }

    // TriggerLevel: continuous signal level for the currently selected trigger type [0,1]
    private readonly record struct TerrainSample(
        double Time, float Overall, float Bass, float TriggerLevel);

    private readonly record struct TriggerMarker(double Time, TriggerKind Kind);
}
