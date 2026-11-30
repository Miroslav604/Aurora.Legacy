using Aurora.UI.Controls.Rig;

namespace Aurora.UI.Tests;

/// <summary>
/// <see cref="EmitterPreview"/>'s PixelBar helpers: the six-emitter display mix, and that a raw
/// 50-byte Channels override previews from its own bytes rather than from the (empty) semantic fields.
/// </summary>
public sealed class PixelBarPreviewTests
{
    private static byte[] Raw(Action<byte[]> edit)
    {
        var raw = new byte[50];
        edit(raw);
        return raw;
    }

    // ── Display mix ────────────────────────────────────────────────────────

    [Fact]
    public void ToDisplayRgb_WhiteAddsEquallyToEveryPrimary()
    {
        var (r, g, b) = EmitterPreview.ToDisplayRgb(new PixelBarPixel(0.1f, 0.2f, 0.3f, 0.4f, 0f, 0f));
        r.Should().BeApproximately(0.5f, 1e-6f);
        g.Should().BeApproximately(0.6f, 1e-6f);
        b.Should().BeApproximately(0.7f, 1e-6f);
    }

    [Fact]
    public void ToDisplayRgb_AmberUsesTheWashWeights_AndNeverTouchesBlue()
    {
        var (r, g, b) = EmitterPreview.ToDisplayRgb(new PixelBarPixel(0f, 0f, 0f, 0f, 1f, 0f));
        r.Should().BeApproximately(0.60f, 1e-6f);
        g.Should().BeApproximately(0.40f, 1e-6f);
        b.Should().Be(0f);
    }

    [Fact]
    public void ToDisplayRgb_UvHasNoDisplayEquivalent()
    {
        EmitterPreview.ToDisplayRgb(new PixelBarPixel(0f, 0f, 0f, 0f, 0f, 1f)).Should().Be((0f, 0f, 0f));
    }

    [Fact]
    public void RendererOutput_PreviewsBackToTheColourThatWasAsked()
    {
        // White's and Amber's contribution are subtracted by the decomposition and added back here,
        // so a pale colour previews as itself (Amber is an estimate; this colour has none).
        var asked = new RgbColor(0.8f, 0.8f, 0.8f);
        var (r, g, b) = EmitterPreview.ToDisplayRgb(ColorMath.DecomposeToRgbwa(asked));
        (r, g, b).Should().Be((0.8f, 0.8f, 0.8f));
    }

    // ── Raw Channels override ──────────────────────────────────────────────

    [Fact]
    public void PixelBarPixelValue_Semantic_ReturnsThePayloadEntry()
    {
        var bar = new PixelBarPayload { Pixels = Enumerable.Range(0, 8).Select(i => new PixelBarPixel(i / 10f, 0, 0, 0, 0, 0)).ToArray() };
        EmitterPreview.PixelBarPixelValue(bar, 3).R.Should().BeApproximately(0.3f, 1e-6f);
    }

    [Fact]
    public void PixelBarPixelValue_Raw_DecodesTheSixByteBlock()
    {
        var raw = Raw(r => { for (int i = 0; i < 6; i++) r[2 + 6 * 2 + i] = (byte)(10 * (i + 1)); });   // pixel 3 = CH15–20
        var px = EmitterPreview.PixelBarPixelValue(new PixelBarPayload { RawChannels = raw }, 2);

        px.R.Should().BeApproximately(10 / 255f, 1e-6f);
        px.UV.Should().BeApproximately(60 / 255f, 1e-6f);
        EmitterPreview.PixelBarPixelValue(new PixelBarPayload { RawChannels = raw }, 0).Should().Be(default(PixelBarPixel));
    }

    [Fact]
    public void Dimmer_Raw_ReadsCh1_NotTheZeroedFrameDimmer()
    {
        var bar   = new PixelBarPayload { RawChannels = Raw(r => r[0] = 255) };
        var frame = new FixtureFrame { Dimmer = 0f, Payload = bar };   // a raw override always renders Dimmer 0

        EmitterPreview.PixelBarDimmer(frame, bar).Should().Be(1f);
    }

    [Fact]
    public void Dimmer_Semantic_ReadsTheFrame()
    {
        var bar = new PixelBarPayload();
        EmitterPreview.PixelBarDimmer(new FixtureFrame { Dimmer = 0.4f, Payload = bar }, bar).Should().Be(0.4f);
    }

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(4, 0f)]      // the undocumented gap reads as off
    [InlineData(5, 0f)]
    [InlineData(255, 1f)]
    public void Strobe_Raw_DecodesCh2(byte ch2, float expected)
    {
        var bar = new PixelBarPayload { RawChannels = Raw(r => r[1] = ch2) };
        EmitterPreview.PixelBarStrobe(new FixtureFrame { Payload = bar }, bar).Should().BeApproximately(expected, 1e-6f);
    }

    [Fact]
    public void ExpectedRawChannelCount_PixelBarIs50()
    {
        BeamEditor.ExpectedRawChannelCount(FixtureProfileStore.PixelBarProfileId).Should().Be(50);
    }

    [Fact]
    public void ChannelsEditor_SupportsThePixelBarProfile()
    {
        ChannelsEditor.IsProfileSupported(FixtureProfileStore.PixelBarProfileId).Should().BeTrue();
    }
}
