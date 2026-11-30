using Aurora.Audio;
using Aurora.UI.Themes;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using System.Numerics;
using Windows.UI;

namespace Aurora.UI.Infrastructure.Rendering;

internal sealed class AudioPageRenderer : IRenderer
{
    // ── Thread-safe snapshot exchange ─────────────────────────────────
    private volatile AudioSnapshot? _snapshot;

    public void Publish(object frame)
    {
        if (frame is AudioSnapshot snap) _snapshot = snap;
    }

    // ── GPU resources — created once, disposed on Unload ─────────────
    private CanvasSolidColorBrush? _brWhite;
    private CanvasSolidColorBrush? _brMuted;
    private CanvasSolidColorBrush? _brOrange;
    private CanvasSolidColorBrush? _brCyan;
    private CanvasSolidColorBrush? _brViolet;
    private CanvasSolidColorBrush? _brThreshold;
    private CanvasSolidColorBrush? _brBeat;
    private CanvasSolidColorBrush? _brBar;
    private CanvasSolidColorBrush? _brFill;
    private CanvasTextFormat?      _labelFmt;

    public void CreateResources(CanvasAnimatedControl sender, CanvasCreateResourcesEventArgs args)
    {
        var d = sender.Device;
        _brWhite     = new CanvasSolidColorBrush(d, Color.FromArgb(0xE0, 0xD8, 0xDD, 0xE6));
        _brMuted     = new CanvasSolidColorBrush(d, Color.FromArgb(0x60, 0xD8, 0xDD, 0xE6));
        _brOrange    = new CanvasSolidColorBrush(d, Color.FromArgb(0xFF, 0xD4, 0x60, 0x20));
        _brCyan      = new CanvasSolidColorBrush(d, AuroraTheme.GetColor("AuroraBrush.Accent"));
        _brViolet    = new CanvasSolidColorBrush(d, Color.FromArgb(0xA0, 0x9B, 0x2F, 0xD4));
        _brThreshold = new CanvasSolidColorBrush(d, Color.FromArgb(0xC0, 0xFF, 0xFF, 0x60));
        _brBeat      = new CanvasSolidColorBrush(d, AuroraTheme.GetColor("AuroraBrush.Accent", 0x00));
        _brBar       = new CanvasSolidColorBrush(d, Color.FromArgb(0x00, 0xFF, 0xD4, 0x40));
        _brFill      = new CanvasSolidColorBrush(d, Colors.Transparent);
        _labelFmt    = new CanvasTextFormat { FontSize = 9, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    }

    public void Unload()
    {
        _brWhite?.Dispose();  _brMuted?.Dispose();
        _brOrange?.Dispose(); _brCyan?.Dispose();
        _brViolet?.Dispose(); _brThreshold?.Dispose();
        _brBeat?.Dispose();   _brBar?.Dispose();
        _brFill?.Dispose();   _labelFmt?.Dispose();
    }

    // ── Operator controls — written on UI thread, read on render thread ──
    internal enum SignalSelection { SubBass, Bass, Overall, Transient }

    private volatile int   _selectedSignal = (int)SignalSelection.Bass;
    private volatile float _threshold      = 0.08f;

    internal void          SetSelectedSignal(SignalSelection s) => _selectedSignal = (int)s;
    internal void          SetThreshold(float t)                => _threshold = Math.Clamp(t, 0f, 1f);
    internal SignalSelection SelectedSignal                     => (SignalSelection)_selectedSignal;
    internal float           Threshold                          => _threshold;

    // ── Animation state — updated in Update() at 60 Hz ───────────────
    private const int   BandCount  = 64;
    private const int   HistoryLen = 160; // ~8 sec at 20 Hz publish rate
    private const float BeatDecay  = 0.08f;
    private const float BarDecay   = 0.04f;
    private const float CrossDecay = 0.12f;

    private readonly float[]    _specSmooth    = new float[BandCount];
    private readonly float[]    _histBass      = new float[HistoryLen];
    private readonly float[]    _histOverall   = new float[HistoryLen];
    private readonly float[]    _histSubBass   = new float[HistoryLen];
    private readonly float[]    _histTransient = new float[HistoryLen];
    private readonly Vector2[]  _linePts       = new Vector2[HistoryLen]; // reused each draw call
    private int   _histIdx;
    private float _beatFlash;
    private float _barFlash;
    private float _crossFlash;
    private bool  _prevAbove;
    private float _phase;
    private float _bpm;
    private bool  _bpmActive;

    // Written on render thread, read on UI thread — volatile for safe single-value exchange.
    private volatile float _selectedSignalValueRaw;
    internal float SelectedSignalValue => _selectedSignalValueRaw;

    private long _lastFrameId = -1;

    public void Update(CanvasAnimatedControl sender, CanvasAnimatedUpdateEventArgs args)
    {
        _beatFlash  = Math.Max(0f, _beatFlash  - BeatDecay);
        _barFlash   = Math.Max(0f, _barFlash   - BarDecay);
        _crossFlash = Math.Max(0f, _crossFlash - CrossDecay);

        var snap = _snapshot;
        if (snap is null || snap.FrameId == _lastFrameId) return;
        _lastFrameId = snap.FrameId;

        // Spectrum — power-curve + frequency-dependent gain to compensate for HF rolloff
        var spectrum = snap.Energy.Spectrum;
        for (int i = 0; i < BandCount; i++)
        {
            double gain = 3.0 + (i / 63.0) * 7.0;
            _specSmooth[i] = (float)Math.Min(1.0, Math.Pow(Math.Max(0.0, spectrum[i]), 0.45) * gain);
        }

        // Signal histories — raw values; power curve applied at draw time
        _histBass     [_histIdx] = snap.Energy.Bass;
        _histOverall  [_histIdx] = snap.Energy.Overall;
        _histSubBass  [_histIdx] = snap.Energy.SubBass;
        _histTransient[_histIdx] = snap.Energy.Transient.Strength;
        _histIdx = (_histIdx + 1) % HistoryLen;

        var b = snap.Rhythm.Beat;
        if (b.IsBeat)        _beatFlash = 1f;
        if (b.IsBarBoundary) _barFlash  = 1f;

        _phase     = b.Phase;
        _bpm       = snap.Rhythm.Bpm.Bpm;
        _bpmActive = snap.Rhythm.Bpm.IsActive;

        float sigVal = (SignalSelection)_selectedSignal switch
        {
            SignalSelection.SubBass   => snap.Energy.SubBass,
            SignalSelection.Overall   => snap.Energy.Overall,
            SignalSelection.Transient => snap.Energy.Transient.Strength,
            _                         => snap.Energy.Bass,
        };
        _selectedSignalValueRaw = sigVal;

        // Rising-edge crossing detection — fires _crossFlash on upward threshold crossing
        bool nowAbove = sigVal >= _threshold;
        if (nowAbove && !_prevAbove) _crossFlash = 1f;
        _prevAbove = nowAbove;
    }

    public void Draw(CanvasAnimatedControl sender, CanvasAnimatedDrawEventArgs args)
    {
        if (_brWhite is null) return;

        var   ds = args.DrawingSession;
        float w  = (float)sender.Size.Width;
        float h  = (float)sender.Size.Height;

        ds.Clear(Colors.Transparent);

        // Vertical layout: 30% spectrum / 45% signal chart / 25% rhythm
        const float divH   = 1f;
        const float pad    = 12f;
        const float labelH = 20f;
        float specH   = (h - divH * 2) * 0.30f;
        float sigH    = (h - divH * 2) * 0.45f;
        float rhythmH = (h - divH * 2) * 0.25f;

        float y0 = 0f;
        float y1 = y0 + specH + divH;
        float y2 = y1 + sigH  + divH;

        DrawSpectrum(ds, pad, y0, w - pad * 2, specH, labelH);
        DrawDivider (ds, 0,   y0 + specH, w, divH);
        DrawSignal  (ds, pad, y1, w - pad * 2, sigH, labelH);
        DrawDivider (ds, 0,   y1 + sigH,  w, divH);
        DrawRhythm  (ds, pad, y2, w - pad * 2, rhythmH, labelH);
    }

    // ── Spectrum ──────────────────────────────────────────────────────

    private void DrawSpectrum(CanvasDrawingSession ds, float x, float y, float w, float h, float labelH)
    {
        ds.DrawText("SPECTRUM", x, y + 4, _brMuted!, _labelFmt!);

        float chartY = y + labelH;
        float chartH = h - labelH;
        if (chartH <= 0) return;

        float gap  = 1f;
        float barW = Math.Max(1f, (w - gap * (BandCount - 1)) / BandCount);

        for (int i = 0; i < BandCount; i++)
        {
            float barH = Math.Max(1f, _specSmooth[i] * chartH);
            float barX = x + i * (barW + gap);

            _brFill!.Color = i < 10 ? Color.FromArgb(0xFF, 0x9B, 0x2F, 0xD4)  // sub-bass: violet
                           : i < 22 ? Color.FromArgb(0xFF, 0xD4, 0x60, 0x20)  // bass: orange
                           : i < 40 ? Color.FromArgb(0xFF, 0x40, 0x88, 0xCC)  // mid: blue
                           :          Color.FromArgb(0xFF, 0x20, 0xCC, 0xCC); // high: cyan
            ds.FillRectangle(barX, chartY + chartH - barH, barW, barH, _brFill!);
        }
    }

    // ── Signal line chart ─────────────────────────────────────────────

    private void DrawSignal(CanvasDrawingSession ds, float x, float y, float w, float h, float labelH)
    {
        ds.DrawText("SIGNAL", x, y + 4, _brMuted!, _labelFmt!);

        float chartY = y + labelH;
        float chartH = h - labelH;
        if (chartH <= 0) return;

        var sel = (SignalSelection)_selectedSignal;

        // Inactive lines drawn first (dim), active line drawn last (on top, bright)
        DrawHistoryLine(ds, _histSubBass,   sel == SignalSelection.SubBass,   x, chartY, w, chartH, _brViolet!);
        DrawHistoryLine(ds, _histBass,      sel == SignalSelection.Bass,      x, chartY, w, chartH, _brOrange!);
        DrawHistoryLine(ds, _histOverall,   sel == SignalSelection.Overall,   x, chartY, w, chartH, _brCyan!);
        DrawHistoryLine(ds, _histTransient, sel == SignalSelection.Transient, x, chartY, w, chartH, _brWhite!);

        // Threshold line — brightens and thickens on upward crossing
        float threshY = chartY + chartH - ScaleSignal(_threshold) * chartH;
        byte  crossA  = (byte)(0x60 + _crossFlash * 0x9F);
        _brThreshold!.Color = Color.FromArgb(crossA, 0xFF, 0xFF, 0x60);
        ds.DrawLine(x, threshY, x + w, threshY, _brThreshold!, _crossFlash > 0.1f ? 2f : 1f);
    }

    private void DrawHistoryLine(CanvasDrawingSession ds, float[] history, bool active,
        float x, float y, float w, float h, CanvasSolidColorBrush brush)
    {
        byte  alpha     = active ? (byte)0xC0 : (byte)0x40;
        float thickness = active ? 2.5f : 1f;
        float stepX     = w / HistoryLen;

        var origColor = brush.Color;
        brush.Color = Color.FromArgb(alpha, origColor.R, origColor.G, origColor.B);

        for (int i = 0; i < HistoryLen; i++)
        {
            int   idx = (_histIdx + i) % HistoryLen;
            float val = ScaleSignal(history[idx]);
            _linePts[i] = new Vector2(x + i * stepX, y + h - val * h);
        }

        for (int i = 0; i < HistoryLen - 1; i++)
            ds.DrawLine(_linePts[i], _linePts[i + 1], brush, thickness);

        brush.Color = origColor;
    }

    // Power curve that maps raw energy values [0..1] to display height [0..1].
    // Exponent 0.35 compresses dynamic range so quiet signals are visible.
    private static float ScaleSignal(float v)
        => (float)Math.Min(1.0, Math.Pow(Math.Max(0.0, v), 0.35) * 1.5);

    // ── Rhythm ────────────────────────────────────────────────────────

    private void DrawRhythm(CanvasDrawingSession ds, float x, float y, float w, float h, float labelH)
    {
        ds.DrawText("RHYTHM", x, y + 4, _brMuted!, _labelFmt!);

        float chartY = y + labelH;
        float chartH = h - labelH;
        if (chartH <= 0) return;

        float cy = chartY + chartH * 0.5f;
        float cx = x + w * 0.5f;

        // Bar boundary ring (gold) — large, behind beat ring
        if (_barFlash > 0)
        {
            _brBar!.Color = Color.FromArgb((byte)(_barFlash * 200), 0xFF, 0xD4, 0x40);
            ds.DrawEllipse(cx, cy, 36f, 36f, _brBar!, 3f);
        }

        // Beat flash ring (cyan)
        if (_beatFlash > 0)
        {
            _brBeat!.Color = AuroraTheme.GetColor("AuroraBrush.Accent", (byte)(_beatFlash * 220));
            ds.DrawEllipse(cx, cy, 22f, 22f, _brBeat!, 2f);
        }

        // Phase orb — sweeps left → right within beat interval
        ds.FillEllipse(x + _phase * w, cy, 5f, 5f, _brCyan!);

        if (_bpmActive)
            ds.DrawText($"{_bpm:F0} BPM", cx + 44f, cy - 8f, _brMuted!, _labelFmt!);
    }

    // ── Divider ───────────────────────────────────────────────────────

    private void DrawDivider(CanvasDrawingSession ds, float x, float y, float w, float h)
    {
        _brFill!.Color = Color.FromArgb(0x40, 0xD8, 0xDD, 0xE6);
        ds.FillRectangle(x, y, w, h, _brFill!);
    }
}
