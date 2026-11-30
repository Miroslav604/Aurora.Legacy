namespace Aurora.Show.Tests;

/// <summary>
/// M1 — the Pixel Bar in the room-brightness budget: governed, weighted (provisionally), counted from its
/// actual eight-zone output, scaled by the same enforcer, and the normalisation consequence stated and pinned.
/// </summary>
public sealed class PixelBarBudgetTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static readonly FixtureInstance Bar  = Rig.Fixtures.Single(f => f.Name == "Pixel Bar");
    private static readonly FixtureInstance Wash = Rig.Fixtures.Single(f => f.Name == "WL");
    private static readonly RoomBrightnessBudget Budget = new() { Enabled = true };
    private const float Tol = 1e-4f;

    private static FixtureIntent Solid(RgbColor color, float dimmer = 1f) =>
        new() { IsActive = true, Dimmer = dimmer, Color = color };

    private static FixtureIntent Zones(float dimmer, params RgbColor[] zones) =>
        new() { IsActive = true, Dimmer = dimmer, SegmentColors = zones };

    private static RgbColor[] OneLit(RgbColor on, int index = 3) =>
        Enumerable.Range(0, 8).Select(i => i == index ? on : RgbColor.Black).ToArray();

    private static float Contribution(FixtureIntent intent, RoomBrightnessBudget? budget = null) =>
        RoomBrightnessModel.Contribution(Bar, intent, budget ?? Budget);

    // ── Governed and weighted ──────────────────────────────────────────────

    [Fact]
    public void ThePixelBar_isGoverned_withAProvisionalDefaultWeight()
    {
        RoomBrightnessModel.Governs(Bar).Should().BeTrue();
        new RoomBrightnessBudget().PixelBarWeight.Should().Be(2.0f,
            "provisional: the ratio of LED count to a wash (24 x 18 W against 12 x 18 W), never measured on the rig");
        RoomBrightnessModel.WeightOf(Bar, Budget).Should().Be(2.0f);
    }

    [Fact]
    public void APerFixtureWeight_overridesTheFamilyWeight_andNegativeIsClampedToZero()
    {
        var overridden = Budget with { FixtureWeights = new Dictionary<string, float> { ["Pixel Bar"] = 0.5f } };
        RoomBrightnessModel.WeightOf(Bar, overridden).Should().Be(0.5f);
        RoomBrightnessModel.WeightOf(Wash, overridden).Should().Be(1f, "other families are unaffected");

        RoomBrightnessModel.WeightOf(Bar, Budget with { PixelBarWeight = -3f }).Should().Be(0f);
    }

    // ── Contribution comes from the eight zones ────────────────────────────

    [Fact]
    public void ASolidWhiteBar_atFullDimmer_contributesItsWholeWeight()
    {
        Contribution(Solid(RgbColor.White)).Should().BeApproximately(2.0f, Tol);
    }

    [Fact]
    public void OneLitZone_contributesAnEighthOfASolidBar()
    {
        var eight = Enumerable.Repeat(RgbColor.White, 8).ToArray();
        float solid = Contribution(Zones(1f, eight));
        float one   = Contribution(Zones(1f, OneLit(RgbColor.White)));

        one.Should().BeApproximately(solid / 8f, Tol);
        one.Should().BeLessThan(solid);
        solid.Should().BeApproximately(Contribution(Solid(RgbColor.White)), Tol,
            "eight explicit zones equal to the solid colour are the same output");
    }

    [Fact]
    public void FullyDarkZones_contributeNothing()
    {
        Contribution(Zones(1f, Enumerable.Repeat(RgbColor.Black, 8).ToArray())).Should().Be(0f);
        Contribution(Solid(RgbColor.Black)).Should().Be(0f);
    }

    [Fact]
    public void AShortZoneList_pads_withDarkZones()
    {
        Contribution(Zones(1f, RgbColor.White)).Should().BeApproximately(2.0f / 8f, Tol);
    }

    [Fact]
    public void TheMasterDimmer_scalesTheContribution_linearly()
    {
        Contribution(Solid(RgbColor.White, 0.5f)).Should().BeApproximately(1.0f, Tol);
        Contribution(Solid(RgbColor.White, 0f)).Should().Be(0f);
    }

    [Fact]
    public void AnInactiveBar_orOneCarryingARawOverride_contributesNothing()
    {
        Contribution(new FixtureIntent { IsActive = false, Dimmer = 1f, Color = RgbColor.White }).Should().Be(0f);

        // Raw overrides are left out of the estimate altogether (the renderer ignores the dimmer for them).
        var fixtures = new Dictionary<Guid, FixtureIntent>
        {
            [Bar.Id] = new FixtureIntent { IsActive = true, RawChannels = new byte[50] },
        };
        RoomBrightnessModel.Estimate(fixtures, Rig, Budget).Should().Be(0f);
    }

    [Fact]
    public void UV_addsItsShare_ofTheBarsWeight()
    {
        // Black colour, UV at full: weight x dimmer x UvWeight x (mean UV across the zones).
        Contribution(new FixtureIntent { IsActive = true, Dimmer = 1f, UV = 1f }).Should().BeApproximately(2.0f * 0.15f, Tol);
        Contribution(new FixtureIntent { IsActive = true, Dimmer = 1f, UV = 0.5f }).Should().BeApproximately(2.0f * 0.15f * 0.5f, Tol);
    }

    [Fact]
    public void PerZoneUV_isAveragedOverTheEightZones()
    {
        var oneZone = new FixtureIntent { IsActive = true, Dimmer = 1f, SegmentUv = [1f] };
        Contribution(oneZone).Should().BeApproximately(2.0f * 0.15f / 8f, Tol, "SegmentUv names zone 1 only; the rest take UV (0)");

        var mixed = new FixtureIntent { IsActive = true, Dimmer = 1f, UV = 1f, SegmentUv = [0f, 0f, 0f, 0f] };
        Contribution(mixed).Should().BeApproximately(2.0f * 0.15f * 4f / 8f, Tol, "four zones UV off, four fall back to the fixture-wide UV");
    }

    [Fact]
    public void ExistingFamilies_contributeExactlyAsBefore()
    {
        RoomBrightnessModel.Contribution(Wash, Solid(RgbColor.White), Budget).Should().BeApproximately(1.0f, Tol);
        RoomBrightnessModel.Contribution(Wash, new FixtureIntent { IsActive = true, Dimmer = 1f, UV = 1f }, Budget).Should().BeApproximately(0.15f, Tol);
    }

    // ── Normalisation ──────────────────────────────────────────────────────

    [Fact]
    public void TheBar_joinsTheTotalWeight_andThatShiftsEveryEstimate()
    {
        // Documented consequence of making the bar governed: the estimate is divided by the whole rig's weight,
        // so adding 2.0 to it lowers EVERY estimate - even with the bar dark - for any profile that enables a budget.
        var withoutBar = Rig with { Fixtures = Rig.Fixtures.Where(f => f.Name != "Pixel Bar").ToList() };

        float totalWith    = RoomBrightnessModel.TotalWeight(Rig, Budget);
        float totalWithout = RoomBrightnessModel.TotalWeight(withoutBar, Budget);
        totalWith.Should().BeApproximately(totalWithout + 2.0f, Tol);
        totalWithout.Should().BeApproximately(9.0f, Tol, "6 washes + the spot (0.6) + 2 spiders (1.2 each)");

        var lit = new Dictionary<Guid, FixtureIntent> { [Wash.Id] = Solid(RgbColor.White) };   // the bar is dark
        float before = RoomBrightnessModel.Estimate(lit, withoutBar, Budget);
        float after  = RoomBrightnessModel.Estimate(lit, Rig, Budget);

        before.Should().BeApproximately(1f / 9f, Tol);
        after.Should().BeApproximately(1f / 11f, Tol);
        after.Should().BeLessThan(before);
    }

    [Fact]
    public void AZeroBarWeight_restoresTheOldNormalisation()
    {
        var noBar = Budget with { PixelBarWeight = 0f };
        var lit   = new Dictionary<Guid, FixtureIntent> { [Wash.Id] = Solid(RgbColor.White) };

        RoomBrightnessModel.TotalWeight(Rig, noBar).Should().BeApproximately(9.0f, Tol);
        RoomBrightnessModel.Estimate(lit, Rig, noBar).Should().BeApproximately(1f / 9f, Tol);
    }

    [Fact]
    public void NoCatalogStageProfile_enablesABudget_soNoVanillaVibeSeesTheShift()
    {
        var all = new List<VibeDefinition>([.. SunsetVibes.All, .. MoonlightVibes.All, .. StarboundVibes.All, .. AfterglowVibes.All]);

        all.Should().HaveCount(32);
        all.Should().OnlyContain(v => v.Stage.Budget == null || !v.Stage.Budget.Enabled);
        StageProfiles.All.Should().OnlyContain(p => p.Budget == null || !p.Budget.Enabled);
    }

    // ── Enforcement ────────────────────────────────────────────────────────

    private static RigIntent Intent(params (FixtureInstance Fixture, FixtureIntent Intent)[] lit) => new()
    {
        Sequence = 1, ProducedAt = DateTimeOffset.UtcNow,
        Fixtures = Rig.Fixtures.ToDictionary(
            f => f.Id,
            f => lit.Where(l => l.Fixture.Id == f.Id).Select(l => l.Intent).DefaultIfEmpty(new FixtureIntent { IsActive = false }).First()),
    };

    [Fact]
    public void OverBudget_theBarsMasterDimmer_isScaledDown_withoutTouchingItsZones()
    {
        var budget = Budget with { MaxBrightness = 0.1f, ReleaseSeconds = 0f };
        var zones  = Enumerable.Repeat(RgbColor.White, 8).ToArray();
        var intent = Intent((Bar, Zones(1f, zones)));

        float estimate = RoomBrightnessModel.Estimate(intent.Fixtures, Rig, budget);
        estimate.Should().BeApproximately(2f / 11f, Tol).And.BeGreaterThan(0.1f);

        var result = new RoomBudgetEnforcer().Apply(intent, Rig, budget, new HashSet<Guid>(), 0.03f);

        result.Fixtures[Bar.Id].Dimmer.Should().BeApproximately(0.1f / estimate, Tol);
        result.Fixtures[Bar.Id].SegmentColors.Should().Equal(zones, "only the master is scaled; colours and patterns are kept");
    }

    [Fact]
    public void UnderBudget_nothingIsScaled()
    {
        var result = new RoomBudgetEnforcer().Apply(Intent((Bar, Solid(RgbColor.White))), Rig, Budget with { MaxBrightness = 0.9f }, new HashSet<Guid>(), 0.03f);
        result.Fixtures[Bar.Id].Dimmer.Should().Be(1f);
    }

    [Fact]
    public void AnExemptBar_isNeitherCountedNorScaled()
    {
        var budget = Budget with { MaxBrightness = 0.01f, ReleaseSeconds = 0f };
        var intent = Intent((Bar, Solid(RgbColor.White)));

        var result = new RoomBudgetEnforcer().Apply(intent, Rig, budget, new HashSet<Guid> { Bar.Id }, 0.03f);

        result.Fixtures[Bar.Id].Dimmer.Should().Be(1f, "a fixture a manual effect forces belongs to the operator");
    }

    [Fact]
    public void ARawOverrideBar_isNotScaled()
    {
        var budget = Budget with { MaxBrightness = 0.01f, ReleaseSeconds = 0f };
        var raw    = new FixtureIntent { IsActive = true, Dimmer = 1f, RawChannels = new byte[50] };
        var intent = Intent((Bar, raw), (Wash, Solid(RgbColor.White)));

        var result = new RoomBudgetEnforcer().Apply(intent, Rig, budget, new HashSet<Guid>(), 0.03f);

        result.Fixtures[Bar.Id].Dimmer.Should().Be(1f);
        result.Fixtures[Wash.Id].Dimmer.Should().BeLessThan(1f, "the wash, which the budget does govern, is");
    }
}
