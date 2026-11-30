namespace Aurora.Rig.Tests;

// Rendered through RigService like every other renderer test (renderers are internal).
public class PixelBarRendererTests
{
    private static readonly RigService _service = RigService.CreateDefault();
    private static readonly FixtureInstance _bar = _service.CurrentRig.Fixtures.First(f => f.Name == "Pixel Bar");

    private FixtureFrame GetFrame(FixtureIntent intent) => _service.Render(new RigIntent
    {
        Sequence = 1, ProducedAt = DateTimeOffset.UtcNow,
        Fixtures = new Dictionary<Guid, FixtureIntent> { [_bar.Id] = intent },
    }).FixtureFrames.First(f => f.FixtureId == _bar.Id);

    private PixelBarPayload Payload(FixtureIntent intent) => (PixelBarPayload)GetFrame(intent).Payload!;

    private static FixtureIntent Lit(RgbColor color) => new() { IsActive = true, Dimmer = 1f, Color = color };

    // — Profile and rig —

    [Fact]
    public void DefaultRig_PatchesThePixelBarAt300_Through349()
    {
        _bar.StartAddress.Should().Be(300);
        _bar.ProfileId.Should().Be(FixtureProfileStore.PixelBarProfileId);
        new FixtureProfileStore().GetProfile(_bar.ProfileId).ChannelCount.Should().Be(50);
        (_bar.StartAddress + 50 - 1).Should().Be(349);
    }

    [Fact]
    public void Profile_HasMasterStrobeThenEightPixelsOfSix()
    {
        var channels = new FixtureProfileStore().GetProfile(FixtureProfileStore.PixelBarProfileId).Channels;

        channels.Should().HaveCount(50);
        channels.Select(c => c.Offset).Should().Equal(Enumerable.Range(0, 50));
        channels[0].Role.Should().Be(FixtureChannelRole.MasterDimmer);
        channels[1].Role.Should().Be(FixtureChannelRole.Strobe);

        var roles = new[] { FixtureChannelRole.Red, FixtureChannelRole.Green, FixtureChannelRole.Blue,
                            FixtureChannelRole.White, FixtureChannelRole.Amber, FixtureChannelRole.UV };
        for (int pixel = 0; pixel < 8; pixel++)
            channels.Skip(2 + pixel * 6).Take(6).Select(c => c.Role).Should().Equal(roles, $"pixel {pixel + 1}");
    }

    // — Core pipeline —

    [Fact]
    public void Inactive_ReturnsDark()
    {
        var ff = GetFrame(new FixtureIntent { IsActive = false });
        ff.Dimmer.Should().Be(0f);
        ff.Payload.Should().BeNull();
    }

    [Fact]
    public void Active_ProducesEightPixels()
    {
        GetFrame(Lit(RgbColor.White)).Payload.Should().BeOfType<PixelBarPayload>();
        Payload(Lit(RgbColor.White)).Pixels.Should().HaveCount(8);
    }

    [Fact]
    public void DimmerAndStrobe_AreGlobalAndClamped()
    {
        var ff = GetFrame(new FixtureIntent { IsActive = true, Dimmer = 2f, Strobe = -1f, Color = RgbColor.White });
        ff.Dimmer.Should().Be(1f);
        ff.Strobe.Should().Be(0f);

        GetFrame(new FixtureIntent { IsActive = true, Dimmer = 0.4f, Strobe = 0.7f, Color = RgbColor.White })
            .Should().Match<FixtureFrame>(f => f.Dimmer == 0.4f && f.Strobe == 0.7f);
    }

    // — Colour: a continuous RGBWA mix, not one emitter per pixel —

    [Fact]
    public void NoSegmentColors_ExpandsColorToEveryPixel()
    {
        var pixels = Payload(Lit(new RgbColor(1f, 0f, 0f))).Pixels;
        pixels.Distinct().Should().HaveCount(1);
        pixels[0].R.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void SegmentColors_DriveEachPixelIndependently()
    {
        RgbColor[] colors = [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), RgbColor.Black, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), RgbColor.Black];
        var pixels = Payload(Lit(RgbColor.White) with { SegmentColors = colors }).Pixels;

        pixels[0].R.Should().BeGreaterThan(0f); pixels[0].G.Should().Be(0f);
        pixels[1].G.Should().BeGreaterThan(0f); pixels[1].R.Should().Be(0f);
        pixels[2].B.Should().BeGreaterThan(0f);
        pixels[3].Should().Be(default(PixelBarPixel));
    }

    [Fact]
    public void SegmentColors_PadWithBlack_AndTruncateToEight()
    {
        var shortList = Payload(Lit(RgbColor.White) with { SegmentColors = [new(1, 0, 0)] }).Pixels;
        shortList[0].R.Should().BeGreaterThan(0f);
        shortList.Skip(1).Should().OnlyContain(p => p.Equals(default(PixelBarPixel)));

        var longList = Payload(Lit(RgbColor.White) with { SegmentColors = Enumerable.Repeat(new RgbColor(1, 0, 0), 12).ToList() }).Pixels;
        longList.Should().HaveCount(8);
    }

    [Fact]
    public void SaturatedColours_PassThroughWithoutWhiteOrAmber()
    {
        foreach (var c in new[] { new RgbColor(1, 0, 0), new RgbColor(0, 1, 0), new RgbColor(0, 0, 1), new RgbColor(0, 1, 1), new RgbColor(1, 0, 1) })
        {
            var p = ColorMath.DecomposeToRgbwa(c);
            p.White.Should().Be(0f);
            p.Amber.Should().Be(0f);
            (p.R, p.G, p.B).Should().Be((c.R, c.G, c.B));
        }
    }

    [Fact]
    public void White_GivesTheWhiteEmitterItsShare_AndNoAmber()
    {
        var p = ColorMath.DecomposeToRgbwa(RgbColor.White);
        p.White.Should().BeGreaterThan(0f);
        p.Amber.Should().Be(0f);
        p.R.Should().BeApproximately(p.G, 1e-6f);
        p.G.Should().BeApproximately(p.B, 1e-6f);
    }

    [Fact]
    public void Orange_RecruitsAmber_AndNothingGoesNegative()
    {
        var p = ColorMath.DecomposeToRgbwa(new RgbColor(1f, 0.5f, 0f));
        p.Amber.Should().BeGreaterThan(0f);
        new[] { p.R, p.G, p.B, p.White, p.Amber }.Should().OnlyContain(v => v >= 0f && v <= 1f);
    }

    [Fact]
    public void Decomposition_NeverBrightensAnyChannel()
    {
        var rng = new Random(1);
        for (int i = 0; i < 500; i++)
        {
            var c = new RgbColor(rng.NextSingle(), rng.NextSingle(), rng.NextSingle());
            var p = ColorMath.DecomposeToRgbwa(c);
            p.R.Should().BeLessThanOrEqualTo(c.R + 1e-6f);
            p.G.Should().BeLessThanOrEqualTo(c.G + 1e-6f);
            p.B.Should().BeLessThanOrEqualTo(c.B + 1e-6f);
            p.UV.Should().Be(0f);
        }
    }

    // — UV: independent per pixel in the model, global by default —

    [Fact]
    public void GlobalUv_AppliesToEveryPixel_AndIsClamped()
    {
        Payload(Lit(RgbColor.Black) with { UV = 0.6f }).Pixels.Should().OnlyContain(p => p.UV == 0.6f);
        Payload(Lit(RgbColor.Black) with { UV = 3f }).Pixels.Should().OnlyContain(p => p.UV == 1f);
    }

    [Fact]
    public void SegmentUv_OverridesPerPixel_AndShortListFallsBackToGlobal()
    {
        var pixels = Payload(Lit(RgbColor.Black) with { UV = 0.25f, SegmentUv = [1f, 0f, 0.5f] }).Pixels;

        pixels[0].UV.Should().Be(1f);
        pixels[1].UV.Should().Be(0f);
        pixels[2].UV.Should().Be(0.5f);
        pixels.Skip(3).Should().OnlyContain(p => p.UV == 0.25f);
    }

    [Fact]
    public void Uv_DoesNotChangeTheColourEmitters()
    {
        var plain = Payload(Lit(new RgbColor(1f, 0.5f, 0.2f))).Pixels[0];
        var uv    = Payload(Lit(new RgbColor(1f, 0.5f, 0.2f)) with { UV = 1f }).Pixels[0];

        (uv.R, uv.G, uv.B, uv.White, uv.Amber).Should().Be((plain.R, plain.G, plain.B, plain.White, plain.Amber));
    }

    // — Raw override —

    [Fact]
    public void RawChannels_50Bytes_PassThroughVerbatim()
    {
        byte[] raw = Enumerable.Range(0, 50).Select(i => (byte)(i + 1)).ToArray();
        var ff = GetFrame(Lit(RgbColor.White) with { RawChannels = raw });

        ff.Dimmer.Should().Be(0f);
        ff.Strobe.Should().Be(0f);
        ((PixelBarPayload)ff.Payload!).RawChannels.Should().Equal(raw);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(36)]
    [InlineData(49)]
    [InlineData(51)]
    public void RawChannels_WrongCount_GoesDark(int count)
    {
        GetFrame(Lit(RgbColor.White) with { RawChannels = new byte[count] }).Payload.Should().BeNull();
    }
}
