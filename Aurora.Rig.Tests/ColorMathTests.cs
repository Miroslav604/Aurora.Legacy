namespace Aurora.Rig.Tests;

// ColorMath.DecomposeToRgbla is internal — tested through the public WashPayload output.
// The WashRenderer calls DecomposeToRgbla then assigns UV independently.

public class RgbColorTests
{
    [Fact]
    public void FromBytes_FullWhite_ReturnsOne()
    {
        var c = RgbColor.FromBytes(255, 255, 255);
        c.R.Should().BeApproximately(1f, 0.001f);
        c.G.Should().BeApproximately(1f, 0.001f);
        c.B.Should().BeApproximately(1f, 0.001f);
    }

    [Fact]
    public void FromBytes_OverRange_Clamps()
    {
        var c = RgbColor.FromBytes(255, 128, 0);
        c.R.Should().BeApproximately(1.0f, 0.001f);
        c.G.Should().BeApproximately(128f / 255f, 0.001f);
        c.B.Should().Be(0f);
    }

    [Fact]
    public void Lerp_HalfWay_ReturnsMiddle()
    {
        var mid = RgbColor.Lerp(RgbColor.Black, RgbColor.White, 0.5f);
        mid.R.Should().BeApproximately(0.5f, 0.001f);
        mid.G.Should().BeApproximately(0.5f, 0.001f);
        mid.B.Should().BeApproximately(0.5f, 0.001f);
    }

    [Fact]
    public void Scale_Half_HalvesChannels()
    {
        var c = new RgbColor(1f, 0.8f, 0.6f).Scale(0.5f);
        c.R.Should().BeApproximately(0.5f, 0.001f);
        c.G.Should().BeApproximately(0.4f, 0.001f);
        c.B.Should().BeApproximately(0.3f, 0.001f);
    }

    [Fact]
    public void Clamp_OverRange_ClampsToOne()
    {
        var c = new RgbColor(2f, -0.5f, 1.5f).Clamp();
        c.R.Should().Be(1f);
        c.G.Should().Be(0f);
        c.B.Should().Be(1f);
    }

    // — Hue angle interpolation —
    //
    // Hue is an angle, so the only interesting cases are the ones that cross 0°.

    [Fact]
    public void LerpHue_WithinRange_MovesDirectly()
    {
        RgbColor.LerpHue(60f, 120f, 0.5f).Should().BeApproximately(90f, 0.01f);
    }

    [Fact]
    public void LerpHue_AcrossZero_TakesTheShortWay()
    {
        // 350° → 10° is a 20° step forward, not a 340° step backward.
        RgbColor.LerpHue(350f, 10f, 0.5f).Should().BeApproximately(0f, 0.01f);
        RgbColor.LerpHue(350f, 10f, 0.25f).Should().BeApproximately(355f, 0.01f);
    }

    [Fact]
    public void LerpHue_AcrossZeroDescending_TakesTheShortWay()
    {
        // And symmetrically in the other direction: 10° → 350° is 20° backward.
        RgbColor.LerpHue(10f, 350f, 0.5f).Should().BeApproximately(0f, 0.01f);
        RgbColor.LerpHue(10f, 350f, 0.25f).Should().BeApproximately(5f, 0.01f);
    }

    [Fact]
    public void LerpHue_NeverTravelsMoreThanHalfTheWheel()
    {
        // The whole point of shortest-path: no midpoint may be further than 90° from either end
        // when the endpoints are 180° apart, and the halfway result is always within 90° of both.
        for (float a = 0f; a < 360f; a += 15f)
        {
            for (float b = 0f; b < 360f; b += 15f)
            {
                float mid = RgbColor.LerpHue(a, b, 0.5f);
                Separation(mid, a).Should().BeLessThanOrEqualTo(90.01f, $"midpoint of {a}→{b}");
                Separation(mid, b).Should().BeLessThanOrEqualTo(90.01f, $"midpoint of {a}→{b}");
            }
        }
    }

    [Theory]
    [InlineData(350f, 10f)]
    [InlineData(10f, 350f)]
    [InlineData(0f, 180f)]
    [InlineData(120f, 240f)]
    public void LerpHue_EndpointsAreExact(float a, float b)
    {
        Separation(RgbColor.LerpHue(a, b, 0f), a).Should().BeLessThan(0.01f);
        Separation(RgbColor.LerpHue(a, b, 1f), b).Should().BeLessThan(0.01f);
    }

    [Theory]
    [InlineData(-0.5f)]
    [InlineData(1.5f)]
    public void LerpHue_ClampsT(float t)
    {
        float h = RgbColor.LerpHue(350f, 10f, t);
        // Clamped t can only ever land on an endpoint.
        Math.Min(Separation(h, 350f), Separation(h, 10f)).Should().BeLessThan(0.01f);
    }

    [Fact]
    public void LerpHue_AlwaysReturnsNormalisedAngle()
    {
        for (float t = 0f; t <= 1f; t += 0.05f)
        {
            RgbColor.LerpHue(350f, 10f, t).Should().BeInRange(0f, 360f);
            RgbColor.LerpHue(10f, 350f, t).Should().BeInRange(0f, 360f);
        }
    }

    // — Achromatic endpoints —
    //
    // ToHsv has to report some hue for white, grey and black, and it reports 0° — red. Blending
    // from that fabricated angle walked the whole wheel between the two ends.

    [Fact]
    public void LerpHsv_WhiteToBlue_StaysOnBlue()
    {
        // The failure this guards: white → blue arriving via pink and magenta, because the blend
        // started at 0° and travelled 240°. Blue's own hue is the only hue in play.
        var blue = new RgbColor(0f, 0f, 1f);
        for (float t = 0f; t <= 1f; t += 0.05f)
        {
            var (h, s, _) = RgbColor.ToHsv(RgbColor.LerpHsv(RgbColor.White, blue, t));
            if (s > 0.01f)
                Separation(h, 240f).Should().BeLessThan(0.5f, $"at t={t:0.00}");
        }
    }

    [Fact]
    public void LerpHsv_BlueToWhite_StaysOnBlue()
    {
        var blue = new RgbColor(0f, 0f, 1f);
        for (float t = 0f; t <= 1f; t += 0.05f)
        {
            var (h, s, _) = RgbColor.ToHsv(RgbColor.LerpHsv(blue, RgbColor.White, t));
            if (s > 0.01f)
                Separation(h, 240f).Should().BeLessThan(0.5f, $"at t={t:0.00}");
        }
    }

    [Fact]
    public void LerpHsv_BlackToBlue_HasNoDetour()
    {
        // Black is achromatic too — ToHsv reports saturation 0 for it, so the same guard covers it.
        // Unguarded this ran 0° → 240° the short way, i.e. backwards through magenta, so the midpoint
        // came out with more Red than Blue on a fade that never left blue.
        //
        // Saturation still ramps from 0, because black genuinely has none: the midpoint is a
        // half-saturated blue at half value, which is what fading up out of black looks like. It is
        // the hue that must not move.
        var blue = new RgbColor(0f, 0f, 1f);
        for (float t = 0f; t <= 1f; t += 0.05f)
        {
            var c = RgbColor.LerpHsv(RgbColor.Black, blue, t);
            c.B.Should().BeGreaterThanOrEqualTo(c.R - 0.001f, $"at t={t:0.00}");
            c.R.Should().BeApproximately(c.G, 0.001f, $"neutral share is grey, at t={t:0.00}");
        }
    }

    [Fact]
    public void LerpHsv_BothAchromatic_StaysGrey()
    {
        var mid = RgbColor.LerpHsv(RgbColor.Black, RgbColor.White, 0.5f);
        mid.R.Should().BeApproximately(0.5f, 0.001f);
        mid.G.Should().BeApproximately(0.5f, 0.001f);
        mid.B.Should().BeApproximately(0.5f, 0.001f);
    }

    [Fact]
    public void LerpHsv_TwoChromaticEnds_StillTakesTheShortWay()
    {
        // The guard must not disturb the ordinary case: neither end is achromatic here, so hue
        // interpolates as before — 350° → 10° crosses 0° rather than unwinding the wheel.
        var a = RgbColor.FromHsv(350f, 1f, 1f);
        var b = RgbColor.FromHsv(10f,  1f, 1f);
        var (h, _, _) = RgbColor.ToHsv(RgbColor.LerpHsv(a, b, 0.5f));
        Separation(h, 0f).Should().BeLessThan(0.5f);
    }

    // Absolute angular distance between two hues, accounting for the wrap at 0°.
    private static float Separation(float a, float b)
    {
        float d = Math.Abs(a - b) % 360f;
        return d > 180f ? 360f - d : d;
    }
}


public class ColorMathDecomposeTests
{
    // Test RGBLA decomposition through WashPayload (public API)
    private static WashPayload Decompose(RgbColor color)
    {
        var service = RigService.CreateDefault();
        var wash    = service.CurrentRig.Fixtures.First(f => f.Name == "WL");
        var intent  = new RigIntent
        {
            Sequence   = 1,
            ProducedAt = DateTimeOffset.UtcNow,
            Fixtures   = new Dictionary<Guid, FixtureIntent>
            {
                [wash.Id] = new FixtureIntent { IsActive = true, Dimmer = 1f, Color = color, UV = 0f },
            },
        };
        var ff = service.Render(intent).FixtureFrames.First(f => f.FixtureId == wash.Id);
        return (WashPayload)ff.Payload!;
    }

    // — Colours with no yellow content get no help —
    //
    // Decomposition keys off min(R, G), so every colour missing either Red or Green passes
    // through untouched. These cases are what keeps the decomposition from distorting hues
    // the extra emitters cannot reach.

    [Theory]
    [InlineData(1f, 0f, 0f)] // red
    [InlineData(0f, 1f, 0f)] // green
    [InlineData(0f, 0f, 1f)] // blue
    [InlineData(0f, 1f, 1f)] // cyan
    [InlineData(1f, 0f, 1f)] // magenta
    public void NoYellowContent_NoLimeNoAmber(float r, float g, float b)
    {
        var p = Decompose(new RgbColor(r, g, b));
        p.Lime.Should().Be(0f);
        p.Amber.Should().Be(0f);
    }

    [Theory]
    [InlineData(1f, 0f, 0f)]
    [InlineData(0f, 1f, 0f)]
    [InlineData(0f, 0f, 1f)]
    [InlineData(0f, 1f, 1f)]
    [InlineData(1f, 0f, 1f)]
    public void NoYellowContent_RgbUnchanged(float r, float g, float b)
    {
        var p = Decompose(new RgbColor(r, g, b));
        p.R.Should().BeApproximately(r, 0.001f);
        p.G.Should().BeApproximately(g, 0.001f);
        p.B.Should().BeApproximately(b, 0.001f);
    }

    // — Yellow content routes to Lime and Amber —

    [Fact]
    public void Yellow_SplitsEvenlyBetweenLimeAndAmber()
    {
        // Neither Red nor Green dominates, so neither emitter is favoured.
        var p = Decompose(new RgbColor(1f, 1f, 0f));
        p.Lime.Should().BeApproximately(0.25f, 0.001f);
        p.Amber.Should().BeApproximately(0.25f, 0.001f);
        p.R.Should().BeApproximately(0.5f, 0.001f, "half the yellow comes out of Red");
        p.G.Should().BeApproximately(0.5f, 0.001f, "the other half comes out of Green");
        p.B.Should().Be(0f);
    }

    [Fact]
    public void Orange_FavoursAmber()
    {
        var p = Decompose(new RgbColor(1f, 0.5f, 0f));
        p.Amber.Should().BeGreaterThan(p.Lime, "Red-dominant hues lean on the warmer emitter");
        p.Amber.Should().BeApproximately(0.1667f, 0.001f);
        p.Lime.Should().BeApproximately(0.0833f, 0.001f);
    }

    [Fact]
    public void Chartreuse_FavoursLime()
    {
        var p = Decompose(new RgbColor(0.5f, 1f, 0f));
        p.Lime.Should().BeGreaterThan(p.Amber, "Green-dominant hues lean on the cooler emitter");
        p.Lime.Should().BeApproximately(0.1667f, 0.001f);
        p.Amber.Should().BeApproximately(0.0833f, 0.001f);
    }

    [Fact]
    public void WarmRed_GetsAmberBiasedHelp()
    {
        var p = Decompose(new RgbColor(1f, 0.3f, 0.1f));
        p.Amber.Should().BeGreaterThan(0f);
        p.Lime.Should().BeGreaterThan(0f);
        p.Amber.Should().BeGreaterThan(p.Lime);
        p.B.Should().BeApproximately(0.1f, 0.001f, "Blue is untouched at the current white point");
    }

    // — The case this was built for —

    [Fact]
    public void LowSaturation_RecruitsBothEmitters()
    {
        // HSV(hue 0, S 0.35, V 1) — a desaturated colour, which is the case the decomposition
        // exists for: an RGB-only wash renders these as thin white. No catalog colour profile
        // sits this low any more — the floor is 0.65 — but Studio tuning and Manual both reach
        // here, so the arithmetic still has to hold across the whole input range.
        var p = Decompose(new RgbColor(1f, 0.65f, 0.65f));
        p.Lime.Should().BeGreaterThan(0f);
        p.Amber.Should().BeGreaterThan(0f);
        p.Amber.Should().BeGreaterThan(p.Lime, "the hue is still red-dominant");
        (p.Lime + p.Amber).Should().BeApproximately(0.325f, 0.001f,
            "at low saturation the yellow content is most of the colour, so a large share of it moves off the RGB dice");
    }

    [Fact]
    public void White_RecruitsBothEmittersEqually()
    {
        var p = Decompose(RgbColor.White);
        p.Lime.Should().BeApproximately(0.25f, 0.001f);
        p.Amber.Should().BeApproximately(0.25f, 0.001f);
        p.B.Should().Be(1f, "Blue is untouched at the current white point");
    }

    // — Invariants —

    [Theory]
    [InlineData(1f, 1f, 1f)]
    [InlineData(1f, 1f, 0f)]
    [InlineData(1f, 0.5f, 0.25f)]
    [InlineData(0.2f, 0.9f, 0.4f)]
    [InlineData(0.05f, 0.05f, 0.05f)]
    public void ExtractionNeverExceedsYellowContent(float r, float g, float b)
    {
        var p = Decompose(new RgbColor(r, g, b));

        // Substitution is bounded by what Lime and Amber can actually stand in for, which is why
        // no channel can be driven negative.
        (p.Lime + p.Amber).Should().BeLessThanOrEqualTo(Math.Min(r, g) + 0.001f);
        p.R.Should().BeGreaterThanOrEqualTo(0f);
        p.G.Should().BeGreaterThanOrEqualTo(0f);
        p.B.Should().BeGreaterThanOrEqualTo(0f);
    }

    // — Red is neutral —
    //
    // An earlier release multiplied the Wash's Red channel by 1.4 to compensate for a weak red die
    // observed on the rig. That coefficient was unmeasured and has been removed: Red is passed at the
    // drive the palette asked for, like every other emitter. These tests pin that neutrality, in both
    // branches of the decomposition, so a per-emitter weight can only come back deliberately.

    [Theory]
    [InlineData(0.1f)]
    [InlineData(0.5f)]
    [InlineData(0.85f)]
    [InlineData(1.0f)]
    public void PureRed_PassesThroughAtTheRequestedDrive(float level)
    {
        // No yellow content (G = 0): the early-return branch.
        var p = Decompose(new RgbColor(level, 0f, 0f));
        p.R.Should().BeApproximately(level, 0.0001f);
        p.G.Should().Be(0f);
        p.B.Should().Be(0f);
        p.Lime.Should().Be(0f);
        p.Amber.Should().Be(0f);
    }

    [Fact]
    public void RedAt85Percent_IsNotLiftedToTheCeiling()
    {
        // The catalogue's Brightness is 0.85: a red at that level must stay distinguishable from full red.
        var catalogue = Decompose(new RgbColor(0.85f, 0f, 0f));
        var full      = Decompose(new RgbColor(1f, 0f, 0f));
        catalogue.R.Should().BeLessThan(full.R);
    }

    [Fact]
    public void WarmRed_RedChannelIsRequestedMinusExtraction_Exactly()
    {
        // The extraction branch: Red keeps exactly what Lime/Amber did not take.
        var p = Decompose(new RgbColor(0.5f, 0.15f, 0.05f));
        float extract = 0.15f * 0.5f; // min(R, G) × SubstitutionDepth (0.5)
        p.R.Should().BeApproximately(0.5f - extract, 0.0001f);
        p.G.Should().BeApproximately(0.15f - extract, 0.0001f);
    }

    [Fact]
    public void EachEmitterIsNeverDrivenAboveWhatTheColourContained()
    {
        // With no gain anywhere, Red + Amber/Lime share never exceeds the requested red + green.
        foreach (var (r, g) in new[] { (1f, 1f), (1f, 0.5f), (0.85f, 0.85f), (0.3f, 1f) })
        {
            var p = Decompose(new RgbColor(r, g, 0f));
            p.R.Should().BeLessThanOrEqualTo(r + 0.0001f);
            p.G.Should().BeLessThanOrEqualTo(g + 0.0001f);
            (p.R + p.G + p.Lime + p.Amber).Should().BeLessThanOrEqualTo(r + g + 0.0001f);
        }
    }

    [Fact]
    public void UvAlwaysZeroFromDecompose()
    {
        // UV = 0 passed → UV should be 0 even for colors that might seem UV-relevant
        var p = Decompose(new RgbColor(1f, 0.5f, 0.2f));
        p.UV.Should().Be(0f, "UV is assigned from FixtureIntent.UV, not from color decomposition");
    }

    [Fact]
    public void Black_ReturnsAllZero()
    {
        var p = Decompose(RgbColor.Black);
        p.R.Should().Be(0f);
        p.G.Should().Be(0f);
        p.B.Should().Be(0f);
        p.Lime.Should().Be(0f);
        p.Amber.Should().Be(0f);
        p.UV.Should().Be(0f);
    }

    [Fact]
    public void AllChannelsClamped()
    {
        // Over-bright input should produce clamped channels
        var p = Decompose(new RgbColor(2f, 2f, 2f));
        p.R.Should().BeLessThanOrEqualTo(1f);
        p.G.Should().BeLessThanOrEqualTo(1f);
        p.B.Should().BeLessThanOrEqualTo(1f);
        p.Lime.Should().BeLessThanOrEqualTo(1f);
        p.Amber.Should().BeLessThanOrEqualTo(1f);
    }
}
