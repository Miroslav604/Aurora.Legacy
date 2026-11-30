namespace Aurora.Show.Tests;

/// <summary>
/// Phase 1 left the LW2418 <c>Pixel Bar</c> in the default rig but unaddressed by Show. These pin that
/// down: it stays dark under every vanilla Vibe, it lights only when a Stage profile names it, and the
/// golden regression leaves out exactly that one fixture — so excluding it from the historical hashes
/// cannot hide a change to anything else.
/// </summary>
public sealed class PixelBarShowTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static readonly FixtureInstance Bar = Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);

    private static IReadOnlyList<VibeDefinition> AllVibes =>
        [.. SunsetVibes.All, .. MoonlightVibes.All, .. StarboundVibes.All, .. AfterglowVibes.All];

    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ThePixelBar_isTheOnlyFixtureTheGoldenHashLeavesOut()
    {
        // GoldenRegressionTests skips fixtures with this profile id and nothing else (lasers and the
        // atmosphere fixture have always been skipped by what they carry, not by identity).
        Rig.Fixtures.Count(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId).Should().Be(1);
    }

    [Fact]
    public void ThePixelBar_staysDark_underEveryVibeWhoseStageDoesNotNameIt()
    {
        var vibes = AllVibes;
        vibes.Should().HaveCount(32);

        for (int v = 0; v < vibes.Count; v++)
        {
            if (vibes[v].Stage.Fixtures.ContainsKey("Pixel Bar")) continue;   // Catalog V1 names it in many Vibes; see CatalogV1Tests
            var director = new ShowDirector(Rig, v + 1);
            director.SetVibeFromAnyPhase(vibes[v].Name);

            for (int i = 0; i < 900; i++)
            {
                if (i == 300) director.ForceNextLook();
                var fi = director.Tick(new ShowContext { Now = T0.AddMilliseconds(i * 33L) }).Fixtures[Bar.Id];

                // Exactly the intent Show gives a fixture no Stage profile names — not merely "inactive".
                fi.Should().Be(new FixtureIntent { IsActive = false }, $"{vibes[v].Name}, tick {i}");
            }
        }
    }

    [Fact]
    public void ThePixelBar_lightsOnlyWhenAStageProfileNamesIt()
    {
        var vibe     = AllVibes[0];
        var director = new ShowDirector(Rig, 1);
        director.SetVibeFromAnyPhase(vibe.Name);

        var stage = new StageProfile
        {
            Name = "bar",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["Pixel Bar"] = new() { Enabled = true, MinIntensity = 0.8f, MaxIntensity = 0.8f },
            },
        };
        director.SetProfileOverrides(new ProfileOverrides { Stage = stage });

        RigIntent last = null!;
        for (int i = 0; i < 120; i++)
            last = director.Tick(new ShowContext { Now = T0.AddMilliseconds(i * 33L) });

        var fi = last.Fixtures[Bar.Id];
        fi.IsActive.Should().BeTrue("a Stage profile that names the fixture is the only thing that lights it");
        fi.Dimmer.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void RetiredSpiderC_cannotReceiveOutput_evenFromProfilesThatStillAuthorIt()
    {
        // The experimental Motion profile animates the Curtain scope and a Stage profile may still name
        // "Spider C" — both survive in the catalog on purpose. With no such fixture in the rig, neither can
        // produce an intent for it, and Spider L/R stay as dark as the Stage profile leaves them.
        var director = new ShowDirector(Rig, 1);
        director.SetVibeFromAnyPhase(AllVibes[0].Name);
        director.SetProfileOverrides(new ProfileOverrides
        {
            Stage = new StageProfile
            {
                Name = "ghost",
                Fixtures = new Dictionary<string, StageFixtureRules>
                {
                    ["Spider C"] = new() { Enabled = true, MinIntensity = 1f, MaxIntensity = 1f },
                },
            },
            Motion = MotionProfiles.ExperimentalSpiderCCurtainAnimation,
        });

        RigIntent last = null!;
        for (int i = 0; i < 200; i++)
            last = director.Tick(new ShowContext { Now = T0.AddMilliseconds(i * 33L) });

        last.Fixtures.Keys.Should().BeEquivalentTo(Rig.Fixtures.Select(f => f.Id), "Show emits exactly one intent per rig fixture");
        foreach (var spider in Rig.Fixtures.Where(f => f.ProfileId == FixtureProfileStore.SpiderProfileId))
            last.Fixtures[spider.Id].IsActive.Should().BeFalse($"{spider.Name} is not named by the Stage profile");
    }
}
