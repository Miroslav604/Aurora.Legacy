using System.Runtime.InteropServices.WindowsRuntime;
using Aurora.Show;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// Procedurally rendered hue donut. Shows the current palette's three color positions
/// as markers on the ring, with a center triangle pointing at Primary.
/// Future primary hue positions (+1..+N looks) are shown as arrowheads outside the ring.
/// Non-interactive — display only.
/// </summary>
public sealed partial class HueWheelControl : UserControl
{
    private const int    Size         = 200;
    private const double Center       = Size / 2.0;
    private const double OuterRadius  = 95.0;
    private const double InnerRadius  = 62.0;
    private const double MarkerRadius = (OuterRadius + InnerRadius) / 2.0;  // 78.5 — ring centerline
    private const double ArrowRadius  = OuterRadius + 12.0;                 // outside the ring

    private WriteableBitmap? _wheelBitmap;

    // ── Dependency properties ────────────────────────────────────────────────

    public static readonly DependencyProperty PrimaryHueProperty =
        DependencyProperty.Register(nameof(PrimaryHue), typeof(float), typeof(HueWheelControl),
            new PropertyMetadata(0f, OnHueChanged));
    public float PrimaryHue { get => (float)GetValue(PrimaryHueProperty); set => SetValue(PrimaryHueProperty, value); }

    public static readonly DependencyProperty SecondaryHueProperty =
        DependencyProperty.Register(nameof(SecondaryHue), typeof(float), typeof(HueWheelControl),
            new PropertyMetadata(0f, OnHueChanged));
    public float SecondaryHue { get => (float)GetValue(SecondaryHueProperty); set => SetValue(SecondaryHueProperty, value); }

    public static readonly DependencyProperty AccentHueProperty =
        DependencyProperty.Register(nameof(AccentHue), typeof(float), typeof(HueWheelControl),
            new PropertyMetadata(0f, OnHueChanged));
    public float AccentHue { get => (float)GetValue(AccentHueProperty); set => SetValue(AccentHueProperty, value); }

    public static readonly DependencyProperty PrimaryColorProperty =
        DependencyProperty.Register(nameof(PrimaryColor), typeof(Color), typeof(HueWheelControl),
            new PropertyMetadata(Colors.Red, OnColorChanged));
    public Color PrimaryColor { get => (Color)GetValue(PrimaryColorProperty); set => SetValue(PrimaryColorProperty, value); }

    public static readonly DependencyProperty SecondaryColorProperty =
        DependencyProperty.Register(nameof(SecondaryColor), typeof(Color), typeof(HueWheelControl),
            new PropertyMetadata(Colors.Green, OnColorChanged));
    public Color SecondaryColor { get => (Color)GetValue(SecondaryColorProperty); set => SetValue(SecondaryColorProperty, value); }

    public static readonly DependencyProperty AccentColorProperty =
        DependencyProperty.Register(nameof(AccentColor), typeof(Color), typeof(HueWheelControl),
            new PropertyMetadata(Colors.Blue, OnColorChanged));
    public Color AccentColor { get => (Color)GetValue(AccentColorProperty); set => SetValue(AccentColorProperty, value); }

    public static readonly DependencyProperty SaturationProperty =
        DependencyProperty.Register(nameof(Saturation), typeof(float), typeof(HueWheelControl),
            new PropertyMetadata(1f, OnRenderChanged));
    public float Saturation { get => (float)GetValue(SaturationProperty); set => SetValue(SaturationProperty, value); }

    // There is deliberately no Brightness property. The wheel is a diagram, not a reading: the
    // ring is the gamut the palette is plotted against and the markers say where in it the
    // palette sits. Dimming the dial face does not make it more truthful about the rig, it just
    // makes the needle unreadable — at the 0.10 Brightness the catalog used to author, it went
    // very nearly black. (The catalog baseline now sits at 0.85, so no shipped profile drives it
    // that low, but Studio's slider still reaches 0.) What the room will look like is answered by
    // the swatches, the fixture previews, and the Brightness slider's own percentage.
    //
    // Saturation stays, because it changes *which* colours the palette can contain. That is a
    // property of the gamut, so it belongs on the dial face.

    // Future primary positions: list of (hue, color, opacity) tuples
    private IReadOnlyList<(float Hue, Color Color, float Opacity)> _futurePositions = [];

    // ── Handlers ────────────────────────────────────────────────────────────

    private static void OnHueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not HueWheelControl c) return;
        c.UpdateMarkerPositions();
        if (e.Property == PrimaryHueProperty) c.UpdatePrimaryIndicator();
    }

    private static void OnColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is HueWheelControl c) c.UpdateMarkerColors();
    }

    private static void OnRenderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is HueWheelControl c) c.RenderWheel();
    }

    // ── Public API ───────────────────────────────────────────────────────────

    public HueWheelControl()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            RenderWheel();
            UpdateMarkerPositions();
            UpdateMarkerColors();
            UpdatePrimaryIndicator();
        };
    }

    /// <summary>
    /// Sets the future primary hue positions shown as arrowheads outside the ring.
    /// Pass palettes for +1..+N looks. First entry = +1, last = most distant.
    /// </summary>
    public void SetFuturePositions(IReadOnlyList<ColorPalette> futurePalettes)
    {
        _futurePositions = futurePalettes
            .Select((p, i) =>
            {
                float opacity = 1f - (i / (float)futurePalettes.Count) * 0.7f; // 1.0 → 0.3
                return (p.PrimaryHue, ToDiagramColor(p.Primary), opacity);
            })
            .ToList();
        DrawFutureArrows();
    }

    // ── Rendering ────────────────────────────────────────────────────────────

    private void RenderWheel()
    {
        _wheelBitmap ??= new WriteableBitmap(Size, Size);
        WheelImage.Source = _wheelBitmap;

        using var stream = _wheelBitmap.PixelBuffer.AsStream();
        var pixels = new byte[Size * Size * 4];

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                double dx = x - Center;
                double dy = y - Center;
                double dist = Math.Sqrt(dx * dx + dy * dy);

                if (dist < InnerRadius || dist > OuterRadius)
                {
                    // Transparent — inside hole or outside ring
                    pixels[(y * Size + x) * 4 + 3] = 0;
                    continue;
                }

                double hue = (Math.Atan2(dy, dx) * 180.0 / Math.PI + 360.0) % 360.0;
                var c = HsvToWindowsColor(hue, Saturation, 1f);

                // Soft anti-alias fade at inner/outer edges
                double edgeFade = Math.Min(
                    Math.Min(dist - InnerRadius, OuterRadius - dist) / 2.0, 1.0);
                byte alpha = (byte)(255 * edgeFade);

                int idx = (y * Size + x) * 4;
                pixels[idx + 0] = c.B;
                pixels[idx + 1] = c.G;
                pixels[idx + 2] = c.R;
                pixels[idx + 3] = alpha;
            }
        }

        stream.Write(pixels, 0, pixels.Length);
        _wheelBitmap.Invalidate();
    }

    private void UpdateMarkerPositions()
    {
        PositionMarker(PrimaryMarker,   PrimaryHue,   18.0);
        PositionMarker(SecondaryMarker, SecondaryHue, 14.0);
        PositionMarker(AccentMarker,    AccentHue,    12.0);
    }

    private static void PositionMarker(FrameworkElement marker, float hue, double size)
    {
        double rad = hue * Math.PI / 180.0;
        double x   = Center + MarkerRadius * Math.Cos(rad) - size / 2.0;
        double y   = Center + MarkerRadius * Math.Sin(rad) - size / 2.0;
        Canvas.SetLeft(marker, x);
        Canvas.SetTop(marker,  y);
    }

    private void UpdateMarkerColors()
    {
        PrimaryMarkerBrush.Color   = PrimaryColor;
        SecondaryMarkerBrush.Color = SecondaryColor;
        AccentMarkerBrush.Color    = AccentColor;
    }

    private void UpdatePrimaryIndicator()
    {
        // Triangle points up by default; +90° aligns 0°=right, the hue then rotates it further.
        PrimaryIndicatorRotation.Angle = PrimaryHue + 90.0;
    }

    private void DrawFutureArrows()
    {
        FutureCanvas.Children.Clear();
        if (_futurePositions.Count == 0) return;

        foreach (var (hue, color, opacity) in _futurePositions)
        {
            double rad = hue * Math.PI / 180.0;
            double cx  = Center + ArrowRadius * Math.Cos(rad);
            double cy  = Center + ArrowRadius * Math.Sin(rad);

            // Small filled triangle pointing inward (toward center)
            var tri = new Polygon
            {
                Points = new Microsoft.UI.Xaml.Media.PointCollection
                {
                    new Windows.Foundation.Point( 0, -5),
                    new Windows.Foundation.Point(-4,  3),
                    new Windows.Foundation.Point( 4,  3),
                },
                Fill    = new Microsoft.UI.Xaml.Media.SolidColorBrush(color),
                Opacity = opacity,
            };

            // Rotate so the tip points inward (toward center)
            tri.RenderTransform = new Microsoft.UI.Xaml.Media.RotateTransform
            {
                Angle   = hue + 90.0,  // same convention as primary indicator
                CenterX = 0,
                CenterY = 0,
            };

            Canvas.SetLeft(tri, cx);
            Canvas.SetTop(tri,  cy);
            FutureCanvas.Children.Add(tri);
        }
    }

    // ── Color math ───────────────────────────────────────────────────────────

    private static Color HsvToWindowsColor(double h, float s, float v)
    {
        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        double m = v - c;
        double r, g, b;
        if      (h < 60)  { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else              { r = c; g = 0; b = x; }
        return Color.FromArgb(255,
            (byte)Math.Round((r + m) * 255),
            (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }

    /// <summary>Exact conversion — the palette value as it stands, Brightness included.</summary>
    internal static Color RgbToWindowsColor(Aurora.Rig.RgbColor c) =>
        Color.FromArgb(255,
            (byte)Math.Round(Math.Clamp(c.R, 0f, 1f) * 255),
            (byte)Math.Round(Math.Clamp(c.G, 0f, 1f) * 255),
            (byte)Math.Round(Math.Clamp(c.B, 0f, 1f) * 255));

    /// <summary>
    /// A palette colour reduced to hue and saturation alone, for anything drawn on the wheel.
    /// </summary>
    /// <remarks>
    /// <c>ColorEngine</c> bakes Brightness into the RGB magnitude, so a palette colour arrives
    /// pre-dimmed. Dividing by the peak component removes exactly that and nothing else — all
    /// three components scale together, so hue and saturation survive untouched. Markers and
    /// future arrows are positions on a diagram; how bright the room will be is not their
    /// question, and encoding it here only made them hard to locate.
    /// </remarks>
    internal static Color ToDiagramColor(Aurora.Rig.RgbColor c)
    {
        float peak = Math.Max(c.R, Math.Max(c.G, c.B));
        return peak <= 0f
            ? Color.FromArgb(255, 0, 0, 0)
            : RgbToWindowsColor(new Aurora.Rig.RgbColor(c.R / peak, c.G / peak, c.B / peak));
    }
}
