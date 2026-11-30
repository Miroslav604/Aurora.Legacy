using Aurora.Rig;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Fixtures;

internal sealed partial class SpiderCard : FixtureCardBase
{
    protected override TextBlock FixtureNameElement => FixtureNameText;

    private const double TiltRange = 10.0; // max pixel travel per unit of [-1..1] tilt

    internal SpiderCard()
    {
        InitializeComponent();
    }

    protected override void OnFixtureSet(FixtureInstance fixture)
    {
        FixtureNameText.Text = fixture.Name;
    }

    public override void SetBodyRotation(double angleDegrees)
        => BodyRotateTransform.Angle = angleDegrees;

    public override void UpdateFrame(FixtureFrame frame)
    {
        if (frame.Payload is not SpiderPayload spider)
        {
            SetAllLenses(Windows.UI.Color.FromArgb(0, 0, 0, 0));
            LeftArmTranslate.X  = 0;
            RightArmTranslate.X = 0;
            return;
        }

        // TiltA/TiltB are [-1, 1] — map to pixel offset. Not spider.TiltA/B directly: those are
        // unset for a raw Channels override (CH1/CH2 live in RawChannels instead; see
        // SpiderRenderer). EmitterPreview.SpiderTiltA/B pick whichever source is meaningful.
        LeftArmTranslate.X  = EmitterPreview.SpiderTiltA(spider) * TiltRange;
        RightArmTranslate.X = EmitterPreview.SpiderTiltB(spider) * TiltRange;

        // One Dimmer for all eight lenses — the fixture has a single master (CH3). Not
        // frame.Dimmer directly — same reasoning as the tilt above; see SpiderDimmer.
        var d = EmitterPreview.SpiderDimmer(frame, spider);
        ApplyLens(LeftLens1,  EmitterPreview.SpiderLens(spider, spider.Lenses.A1, 0),  d);
        ApplyLens(LeftLens2,  EmitterPreview.SpiderLens(spider, spider.Lenses.A2, 4),  d);
        ApplyLens(LeftLens3,  EmitterPreview.SpiderLens(spider, spider.Lenses.A3, 8),  d);
        ApplyLens(LeftLens4,  EmitterPreview.SpiderLens(spider, spider.Lenses.A4, 12), d);
        ApplyLens(RightLens1, EmitterPreview.SpiderLens(spider, spider.Lenses.B1, 16), d);
        ApplyLens(RightLens2, EmitterPreview.SpiderLens(spider, spider.Lenses.B2, 20), d);
        ApplyLens(RightLens3, EmitterPreview.SpiderLens(spider, spider.Lenses.B3, 24), d);
        ApplyLens(RightLens4, EmitterPreview.SpiderLens(spider, spider.Lenses.B4, 28), d);
    }

    private static void ApplyLens(LensVisual visual, SpiderLensValue lens, float dimmer)
    {
        var (r, g, b) = EmitterPreview.ToDisplayRgb(lens);
        visual.LensColor = ToColor(r, g, b);
        visual.Dimmer    = dimmer;
    }

    private void SetAllLenses(Windows.UI.Color color)
    {
        LeftLens1.LensColor  = color; LeftLens2.LensColor  = color;
        LeftLens3.LensColor  = color; LeftLens4.LensColor  = color;
        RightLens1.LensColor = color; RightLens2.LensColor = color;
        RightLens3.LensColor = color; RightLens4.LensColor = color;
    }
}
