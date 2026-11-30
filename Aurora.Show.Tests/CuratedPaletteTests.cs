namespace Aurora.Show.Tests;

/// <summary>
/// Curated palette generation (the catalog, selection, repeat avoidance) and its effect on profile matching and
/// authoring output. A curated palette is used exactly; procedural generation must be exactly what it was.
/// </summary>
public sealed class CuratedPaletteTests
{
    private static ColorProfile Curated(params string[] ids) => new()
    {
        Name = "curated", Generation = PaletteGeneration.Curated, Palettes = ids,
    };

    private static List<ColorPalette> Looks(ColorEngine engine, ColorProfile profile, int count) =>
        Enumerable.Range(0, count).Select(_ => engine.Generate(profile)).ToList();

    // ── The catalog ────────────────────────────────────────────────────────

    [Fact]
    public void Catalog_isModest_andEveryEntryIsComplete()
    {
        CuratedPalettes.All.Count.Should().BeInRange(12, 20);

        foreach (var p in CuratedPalettes.All)
        {
            p.Id.Should().MatchRegex("^[a-z]+(-[a-z]+)*$", "stable kebab-case key");
            p.Name.Should().NotBeNullOrWhiteSpace();
            p.Relationship.Should().NotBeNullOrWhiteSpace();
            p.Description.Should().NotBeNullOrWhiteSpace();

            foreach (var role in new[] { p.Primary, p.Secondary, p.Accent })
            {
                role.Hue.Should().BeInRange(0f, 359.99f, p.Id);
                role.Saturation.Should().BeInRange(0f, 1f, p.Id);
                role.Value.Should().BeInRange(0f, 1f, p.Id);
            }
        }
    }

    [Fact]
    public void Catalog_identifiersAndNamesAreUnique_andNoTwoPalettesAreTheSame()
    {
        CuratedPalettes.All.Select(p => p.Id).Should().OnlyHaveUniqueItems();
        CuratedPalettes.All.Select(p => p.Name).Should().OnlyHaveUniqueItems();
        CuratedPalettes.All.Select(p => (p.Primary, p.Secondary, p.Accent)).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Catalog_isNotTiedToPartyPhases()
    {
        foreach (var p in CuratedPalettes.All)
            foreach (var phase in new[] { "sunset", "moonlight", "starbound", "afterglow" })
            {
                (p.Id + " " + p.Name + " " + p.Description + " " + p.Relationship).ToLowerInvariant()
                    .Should().NotContain(phase, "phases describe the party's progression, not a colour family");
            }
    }

    [Fact]
    public void NewProfiles_startVivid_andFullValue_whileTheCatalogStatesItsOwn()
    {
        new ColorProfile().Saturation.Should().Be(0.9f);
        new ColorProfile().Brightness.Should().Be(1f);

        // Every catalog profile spells its values out (so the new defaults reach none of them), and the range they use is
        // wider than Studio's 80–100% saturation slider — which is why a profile's own value is carried, not clamped.
        ColorProfiles.All.Should().OnlyContain(p => p.Brightness == 0.85f);
        ColorProfiles.All.Min(p => p.Saturation).Should().BeApproximately(0.60f, 1e-4f);
        ColorProfiles.All.Max(p => p.Saturation).Should().BeApproximately(0.95f, 1e-4f);
        ColorProfiles.All.Count(p => p.Saturation < 0.80f).Should().BeGreaterThan(0);
    }

    [Fact]
    public void TheColorProfile_canStillHoldTheWholeSaturationRange()
    {
        foreach (var s in new[] { 0f, 0.35f, 0.6f, 1f })
            ProfileValues.Equal(new ColorProfile { Saturation = s }, new ColorProfile { Saturation = s }).Should().BeTrue();
        new ColorProfile { Saturation = 0.35f }.HasSameSettingsAs(new ColorProfile { Saturation = 0.9f }).Should().BeFalse();
    }

    [Fact]
    public void Catalog_hasEnoughSpiderDistinctPalettes_andAlsoWashLeaningOnes()
    {
        CuratedPalettes.All.Count(p => p.SpiderDistinct).Should().BeGreaterThanOrEqualTo(5);
        CuratedPalettes.All.Count(p => !p.SpiderDistinct).Should().BeGreaterThanOrEqualTo(3, "close relationships have their place on washes");
    }

    [Fact]
    public void Find_andResolve()
    {
        CuratedPalettes.Find("candy")!.Name.Should().Be("Candy");
        CuratedPalettes.Find("nope").Should().BeNull();

        CuratedPalettes.Resolve([]).Should().Equal(CuratedPalettes.All, "empty enables everything");
        CuratedPalettes.Resolve(["tropical", "candy"]).Select(p => p.Id).Should().Equal(
            CuratedPalettes.All.Select(p => p.Id).Where(id => id is "candy" or "tropical"), "catalog order, whatever order they were listed in");
        CuratedPalettes.Resolve(["candy", "no-such"]).Select(p => p.Id).Should().Equal("candy");
        CuratedPalettes.Resolve(["no-such"]).Should().Equal(CuratedPalettes.All, "a stale id must not leave a Vibe with no colours");
    }

    // ── Spider compatibility, through the real renderer ────────────────────

    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();

    /// <summary>
    /// Renders a palette's three roles through Rig's Spider renderer and reports which emitters each lens drove, as a bit set
    /// (1=R, 2=G, 4=B, 8=W). The Spider mixes emitters, so a lens may light several.
    /// </summary>
    private static int[] SpiderEmitters(ColorPalette palette) => SpiderLenses(palette).Select(Emitter).ToArray();

    private static SpiderLensValue[] SpiderLenses(ColorPalette palette)
    {
        var rig = RigService.CreateDefault();
        var spider = rig.CurrentRig.Fixtures.First(f => f.Name == "Spider L");
        var intent = new RigIntent
        {
            Sequence = 1,
            ProducedAt = DateTimeOffset.UtcNow,
            Fixtures = new Dictionary<Guid, FixtureIntent>
            {
                [spider.Id] = new FixtureIntent
                {
                    IsActive = true, Dimmer = 1f,
                    SegmentColors = [palette.Primary, palette.Secondary, palette.Accent, RgbColor.Black, RgbColor.Black, RgbColor.Black, RgbColor.Black, RgbColor.Black],
                },
            },
        };

        var payload = (SpiderPayload)rig.Render(intent).FixtureFrames.First(f => f.FixtureId == spider.Id).Payload!;
        return [payload.Lenses.A1, payload.Lenses.A2, payload.Lenses.A3];
    }

    private static int Emitter(SpiderLensValue v) =>
        (v.R > 0f ? 1 : 0) | (v.G > 0f ? 2 : 0) | (v.B > 0f ? 4 : 0) | (v.White > 0f ? 8 : 0);

    [Fact]
    public void EverySpiderDistinctPalette_stillRendersItsThreeRolesAsThreeDifferentLenses()
    {
        // SpiderDistinct was defined for the old one-emitter-per-lens renderer. The Spider now mixes emitters, so a palette
        // not flagged distinct may well render distinct too; the flag's promise is therefore one-directional here (and a candidate for retirement in the Show redesign).
        foreach (var p in CuratedPalettes.All.Where(p => p.Id != "all-black" && p.SpiderDistinct))   // all-black lights no emitter by design (CatalogV1Tests)
        {
            var lenses = SpiderLenses(p.ToColorPalette());

            lenses.Distinct().Count().Should().Be(3, $"{p.Id}: the three roles must render as three different lens colours");
        }
    }

    [Fact]
    public void ASpiderDistinctPalette_gives_each_role_its_own_emitter_andTheCoordinationHoldsAcrossWashes()
    {
        var palette = CuratedPalettes.Find("primary-triad")!.ToColorPalette();

        SpiderEmitters(palette).Should().Equal(1, 2, 4);

        // Roles keep their meaning across families: a wash assigned Primary and a Spider assigned Secondary
        // each get that palette role's colour, whatever the palette.
        var stage = new StageProfile
        {
            Name = "roles",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"]       = new() { Enabled = true, MinIntensity = 0.5f, MaxIntensity = 0.5f, ColorWeights = new ColorWeights { Primary = 1, Secondary = 0, Accent = 0 } },
                ["Spider L"] = new() { Enabled = true, MinIntensity = 0.5f, MaxIntensity = 0.5f, ColorWeights = new ColorWeights { Primary = 0, Secondary = 1, Accent = 0 } },
                ["Spot"]     = new() { Enabled = true, MinIntensity = 0.5f, MaxIntensity = 0.5f, ColorWeights = new ColorWeights { Primary = 0, Secondary = 0, Accent = 1 } },
            },
        };
        var engine = new StageEngine();
        var plan   = engine.Plan(stage, Rig);
        var (colors, _, _, _) = engine.BuildColorMap(plan, palette, Rig);

        colors[Rig.Fixtures.First(f => f.Name == "WL").Id].Should().Be(palette.Primary);
        colors[Rig.Fixtures.First(f => f.Name == "Spider L").Id].Should().Be(palette.Secondary);
        colors[Rig.Fixtures.First(f => f.Name == "Spot").Id].Should().Be(palette.Accent);
    }

    // ── Curated generation ─────────────────────────────────────────────────

    [Fact]
    public void Curated_outputIsExactlyTheAuthoredPalette()
    {
        var triad = new ColorEngine(new Random(1)).Generate(Curated("primary-triad"));

        triad.Primary.Should().Be(new RgbColor(1f, 0f, 0f));
        triad.Secondary.Should().Be(new RgbColor(0f, 1f, 0f));
        triad.Accent.Should().Be(new RgbColor(0f, 0f, 1f));
        triad.PrimaryHue.Should().Be(0f);
        triad.SecondaryHue.Should().Be(120f);
        triad.AccentHue.Should().Be(240f);

        foreach (var p in CuratedPalettes.All)
        {
            var made = new ColorEngine(new Random(2)).Generate(Curated(p.Id));
            made.Should().Be(p.ToColorPalette(), p.Id);
            made.Primary.Should().Be(ColorEngine.HsvToRgb(p.Primary.Hue, p.Primary.Saturation, p.Primary.Value));
            made.AccentHue.Should().Be(p.Accent.Hue);
        }
    }

    [Fact]
    public void Curated_ignoresEveryProceduralSetting()
    {
        var plain = Curated("candy", "tropical", "red-alert");
        var noisy = plain with
        {
            Saturation = 0.1f, Brightness = 0.2f, Harmony = ColorHarmony.Monochrome, Progression = HueProgression.Random,
            DriftSpeed = HueStep.Fast,
        };

        Looks(new ColorEngine(new Random(9)), noisy, 40).Should().Equal(Looks(new ColorEngine(new Random(9)), plain, 40));
    }

    [Fact]
    public void Curated_selectionStaysInsideTheEnabledSubset_andReachesEveryMember()
    {
        string[] subset = ["candy", "tropical", "marigold"];
        var seen = new HashSet<string>();
        var engine = new ColorEngine(new Random(3));

        foreach (var look in Looks(engine, Curated(subset), 300))
            seen.Add(CuratedPalettes.All.Single(p => p.ToColorPalette() == look).Id);

        seen.Should().BeEquivalentTo(subset);
    }

    [Fact]
    public void Curated_oneSpecificPalette_isAlwaysThatPalette()
    {
        Looks(new ColorEngine(new Random(4)), Curated("fire-and-ice"), 50)
            .Should().OnlyContain(l => l == CuratedPalettes.Find("fire-and-ice")!.ToColorPalette());
    }

    [Fact]
    public void Curated_isEquallyLikely_byDefault()
    {
        var counts = new Dictionary<string, int>();
        foreach (var look in Looks(new ColorEngine(new Random(5)), Curated(), 3200))
        {
            string id = CuratedPalettes.All.Single(p => p.ToColorPalette() == look).Id;
            counts[id] = counts.GetValueOrDefault(id) + 1;
        }

        counts.Keys.Should().BeEquivalentTo(CuratedPalettes.All.Select(p => p.Id));
        foreach (var (id, n) in counts) n.Should().BeInRange(140, 260, $"{id}: 200 expected of 3200");
    }

    [Fact]
    public void Curated_neverPlaysThesamePaletteTwiceRunning_whenThereIsAChoice()
    {
        var all = Looks(new ColorEngine(new Random(6)), Curated(), 2000);
        for (int i = 1; i < all.Count; i++) all[i].Should().NotBe(all[i - 1], $"look {i}");

        var two = Looks(new ColorEngine(new Random(6)), Curated("candy", "tropical"), 20);
        for (int i = 1; i < two.Count; i++) two[i].Should().NotBe(two[i - 1], "with two to choose from, they alternate");
    }

    [Theory]
    [InlineData(PaletteGeneration.Procedural)]
    [InlineData(PaletteGeneration.Curated)]
    public void SeededGeneration_isDeterministic(PaletteGeneration mode)
    {
        var profile = new ColorProfile
        {
            Generation = mode, Progression = HueProgression.Random,            Saturation = 0.8f, Brightness = 0.85f, Harmony = ColorHarmony.Triadic,
        };

        Looks(new ColorEngine(new Random(77)), profile, 80).Should().Equal(Looks(new ColorEngine(new Random(77)), profile, 80));
        Looks(new ColorEngine(new Random(77)), profile, 80).Should().NotEqual(Looks(new ColorEngine(new Random(78)), profile, 80));
    }

    // ── Compatibility ──────────────────────────────────────────────────────

    [Fact]
    public void EveryExistingProfile_isStillProcedural_withNoPaletteSet()
    {
        ColorProfiles.All.Where(p => !p.Name.StartsWith("Curated")).Should().OnlyContain(p => p.Generation == PaletteGeneration.Procedural && p.Palettes.Count == 0);   // Catalog V1 adds the Curated* profiles
        ColorProfiles.All.Where(p => p.Name.StartsWith("Curated")).Should().HaveCount(8).And.OnlyContain(p => p.Generation == PaletteGeneration.Curated && p.Palettes.Count > 0);

        var vibes = SunsetVibes.All.Concat(MoonlightVibes.All).Concat(StarboundVibes.All).Concat(AfterglowVibes.All).ToList();
        vibes.Should().HaveCount(32);
        new ColorProfile().Generation.Should().Be(PaletteGeneration.Procedural);
    }

    [Fact]
    public void Procedural_isUnchanged_whateverTheCuratedFieldsSay()
    {
        var plain = new ColorProfile { DriftSpeed = HueStep.Medium, Harmony = ColorHarmony.Triadic, Saturation = 0.8f, Brightness = 0.85f };
        var set   = plain with { Palettes = ["candy"] };

        Looks(new ColorEngine(new Random(21)), set, 60).Should().Equal(Looks(new ColorEngine(new Random(21)), plain, 60));
    }

    [Fact]
    public void SeedHue_alwaysAgreesWithThePaletteJustProduced_inEveryMode()
    {
        foreach (var profile in new[] { Curated(), new ColorProfile { Progression = HueProgression.Random }, new ColorProfile { Saturation = 0.8f, Brightness = 0.8f } })
        {
            var engine = new ColorEngine(new Random(22));
            for (int i = 0; i < 40; i++)
            {
                var look = engine.Generate(profile);
                engine.SeedHue.Should().BeApproximately(look.PrimaryHue, 1e-3f, profile.Generation.ToString());
            }
        }
    }

    [Fact]
    public void SwitchingFromCuratedToProcedural_carriesOnFromTheCuratedPrimary()
    {
        var engine = new ColorEngine(new Random(23));
        var curated = engine.Generate(Curated("primary-triad"));
        var next = engine.Generate(new ColorProfile { DriftSpeed = HueStep.Slow, Saturation = 1f, Brightness = 1f });

        ((next.PrimaryHue - curated.PrimaryHue + 360f) % 360f).Should().BeInRange(10f, 30f);
    }

    // ── Preview ────────────────────────────────────────────────────────────

    [Fact]
    public void Simulate_curatedSamplesThePool_withoutImmediateRepeats()
    {
        var future = ColorEngine.Simulate(0f, Curated("candy", "tropical", "marigold"), 50, rng: new Random(31));

        future.Should().HaveCount(50);
        future.Should().OnlyContain(f => new[] { "candy", "tropical", "marigold" }.Any(id => CuratedPalettes.Find(id)!.ToColorPalette() == f));
        for (int i = 1; i < future.Count; i++) future[i].Should().NotBe(future[i - 1]);
    }

    // ── Authoring output and Studio matching ───────────────────────────────

    [Fact]
    public void ProfileSource_emitsCuratedProfiles()
    {
        string curated = ProfileSource.Emit(Curated("candy", "tropical"));
        static string Flat(string s) => string.Join(' ', s.Split('\n', '\r').Select(l => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries))));

        Flat(curated).Should().Contain("Generation = PaletteGeneration.Curated").And.Contain("Palettes = [\"candy\", \"tropical\"]");
        curated.Should().Contain("Curated palettes (2 chosen)");
    }

    [Fact]
    public void ProfileSource_describesProceduralProfilesExactlyAsBefore()
    {
        string emitted = ProfileSource.Emit(new ColorProfile { DriftSpeed = HueStep.Slow, Harmony = ColorHarmony.Analogous, Saturation = 0.7f, Brightness = 0.85f });

        emitted.Should().Contain("Saturation 0.70, Brightness 0.85. Slow drift. Analogous.");
    }

    [Fact]
    public void ProfileMatching_comparesOnlyWhatTheModeReads()
    {
        var proc = new ColorProfile { DriftSpeed = HueStep.Slow, Harmony = ColorHarmony.Analogous, Saturation = 0.7f, Brightness = 0.85f };
        proc.HasSameSettingsAs(proc with { Name = "other", Palettes = ["candy"] }).Should().BeTrue("curated fields are invisible to a procedural profile");
        proc.HasSameSettingsAs(proc with { Saturation = 0.8f }).Should().BeFalse();
        proc.HasSameSettingsAs(proc with { Generation = PaletteGeneration.Curated }).Should().BeFalse("a different mode is a different profile");
        (proc with { Progression = HueProgression.Random }).HasSameSettingsAs(proc).Should().BeFalse();
        proc.HasSameSettingsAs(proc with { DriftSpeed = HueStep.Fast }).Should().BeFalse();

        var cur = Curated("candy", "tropical");
        cur.HasSameSettingsAs(Curated("tropical", "candy")).Should().BeTrue("order of enabling does not matter");
        cur.HasSameSettingsAs(Curated("candy")).Should().BeFalse();
        Curated().HasSameSettingsAs(Curated(CuratedPalettes.All.Select(p => p.Id).ToArray())).Should().BeTrue("none listed and all listed enable the same thing");
        cur.HasSameSettingsAs(cur with { Saturation = 0.1f, Harmony = ColorHarmony.Monochrome }).Should().BeTrue("a curated profile reads neither");

    }

    // ── Scope ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("StageEngine.cs")]
    [InlineData("MotionEngine.cs")]
    [InlineData("TransitionEngine.cs")]
    [InlineData("EffectsEngine.cs")]
    public void NoOtherEngine_knowsTheCuratedCatalog(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Aurora.Show", "Engines"))) dir = dir.Parent;
        string text = File.ReadAllText(Path.Combine(dir!.FullName, "Aurora.Show", "Engines", file));

        text.Should().NotContain("CuratedPalette").And.NotContain("PaletteGeneration", "Color alone generates colours");
    }

    [Fact]
    public void TheColorEngine_stillHoldsNoClock()
    {
        var banned = new[] { typeof(DateTime), typeof(DateTimeOffset), typeof(TimeSpan), typeof(System.Diagnostics.Stopwatch) };
        var flags  = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        foreach (var field in typeof(ColorEngine).GetFields(flags))
            banned.Should().NotContain(field.FieldType, field.Name);
    }
}
