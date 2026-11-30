using Aurora.Rig;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Fixtures;

internal sealed partial class SpotCard : FixtureCardBase
{
    protected override TextBlock FixtureNameElement => FixtureNameText;

    internal SpotCard()
    {
        InitializeComponent();
    }

    protected override void OnFixtureSet(FixtureInstance fixture)
    {
        FixtureNameText.Text = fixture.Name;
    }

    public override void UpdateFrame(FixtureFrame frame)
    {
        if (frame.Payload is not SpotPayload spot)
        {
            Lens.LensColor = Windows.UI.Color.FromArgb(0, 0, 0, 0);
            return;
        }

        var (r, g, b) = EmitterPreview.ToDisplayRgb(spot);

        Lens.LensColor = ToColor(r, g, b);
        // Not frame.Dimmer directly — that is always 0 for a raw Channels override (CH5 lives in
        // the payload's RawChannels instead; see SpotRenderer). SpotDimmer picks whichever of the
        // two is actually meaningful for this payload.
        Lens.Dimmer    = EmitterPreview.SpotDimmer(frame, spot);
    }
}
