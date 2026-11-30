namespace Aurora.Rig.Tests;

/// <summary>
/// The active rig after Spider C was retired and the Pixel Bar took the centre-stage slot and its patch.
/// </summary>
public class ActiveRigTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static readonly FixtureProfileStore Profiles = new();

    private static (string Name, int Start, int End) Range(FixtureInstance f) =>
        (f.Name, f.StartAddress, f.StartAddress + Profiles.GetProfile(f.ProfileId).ChannelCount - 1);

    [Fact]
    public void SpiderC_isNotInTheActiveRig()
    {
        Rig.Fixtures.Should().NotContain(f => f.Name == "Spider C");
        Rig.Fixtures.Should().NotContain(f => f.Placement.Zone == FixtureMountZone.CurtainCenter);
        Rig.Fixtures.Should().NotContain(f => f.GroupIds.Contains(FixtureGroup.Curtain));
        Rig.Groups.Should().NotContain(g => g.GroupId == FixtureGroup.Curtain);
        Rig.Fixtures.Should().HaveCount(13);
    }

    [Fact]
    public void SpiderLAndR_areUnchanged()
    {
        var spiders = Rig.Fixtures.Where(f => f.ProfileId == FixtureProfileStore.SpiderProfileId).ToList();

        spiders.Select(f => (f.Name, f.StartAddress)).Should().Equal(("Spider L", 100), ("Spider R", 150));
        spiders.Should().OnlyContain(f => f.GroupIds.Contains(FixtureGroup.Spiders));
    }

    [Fact]
    public void ThePixelBar_takes300To349_andHazeStaysAt510()
    {
        Range(Rig.Fixtures.Single(f => f.Name == "Pixel Bar")).Should().Be(("Pixel Bar", 300, 349));
        Range(Rig.Fixtures.Single(f => f.Name == "Haze")).Should().Be(("Haze", 510, 511));
    }

    [Fact]
    public void NoTwoFixturesShareAChannel_andAllFitTheUniverse()
    {
        var ranges = Rig.Fixtures.Select(Range).OrderBy(r => r.Start).ToList();

        for (int i = 1; i < ranges.Count; i++)
            ranges[i].Start.Should().BeGreaterThan(ranges[i - 1].End, $"{ranges[i - 1].Name} and {ranges[i].Name} must not overlap");
        ranges.Max(r => r.End).Should().BeLessThanOrEqualTo(512);
        ranges.Min(r => r.Start).Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public void TheActiveRig_passesTheValidator()
    {
        new RigValidator().Validate(Rig, Profiles).IsValid.Should().BeTrue();
    }
}
