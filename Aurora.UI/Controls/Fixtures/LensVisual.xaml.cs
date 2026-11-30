using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI;

namespace Aurora.UI.Controls.Fixtures;

public sealed partial class LensVisual : UserControl
{
    public static readonly DependencyProperty LensSizeProperty =
        DependencyProperty.Register(nameof(LensSize), typeof(double), typeof(LensVisual),
            new PropertyMetadata(38.0, (d, _) => ((LensVisual)d).ApplySizing()));

    public static readonly DependencyProperty LensColorProperty =
        DependencyProperty.Register(nameof(LensColor), typeof(Color), typeof(LensVisual),
            new PropertyMetadata(Color.FromArgb(0, 0, 0, 0), (d, _) => ((LensVisual)d).UpdateLensColor()));

    public static readonly DependencyProperty DimmerProperty =
        DependencyProperty.Register(nameof(Dimmer), typeof(double), typeof(LensVisual),
            new PropertyMetadata(1.0, (d, _) => ((LensVisual)d).UpdateLensColor()));

    public double LensSize
    {
        get => (double)GetValue(LensSizeProperty);
        set => SetValue(LensSizeProperty, value);
    }

    /// <summary>
    /// The lens colour. Alpha is ignored — use <see cref="Dimmer"/> for output level.
    /// </summary>
    public Color LensColor
    {
        get => (Color)GetValue(LensColorProperty);
        set => SetValue(LensColorProperty, value);
    }

    /// <summary>
    /// The fixture's master level, 0..1. Separate from <see cref="LensColor"/> because it is
    /// separate on the hardware: the mapper writes it to its own DMX channel and the fixture
    /// dims itself, while the colour bytes go out untouched.
    /// </summary>
    public double Dimmer
    {
        get => (double)GetValue(DimmerProperty);
        set => SetValue(DimmerProperty, value);
    }

    public static readonly DependencyProperty StrobeProperty =
        DependencyProperty.Register(nameof(Strobe), typeof(double), typeof(LensVisual),
            new PropertyMetadata(0.0, (d, _) => ((LensVisual)d).UpdateStrobe()));

    /// <summary>
    /// [0..1] — the fixture's Strobe channel value (speed), never a colour or a dimmer level.
    /// Drives a looping flash on the whole lens rather than folding into <see cref="UpdateLensColor"/>'s
    /// own opacity math, so it composites on top of whatever Dimmer/LensColor already produced —
    /// the same reason Dimmer is its own property rather than baked into LensColor's alpha.
    /// </summary>
    public double Strobe
    {
        get => (double)GetValue(StrobeProperty);
        set => SetValue(StrobeProperty, value);
    }

    // Star-burst ray rectangles — built once in ApplySizing, clipped to lens circle.
    private readonly List<Microsoft.UI.Xaml.Shapes.Rectangle> _rays = new();
    private Microsoft.UI.Xaml.Controls.Border? _rayClipContainer;

    public LensVisual()
    {
        InitializeComponent();
        Loaded += (_, _) => { ApplySizing(); UpdateLensColor(); };
    }

    private void ApplySizing()
    {
        var s = LensSize;
        var d = GetDimensions(s);

        RootContainer.Width  = d.OuterGlow;
        RootContainer.Height = d.OuterGlow;

        OuterGlow.Width  = d.OuterGlow;  OuterGlow.Height  = d.OuterGlow;
        CenterGlow.Width = d.CenterGlow; CenterGlow.Height = d.CenterGlow;
        CenterLens.Width = s;            CenterLens.Height = s;
        CenterHotspot.Width = d.Hotspot; CenterHotspot.Height = d.Hotspot;

        BuildRays(s);
    }

    private void BuildRays(double lensSize)
    {
        // Remove old clip container and rays.
        if (_rayClipContainer is not null)
            RootContainer.Children.Remove(_rayClipContainer);
        _rayClipContainer = null;
        _rays.Clear();

        // Clip container at half the lens diameter — rays stay within central bright zone only.
        double clipSize = lensSize * 0.5;
        var clipContainer = new Microsoft.UI.Xaml.Controls.Grid
        {
            Width               = clipSize,
            Height              = clipSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment   = VerticalAlignment.Center,
            IsHitTestVisible    = false,
        };

        // Rays slightly longer than clip so gradient fades to transparent before the clip boundary.
        double rayLength = clipSize * 1.5;
        double rayWidth  = lensSize * 0.03;

        for (int i = 0; i < 4; i++)
        {
            var ray = new Microsoft.UI.Xaml.Shapes.Rectangle
            {
                Width               = rayWidth,
                Height              = rayLength,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center,
                Opacity             = 0,
                IsHitTestVisible    = false,
                RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5),
                RenderTransform       = new RotateTransform { Angle = i * 45.0 },
            };
            ray.Fill = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0.5, 0),
                EndPoint   = new Windows.Foundation.Point(0.5, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(0,  255, 255, 255), Offset = 0.0  },
                    new GradientStop { Color = Color.FromArgb(80, 255, 255, 255), Offset = 0.35 },
                    new GradientStop { Color = Color.FromArgb(80, 255, 255, 255), Offset = 0.65 },
                    new GradientStop { Color = Color.FromArgb(0,  255, 255, 255), Offset = 0.85 },
                }
            };
            clipContainer.Children.Add(ray);
            _rays.Add(ray);
        }

        _rayClipContainer = new Microsoft.UI.Xaml.Controls.Border
        {
            Width               = clipSize,
            Height              = clipSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment   = VerticalAlignment.Center,
            IsHitTestVisible    = false,
            CornerRadius        = new CornerRadius(clipSize / 2),
            Child               = clipContainer,
        };
        RootContainer.Children.Add(_rayClipContainer);
    }

    private static (double OuterGlow, double CenterGlow, double Hotspot) GetDimensions(double s) => s switch
    {
        80 => (108, 86, 24),
        64 => (86,  69, 18),
        38 => (52,  42, 12),
        _  => (s * 1.35, s * 1.075, s * 0.30)
    };

    /// <remarks>
    /// Everything visible here is driven by one scalar, <c>drive</c> — how hard the emitter is
    /// actually being run. It has two inputs because the hardware has two: <c>ColorEngine</c> bakes
    /// HSV Value into the RGB magnitude, and Dimmer rides its own DMX channel. Both reach the
    /// fixture, so both belong in the preview, multiplied once.
    ///
    /// Previously Dimmer arrived as the colour's alpha, which meant it attenuated the three inner
    /// layers a second time through their brushes (quadratic falloff) and the outer glow not at
    /// all, since those gradient stops carry literal alphas. The halo therefore outlived the core
    /// as a fixture dimmed — backwards from a real lens, where the hot centre is the last thing to
    /// go.
    /// </remarks>
    private void UpdateLensColor()
    {
        if (OuterGlowCenterStop == null) return;

        // Alpha is deliberately discarded: Dimmer is its own property, and any alpha surviving
        // into the brushes below would silently attenuate a second time.
        var color = LensColor;
        var peak  = Math.Max(color.R, Math.Max(color.G, color.B));

        var drive   = peak / 255.0 * Math.Clamp(Dimmer, 0.0, 1.0);
        var opacity = EmitterPreview.ToDisplayLevel(drive);

        // Normalise to full chroma so `drive` is the only thing carrying intensity. ColorEngine
        // bakes HSV Value into the RGB magnitude; leaving it there *and* driving opacity from it
        // attenuates twice, which is what made the bottom of the range vanish — Brightness 0.1
        // gave a near-black colour composited at 0.35, so 0.035 on screen instead of the 0.35 a
        // fixture at a tenth of its output looks like. Dividing by the peak preserves hue and
        // saturation exactly, since all three components scale together.
        color = peak > 0
            ? Color.FromArgb(255, Renormalise(color.R, peak), Renormalise(color.G, peak), Renormalise(color.B, peak))
            : Color.FromArgb(255, 0, 0, 0);

        // Emission layers scale with perceived output.
        OuterGlow.Opacity     = opacity * 0.85;
        CenterGlow.Opacity    = opacity * 0.90;
        CenterLens.Opacity    = opacity;
        CenterHotspot.Opacity = opacity * 0.85;

        var glow = BlendColors(color, Lighten(color, 0.18), 0.65);
        OuterGlowCenterStop.Color = Color.FromArgb(0,   color.R, color.G, color.B);
        OuterGlowMidStop.Color    = Color.FromArgb(165, glow.R,  glow.G,  glow.B);
        OuterGlowOuterStop.Color  = Color.FromArgb(92,  glow.R,  glow.G,  glow.B);

        var cg = Lighten(color, 0.18);
        CenterGlowCenterStop.Color = cg;
        CenterGlowMidStop.Color    = Darken(cg, 0.6);
        CenterGlowEdgeStop.Color   = Darken(cg, 0.3);

        // CenterLens: core lightens toward white at high drive, stays saturated at low drive.
        var coreWhiteness = drive * drive; // quadratic so it only kicks in near full output
        var core = Lighten(color, coreWhiteness * 0.90);
        CenterLens.Fill = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop { Color = core,               Offset = 0.0  },
                new GradientStop { Color = color,              Offset = 0.35 },
                new GradientStop { Color = Darken(color, 0.6), Offset = 0.75 },
                new GradientStop { Color = Darken(color, 0.3), Offset = 1.00 },
            }
        };

        var hs = Lighten(color, 0.85);
        HotspotCenterStop.Color = hs;
        HotspotMidStop.Color    = Darken(hs, 0.6);
        HotspotEdgeStop.Color   = Darken(hs, 0.3);

        // Star-burst rays — tinted with lens color, whitening at high drive. Left linear rather
        // than gamma-corrected: this is bloom, and bloom should be scarce until a lens is driven
        // hard, so it fades out faster than the lens body it sits on.
        var rayCenterColor = Color.FromArgb(80, core.R, core.G, core.B);
        double rayOpacity  = drive * 0.20;
        foreach (var r in _rays)
        {
            r.Opacity = rayOpacity;
            if (r.Fill is LinearGradientBrush lgb && lgb.GradientStops.Count == 4)
            {
                lgb.GradientStops[1].Color = rayCenterColor;
                lgb.GradientStops[2].Color = rayCenterColor;
            }
        }
    }

    private Storyboard? _strobeStoryboard;

    // GUESSED, not measured — Specs.Reference/Fixtures/Betopper-LPC1218-Extraction.md §4 only documents CH8
    // as "stroboscopic, slow to fast" with no Hz numbers of its own. Retune these once the real
    // Wash has been watched at a few Speed values; nothing else about this animation depends on
    // the exact numbers, only on Strobe being [0..1].
    private const double MinFlashHz        = 2.0;
    private const double MaxFlashHz        = 14.0;
    private const double FlashFloorOpacity = 0.08;

    // Fraction of one cycle the lens stays at full bright before dropping to the floor. Discrete,
    // not linear, key frames on purpose — a real strobe reads as a sharp pulse, not a smooth pulse
    // fading up and down like the mirror ball's sparkle drift (Stage.xaml.cs) does.
    private const double FlashPulseWidth = 0.12;

    /// <summary>
    /// Starts, retunes, or stops a looping opacity flash on <see cref="RootContainer"/> — the same
    /// "independent Storyboard, not the ~30 Hz poll tick" mechanism <c>Stage.xaml.cs</c> already
    /// uses for the mirror ball's sparkle drift, chosen for the same reason: a real composition
    /// animation reads as genuinely fast and smooth, where redrawing only on RigFrame updates would
    /// alias at higher speeds.
    /// </summary>
    private void UpdateStrobe()
    {
        _strobeStoryboard?.Stop();
        _strobeStoryboard = null;

        double speed = Math.Clamp(Strobe, 0.0, 1.0);
        if (speed <= 0.0)
        {
            RootContainer.Opacity = 1.0;
            return;
        }

        double hz     = MinFlashHz + speed * (MaxFlashHz - MinFlashHz);
        double period = 1.0 / hz;

        var flash = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        flash.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.Zero, Value = 1.0 });
        flash.KeyFrames.Add(new DiscreteDoubleKeyFrame
        {
            KeyTime = TimeSpan.FromSeconds(period * FlashPulseWidth),
            Value   = FlashFloorOpacity,
        });
        // Holds the floor until the cycle's own end, so RepeatBehavior.Forever loops back to a
        // fresh bright flash exactly every `period` rather than drifting.
        flash.KeyFrames.Add(new DiscreteDoubleKeyFrame
        {
            KeyTime = TimeSpan.FromSeconds(period),
            Value   = FlashFloorOpacity,
        });

        Storyboard.SetTarget(flash, RootContainer);
        Storyboard.SetTargetProperty(flash, "Opacity");

        _strobeStoryboard = new Storyboard();
        _strobeStoryboard.Children.Add(flash);
        _strobeStoryboard.Begin();
    }

    /// <summary>Scales one component so the colour's brightest component becomes 255.</summary>
    private static byte Renormalise(byte component, byte peak) =>
        (byte)Math.Clamp((int)Math.Round(component * 255.0 / peak), 0, 255);

    private static Color Darken(Color c, double f) =>
        Color.FromArgb(c.A, (byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    private static Color Lighten(Color c, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte L(byte v) => (byte)Math.Clamp((int)Math.Round(v + (255 - v) * t), 0, 255);
        return Color.FromArgb(c.A, L(c.R), L(c.G), L(c.B));
    }

    private static Color BlendColors(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte Lerp(byte x, byte y) => (byte)Math.Clamp((int)Math.Round(x + (y - x) * t), 0, 255);
        return Color.FromArgb(255, Lerp(a.R, b.R), Lerp(a.G, b.G), Lerp(a.B, b.B));
    }
}
