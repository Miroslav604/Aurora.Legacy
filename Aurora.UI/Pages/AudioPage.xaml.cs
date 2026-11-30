using Aurora.UI.Controls.Audio;
using Aurora.UI.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;
using Aurora.Audio;
using Aurora.UI.Services;

namespace Aurora.UI.Pages;

internal sealed partial class AudioPage : Microsoft.UI.Xaml.Controls.Page, IAuroraPage
{
    private const double TickHz = 20.0;

    private bool _loading;

    private readonly AudioUiSampler      _audioSampler;
    private readonly AuroraSessionService _session;
    private DispatcherQueueTimer?         _timer;

    // Rhythm state
    private float _barBoundaryFlash;
    private int   _lastBeatInBar;
    private float _sStability, _sPhase;

    // Chase fixture state
    private enum ChasePattern { Chase, Pairs, Alt, Mirror }
    private ChasePattern _chasePattern  = ChasePattern.Chase;
    private int          _chaseStepBeats = 1;        // 1 / 2 / 4
    private int          _chasePos       = 0;         // runner head [0..3]
    private double       _chaseAccumMs   = 0;
    private int          _transitionPhrases = 4;      // 1/2/4/8/16/32
    private int          _transitionPhrasesAccum = 0; // phrases elapsed since last transition
    private Color        _chaseColorPrimary;
    private Color        _chaseColorSecondary;
    private bool         _chaseColorsSwapped  = false;
    private int          _lastTransitionCheckPos = -1;

    // 32-dot phrase clock (8 bars × 4 beats)
    private const int PhraseBarCount  = 8;
    private const int BeatsPerBar     = 4;
    private const int PhraseDotCount  = PhraseBarCount * BeatsPerBar;  // 32
    private readonly Ellipse[] _phraseDots = new Ellipse[PhraseDotCount];
    private int    _phraseDotPos;
    private double _phraseDotAccumMs;
    private double _lastTickMs = -1;

    internal AudioPage(AudioUiSampler audioSampler, AuroraSessionService session)
    {
        _loading = true;
        _audioSampler = audioSampler;
        _session      = session;
        InitializeComponent();
        _loading = false;
    }

    /// <summary>
    /// Starts this page's 20 Hz tick and refreshes every chip from current state.
    /// </summary>
    /// <remarks>
    /// This page used to drive itself from <c>Loaded</c>/<c>Unloaded</c> instead, which is the one
    /// thing the shell's teardown cannot see: <c>Unloaded</c> does not fire when the window closes,
    /// so closing Aurora while on Audio left the tick running into a XAML core that was already gone.
    /// That is the same <c>COMException</c> the Vibes page produced — see
    /// <c>AuroraWindow.DeactivateCurrentPage</c>. The activate/deactivate pair is called by the shell
    /// on navigation *and* on close, so there is one lifecycle for all five pages.
    /// </remarks>
    public void OnPageActivated()
    {
        EnergyCanvas.Initialize(_audioSampler);
        TerrainLarge.Initialize(_audioSampler);
        BuildPhraseDots();
        StartTimer();
        ApplySourceChipState();
        ApplyPatternChipState();
        ApplyStepChipState();
        ApplyTransitionChipState();
        UpdateEnergyCanvasSettings();
        UpdateRangeBar();
    }

    public void OnPageDeactivated() => StopTimer();

    private void BuildPhraseDots()
    {
        BarClockDots.Children.Clear();
        for (int i = 0; i < PhraseDotCount; i++)
        {
            int bar  = i / BeatsPerBar;
            int beat = i % BeatsPerBar;

            var dot = new Ellipse { Width = 7, Height = 7 };
            _phraseDots[i] = dot;

            // Gap logic: no leading margin on the very first dot;
            // larger gap before each bar start, even larger at the phrase midpoint (bar 4).
            double left = beat == 0
                ? (bar == 0 ? 0 : bar == 4 ? 10 : 6)
                : 3;

            dot.Margin = new Microsoft.UI.Xaml.Thickness(left, 0, 0, 0);
            BarClockDots.Children.Add(dot);
        }
        SetPhraseDots(-1, false);
    }

    // ── Energy source ─────────────────────────────────────────────────

    private bool _sourceIsDelta = false;

    private void OnSourceChipClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        _sourceIsDelta = tag == "Delta";
        var source = _sourceIsDelta
            ? EnergyActivityControl.EnergySource.Delta
            : EnergyActivityControl.EnergySource.Overall;
        EnergyCanvas.SetSource(source);

        // Show/hide the appropriate slider pair
        OverallSliders.Visibility = _sourceIsDelta ? Visibility.Collapsed : Visibility.Visible;
        DeltaSliders.Visibility   = _sourceIsDelta ? Visibility.Visible   : Visibility.Collapsed;

        ApplySourceChipState();
        UpdateRangeBar();
        UpdateEnergyCanvasSettings();
    }

    private void ApplySourceChipState()
    {
        ApplyChip(ChipSourceOverall, !_sourceIsDelta);
        ApplyChip(ChipSourceBass,     _sourceIsDelta);
    }

    // ── Pattern / Step / Transition chip selectors ────────────────────

    private void OnPatternChipClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        _chasePattern = tag switch
        {
            "Pairs"  => ChasePattern.Pairs,
            "Alt"    => ChasePattern.Alt,
            "Mirror" => ChasePattern.Mirror,
            _        => ChasePattern.Chase,
        };
        ApplyPatternChipState();
    }

    private void ApplyPatternChipState()
    {
        ApplyChip(ChipPatChase,  _chasePattern == ChasePattern.Chase);
        ApplyChip(ChipPatPairs,  _chasePattern == ChasePattern.Pairs);
        ApplyChip(ChipPatAlt,    _chasePattern == ChasePattern.Alt);
        ApplyChip(ChipPatMirror, _chasePattern == ChasePattern.Mirror);
    }

    private void OnStepChipClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        _chaseStepBeats = tag switch { "2" => 2, "4" => 4, _ => 1 };
        ApplyStepChipState();
    }

    private void ApplyStepChipState()
    {
        ApplyChip(ChipStep1, _chaseStepBeats == 1);
        ApplyChip(ChipStep2, _chaseStepBeats == 2);
        ApplyChip(ChipStep4, _chaseStepBeats == 4);
    }

    private void OnTransitionChipClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        _transitionPhrases = tag switch
        {
            "2"  =>  2, "4"  =>  4, "8"  =>  8,
            "16" => 16, "32" => 32, _    =>  1,
        };
        ApplyTransitionChipState();
    }

    private void ApplyTransitionChipState()
    {
        ApplyChip(ChipTr1,  _transitionPhrases ==  1);
        ApplyChip(ChipTr2,  _transitionPhrases ==  2);
        ApplyChip(ChipTr4,  _transitionPhrases ==  4);
        ApplyChip(ChipTr8,  _transitionPhrases ==  8);
        ApplyChip(ChipTr16, _transitionPhrases == 16);
        ApplyChip(ChipTr32, _transitionPhrases == 32);
    }

    // ── Overall sliders ───────────────────────────────────────────────

    private void OnOverallSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        CentreVal.Text    = SliderCentre.Value.ToString("0.00");
        AmplitudeVal.Text = SliderAmplitude.Value.ToString("0.00");
        UpdateRangeBar();
        UpdateEnergyCanvasSettings();
    }

    // ── Delta sliders ─────────────────────────────────────────────────

    private void OnDeltaSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        FloorVal.Text  = SliderFloor.Value.ToString("0.00");
        FactorVal.Text = SliderFactor.Value.ToString("0.00");
        UpdateRangeBar();
        UpdateEnergyCanvasSettings();
    }

    private void OnRangeTrackSizeChanged(object sender, SizeChangedEventArgs e)
        => UpdateRangeBar();

    // ── Range bar + canvas settings ───────────────────────────────────

    private void UpdateEnergyCanvasSettings()
    {
        if (_sourceIsDelta)
        {
            EnergyCanvas.SetPulsationModel(
                (float)SliderFloor.Value,
                (float)SliderFactor.Value,
                centre: 0f, amplitude: 0f);
        }
        else
        {
            EnergyCanvas.SetPulsationModel(
                floor: 0f, factor: 0f,
                (float)SliderCentre.Value,
                (float)SliderAmplitude.Value);
        }
    }

    private void UpdateRangeBar()
    {
        double trackW = RangeTrack.ActualWidth;
        if (trackW <= 0) return;

        float lo, hi;
        if (_sourceIsDelta)
        {
            lo = (float)SliderFloor.Value;
            hi = Math.Min(1f, lo + (float)SliderFactor.Value);
        }
        else
        {
            float c = (float)SliderCentre.Value;
            float a = (float)SliderAmplitude.Value;
            lo = Math.Max(0f, c - a);
            hi = Math.Min(1f, c + a);
        }

        RangeHighlight.Margin = new Microsoft.UI.Xaml.Thickness(lo * trackW, 0, 0, 0);
        RangeHighlight.Width  = (hi - lo) * trackW;
        RangeHighlight.Background = new SolidColorBrush(_sourceIsDelta
            ? Color.FromArgb(0x50, 0xFF, 0xD4, 0x4A)
            : Color.FromArgb(0x50, 0x9B, 0x2F, 0xD4));

        RangeLabel.Text = $"Range: {lo:0.00} – {hi:0.00}";
    }


    private void ApplyChip(Button btn, bool active)
    {
        btn.Background  = new SolidColorBrush(active
            ? Color.FromArgb(0x28, 0x7B, 0x5E, 0xFF)
            : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        btn.BorderBrush = new SolidColorBrush(active
            ? Color.FromArgb(0xFF, 0x3A, 0x2E, 0x6E)
            : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        btn.Foreground  = Brush(active ? "AuroraBrush.Focus" : "AuroraBrush.TextMuted");
    }

    // ── Timer ─────────────────────────────────────────────────────────

    private void StartTimer()
    {
        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval    = TimeSpan.FromSeconds(1.0 / TickHz);
        _timer.IsRepeating = true;
        _timer.Tick        += (_, _) => Tick();
        _timer.Start();
    }

    private void StopTimer()
    {
        _timer?.Stop();
        _timer = null;
    }

    private void Tick()
    {
        var snap = _audioSampler.Latest;

        // ── Energy circle + range cursor ──────────────────────────────
        float lensLevel = EnergyCanvas.CurrentLensLevel;

        // Get vibe primary color — falls back to violet if not yet available
        var palette = _session.ShowService.GetCurrentPalette();
        var primary = palette.HasValue
            ? palette.Value.Palette.Primary
            : new Aurora.Rig.RgbColor { R = 0.61f, G = 0.18f, B = 0.83f };
        var secondary = palette.HasValue
            ? palette.Value.Palette.Secondary
            : new Aurora.Rig.RgbColor { R = 0.18f, G = 0.61f, B = 0.83f };

        var priColor = Color.FromArgb(0xFF,
            (byte)(primary.R * 255f), (byte)(primary.G * 255f), (byte)(primary.B * 255f));
        var secColor = Color.FromArgb(0xFF,
            (byte)(secondary.R * 255f), (byte)(secondary.G * 255f), (byte)(secondary.B * 255f));
        var priDark   = Color.FromArgb(0xFF,
            (byte)(primary.R * 140f), (byte)(primary.G * 140f), (byte)(primary.B * 140f));

        EnergyCircle.Opacity = Math.Min(1.0, lensLevel * 1.2);
        EnergyCanvas.SetVibePrimaryColor(priColor);

        // Assign a fresh brush each tick — mutating XAML-compiled gradient stops
        // has no visual effect in WinUI 3 due to brush sharing/freezing.
        EnergyCircle.Fill = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop { Offset = 0.0, Color = priColor },
                new GradientStop { Offset = 1.0, Color = priDark },
            }
        };

        // Bezel glow outer ring
        EnergyBezelGlow.Fill = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop { Offset = 0.50, Color = Color.FromArgb(0, priColor.R, priColor.G, priColor.B) },
                new GradientStop { Offset = 0.85, Color = Color.FromArgb((byte)(lensLevel * 100f), priColor.R, priColor.G, priColor.B) },
                new GradientStop { Offset = 1.00, Color = Color.FromArgb(0, priColor.R, priColor.G, priColor.B) },
            }
        };

        // Live cursor position in range bar
        double trackW = RangeTrack.ActualWidth;
        if (trackW > 0)
            RangeCursor.Margin = new Microsoft.UI.Xaml.Thickness(
                Math.Clamp(lensLevel * trackW - 1.5, 0, trackW - 3), 0, 0, 0);

        SetBar(EnergyLevelFill, EnergyLevelTrack, lensLevel);
        EnergyLevelValue.Text = snap is not null
            ? (_sourceIsDelta
                ? snap.Energy.EnergyDelta.ToString("+0.000;-0.000")
                : snap.Energy.Overall.ToString("0.000"))
            : "0.000";

        // Seed chase colors from palette if not yet set
        if (_chaseColorPrimary.A == 0) { _chaseColorPrimary = priColor; _chaseColorSecondary = secColor; }

        if (snap is null) { ApplyNoSignal(priColor); return; }
        ApplyRhythm(snap, priColor, secColor);
        ApplyChaseFixtures();
    }

    private void ApplyNoSignal(Color priColor)
    {
        BpmValue.Text               = "---";
        ReliabilityLabel.Text       = "NO SIGNAL";
        ReliabilityLabel.Foreground = Brush("AuroraBrush.TextMuted");
        SetBar(StabilityFill, StabilityTrack, 0f);
        SetBar(PhaseFill,     PhaseTrack,     0f);
        SetBeatDots(0, false);
        SetPhraseDots(-1, false);
        SetDot(BarBoundaryDot, false);
        TempoStateLabel.Text       = "UNLOCKED";
        TempoStateLabel.Foreground = Brush("AuroraBrush.TextMuted");
    }

    private void ApplyRhythm(AudioSnapshot snap, Color priColor, Color secColor)
    {
        var r = snap.Rhythm;
        var b = r.Beat;

        _sStability = Ema(_sStability, b.Stability, 0.15f);
        _sPhase     = Ema(_sPhase,     b.Phase,     0.15f);

        if (b.IsBarBoundary) _barBoundaryFlash = 1f;
        _barBoundaryFlash = Decay(_barBoundaryFlash, 0.06f);
        if (b.IsBeat && b.BeatInBar != _lastBeatInBar) _lastBeatInBar = b.BeatInBar;

        BpmValue.Text = r.Bpm.IsActive ? r.Bpm.Bpm.ToString("F1") : "---";

        (string label, string brushKey) = r.Reliability switch
        {
            RhythmReliability.Stable        => ("STABLE",         "AuroraBrush.Accent"),
            RhythmReliability.Approximate   => ("APPROXIMATE",    "AuroraBrush.Warning"),
            RhythmReliability.TransientOnly => ("TRANSIENT ONLY", "AuroraBrush.TextMuted"),
            _                               => ("NO SIGNAL",      "AuroraBrush.TextMuted"),
        };
        ReliabilityLabel.Text       = label;
        ReliabilityLabel.Foreground = Brush(brushKey);

        SetBar(StabilityFill, StabilityTrack, _sStability);
        SetBar(PhaseFill,     PhaseTrack,     _sPhase);
        SetBeatDots(b.BeatInBar, b.IsBeat);
        SetDot(BarBoundaryDot, _barBoundaryFlash > 0.1f);

        bool reliable = r.Reliability >= RhythmReliability.Approximate;

        bool hasPhrase = r.Bpm.IsActive && r.Bpm.Bpm > 0;
        if (hasPhrase)
        {
            double nowMs    = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            double beatMs   = 60000.0 / r.Bpm.Bpm;
            if (_lastTickMs < 0) _lastTickMs = nowMs;
            double elapsed  = nowMs - _lastTickMs;
            _lastTickMs     = nowMs;
            _phraseDotAccumMs += elapsed;
            while (_phraseDotAccumMs >= beatMs)
            {
                _phraseDotAccumMs -= beatMs;
                _phraseDotPos = (_phraseDotPos + 1) % PhraseDotCount;
                bool isBar    = _phraseDotPos % BeatsPerBar == 0;
                bool isPhrase = _phraseDotPos == 0;
                TerrainLarge.RecordClockTick(isBar, isPhrase);
            }

            // Soft phase correction: gently pull the free-running timer toward the audio PLL.
            // At gain 0.08 the error halves in ~8 ticks (~0.4 s) — smooth, not jittery.
            // Only applied when Detector A is active enough to trust its phase.
            if (reliable && b.Phase > 0f)
            {
                const double PhaseGain = 0.08;
                double ourPhase   = _phraseDotAccumMs / beatMs;
                double phaseError = b.Phase - ourPhase;
                if (phaseError >  0.5) phaseError -= 1.0;
                if (phaseError < -0.5) phaseError += 1.0;
                _phraseDotAccumMs += phaseError * beatMs * PhaseGain;
                while (_phraseDotAccumMs >= beatMs)
                {
                    _phraseDotAccumMs -= beatMs;
                    _phraseDotPos = (_phraseDotPos + 1) % PhraseDotCount;
                    bool isBar    = _phraseDotPos % BeatsPerBar == 0;
                    bool isPhrase = _phraseDotPos == 0;
                    TerrainLarge.RecordClockTick(isBar, isPhrase);
                }
                if (_phraseDotAccumMs < 0) _phraseDotAccumMs = 0;
            }

            SetPhraseDots(_phraseDotPos, true);

            // Chase step accumulator — advances runner every N beats
            double stepMs = beatMs * _chaseStepBeats;
            _chaseAccumMs += elapsed;
            while (_chaseAccumMs >= stepMs)
            {
                _chaseAccumMs -= stepMs;
                _chasePos = (_chasePos + 1) % 4;
            }

            // Transition: fire every N phrases (1 phrase = PhraseDotCount/2 dots = 16 beats)
            // Detect phrase boundary — dot crossing position 0 or 16 (the two phrase starts)
            int beatsPerPhrase = PhraseDotCount / 2;   // 16
            if (_phraseDotPos % beatsPerPhrase == 0 && _phraseDotPos != _lastTransitionCheckPos)
            {
                _lastTransitionCheckPos = _phraseDotPos;
                _transitionPhrasesAccum++;
                if (_transitionPhrasesAccum >= _transitionPhrases)
                {
                    _transitionPhrasesAccum = 0;
                    FireChaseTransition(priColor, secColor);
                }
            }
        }
        else
        {
            _lastTickMs       = -1;
            _phraseDotAccumMs = 0;
            SetPhraseDots(-1, false);
        }


        // Tempo state + bar/phrase clock
        (string tempoText, string tempoBrushKey) = r.Tempo switch
        {
            TempoState.Locked   => ("LOCKED",   "AuroraBrush.Accent"),
            TempoState.Locking  => ("LOCKING",  "AuroraBrush.Warning"),
            TempoState.Unstable => ("UNSTABLE", "AuroraBrush.Warning"),
            _                   => ("UNLOCKED", "AuroraBrush.TextMuted"),
        };
        TempoStateLabel.Text       = tempoText;
        TempoStateLabel.Foreground = Brush(tempoBrushKey);

    }

    private void FireChaseTransition(Color newPrimary, Color newSecondary)
    {
        // If the palette has changed meaningfully from what we stored, adopt the new colors.
        // Otherwise swap primary ↔ secondary so the room feels the change.
        bool paletteChanged = newPrimary.R != _chaseColorPrimary.R
                           || newPrimary.G != _chaseColorPrimary.G
                           || newPrimary.B != _chaseColorPrimary.B;
        if (paletteChanged)
        {
            _chaseColorPrimary   = newPrimary;
            _chaseColorSecondary = newSecondary;
            _chaseColorsSwapped  = false;
        }
        else
        {
            (_chaseColorPrimary, _chaseColorSecondary) = (_chaseColorSecondary, _chaseColorPrimary);
            _chaseColorsSwapped = !_chaseColorsSwapped;
        }
    }

    private void ApplyChaseFixtures()
    {
        // Build 4-element color assignment based on pattern + current runner position
        Color[] colors = new Color[4];
        Color pri  = _chaseColorPrimary;
        Color sec  = _chaseColorSecondary;
        Color dark = Color.FromArgb(0x18, pri.R, pri.G, pri.B);
        int   p    = _chasePos;

        switch (_chasePattern)
        {
            case ChasePattern.Chase:
                // Single runner: one lit at full, rest dark
                for (int i = 0; i < 4; i++)
                    colors[i] = i == p ? pri : dark;
                break;

            case ChasePattern.Pairs:
                // Two adjacent fixtures lit, alternating pair advances each step
                // Step 0: 0+1 lit; Step 1: 1+2; Step 2: 2+3; Step 3: 3+0
                for (int i = 0; i < 4; i++)
                    colors[i] = (i == p || i == (p + 1) % 4) ? pri : dark;
                break;

            case ChasePattern.Alt:
                // Even/odd alternation — primary on evens, secondary on odds, flips each step
                for (int i = 0; i < 4; i++)
                    colors[i] = ((i + p) % 2 == 0) ? pri : sec;
                break;

            case ChasePattern.Mirror:
                // Symmetric from center — positions 0+3 are a pair, 1+2 are a pair
                // Steps: pair A lit, pair B lit, both lit, both dark (cycle of 4)
                colors = p switch
                {
                    0 => [pri,  dark, dark, pri ],
                    1 => [dark, pri,  pri,  dark],
                    2 => [sec,  sec,  sec,  sec ],
                    _ => [dark, dark, dark, dark],
                };
                break;
        }

        SetChaseFixture(ChaseCircle0, ChaseGlow0, colors[0]);
        SetChaseFixture(ChaseCircle1, ChaseGlow1, colors[1]);
        SetChaseFixture(ChaseCircle2, ChaseGlow2, colors[2]);
        SetChaseFixture(ChaseCircle3, ChaseGlow3, colors[3]);
    }

    private void SetChaseFixture(Ellipse circle, Ellipse glow, Color color)
    {
        bool lit  = color.A > 0x20;
        byte alpha = color.A;

        circle.Fill = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop { Offset = 0.0, Color = color },
                new GradientStop { Offset = 1.0, Color = Color.FromArgb(alpha,
                    (byte)(color.R * 0.55f), (byte)(color.G * 0.55f), (byte)(color.B * 0.55f)) },
            }
        };
        glow.Fill = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop { Offset = 0.50, Color = Color.FromArgb(0, color.R, color.G, color.B) },
                new GradientStop { Offset = 0.85, Color = Color.FromArgb(lit ? (byte)(alpha / 3) : (byte)0, color.R, color.G, color.B) },
                new GradientStop { Offset = 1.00, Color = Color.FromArgb(0, color.R, color.G, color.B) },
            }
        };
    }

    // ── Helpers ───────────────────────────────────────────────────────

    private void SetPhraseDots(int position, bool hasSignal)
    {
        // position = 0..31 (current dot); -1 = no signal
        var accentBrush = Brush("AuroraBrush.Accent");
        var mutedBrush  = Brush("AuroraBrush.TextMuted");

        for (int i = 0; i < PhraseDotCount; i++)
        {
            bool isCurrent = hasSignal && i == position;
            bool isPast    = hasSignal && i < position;
            _phraseDots[i].Fill    = isCurrent ? accentBrush : mutedBrush;
            _phraseDots[i].Opacity = isCurrent ? 1.0 : isPast ? 0.30 : 0.10;
        }
    }

    private static void SetBar(Border fill, Border track, float value)
    {
        double w = track.ActualWidth;
        if (w <= 0) return;
        fill.Width = Math.Clamp(value, 0f, 1f) * w;
    }

    private void SetBeatDots(int beatInBar, bool active)
    {
        SetBeatDot(Beat1, beatInBar == 1, active);
        SetBeatDot(Beat2, beatInBar == 2, active);
        SetBeatDot(Beat3, beatInBar == 3, active);
        SetBeatDot(Beat4, beatInBar == 4, active);
    }

    private void SetBeatDot(Ellipse dot, bool isCurrent, bool active)
    {
        dot.Fill    = Brush(isCurrent && active ? "AuroraBrush.Accent" : "AuroraBrush.TextMuted");
        dot.Opacity = isCurrent && active ? 1.0 : isCurrent ? 0.45 : 0.18;
    }

    private void SetDot(Ellipse dot, bool lit)
    {
        dot.Fill    = Brush(lit ? "AuroraBrush.Accent" : "AuroraBrush.TextMuted");
        dot.Opacity = lit ? 1.0 : 0.18;
    }

    private SolidColorBrush Brush(string key)
    {
        if (Resources.TryGetValue(key, out var local) && local is SolidColorBrush lb) return lb;
        if (Application.Current.Resources.TryGetValue(key, out var app) && app is SolidColorBrush ab) return ab;
        return new SolidColorBrush(Color.FromArgb(0xFF, 0x60, 0x70, 0x80));
    }

    private static float Ema(float prev, float raw, float alpha) => prev + (raw - prev) * alpha;
    private static float Decay(float v, float rate) => Math.Max(0f, v - rate);
}
