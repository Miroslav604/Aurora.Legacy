using Aurora.Rig;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Fixtures;

internal sealed partial class WashCard : FixtureCardBase
{
    protected override TextBlock FixtureNameElement => FixtureNameText;

    internal WashCard()
    {
        InitializeComponent();
    }

    protected override void OnFixtureSet(FixtureInstance fixture)
    {
        FixtureNameText.Text = fixture.Name;
    }

    public override void UpdateFrame(FixtureFrame frame)
    {
        if (frame.Payload is not WashPayload wash)
        {
            Lens.LensColor  = Windows.UI.Color.FromArgb(0, 0, 0, 0);
            Lens.Strobe     = 0;
            UvText.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            return;
        }

        var (r, g, b) = EmitterPreview.ToDisplayRgb(wash);
        float uv      = EmitterPreview.WashUv(wash);

        Lens.LensColor = ToColor(r, g, b);
        // Not frame.Dimmer directly — that is always 0 for a raw Channels override (CH1 lives in
        // the payload's RawChannels instead; see WashRenderer). WashDimmer picks whichever of the
        // two is actually meaningful for this payload.
        Lens.Dimmer    = EmitterPreview.WashDimmer(frame, wash);
        Lens.Strobe    = frame.Strobe;

        // UV has no display equivalent in the lens colour (see EmitterPreview.ToDisplayRgb), so
        // it gets its own readout rather than being folded into a preview it doesn't mix with.
        if (uv > 0f)
        {
            UvText.Text       = $"UV {(int)Math.Round(uv * 100)}%";
            UvText.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
        }
        else
        {
            UvText.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        }
    }
}
