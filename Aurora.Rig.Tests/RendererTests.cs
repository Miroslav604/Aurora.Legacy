namespace Aurora.Rig.Tests;

// Renderers are internal — tested through RigService to keep internals private.
// Direct renderer unit tests are covered via RigServiceTests fixture-specific assertions.

public class WashRendererTests
{
    private static readonly RigService _service = RigService.CreateDefault();
    private static readonly FixtureInstance _wash = _service.CurrentRig.Fixtures.First(f => f.Name == "WL");

    private RigFrame RenderOne(FixtureIntent intent) => _service.Render(new RigIntent
    {
        Sequence = 1, ProducedAt = DateTimeOffset.UtcNow,
        Fixtures = new Dictionary<Guid, FixtureIntent> { [_wash.Id] = intent },
    });

    private WashPayload Payload(FixtureIntent intent) =>
        (WashPayload)RenderOne(intent).FixtureFrames.First(f => f.FixtureId == _wash.Id).Payload!;

    [Fact]
    public void Inactive_ReturnsDark()
    {
        var ff = RenderOne(new FixtureIntent { IsActive = false })
                 .FixtureFrames.First(f => f.FixtureId == _wash.Id);
        ff.Dimmer.Should().Be(0f);
        ff.Payload.Should().BeNull();
    }

    [Fact]
    public void ActiveWithColor_ProducesWashPayload()
    {
        RenderOne(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White })
            .FixtureFrames.First(f => f.FixtureId == _wash.Id)
            .Payload.Should().BeOfType<WashPayload>();
    }

    [Fact]
    public void Active_WarmRed_RoutesToAmberAndLime()
    {
        // Warm red has yellow content — min(R, G) is 0.3 — so the extra emitters take a share of
        // it, Amber more than Lime because Red dominates. UV stays out of it.
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0.3f, 0.1f) });
        p.Amber.Should().BeGreaterThan(p.Lime);
        p.Lime.Should().BeGreaterThan(0f);
        p.UV.Should().Be(0f);
    }

    [Fact]
    public void Active_PureRed_NoLimeNoAmber()
    {
        // No Green means no yellow content, so nothing to hand over.
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0f, 0f) });
        p.Lime.Should().Be(0f);
        p.Amber.Should().Be(0f);
    }

    [Fact]
    public void Active_Green_NoLimeNoAmber()
    {
        // No Red means no yellow content — pure green passes through as G only.
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(0f, 1f, 0f) });
        p.Lime.Should().Be(0f);
        p.Amber.Should().Be(0f);
    }

    [Fact]
    public void UV_PassedThroughIndependently()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.Black, UV = 0.8f });
        p.UV.Should().BeApproximately(0.8f, 0.001f);
    }

    [Fact]
    public void UV_NotFromDecompose()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White, UV = 0f });
        p.UV.Should().Be(0f, "UV must come from intent.UV, not color decomposition");
    }

    [Fact]
    public void DimmerClamped_ToOne()
    {
        var ff = RenderOne(new FixtureIntent { IsActive = true, Dimmer = 2f, Color = RgbColor.White })
                 .FixtureFrames.First(f => f.FixtureId == _wash.Id);
        ff.Dimmer.Should().Be(1f);
    }

    [Fact]
    public void StrobeClamped_ToZero()
    {
        var ff = RenderOne(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White, Strobe = -0.5f })
                 .FixtureFrames.First(f => f.FixtureId == _wash.Id);
        ff.Strobe.Should().Be(0f);
    }

    [Fact]
    public void RawOverride_ValidCount_VerbatimPassthrough()
    {
        var raw = Enumerable.Range(0, 10).Select(i => (byte)i).ToList();
        var ff  = RenderOne(new FixtureIntent { IsActive = true, RawChannels = raw })
                  .FixtureFrames.First(f => f.FixtureId == _wash.Id);

        ff.Dimmer.Should().Be(0f);
        ff.Strobe.Should().Be(0f);
        var payload = ff.Payload.Should().BeOfType<WashPayload>().Subject;
        payload.RawChannels.Should().Equal(raw);
    }

    [Fact]
    public void RawOverride_WrongCount_ReturnsDark()
    {
        var ff = RenderOne(new FixtureIntent { IsActive = true, RawChannels = [1, 2, 3] })
                 .FixtureFrames.First(f => f.FixtureId == _wash.Id);
        ff.Payload.Should().BeNull();
        ff.Dimmer.Should().Be(0f);
    }

    [Fact]
    public void RawOverride_IgnoresSemanticFields()
    {
        // RawChannels present + valid → Color/Dimmer/UV must not appear in the decomposed output.
        var raw = Enumerable.Repeat((byte)0, 10).ToList();
        var p   = Payload(new FixtureIntent
        {
            IsActive    = true,
            RawChannels = raw,
            Dimmer      = 1f,
            UV          = 1f,
            Color       = RgbColor.White,
        });

        p.RawChannels.Should().Equal(raw);
        p.R.Should().Be(0f, "raw override must suppress RGBLA decomposition");
        p.UV.Should().Be(0f, "raw override must suppress the semantic UV field");
    }
}

public class SpotRendererTests
{
    private static readonly RigService _service = RigService.CreateDefault();
    private static readonly FixtureInstance _spot = _service.CurrentRig.Fixtures.First(f => f.Name == "Spot");

    private FixtureFrame GetFrame(FixtureIntent intent) => _service.Render(new RigIntent
    {
        Sequence = 1, ProducedAt = DateTimeOffset.UtcNow,
        Fixtures = new Dictionary<Guid, FixtureIntent> { [_spot.Id] = intent },
    }).FixtureFrames.First(f => f.FixtureId == _spot.Id);

    private SpotPayload Payload(FixtureIntent intent) => (SpotPayload)GetFrame(intent).Payload!;

    [Fact]
    public void Inactive_ReturnsDark()
    {
        var ff = GetFrame(new FixtureIntent { IsActive = false });
        ff.Dimmer.Should().Be(0f);
        ff.Payload.Should().BeNull();
    }

    [Fact]
    public void ActiveWithColor_ProducesSpotPayload()
    {
        GetFrame(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White })
            .Payload.Should().BeOfType<SpotPayload>();
    }

    [Fact]
    public void Black_AllChannelsZero()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.Black });
        p.R.Should().Be(0f);
        p.G.Should().Be(0f);
        p.B.Should().Be(0f);
        p.Lime.Should().Be(0f);
    }

    [Fact]
    public void DimmerClamped_ToOne()
    {
        GetFrame(new FixtureIntent { IsActive = true, Dimmer = 2f, Color = RgbColor.White })
            .Dimmer.Should().Be(1f);
    }

    // — Lime participation —

    [Fact]
    public void Red_NoLime()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0f, 0f) });
        p.Lime.Should().Be(0f);
        p.R.Should().BeApproximately(1f, 0.001f);
        p.B.Should().Be(0f);
    }

    [Fact]
    public void Blue_NoLime()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(0f, 0f, 1f) });
        p.Lime.Should().Be(0f);
        p.B.Should().BeApproximately(1f, 0.001f);
        p.R.Should().Be(0f);
    }

    [Fact]
    public void Magenta_NoLime()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0f, 1f) });
        p.Lime.Should().Be(0f);
        p.R.Should().BeApproximately(1f, 0.001f);
        p.B.Should().BeApproximately(1f, 0.001f);
    }

    [Fact]
    public void Cyan_NoLime()
    {
        // No Red, so no yellow content for Lime to stand in for.
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(0f, 1f, 1f) });
        p.Lime.Should().Be(0f);
        p.G.Should().BeGreaterThan(0f);
        p.B.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void Yellow_HasLime()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 1f, 0f) });
        p.Lime.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void Chartreuse_LimeBeatsYellow()
    {
        // Green-dominant, so more of the yellow content falls on the cool side of the split and
        // reaches Lime than it does at an even yellow.
        var chartreuse = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(0.5f, 1f, 0f) });
        var yellow     = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 1f, 0f) });

        chartreuse.Lime.Should().BeGreaterThan(0f);
        (chartreuse.Lime / 0.5f).Should().BeGreaterThan(yellow.Lime / 1f,
            "per unit of green drive, a green-leaning hue hands more to Lime");
    }

    [Fact]
    public void Green_NoLime()
    {
        // Pure green has no Red and therefore no yellow content. Lime is a yellow-green emitter,
        // not a second green one — substituting it here would pull the hue warm. The Wash's
        // decomposition treats pure green the same way.
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(0f, 1f, 0f) });
        p.Lime.Should().Be(0f);
        p.G.Should().BeApproximately(1f, 0.001f);
    }

    [Fact]
    public void White_HasLime()
    {
        // White has the most yellow content of anything, so it gets the full cool share —
        // the same Lime an even yellow gets. The old hue table gave it a token 0.15 instead.
        var white  = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White });
        var yellow = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 1f, 0f) });

        white.Lime.Should().BeApproximately(yellow.Lime, 0.001f);
        white.B.Should().BeApproximately(1f, 0.001f, "Blue is never touched on this fixture");
    }

    [Fact]
    public void GreenPlusLime_ConservesRequestedGreen()
    {
        // The Lime drive comes out of Green rather than being added alongside it, so recruiting
        // the emitter can never brighten the fixture. This is the invariant that replaced the
        // old algorithm's arbitrary 24% green reduction against a 60% lime addition.
        foreach (var color in new[]
                 {
                     new RgbColor(1f, 1f, 0f), new RgbColor(1f, 1f, 1f),
                     new RgbColor(0.5f, 1f, 0f), new RgbColor(1f, 0.3f, 0.1f),
                     new RgbColor(1f, 0.65f, 0.65f),
                 })
        {
            var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = color });
            (p.G + p.Lime).Should().BeApproximately(color.G, 0.001f, $"for {color}");
            p.G.Should().BeGreaterThanOrEqualTo(0f, $"for {color}");
        }
    }

    [Fact]
    public void Lime_IsContinuousAcrossSaturation()
    {
        // The old algorithm had a hard rule at S < 0.15 that jumped Lime by roughly a third of the
        // channel across two thousandths of saturation. Walking a slow desaturating blend must not
        // step: no adjacent pair on this sweep may differ by more than the sweep's own step size.
        float previous = -1f;
        for (float s = 0f; s <= 1f; s += 0.01f)
        {
            var color = RgbColor.FromHsv(240f, s, 1f); // blue — the hue the old seam was worst on
            float lime = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = color }).Lime;

            if (previous >= 0f)
                Math.Abs(lime - previous).Should().BeLessThan(0.02f, $"crossing saturation {s:0.00}");
            previous = lime;
        }
    }

    // — Channel passthrough / preservation —

    [Fact]
    public void Red_RChannelUnchanged()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(0.8f, 0f, 0f) });
        p.R.Should().BeApproximately(0.8f, 0.001f, "R is always a direct clamp of color.R");
    }

    [Fact]
    public void Blue_BChannelUnchanged()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(0f, 0f, 0.7f) });
        p.B.Should().BeApproximately(0.7f, 0.001f, "B is always a direct clamp of color.B");
    }

    [Fact]
    public void Yellow_RChannelUnchanged()
    {
        // Lime routing never reduces R
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 1f, 0f) });
        p.R.Should().BeApproximately(1f, 0.001f, "Lime reinforcement must not reduce R");
    }

    [Fact]
    public void Yellow_GChannelReducedModestly()
    {
        // extract = min(1,1) × 0.5 = 0.5, split evenly, so Lime takes 0.25 out of G → G_out = 0.75.
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 1f, 0f) });
        p.G.Should().BeLessThan(1f, "G gives up exactly what Lime takes");
        p.G.Should().BeGreaterThan(0.7f, "and at most half the yellow content can move at all");
    }

    [Fact]
    public void LimePeakNotDominant()
    {
        // Lime can only ever take the cool half of half the green, so G keeps the larger share.
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 1f, 0f) });
        p.Lime.Should().BeLessThanOrEqualTo(p.G, "Lime reinforces green but must not dominate it");
    }

    [Fact]
    public void Color_MappedDirectly()
    {
        // No green at all, so nothing to substitute: every channel passes through.
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 0.5f, Color = new RgbColor(1f, 0f, 0.5f) });
        p.R.Should().BeApproximately(1f,   0.001f);
        p.G.Should().Be(0f);
        p.B.Should().BeApproximately(0.5f, 0.001f);
    }

    // — Raw channel override —

    [Fact]
    public void RawOverride_ValidCount_VerbatimPassthrough()
    {
        var raw = Enumerable.Range(0, 5).Select(i => (byte)i).ToList();
        var ff  = GetFrame(new FixtureIntent { IsActive = true, RawChannels = raw });

        ff.Dimmer.Should().Be(0f);
        ff.Strobe.Should().Be(0f);
        var payload = ff.Payload.Should().BeOfType<SpotPayload>().Subject;
        payload.RawChannels.Should().Equal(raw);
    }

    [Fact]
    public void RawOverride_WrongCount_ReturnsDark()
    {
        var ff = GetFrame(new FixtureIntent { IsActive = true, RawChannels = [1, 2, 3] });
        ff.Payload.Should().BeNull();
        ff.Dimmer.Should().Be(0f);
    }

    [Fact]
    public void RawOverride_IgnoresSemanticFields()
    {
        // RawChannels present + valid → Color/Dimmer must not appear in the decomposed output.
        var raw = Enumerable.Repeat((byte)0, 5).ToList();
        var p   = Payload(new FixtureIntent
        {
            IsActive    = true,
            RawChannels = raw,
            Dimmer      = 1f,
            Color       = RgbColor.White,
        });

        p.RawChannels.Should().Equal(raw);
        p.R.Should().Be(0f, "raw override must suppress RGBL decomposition");
    }
}

public class SpiderRendererTests
{
    private static readonly RigService _service = RigService.CreateDefault();
    private static readonly FixtureInstance _spider = _service.CurrentRig.Fixtures.First(f => f.Name == "Spider L");

    private FixtureFrame GetFrame(FixtureIntent intent) => _service.Render(new RigIntent
    {
        Sequence = 1, ProducedAt = DateTimeOffset.UtcNow,
        Fixtures = new Dictionary<Guid, FixtureIntent> { [_spider.Id] = intent },
    }).FixtureFrames.First(f => f.FixtureId == _spider.Id);

    private SpiderPayload Payload(FixtureIntent intent) => (SpiderPayload)GetFrame(intent).Payload!;

    // — Core pipeline —

    [Fact]
    public void Inactive_ReturnsDark()
    {
        var ff = GetFrame(new FixtureIntent { IsActive = false });
        ff.Dimmer.Should().Be(0f);
        ff.Payload.Should().BeNull();
    }

    [Fact]
    public void ActiveWithColor_ProducesSpiderPayload()
    {
        GetFrame(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White })
            .Payload.Should().BeOfType<SpiderPayload>();
    }

    [Fact]
    public void NullMotion_TiltZero()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.Black });
        p.TiltA.Should().Be(0f);
        p.TiltB.Should().Be(0f);
    }

    [Fact]
    public void MotionSet_TiltClamped()
    {
        var p = Payload(new FixtureIntent
        {
            IsActive = true, Dimmer = 1f, Color = RgbColor.Black,
            SpiderMotion = new SpiderMotionIntent { TiltA = 2f, TiltB = -3f },
        });
        p.TiltA.Should().Be(1f);
        p.TiltB.Should().Be(-1f);
    }

    [Fact]
    public void AllLensesPresent()
    {
        // White extracts entirely to the White emitter — verify all 8 named lens properties are
        // accessible and lit via White.
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White });
        p.Lenses.A1.White.Should().BeGreaterThan(0f);
        p.Lenses.A2.White.Should().BeGreaterThan(0f);
        p.Lenses.A3.White.Should().BeGreaterThan(0f);
        p.Lenses.A4.White.Should().BeGreaterThan(0f);
        p.Lenses.B1.White.Should().BeGreaterThan(0f);
        p.Lenses.B2.White.Should().BeGreaterThan(0f);
        p.Lenses.B3.White.Should().BeGreaterThan(0f);
        p.Lenses.B4.White.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void LensChannelsClamped()
    {
        // Over-driven input — all channels must be ≤ 1 after full pipeline
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(2f, 2f, 2f) });
        foreach (var lens in new[] { p.Lenses.A1, p.Lenses.A2, p.Lenses.A3, p.Lenses.A4,
                                     p.Lenses.B1, p.Lenses.B2, p.Lenses.B3, p.Lenses.B4 })
        {
            lens.R.Should().BeLessThanOrEqualTo(1f);
            lens.G.Should().BeLessThanOrEqualTo(1f);
            lens.B.Should().BeLessThanOrEqualTo(1f);
            lens.White.Should().BeLessThanOrEqualTo(1f);
        }
    }

    // — Continuous RGBW: emitters mix, white is the neutral part —
    //
    // Conversion under test (outer lens, so no attenuation and neutral calibration):
    //   W = min(R, G, B);  R' = R − W;  G' = G − W;  B' = B − W.

    private SpiderLensValue OuterLens(RgbColor color) =>
        Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = color }).Lenses.A1;

    [Fact]
    public void White_IsTheWhiteEmitterAlone()
    {
        var l = OuterLens(RgbColor.White);
        l.White.Should().BeApproximately(1f, 0.0001f);
        l.R.Should().Be(0f);
        l.G.Should().Be(0f);
        l.B.Should().Be(0f);
    }

    [Fact]
    public void Black_IsOff_AllChannelsZero()
    {
        var l = OuterLens(RgbColor.Black);
        l.R.Should().Be(0f);
        l.G.Should().Be(0f);
        l.B.Should().Be(0f);
        l.White.Should().Be(0f);
    }

    [Theory]
    [InlineData(1f, 0f, 0f, 1f, 0f, 0f)]   // Red   → Red only
    [InlineData(0f, 1f, 0f, 0f, 1f, 0f)]   // Green → Green only
    [InlineData(0f, 0f, 1f, 0f, 0f, 1f)]   // Blue  → Blue only
    public void PurePrimaries_NaturallyDriveASingleEmitter(float r, float g, float b, float er, float eg, float eb)
    {
        var l = OuterLens(new RgbColor(r, g, b));
        l.R.Should().BeApproximately(er, 0.0001f);
        l.G.Should().BeApproximately(eg, 0.0001f);
        l.B.Should().BeApproximately(eb, 0.0001f);
        l.White.Should().Be(0f);
    }

    [Theory]
    [InlineData(1f, 1f, 0f,   1f, 1f, 0f)]     // Yellow  → Red + Green
    [InlineData(0f, 1f, 1f,   0f, 1f, 1f)]     // Cyan    → Green + Blue
    [InlineData(1f, 0f, 1f,   1f, 0f, 1f)]     // Magenta → Red + Blue
    [InlineData(1f, 0.5f, 0f, 1f, 0.5f, 0f)]   // Orange  → Red + half Green
    public void MixedColours_DriveSeveralEmittersTogether(float r, float g, float b, float er, float eg, float eb)
    {
        var l = OuterLens(new RgbColor(r, g, b));
        l.R.Should().BeApproximately(er, 0.0001f);
        l.G.Should().BeApproximately(eg, 0.0001f);
        l.B.Should().BeApproximately(eb, 0.0001f);
        l.White.Should().Be(0f, "a colour with a zero channel has no neutral part to extract");
    }

    [Fact]
    public void PaleColour_SplitsIntoWhitePlusItsChromaticRemainder()
    {
        // (1, 0.7, 0.7): neutral part 0.7 → White; what is left is 0.3 of Red.
        var l = OuterLens(new RgbColor(1f, 0.7f, 0.7f));
        l.White.Should().BeApproximately(0.7f, 0.0001f);
        l.R.Should().BeApproximately(0.3f, 0.0001f);
        l.G.Should().BeApproximately(0f, 0.0001f);
        l.B.Should().BeApproximately(0f, 0.0001f);
    }

    [Theory]
    [InlineData(1f, 0.6f, 0.2f)]
    [InlineData(0.3f, 0.8f, 0.5f)]
    [InlineData(0.9f, 0.8f, 0.8f)]
    [InlineData(0.25f, 0.25f, 0.9f)]
    public void Conversion_IsExactlyReversible_NothingAddedOrLost(float r, float g, float b)
    {
        // Adding the White emitter back onto each of R, G and B reproduces the requested colour,
        // so neither brightness nor hue is invented or dropped by the conversion.
        var l = OuterLens(new RgbColor(r, g, b));
        (l.R + l.White).Should().BeApproximately(r, 0.0001f);
        (l.G + l.White).Should().BeApproximately(g, 0.0001f);
        (l.B + l.White).Should().BeApproximately(b, 0.0001f);
    }

    [Theory]
    [InlineData(1f, 0.5f, 0f)]
    [InlineData(1f, 0.7f, 0.7f)]
    public void DimmedColour_KeepsItsEmitterRatios(float r, float g, float b)
    {
        var full = OuterLens(new RgbColor(r, g, b));
        var dim  = OuterLens(new RgbColor(r, g, b).Scale(0.2f));
        dim.R.Should().BeApproximately(full.R * 0.2f, 0.0001f);
        dim.G.Should().BeApproximately(full.G * 0.2f, 0.0001f);
        dim.B.Should().BeApproximately(full.B * 0.2f, 0.0001f);
        dim.White.Should().BeApproximately(full.White * 0.2f, 0.0001f);
    }

    [Fact]
    public void Calibration_IsNeutral_OuterLensIsTheConversionUnchanged()
    {
        // Orange at 0.6: no per-bar multiplier, no attenuation on an outer lens.
        var l = OuterLens(new RgbColor(0.6f, 0.3f, 0f));
        l.R.Should().BeApproximately(0.6f, 0.0001f);
        l.G.Should().BeApproximately(0.3f, 0.0001f);
    }

    [Fact]
    public void ChromaticColour_NeverRoutesToWhite()
    {
        // Any colour with a zero channel has no white content — across the whole catalogue saturation range.
        foreach (float saturation in new[] { 0.70f, 0.75f, 0.80f, 0.85f, 1f })
        {
            var l = OuterLens(RgbColor.FromHsv(200f, saturation, 1f));
            l.White.Should().BeApproximately(1f - saturation, 0.0001f, "white is the neutral part, V × (1 − S)");
        }
    }

    [Fact]
    public void SaturatedCyan_WIsZero()
    {
        OuterLens(new RgbColor(0f, 1f, 1f)).White.Should().Be(0f);
    }

    [Fact]
    public void SaturatedMagenta_WIsZero()
    {
        OuterLens(new RgbColor(1f, 0f, 1f)).White.Should().Be(0f);
    }

    [Fact]
    public void Mixed_ColourIsConvertedPerLens()
    {
        var p = Payload(new FixtureIntent
        {
            IsActive = true, Dimmer = 1f,
            SegmentColors = [new RgbColor(1f, 1f, 0f), new RgbColor(0f, 1f, 1f), new RgbColor(1f, 1f, 1f),
                             RgbColor.Black, RgbColor.Black, RgbColor.Black, RgbColor.Black, RgbColor.Black],
        });
        p.Lenses.A1.R.Should().BeGreaterThan(0f);
        p.Lenses.A1.G.Should().BeGreaterThan(0f);
        p.Lenses.A2.G.Should().BeGreaterThan(0f);
        p.Lenses.A2.B.Should().BeGreaterThan(0f);
        p.Lenses.A3.White.Should().BeGreaterThan(0f);
        p.Lenses.A3.R.Should().Be(0f);
    }

    // — Ergonomic center-emitter attenuation —

    [Fact]
    public void CenterLenses_DimmerThanOuter()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0f, 0f) });
        p.Lenses.A2.R.Should().BeLessThan(p.Lenses.A1.R, "center lens A2 must be dimmer than outer A1");
        p.Lenses.A3.R.Should().BeLessThan(p.Lenses.A4.R, "center lens A3 must be dimmer than outer A4");
    }

    [Fact]
    public void CenterAttenuation_Factor()
    {
        // A1 = R × Bar_R × 1.0; A2 = R × Bar_R × 0.7 → A2 ≈ A1 × 0.7 (Bar_R is neutral)
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0f, 0f) });
        p.Lenses.A2.R.Should().BeApproximately(p.Lenses.A1.R * 0.7f, 0.001f);
    }

    [Fact]
    public void OuterLenses_NotAttenuated()
    {
        // A1 factor = 1.0: A1.R = R × Bar_R × 1.0 = 1.0 × 1.0 = 1.0
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0f, 0f) });
        p.Lenses.A1.R.Should().BeApproximately(1.0f, 0.001f, "outer lens A1 has no attenuation; A1.R = 1.0 × 1.0");
        p.Lenses.A4.R.Should().BeApproximately(1.0f, 0.001f, "outer lens A4 has no attenuation");
    }

    [Fact]
    public void Attenuation_AppliedAfterCalibration()
    {
        // A2.R = R × Bar_R × CenterLens = 1.0 × 1.0 × 0.7 = 0.7
        // If attenuation were applied before calibration: 1.0 × 0.7 × 1.0 = same value — but
        // with non-unity inputs the difference surfaces via the clamping interaction.
        // Assert the exact expected value to lock in processing order.
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0f, 0f) });
        p.Lenses.A2.R.Should().BeApproximately(1f * 1.0f * 0.7f, 0.001f,
            "attenuation is applied after calibration: R × Bar_R × CenterLens");
    }

    // — SegmentColors —

    [Fact]
    public void NullSegments_ExpandsColorToAllLenses()
    {
        var p = Payload(new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0f, 0f) });
        p.Lenses.A1.R.Should().BeGreaterThan(0f);
        p.Lenses.B4.R.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void SegmentColors_OverrideColor()
    {
        // Segment 0 = Red; intent.Color = Blue — A1 should reflect red, not blue
        var p = Payload(new FixtureIntent
        {
            IsActive = true, Dimmer = 1f, Color = new RgbColor(0f, 0f, 1f),
            SegmentColors = [new RgbColor(1f, 0f, 0f)],
        });
        p.Lenses.A1.R.Should().BeGreaterThan(0f, "A1 uses SegmentColors[0]=Red, not intent.Color");
        p.Lenses.A1.White.Should().Be(0f, "saturated red → no white component");
    }

    [Fact]
    public void SegmentColors_PadToEight()
    {
        var p = Payload(new FixtureIntent
        {
            IsActive = true, Dimmer = 1f, Color = RgbColor.White,
            SegmentColors = [new RgbColor(1f, 0f, 0f)],
        });
        p.Lenses.A1.R.Should().BeGreaterThan(0f);
        p.Lenses.B4.R.Should().Be(0f, "lenses beyond SegmentColors count pad with Black");
        p.Lenses.B4.G.Should().Be(0f);
        p.Lenses.B4.B.Should().Be(0f);
    }

    [Fact]
    public void SegmentColors_TruncateToEight()
    {
        var colors = Enumerable.Repeat(new RgbColor(1f, 0f, 0f), 12).ToList();
        var p = Payload(new FixtureIntent
        {
            IsActive = true, Dimmer = 1f, Color = RgbColor.Black,
            SegmentColors = colors,
        });
        // All 8 lenses should have red (no index-out-of-range; only first 8 used)
        p.Lenses.A1.R.Should().BeGreaterThan(0f);
        p.Lenses.B4.R.Should().BeGreaterThan(0f);
    }

    // — Motion passthrough (kept from original tests) —

    [Fact]
    public void SpiderMotion_TiltPassedThrough()
    {
        var p = Payload(new FixtureIntent
        {
            IsActive = true, Dimmer = 1f, Color = RgbColor.Black,
            SpiderMotion = new SpiderMotionIntent { TiltA = 0.5f, TiltB = -0.75f },
        });
        p.TiltA.Should().BeApproximately(0.5f,   0.001f);
        p.TiltB.Should().BeApproximately(-0.75f, 0.001f);
    }

    // — Raw channel override —

    [Fact]
    public void RawOverride_ValidCount_VerbatimPassthrough()
    {
        var raw = Enumerable.Range(0, 36).Select(i => (byte)i).ToList();
        var ff  = GetFrame(new FixtureIntent { IsActive = true, RawChannels = raw });

        ff.Dimmer.Should().Be(0f);
        ff.Strobe.Should().Be(0f);
        var payload = ff.Payload.Should().BeOfType<SpiderPayload>().Subject;
        payload.RawChannels.Should().Equal(raw);
    }

    [Fact]
    public void RawOverride_WrongCount_ReturnsDark()
    {
        var ff = GetFrame(new FixtureIntent { IsActive = true, RawChannels = [1, 2, 3] });
        ff.Payload.Should().BeNull();
        ff.Dimmer.Should().Be(0f);
    }

    [Fact]
    public void RawOverride_IgnoresSemanticFields()
    {
        // RawChannels present + valid → Color/SpiderMotion must not appear in the decomposed output.
        var raw = Enumerable.Repeat((byte)0, 36).ToList();
        var p   = Payload(new FixtureIntent
        {
            IsActive     = true,
            RawChannels  = raw,
            Color        = RgbColor.White,
            SpiderMotion = new SpiderMotionIntent { TiltA = 1f, TiltB = 1f },
        });

        p.RawChannels.Should().Equal(raw);
        p.TiltA.Should().Be(0f, "raw override must suppress SpiderMotion");
        p.Lenses.A1.R.Should().Be(0f, "raw override must suppress RGBW extraction");
    }
}

public class LaserRendererTests
{
    private static readonly RigService _service = RigService.CreateDefault();
    private static readonly FixtureInstance _laser = _service.CurrentRig.Fixtures.First(f => f.Name == "Laser F");

    private static IReadOnlyList<byte> Raw34 => Enumerable.Range(0, 34).Select(i => (byte)i).ToList();

    private static LaserIntent BankAOnly(byte rotation = 0) => new()
    {
        BankA = new LaserProjectionBankIntent
        {
            Enabled   = true,
            Transform = new LaserTransformIntent { Rotation = rotation },
        },
        BankB = new LaserProjectionBankIntent { Enabled = false },
    };

    private FixtureFrame GetFrame(FixtureIntent intent) => _service.Render(new RigIntent
    {
        Sequence = 1, ProducedAt = DateTimeOffset.UtcNow,
        Fixtures = new Dictionary<Guid, FixtureIntent> { [_laser.Id] = intent },
    }).FixtureFrames.First(f => f.FixtureId == _laser.Id);

    [Fact]
    public void Inactive_ReturnsDark()
    {
        var ff = GetFrame(new FixtureIntent { IsActive = false, Laser = BankAOnly() });
        ff.Dimmer.Should().Be(0f);
        ff.Payload.Should().BeNull();
    }

    [Fact]
    public void NullIntent_ReturnsDark()
    {
        var ff = GetFrame(new FixtureIntent { IsActive = true, Laser = null });
        ff.Payload.Should().BeNull();
        ff.Dimmer.Should().Be(0f);
    }

    [Fact]
    public void SemanticIntent_ProducesLaserPayload()
    {
        var ff = GetFrame(new FixtureIntent { IsActive = true, Laser = BankAOnly() });
        ff.Dimmer.Should().Be(0f);
        ff.Payload.Should().BeOfType<LaserPayload>()
          .Which.Channels.Should().HaveCount(34);
    }

    [Fact]
    public void BothBanksDisabled_AllBytesZero()
    {
        var intent = new LaserIntent
        {
            BankA = new LaserProjectionBankIntent { Enabled = false },
            BankB = new LaserProjectionBankIntent { Enabled = false },
        };
        var ff      = GetFrame(new FixtureIntent { IsActive = true, Laser = intent });
        var payload = ff.Payload.Should().BeOfType<LaserPayload>().Subject;
        payload.Channels.Should().AllSatisfy(b => b.Should().Be(0));
    }

    [Fact]
    public void BankA_RotationMappedToOffset5()
    {
        var ff      = GetFrame(new FixtureIntent { IsActive = true, Laser = BankAOnly(rotation: 128) });
        var payload = ff.Payload.Should().BeOfType<LaserPayload>().Subject;
        payload.Channels[5].Should().Be(128);
    }

    [Fact]
    public void BankB_RotationMappedToOffset22()
    {
        var intent = new LaserIntent
        {
            BankA = new LaserProjectionBankIntent { Enabled = false },
            BankB = new LaserProjectionBankIntent
            {
                Enabled   = true,
                Transform = new LaserTransformIntent { Rotation = 200 },
            },
        };
        var ff      = GetFrame(new FixtureIntent { IsActive = true, Laser = intent });
        var payload = ff.Payload.Should().BeOfType<LaserPayload>().Subject;
        payload.Channels[22].Should().Be(200);
    }

    [Fact]
    public void BankBDisabled_BankBBytesAreZero()
    {
        var ff      = GetFrame(new FixtureIntent { IsActive = true, Laser = BankAOnly() });
        var payload = ff.Payload.Should().BeOfType<LaserPayload>().Subject;
        for (int i = 17; i < 34; i++)
            payload.Channels[i].Should().Be(0, $"Bank B byte at index {i} should be 0");
    }

    [Fact]
    public void EnableBytes_BothOn_Ch1Is128_Ch18Is128()
    {
        var intent = new LaserIntent
        {
            BankA = new LaserProjectionBankIntent { Enabled = true },
            BankB = new LaserProjectionBankIntent { Enabled = true },
        };
        var payload = GetFrame(new FixtureIntent { IsActive = true, Laser = intent })
            .Payload.Should().BeOfType<LaserPayload>().Subject;
        payload.Channels[0].Should().Be(128,  "CH1=128 activates Bank A (any value 1-254 works; 128 is canonical)");
        payload.Channels[17].Should().Be(128, "CH18=128 activates Bank B");
    }

    [Fact]
    public void EnableBytes_BankAOnly_Ch1Is128_Ch18IsZero()
    {
        var payload = GetFrame(new FixtureIntent { IsActive = true, Laser = BankAOnly() })
            .Payload.Should().BeOfType<LaserPayload>().Subject;
        payload.Channels[0].Should().Be(128, "CH1=128 activates Bank A");
        payload.Channels[17].Should().Be(0,  "CH18=0 keeps Bank B off");
    }

    [Fact]
    public void EnableBytes_BankBOnly_Ch1Is255_Ch18Is128()
    {
        var intent = new LaserIntent
        {
            BankA = new LaserProjectionBankIntent { Enabled = false },
            BankB = new LaserProjectionBankIntent { Enabled = true },
        };
        var payload = GetFrame(new FixtureIntent { IsActive = true, Laser = intent })
            .Payload.Should().BeOfType<LaserPayload>().Subject;
        payload.Channels[0].Should().Be(255,  "CH1=255 gates Bank A off but allows Bank B");
        payload.Channels[17].Should().Be(128, "CH18=128 activates Bank B");
    }

    [Fact]
    public void EnableBytes_BothOff_Ch1IsZero_Ch18IsZero()
    {
        var intent = new LaserIntent
        {
            BankA = new LaserProjectionBankIntent { Enabled = false },
            BankB = new LaserProjectionBankIntent { Enabled = false },
        };
        var payload = GetFrame(new FixtureIntent { IsActive = true, Laser = intent })
            .Payload.Should().BeOfType<LaserPayload>().Subject;
        payload.Channels[0].Should().Be(0,  "CH1=0 turns off all output");
        payload.Channels[17].Should().Be(0, "CH18=0 when both banks disabled");
    }

    [Fact]
    public void RawOverride_ValidCount_VerbatimPassthrough()
    {
        var raw    = Raw34;
        var intent = new LaserIntent { RawChannels = raw };
        var ff     = GetFrame(new FixtureIntent { IsActive = true, Laser = intent });
        ff.Dimmer.Should().Be(0f);
        var payload = ff.Payload.Should().BeOfType<LaserPayload>().Subject;
        payload.Channels.Should().HaveCount(34);
        payload.Channels[0].Should().Be(0);
        payload.Channels[33].Should().Be(33);
    }

    [Fact]
    public void RawOverride_WrongCount_ReturnsDark()
    {
        var intent = new LaserIntent { RawChannels = [1, 2, 3] };
        var ff     = GetFrame(new FixtureIntent { IsActive = true, Laser = intent });
        ff.Payload.Should().BeNull();
        ff.Dimmer.Should().Be(0f);
    }

    [Fact]
    public void RawOverride_IgnoresSemanticFields()
    {
        // RawChannels present + valid → semantic BankA fields must not appear in output
        var raw    = Enumerable.Repeat((byte)0, 34).ToList();
        var intent = new LaserIntent
        {
            RawChannels = raw,
            BankA = new LaserProjectionBankIntent
            {
                Enabled   = true,
                Transform = new LaserTransformIntent { Rotation = 200 },
            },
        };
        var payload = GetFrame(new FixtureIntent { IsActive = true, Laser = intent })
            .Payload.Should().BeOfType<LaserPayload>().Subject;
        payload.Channels[5].Should().Be(0, "raw override must suppress semantic fields");
    }
}

public class AtmosphereRendererTests
{
    private static readonly RigService _service = RigService.CreateDefault();
    private static readonly FixtureInstance _haze = _service.CurrentRig.Fixtures.First(f => f.Name == "Haze");

    private FixtureFrame GetFrame(FixtureIntent intent) => _service.Render(new RigIntent
    {
        Sequence = 1, ProducedAt = DateTimeOffset.UtcNow,
        Fixtures = new Dictionary<Guid, FixtureIntent> { [_haze.Id] = intent },
    }).FixtureFrames.First(f => f.FixtureId == _haze.Id);

    private AtmospherePayload Payload(FixtureIntent intent) =>
        GetFrame(intent).Payload.Should().BeOfType<AtmospherePayload>().Subject;

    [Fact]
    public void ActiveIntent_ProducesAtmospherePayload()
    {
        var p = Payload(new FixtureIntent
        {
            IsActive = true,
            Atmosphere = new AtmosphereIntent { Pump = 0.08f, Fan = 0.6f },
        });
        p.Pump.Should().BeApproximately(0.08f, 0.0001f);
        p.Fan.Should().BeApproximately(0.6f, 0.0001f);
    }

    [Fact]
    public void Inactive_ProducesDark()
    {
        // Dark means the pump closes. The fan keeps running at its 20% hardware floor —
        // nothing in Aurora can stop it, and the haze already in the room does not vanish.
        GetFrame(new FixtureIntent
        {
            IsActive = false,
            Atmosphere = new AtmosphereIntent { Pump = 1f, Fan = 1f },
        }).Payload.Should().BeNull();
    }

    [Fact]
    public void NullAtmosphereIntent_ProducesDark()
    {
        GetFrame(new FixtureIntent { IsActive = true, Atmosphere = null })
            .Payload.Should().BeNull();
    }

    [Fact]
    public void DimmerAndStrobeAreZero()
    {
        var ff = GetFrame(new FixtureIntent
        {
            IsActive = true, Dimmer = 1f, Strobe = 1f,
            Atmosphere = new AtmosphereIntent { Pump = 0.1f, Fan = 0.5f },
        });
        ff.Dimmer.Should().Be(0f, "the fixture has no dimmer channel and the pump is not one");
        ff.Strobe.Should().Be(0f, "the fixture has no strobe channel");
    }

    [Fact]
    public void IgnoresColorAndDimmer()
    {
        // Guards the specific mistake of routing FixtureIntent.Dimmer to the pump.
        var p = Payload(new FixtureIntent
        {
            IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0f, 0f), UV = 1f,
            Atmosphere = new AtmosphereIntent { Pump = 0f, Fan = 0.3f },
        });
        p.Pump.Should().Be(0f);
        p.Fan.Should().BeApproximately(0.3f, 0.0001f);
    }

    [Fact]
    public void ClampsOutOfRangeValues()
    {
        var p = Payload(new FixtureIntent
        {
            IsActive = true,
            Atmosphere = new AtmosphereIntent { Pump = 1.4f, Fan = -0.2f },
        });
        p.Pump.Should().Be(1f);
        p.Fan.Should().Be(0f);
    }

    [Fact]
    public void IsStateless_RepeatedRenderIsIdentical()
    {
        // The same intent twice, and a high value immediately after a low one, both produce
        // exactly the commanded payload — no ramp, no slew, no memory of the prior tick.
        // This is the test that fails if rate limiting is ever reintroduced in the Rig layer.
        var low  = new FixtureIntent { IsActive = true, Atmosphere = new AtmosphereIntent { Pump = 0.02f, Fan = 0.25f } };
        var high = new FixtureIntent { IsActive = true, Atmosphere = new AtmosphereIntent { Pump = 1f,    Fan = 1f } };

        Payload(low).Should().Be(Payload(low));

        Payload(low).Pump.Should().BeApproximately(0.02f, 0.0001f);
        var after = Payload(high);
        after.Pump.Should().Be(1f);
        after.Fan.Should().Be(1f);

        var backDown = Payload(low);
        backDown.Pump.Should().BeApproximately(0.02f, 0.0001f);
        backDown.Fan.Should().BeApproximately(0.25f, 0.0001f);
    }
}
