using Aurora.Rig;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Aurora.UI.Controls.Fixtures;

/// <summary>
/// Stage card for the Betopper LW2418: the fixture photograph with eight lenses laid over its eight
/// apertures — one per independently controlled pixel. UV has no equivalent in the lens colour, so, as on the
/// wash cards, it is shown only as the violet "UV nn%" readout beside the name.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where the lenses go.</b> Aperture centres are measured on <c>PixelBar.png</c> itself (512 × 187,
/// with transparent margins — the opaque content is x 14–499, y 42–152) as the midpoints of each lit
/// aperture's bounding box, and kept as source-pixel coordinates in <see cref="ApertureCentresX"/>.
/// They are <i>not</i> a formula over the card: the apertures are 52.9 px apart in the photograph and
/// the first one starts 70.5 px in, not at the content edge. <see cref="PlaceLenses"/> maps them through
/// the same <c>Stretch="Uniform"</c> fit the <see cref="Image"/> uses, so the overlay follows the picture
/// whatever size the card is laid out at.
/// </para>
/// <para>
/// <b>Why each lens sits in a wrapper.</b> <see cref="LensVisual"/> draws an outer glow 1.35 × its
/// <see cref="LensVisual.LensSize"/> across and arranges it from the control's top-left, so a
/// <c>LensVisual</c> forced to exactly <c>LensSize</c> renders its lens off-centre by half the glow's
/// overhang. The wrapper is the glow's own size, so the lens circle lands on the wrapper's centre.
/// </para>
/// </remarks>
internal sealed partial class PixelBarCard : FixtureCardBase
{
    // PixelBar.png, measured (see class remarks).
    private const double SourceWidth    = 512;
    private const double SourceHeight   = 187;
    private const double ApertureCentreY = 78;      // all eight share one row
    private const double ApertureDiameter = 34;     // lit aperture bounding boxes are 34–35 px across

    /// <summary>Source-pixel x of each aperture centre, left to right (pixel 1 first).</summary>
    private static readonly double[] ApertureCentresX = [70.5, 123, 176, 229, 282, 335, 388, 441];

    private const double GlowRatio = 1.35;          // LensVisual's OuterGlow / LensSize


    private readonly LensVisual[] _lenses  = new LensVisual[PixelBarPayload.PixelCount];
    private readonly Grid[]       _wrappers = new Grid[PixelBarPayload.PixelCount];
    private readonly Microsoft.UI.Xaml.Shapes.Ellipse[] _caps = new Microsoft.UI.Xaml.Shapes.Ellipse[PixelBarPayload.PixelCount];

    protected override TextBlock FixtureNameElement => FixtureNameText;

    internal PixelBarCard()
    {
        InitializeComponent();
        BuildPixels();
        BarGrid.SizeChanged += (_, _) => PlaceLenses();
    }

    protected override void OnFixtureSet(FixtureInstance fixture)
    {
        FixtureNameText.Text = fixture.Name;
    }

    private void BuildPixels()
    {
        for (int i = 0; i < PixelBarPayload.PixelCount; i++)
        {
            // Dark cap under the lens, as on every other card: an unlit aperture reads as glass, not as the photo.
            var cap = new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Fill = new SolidColorBrush(Color.FromArgb(0xFF, 0x08, 0x0A, 0x0C)),
                Opacity = 0.75, IsHitTestVisible = false,
            };
            PixelCanvas.Children.Add(cap);
            _caps[i] = cap;

            var lens = new LensVisual
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center,
            };
            var wrapper = new Grid { IsHitTestVisible = false };
            wrapper.Children.Add(lens);
            PixelCanvas.Children.Add(wrapper);
            _lenses[i]   = lens;
            _wrappers[i] = wrapper;
        }
    }

    /// <summary>
    /// Maps the measured aperture centres through the image's own Uniform fit into the overlay's
    /// coordinates, and sizes each lens to the aperture it sits in. Re-run whenever the picture's
    /// area changes size.
    /// </summary>
    private void PlaceLenses()
    {
        double w = BarGrid.ActualWidth, h = BarGrid.ActualHeight;
        if (w <= 0 || h <= 0) return;

        double scale   = Math.Min(w / SourceWidth, h / SourceHeight);   // Stretch="Uniform"
        double originX = (w - SourceWidth  * scale) / 2;
        double originY = (h - SourceHeight * scale) / 2;

        double lensSize = ApertureDiameter * scale;
        double glow     = lensSize * GlowRatio;
        double cy       = originY + ApertureCentreY * scale;

        for (int i = 0; i < PixelBarPayload.PixelCount; i++)
        {
            double cx = originX + ApertureCentresX[i] * scale;

            _caps[i].Width = _caps[i].Height = lensSize;
            Canvas.SetLeft(_caps[i], cx - lensSize / 2);
            Canvas.SetTop(_caps[i],  cy - lensSize / 2);

            if (_lenses[i].LensSize != lensSize) _lenses[i].LensSize = lensSize;
            _wrappers[i].Width = _wrappers[i].Height = glow;
            Canvas.SetLeft(_wrappers[i], cx - glow / 2);
            Canvas.SetTop(_wrappers[i],  cy - glow / 2);

        }
    }

    public override void UpdateFrame(FixtureFrame frame)
    {
        if (frame.Payload is not PixelBarPayload bar)
        {
            for (int i = 0; i < _lenses.Length; i++)
            {
                _lenses[i].LensColor = Color.FromArgb(0, 0, 0, 0);
                _lenses[i].Strobe    = 0;
            }
            UvText.Visibility = Visibility.Collapsed;
            return;
        }

        // Not frame.Dimmer directly — a raw override carries CH1/CH2 inside the payload instead
        // (see EmitterPreview.PixelBarDimmer), so each is read from whichever source is meaningful.
        float dimmer = EmitterPreview.PixelBarDimmer(frame, bar);
        float strobe = EmitterPreview.PixelBarStrobe(frame, bar);

        for (int i = 0; i < _lenses.Length; i++)
        {
            var pixel = EmitterPreview.PixelBarPixelValue(bar, i);
            var (r, g, b) = EmitterPreview.ToDisplayRgb(pixel);

            _lenses[i].LensColor = ToColor(r, g, b);
            _lenses[i].Dimmer    = dimmer;
            _lenses[i].Strobe    = strobe;
        }

        // The same readout the wash cards carry: violet "UV nn%" beside the name while any zone has UV. The zones can
        // differ (a Manual per-zone override), so it shows one figure when they agree and "lo–hi" when they do not.
        var (uvMin, uvMax) = EmitterPreview.PixelBarUvRange(bar);
        if (uvMax > 0f)
        {
            int lo = (int)Math.Round(uvMin * 100), hi = (int)Math.Round(uvMax * 100);
            UvText.Text       = lo == hi ? $"UV {hi}%" : $"UV {lo}–{hi}%";
            UvText.Visibility = Visibility.Visible;
        }
        else
        {
            UvText.Visibility = Visibility.Collapsed;
        }
    }
}
