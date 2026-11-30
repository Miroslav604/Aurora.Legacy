namespace Aurora.Show.Tests;

/// <summary>
/// Emitting a Stage profile — specifically one that names the Pixel Bar, and one that sets per-lens roles.
/// </summary>
public sealed class PixelBarStageSourceTests
{
    private static string Flat(string s) =>
        string.Join(' ', s.Split('\n', '\r').Select(l => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries))));

    [Fact]
    public void AStageProfileWithLensRoles_emits_theRolesItSet()
    {
        // StageFixtureRules.LensRoles is an IReadOnlyList<PaletteRole>. ProfileSource had no case for that list type,
        // but did not throw: a PaletteRole[] is also an IReadOnlyList<int> to the CLR, so it was written as bare
        // numbers (`[0, 0, 0, 0, 2, 2, 2, 2]`) that do not compile as roles. Silent wrong source, which is worse.
        var profile = new StageProfile
        {
            Name = "lens",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["Spider L"] = new() { Enabled = true, LensRoles = LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Accent) },
            },
        };

        string emitted = Flat(ProfileSource.Emit(profile));

        emitted.Should().Contain("LensRoles = [PaletteRole.Primary, PaletteRole.Primary, PaletteRole.Primary, PaletteRole.Primary, "
                               + "PaletteRole.Accent, PaletteRole.Accent, PaletteRole.Accent, PaletteRole.Accent]")
               .And.NotContain("LensRoles = [0", "numbers are not PaletteRole literals - they would not compile when pasted");
    }

    [Fact]
    public void AStageProfileNamingThePixelBar_emits_itsRules()
    {
        var profile = new StageProfile
        {
            Name = "bar",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["Pixel Bar"] = new()
                {
                    Enabled = true, MinIntensity = 0.3f, MaxIntensity = 0.7f, Ceiling = 0.8f,
                    ColorWeights = new ColorWeights { Primary = 0f, Secondary = 1f, Accent = 0f },
                },
            },
        };

        string emitted = Flat(ProfileSource.Emit(profile));

        emitted.Should().Contain("[\"Pixel Bar\"] = new StageFixtureRules")
               .And.Contain("MinIntensity = 0.3f").And.Contain("MaxIntensity = 0.7f").And.Contain("Ceiling = 0.8f")
               .And.Contain("Secondary = 1.0f");
        emitted.Should().NotContain("LensRoles", "the Pixel Bar never carries per-lens roles");
    }

    [Fact]
    public void ABudgetWithAPixelBarWeightAndOverride_emits_both()
    {
        var profile = new StageProfile
        {
            Name = "budget",
            Budget = new RoomBrightnessBudget
            {
                Enabled = true, PixelBarWeight = 1.5f,
                FixtureWeights = new Dictionary<string, float> { ["Pixel Bar"] = 0.5f },
            },
        };

        string emitted = Flat(ProfileSource.Emit(profile));

        emitted.Should().Contain("PixelBarWeight = 1.5f").And.Contain("[\"Pixel Bar\"] = 0.5f");
    }
}
