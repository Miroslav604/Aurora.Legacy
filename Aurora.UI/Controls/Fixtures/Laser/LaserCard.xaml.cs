using Aurora.Rig;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace Aurora.UI.Controls.Fixtures;

internal sealed partial class LaserCard : FixtureCardBase
{
    protected override TextBlock FixtureNameElement => FixtureNameText;

    private static readonly (int Start, int End, string? Asset)[] s_movieRanges =
    [
        (0,   30,  "ms-appx:///Assets/Fixtures/Laser/Dolphin.001.png"),
        (33,  47,  "ms-appx:///Assets/Fixtures/Laser/Ostrich.001.png"),
        (48,  55,  "ms-appx:///Assets/Fixtures/Laser/PoohButterfly.001.png"),
        (56,  56,  "ms-appx:///Assets/Fixtures/Laser/Butterfly.001.png"),
        (57,  57,  "ms-appx:///Assets/Fixtures/Laser/Flower.001.png"),
        (58,  73,  "ms-appx:///Assets/Fixtures/Laser/PearlDancer.001.png"),
        (74,  128, "ms-appx:///Assets/Fixtures/Laser/WingedHearts.001.png"),
        (129, 148, "ms-appx:///Assets/Fixtures/Laser/GirlDancing.001.png"),
        (149, 196, "ms-appx:///Assets/Fixtures/Laser/BellyDancer.001.png"),
        (197, 234, "ms-appx:///Assets/Fixtures/Laser/Breakdancer.001.png"),
    ];

    // Animated clips authored into the static geometry bank (CH3=240) — these have real frame
    // sequences, unlike the single-frame shapes DrawGeometryShape renders procedurally.
    private static readonly (int Start, int End, string? Asset)[] s_geoAnimRanges =
    [
        (80, 96,  "ms-appx:///Assets/Fixtures/Laser/CellDivision.001.png"),
        (97, 120, "ms-appx:///Assets/Fixtures/Laser/Tunnel.001.png"),
    ];

    private const int    SwatchCount    = 12;
    private const double SwatchActive   = 1.0;
    private const double SwatchInactive = 0.18;
    private const double LensSize       = 101.0;
    private const double LensCenter     = LensSize / 2.0;

    private string? _lastAsset;
    private int     _lastActiveIndex = -1;
    private int     _lastGeoShape    = -1;
    private byte    _lastGeoColor    = 255; // 255 = unset, forces first draw

    // Laser color for geometry rendering — derived from CH12.
    private static readonly Color[] s_fixedColors =
    [
        Colors.White,   // 0–7 native
        Colors.Red,     // 8–15
        Color.FromArgb(0xFF, 0xC8, 0xFF, 0x00), // lime 16–23
        Colors.Green,   // 24–31
        Colors.Cyan,    // 32–39
        Colors.Blue,    // 40–47
        Color.FromArgb(0xFF, 0xFF, 0x80, 0xFF), // pink 48–55
        Colors.White,   // 56–63
    ];

    internal LaserCard()
    {
        InitializeComponent();
        Loaded += (_, _) => InitSwatches();
    }

    protected override void OnFixtureSet(FixtureInstance fixture)
    {
        FixtureNameText.Text = fixture.Name;
    }

    private void InitSwatches()
    {
        AnimSwatches.ItemsSource = Enumerable.Repeat(SwatchInactive, SwatchCount).ToList();
    }

    public override void UpdateFrame(FixtureFrame frame)
    {
        if (frame.Payload is not LaserPayload laser || laser.Channels.Count < 34)
        {
            AnimationClip.Opacity   = 0;
            GeometryClip.Opacity    = 0;
            AnimSwatches.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            SetBankDots(false, false);
            SetColorDots(false, Colors.White);
            SetActiveSwatch(-1);
            return;
        }

        byte ch1  = laser.Channels[0];
        byte ch18 = laser.Channels[17];
        byte ch3  = laser.Channels[2];
        byte ch4  = laser.Channels[3];
        byte ch12 = laser.Channels[11];

        bool bankAActive = ch1 >= 1 && ch1 <= 254;
        bool bankBActive = ch18 > 0 && ch1 != 0;

        SetBankDots(bankAActive, bankBActive);

        if (!bankAActive)
        {
            AnimationClip.Opacity = 0;
            GeometryClip.Opacity  = 0;
            SetColorDots(false, Colors.White);
            SetActiveSwatch(-1);
            return;
        }

        // Derive display color from CH12.
        Color laserColor = ResolveColor(ch12);
        SetColorDots(true, laserColor);

        bool isMovie = ch3 <= 239;

        if (isMovie)
        {
            // Animation mode — show PNG and frame swatches.
            GeometryClip.Opacity       = 0;
            AnimSwatches.Visibility    = Microsoft.UI.Xaml.Visibility.Visible;

            int activeIndex = ResolveAnimIndex(ch4);
            string? asset   = activeIndex >= 0 ? s_movieRanges[activeIndex].Asset : null;

            if (asset != _lastAsset)
            {
                AnimationImage.Source = asset is not null ? new BitmapImage(new Uri(asset)) : null;
                _lastAsset = asset;
            }

            AnimationClip.Opacity = asset is not null ? 0.75 : 0;

            int swatchIndex = -1;
            if (activeIndex >= 0)
            {
                var (start, end, _) = s_movieRanges[activeIndex];
                int frameCount = Math.Max(end - start + 1, 1);
                int framePos   = Math.Clamp(ch4 - start, 0, frameCount - 1);
                swatchIndex = frameCount > 1
                    ? (int)Math.Round((double)framePos / (frameCount - 1) * (SwatchCount - 1))
                    : 0;
            }
            SetActiveSwatch(swatchIndex);
        }
        else
        {
            int geoAnimIndex = ResolveGeoAnimIndex(ch4);
            string? geoAnimAsset = geoAnimIndex >= 0 ? s_geoAnimRanges[geoAnimIndex].Asset : null;

            if (geoAnimAsset is not null)
            {
                // Animated geometry-bank clip (e.g. Cell Division) — show its illustration like a movie clip.
                GeometryClip.Opacity   = 0;
                AnimSwatches.Visibility = Microsoft.UI.Xaml.Visibility.Visible;

                if (geoAnimAsset != _lastAsset)
                {
                    AnimationImage.Source = new BitmapImage(new Uri(geoAnimAsset));
                    _lastAsset = geoAnimAsset;
                }
                AnimationClip.Opacity = 0.75;

                var (start, end, _) = s_geoAnimRanges[geoAnimIndex];
                int frameCount  = Math.Max(end - start + 1, 1);
                int framePos    = Math.Clamp(ch4 - start, 0, frameCount - 1);
                int swatchIndex = frameCount > 1
                    ? (int)Math.Round((double)framePos / (frameCount - 1) * (SwatchCount - 1))
                    : 0;
                SetActiveSwatch(swatchIndex);

                _lastGeoShape = -1; // force a redraw if we return to procedural geometry
            }
            else
            {
                // Geometry mode — draw shape, hide frame swatches.
                AnimationClip.Opacity      = 0;
                GeometryClip.Opacity       = 0.80;
                AnimSwatches.Visibility    = Microsoft.UI.Xaml.Visibility.Collapsed;
                SetActiveSwatch(-1);

                if (ch4 != _lastGeoShape || ch12 != _lastGeoColor)
                {
                    DrawGeometryShape(ch4, laserColor);
                    _lastGeoShape = ch4;
                    _lastGeoColor = ch12;
                }
            }
        }
    }

    // ── Color dots ────────────────────────────────────────────────────

    private void SetColorDots(bool active, Color color)
    {
        DotR.Opacity = active ? 0.90 : 0.25;
        DotG.Opacity = active ? 0.90 : 0.25;
        DotB.Opacity = active ? 0.90 : 0.25;

        if (!active) return;

        // Tint each dot toward its channel contribution in the active laser color.
        ((SolidColorBrush)DotR.Fill).Color = Color.FromArgb(0xFF, color.R, 0x20, 0x20);
        ((SolidColorBrush)DotG.Fill).Color = Color.FromArgb(0xFF, 0x20, color.G, 0x20);
        ((SolidColorBrush)DotB.Fill).Color = Color.FromArgb(0xFF, 0x20, 0x20, color.B);
    }

    private static Color ResolveColor(byte ch12)
    {
        if (ch12 >= 8 && ch12 < 64)
            return s_fixedColors[ch12 / 8];
        return Colors.Cyan; // default / cycling
    }

    // ── Geometry drawing ──────────────────────────────────────────────

    private enum GeoShapeType { Circle, Star, Square, Triangle, Diamond, Spiral, Line, Cross }

    // Maps CH4 values in the static geometry bank (CH3=240–255) to representative shape types.
    // Based on observed pattern catalog from Ehaho-L2600 behavioral spec.
    private static readonly Dictionary<byte, GeoShapeType> s_geoShapeMap = new()
    {
        [0]  = GeoShapeType.Circle, [2]  = GeoShapeType.Circle, [3]  = GeoShapeType.Circle,
        [4]  = GeoShapeType.Circle, [5]  = GeoShapeType.Circle, [6]  = GeoShapeType.Circle,
        [7]  = GeoShapeType.Circle, [10] = GeoShapeType.Circle, [11] = GeoShapeType.Circle,
        [13] = GeoShapeType.Circle, [18] = GeoShapeType.Circle, [25] = GeoShapeType.Circle,
        [1]  = GeoShapeType.Star,   [29] = GeoShapeType.Star,
        [30] = GeoShapeType.Square, [42] = GeoShapeType.Square, [121] = GeoShapeType.Square, [126] = GeoShapeType.Square,
        [123] = GeoShapeType.Triangle,
        [125] = GeoShapeType.Diamond,
        [21] = GeoShapeType.Spiral, [51] = GeoShapeType.Spiral,
        [8]  = GeoShapeType.Line,   [9]  = GeoShapeType.Line,   [19] = GeoShapeType.Line,
        [22] = GeoShapeType.Line,   [23] = GeoShapeType.Line,   [24] = GeoShapeType.Line,
        [26] = GeoShapeType.Line,   [31] = GeoShapeType.Line,   [34] = GeoShapeType.Line,
        [37] = GeoShapeType.Line,   [38] = GeoShapeType.Line,   [39] = GeoShapeType.Line,
        [43] = GeoShapeType.Line,   [45] = GeoShapeType.Line,
        [55] = GeoShapeType.Cross,  [72] = GeoShapeType.Cross,
    };

    private void DrawGeometryShape(byte ch4, Color color)
    {
        GeometryCanvas.Children.Clear();

        var stroke = new SolidColorBrush(color);
        const double thick = 1.5;

        var shape = s_geoShapeMap.TryGetValue(ch4, out var t) ? t : GeoShapeType.Circle;

        switch (shape)
        {
            case GeoShapeType.Circle:
                AddEllipse(stroke, thick, LensCenter - 30, LensCenter - 30, 60, 60);
                break;
            case GeoShapeType.Star:
                DrawStar(stroke, thick, 5);
                break;
            case GeoShapeType.Square:
                AddRect(stroke, thick, LensCenter - 28, LensCenter - 28, 56, 56);
                break;
            case GeoShapeType.Triangle:
                DrawTriangle(stroke, thick);
                break;
            case GeoShapeType.Diamond:
                DrawStar(stroke, thick, 4);
                break;
            case GeoShapeType.Spiral:
                DrawSpiral(stroke, thick);
                break;
            case GeoShapeType.Line:
                AddLine(stroke, thick, 10, LensCenter, 91, LensCenter);
                break;
            case GeoShapeType.Cross:
                AddLine(stroke, thick, 20, 20, 81, 81);
                AddLine(stroke, thick, 81, 20, 20, 81);
                break;
        }
    }

    private void AddEllipse(Brush stroke, double thick, double x, double y, double w, double h)
    {
        var el = new Ellipse
        {
            Width = w, Height = h,
            Stroke = stroke, StrokeThickness = thick,
            Fill = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),
        };
        Canvas.SetLeft(el, x); Canvas.SetTop(el, y);
        GeometryCanvas.Children.Add(el);
    }

    private void AddRect(Brush stroke, double thick, double x, double y, double w, double h)
    {
        var r = new Rectangle
        {
            Width = w, Height = h,
            Stroke = stroke, StrokeThickness = thick,
            Fill = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),
        };
        Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
        GeometryCanvas.Children.Add(r);
    }

    private void AddLine(Brush stroke, double thick, double x1, double y1, double x2, double y2)
    {
        GeometryCanvas.Children.Add(new Line
        {
            X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
            Stroke = stroke, StrokeThickness = thick,
            StrokeStartLineCap = Microsoft.UI.Xaml.Media.PenLineCap.Round,
            StrokeEndLineCap   = Microsoft.UI.Xaml.Media.PenLineCap.Round,
        });
    }

    private void DrawStar(Brush stroke, double thick, int points)
    {
        double outerR = 35, innerR = 15;
        var geom = new PathGeometry();
        var fig  = new PathFigure { IsClosed = true };
        for (int i = 0; i < points * 2; i++)
        {
            double angle = (Math.PI / points) * i - Math.PI / 2;
            double r     = i % 2 == 0 ? outerR : innerR;
            double x     = LensCenter + r * Math.Cos(angle);
            double y     = LensCenter + r * Math.Sin(angle);
            if (i == 0) fig.StartPoint = new Windows.Foundation.Point(x, y);
            else fig.Segments.Add(new LineSegment { Point = new Windows.Foundation.Point(x, y) });
        }
        geom.Figures.Add(fig);
        GeometryCanvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Path { Data = geom, Stroke = stroke, StrokeThickness = thick,
            Fill = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)) });
    }

    private void DrawTriangle(Brush stroke, double thick)
    {
        var geom = new PathGeometry();
        var fig  = new PathFigure { IsClosed = true, StartPoint = new Windows.Foundation.Point(LensCenter, 18) };
        fig.Segments.Add(new LineSegment { Point = new Windows.Foundation.Point(83, 83) });
        fig.Segments.Add(new LineSegment { Point = new Windows.Foundation.Point(18, 83) });
        geom.Figures.Add(fig);
        GeometryCanvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Path { Data = geom, Stroke = stroke, StrokeThickness = thick,
            Fill = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)) });
    }

    private void DrawSpiral(Brush stroke, double thick)
    {
        // Approximate spiral with an arc series.
        for (int i = 1; i <= 3; i++)
        {
            double r = i * 12;
            AddEllipse(stroke, thick * 0.8, LensCenter - r, LensCenter - r, r * 2, r * 2);
        }
    }

    // ── Bank dots ─────────────────────────────────────────────────────

    private void SetBankDots(bool bankA, bool bankB)
    {
        BankADot.Opacity = bankA ? 1.0 : 0.20;
        BankBDot.Opacity = bankB ? 1.0 : 0.20;
    }

    // ── Swatch ────────────────────────────────────────────────────────

    private void SetActiveSwatch(int index)
    {
        if (index == _lastActiveIndex) return;
        _lastActiveIndex = index;

        if (AnimSwatches.ItemsSource is not List<double> opacities) return;
        for (int i = 0; i < SwatchCount; i++)
            opacities[i] = i == index ? SwatchActive : SwatchInactive;
        AnimSwatches.ItemsSource = null;
        AnimSwatches.ItemsSource = opacities;
    }

    private static int ResolveAnimIndex(byte ch4)
    {
        for (int i = 0; i < s_movieRanges.Length; i++)
        {
            var (start, end, _) = s_movieRanges[i];
            if (ch4 >= start && ch4 <= end) return i;
        }
        return -1;
    }

    private static int ResolveGeoAnimIndex(byte ch4)
    {
        for (int i = 0; i < s_geoAnimRanges.Length; i++)
        {
            var (start, end, _) = s_geoAnimRanges[i];
            if (ch4 >= start && ch4 <= end) return i;
        }
        return -1;
    }
}
