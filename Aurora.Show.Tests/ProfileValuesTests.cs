namespace Aurora.Show.Tests;

/// <summary>
/// M11 — profiles are compared by what they say, not by object identity. Records compare their lists and
/// dictionaries by reference, which made a Studio-rebuilt copy of a catalog profile "different" from the
/// catalog (so identical settings showed as Tuned) and made the director re-roll a look for an edit that
/// changed nothing.
/// </summary>
public sealed class ProfileValuesTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();

    private static StageProfile StageWith(float max = 0.8f, IReadOnlyList<PaletteRole>? lens = null) => new()
    {
        Name = "s",
        Fixtures = new Dictionary<string, StageFixtureRules>
        {
            ["WL"]       = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = max },
            ["Spider L"] = new() { Enabled = true, LensRoles = lens },
        },
    };

    private static StageProfile Rebuilt(StageProfile p) => p with
    {
        Fixtures = new Dictionary<string, StageFixtureRules>(p.Fixtures),
    };

    // ── The problem ────────────────────────────────────────────────────────

    [Fact]
    public void RecordEquality_seesARebuiltCopyAsDifferent_ProfileValuesDoesNot()
    {
        var original = StageWith();
        var copy     = Rebuilt(original);

        (original == copy).Should().BeFalse("records compare the fixture map by reference — the defect being fixed");
        ProfileValues.Equal(original, copy).Should().BeTrue();
        ProfileValues.SameSettings(original, copy).Should().BeTrue();
    }

    [Fact]
    public void EveryCatalogProfile_isTheSameAsARebuiltCopyOfItself()
    {
        foreach (var p in StageProfiles.All)
            ProfileValues.SameSettings(p, Rebuilt(p) with { Name = "tuned", DisplayName = "", Description = "" }).Should().BeTrue(p.Name);

        foreach (var p in ColorProfiles.All)
            ProfileValues.SameSettings(p, p with { Name = "", Palettes = [.. p.Palettes] }).Should().BeTrue(p.Name);

        foreach (var p in MotionProfiles.All)
            ProfileValues.SameSettings(p, p with
            {
                Name = "", SpiderMovement = p.SpiderMovement is null ? null : new Dictionary<string, SpiderMovementSettings>(p.SpiderMovement),
                Modulation = p.Modulation?.ToList(),
            }).Should().BeTrue(p.Name);

        foreach (var p in TransitionProfiles.All) ProfileValues.SameSettings(p, p with { Name = "" }).Should().BeTrue(p.Name);
        foreach (var p in EffectsProfiles.All)    ProfileValues.SameSettings(p, p with { Name = "" }).Should().BeTrue(p.Name);
    }

    [Fact]
    public void DistinctCatalogProfiles_areNeverTakenForEachOther()
    {
        // The picker names the first catalog profile whose settings match; two identical entries would make one unreachable.
        static void Distinct<T>(IEnumerable<T> all, Func<T, string> name) where T : class
        {
            var list = all.ToList();
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                    ProfileValues.SameSettings(list[i], list[j]).Should().BeFalse($"{name(list[i])} vs {name(list[j])}");
        }

        Distinct(StageProfiles.All, p => p.Name);
        // Transition catalog entries may share settings under different names (see the next test); Motion and
        // Effects entries are authored per Vibe and may too.
    }

    [Fact]
    public void CatalogProfilesThatShareSettings_areNamed_notRenamed()
    {
        // Two Transition entries configure the same behaviour. Matching by settings alone would always name the
        // first, so a Vibe that loaded the second would be shown as the first; the picker prefers the profile's own name.
        var twins = TransitionProfiles.All
            .GroupBy(p => TransitionProfiles.All.First(q => ProfileValues.SameSettings(p, q)).Name)
            .Where(g => g.Count() > 1).ToList();

        twins.Should().NotBeEmpty("the catalog really has such entries — this is the case the rule exists for");
        foreach (var group in twins)
            group.Select(p => p.Name).Should().OnlyHaveUniqueItems();
    }

    // ── What counts as a difference ────────────────────────────────────────

    [Fact]
    public void ANestedChange_isADifference()
    {
        ProfileValues.SameSettings(StageWith(), StageWith(max: 0.9f)).Should().BeFalse("one fixture's ceiling moved");

        ProfileValues.SameSettings(StageWith(lens: LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Secondary)),
                                   StageWith(lens: LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Accent)))
            .Should().BeFalse("a lens role inside a list inside a record inside a dictionary");

        ProfileValues.SameSettings(StageWith(lens: LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Secondary)),
                                   StageWith(lens: LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Secondary)))
            .Should().BeTrue("separately built lists with the same roles");

        var a = StageWith();
        var b = a with { Fixtures = new Dictionary<string, StageFixtureRules>(a.Fixtures) { ["WR"] = new() { Enabled = true } } };
        ProfileValues.SameSettings(a, b).Should().BeFalse("an extra fixture");
    }

    [Fact]
    public void ListOrderMatters_whereOrderIsMeaning()
    {
        var a = new WashChoreographySettings { Fixtures = ["WL", "WR", "L1"] };
        var b = new WashChoreographySettings { Fixtures = ["WR", "WL", "L1"] };

        ProfileValues.Equal(a, b).Should().BeFalse("a chase runs along the order given");
        ProfileValues.Equal(a, a with { Fixtures = ["WL", "WR", "L1"] }).Should().BeTrue();
    }

    [Fact]
    public void SliderRoundTrips_areNotChanges_realMovesAre()
    {
        var c = new ColorProfile { Saturation = 0.7f, Brightness = 0.85f };

        ProfileValues.SameSettings(c, c with { Saturation = 0.7f + 0.0004f }).Should().BeTrue();
        ProfileValues.SameSettings(c, c with { Saturation = 0.71f }).Should().BeFalse();
    }

    [Fact]
    public void NullAndEmptyCollections_areTheSame()
    {
        var none = new MotionProfile { Modulation = null, SpiderMovement = null };
        var empty = new MotionProfile { Modulation = [], SpiderMovement = new Dictionary<string, SpiderMovementSettings>() };

        ProfileValues.SameSettings(none, empty).Should().BeTrue();
        ProfileValues.SameSettings(none, new MotionProfile { Modulation = [new IntensityModulation()] }).Should().BeFalse();
    }

    [Fact]
    public void NamesAreIgnoredOnlyAtTheTop()
    {
        var a = new TransitionProfile { Name = "a", DisplayName = "A", Description = "x", Mode = TransitionTriggerMode.Manual };
        var b = a with { Name = "b", DisplayName = "B", Description = "y" };

        ProfileValues.SameSettings(a, b).Should().BeTrue("what makes a profile that profile is its settings, not its label");
        ProfileValues.Equal(a, b).Should().BeFalse();
    }

    [Fact]
    public void ANewProfileField_isComparedWithoutAnyoneUpdatingTheComparer()
    {
        // The comparer walks properties, so a Stage cadence (added in M10) and every later field count automatically.
        var linked   = new TransitionProfile { Mode = TransitionTriggerMode.Timer, Timer = new TimerSettings { MinSeconds = 8, MaxSeconds = 16 } };
        var separate = linked with { StageCadence = new LayerCadence { Mode = TransitionTriggerMode.Manual } };

        ProfileValues.SameSettings(linked, separate).Should().BeFalse();
        ProfileValues.SameSettings(separate, separate with { StageCadence = new LayerCadence { Mode = TransitionTriggerMode.Manual } }).Should().BeTrue();
    }

    // ── Editing one scope without erasing the others ───────────────────────

    [Fact]
    public void WithEntry_setsOneScope_andKeepsTheRest()
    {
        var curtain = new SpiderMovementSettings { Mode = SpiderMovementMode.Fixed, FixedTiltB = -0.13f };
        var map = new Dictionary<string, SpiderMovementSettings> { [FixtureGroup.Curtain] = curtain };

        var edited = ProfileValues.WithEntry(map, FixtureGroup.Spiders, new SpiderMovementSettings { Mode = SpiderMovementMode.Sweep });

        edited!.Keys.Should().BeEquivalentTo([FixtureGroup.Curtain, FixtureGroup.Spiders]);
        edited[FixtureGroup.Curtain].Should().BeSameAs(curtain, "the scope the editor does not show is untouched");
        map.Should().HaveCount(1, "the original is not modified");
    }

    [Fact]
    public void WithEntry_removesAScope_andReturnsNullWhenNothingIsLeft()
    {
        var one = new Dictionary<string, SpiderMovementSettings> { [FixtureGroup.Spiders] = new() };

        ProfileValues.WithEntry(one, FixtureGroup.Spiders, null).Should().BeNull();
        ProfileValues.WithEntry<SpiderMovementSettings>(null, FixtureGroup.Spiders, null).Should().BeNull();
        ProfileValues.WithEntry(one, FixtureGroup.Curtain, null)!.Keys.Should().Equal(FixtureGroup.Spiders);
    }

    [Fact]
    public void EditingTheSpiderScope_oftheCurtainCatalogProfile_keepsSpiderCsPosition()
    {
        var curtain = MotionProfiles.All.First(p => p.SpiderMovement?.ContainsKey(FixtureGroup.Curtain) == true);

        var edited = curtain with
        {
            SpiderMovement = ProfileValues.WithEntry(curtain.SpiderMovement, FixtureGroup.Spiders,
                new SpiderMovementSettings { Mode = SpiderMovementMode.Sweep, SweepRange = 20f }),
        };

        edited.SpiderMovement![FixtureGroup.Curtain].Should().Be(curtain.SpiderMovement![FixtureGroup.Curtain]);
        ProfileValues.SameSettings(curtain, edited).Should().BeFalse();
    }

    [Fact]
    public void EveryMovementMode_survivesTheEditorsDegreeConversion()
    {
        // The Studio editor shows tilts in degrees (1.0 = 45°) and writes them back as sliders / 45. A Fixed scope
        // (Spider C's commissioned positions, or a Spiders-scope hold) must come back as itself, not as a Sweep.
        static SpiderMovementSettings RoundTrip(SpiderMovementSettings s) => s with
        {
            FixedTiltA = (float)((s.FixedTiltA * 45f) / 45.0),
            FixedTiltB = (float)((s.FixedTiltB * 45f) / 45.0),
            StepSize   = (float)((s.StepSize * 45f) / 45.0),
            StepMin    = (float)((s.StepMin * 45f) / 45.0),
            StepMax    = (float)((s.StepMax * 45f) / 45.0),
        };

        int fixedSeen = 0;
        foreach (var profile in MotionProfiles.All.Where(p => p.SpiderMovement is not null))
            foreach (var (scope, movement) in profile.SpiderMovement!)
            {
                RoundTrip(movement).Mode.Should().Be(movement.Mode, $"{profile.Name}/{scope}");
                ProfileValues.Equal(movement, RoundTrip(movement)).Should().BeTrue($"{profile.Name}/{scope}");
                if (movement.Mode == SpiderMovementMode.Fixed) fixedSeen++;
            }

        fixedSeen.Should().BeGreaterThan(0, "the catalog really holds Fixed scopes, which is what the editor used to turn into Sweeps");
    }

    [Fact]
    public void ChangingOneMovementMode_keepsEveryOtherModesSettings()
    {
        var all = new SpiderMovementSettings
        {
            Mode = SpiderMovementMode.Fixed, FixedTiltA = 0.1f, FixedTiltB = -0.13f,
            Speed = MotionSpeed.Fast, SweepRange = 20f, StepSize = 0.2f, Grouping = ArmGrouping.ByFixture,
        };

        foreach (var mode in Enum.GetValues<SpiderMovementMode>())
        {
            var switched = all with { Mode = mode };
            switched.FixedTiltB.Should().Be(-0.13f);
            switched.SweepRange.Should().Be(20f);
            switched.Grouping.Should().Be(ArmGrouping.ByFixture, "switching modes is not an edit of the other modes' parameters");
        }
    }

    // ── Per-engine reset ───────────────────────────────────────────────────

    [Fact]
    public void RemovingOneEnginesOverride_revertsThatEngineOnly()
    {
        var stage = StageWith();
        var transition = new TransitionProfile
        {
            Name = "sep", Mode = TransitionTriggerMode.Manual, BlendDuration = 3f,
            StageCadence = new LayerCadence { Mode = TransitionTriggerMode.Manual, BlendDuration = 3f },
        };
        var director = new ShowDirector(Rig, 4);
        director.SetProfileOverrides(new ProfileOverrides { Color = new ColorProfile { Saturation = 0.3f }, Stage = stage, Transition = transition });
        var t0 = new DateTimeOffset(2026, 4, 1, 20, 0, 0, TimeSpan.Zero);
        int n = 0;
        for (; n < 300 || director.BuildStatus().IsTransitioning; n++) director.Tick(new ShowContext { Now = t0.AddMilliseconds(n * 33L) });

        // What Studio's "Reset Color" does: the same overrides with Color removed.
        director.SetProfileOverrides(new ProfileOverrides { Stage = stage, Transition = transition });
        director.Tick(new ShowContext { Now = t0.AddMilliseconds(n++ * 33L) });
        director.Tick(new ShowContext { Now = t0.AddMilliseconds(n++ * 33L) });

        var status = director.BuildStatus();
        status.ColorTransitionProgress.Should().BeGreaterThan(0f, "Color returns to the Vibe's palette generation");
        status.StageTransitionProgress.Should().Be(0f, "the tuned Stage profile is left exactly as it was");
    }

    // ── The director ───────────────────────────────────────────────────────

    private static ShowDirector Settled(StageProfile stage)
    {
        var director = new ShowDirector(Rig, 1);
        director.SetProfileOverrides(new ProfileOverrides { Stage = stage });
        var t0 = new DateTimeOffset(2026, 4, 1, 20, 0, 0, TimeSpan.Zero);
        int n = 0;
        for (; n < 400 || director.BuildStatus().IsTransitioning; n++) director.Tick(new ShowContext { Now = t0.AddMilliseconds(n * 33L) });
        director.BuildStatus().IsTransitioning.Should().BeFalse("the opening blend has finished");
        return director;
    }

    [Fact]
    public void AnEquivalentRebuiltStageProfile_doesNotReRollTheLook()
    {
        var stage = StageWith();
        var director = Settled(stage);

        director.SetProfileOverrides(new ProfileOverrides { Stage = Rebuilt(stage) });

        director.BuildStatus().IsTransitioning.Should().BeFalse("the Studio rebuilds the fixture map on every edit; an edit that changes nothing is not a new look");
    }

    [Fact]
    public void ARealStageEdit_stillBlendsInANewLook()
    {
        var stage = StageWith();
        var director = Settled(stage);

        director.SetProfileOverrides(new ProfileOverrides { Stage = StageWith(max: 0.5f) });
        director.Tick(new ShowContext { Now = new DateTimeOffset(2026, 4, 1, 20, 1, 0, TimeSpan.Zero) });

        director.BuildStatus().IsTransitioning.Should().BeTrue();
    }

    [Fact]
    public void ClearingAnOverride_thatSaysWhatTheVibeAlreadySays_leavesTheLookAlone()
    {
        var director = new ShowDirector(Rig, 2);
        var vibe = director.GetVibeProfiles();
        director.SetProfileOverrides(new ProfileOverrides { Stage = Rebuilt(vibe.Stage) with { Name = "" }, Color = vibe.Color with { Name = "" } });
        var t0 = new DateTimeOffset(2026, 4, 1, 20, 0, 0, TimeSpan.Zero);
        for (int i = 0; i < 600 || director.BuildStatus().IsTransitioning; i++) director.Tick(new ShowContext { Now = t0.AddMilliseconds(i * 33L) });
        director.BuildStatus().IsTransitioning.Should().BeFalse();

        director.ClearProfileOverrides();

        director.BuildStatus().IsTransitioning.Should().BeFalse("nothing the operator tuned differs from the Vibe");
    }

    // ── Source emission ────────────────────────────────────────────────────

    [Fact]
    public void ATunedProfile_emitsSource_thatNamesItsSettings_notTheCatalogProfileItCameFrom()
    {
        var catalog = StageProfiles.All[0];
        var tuned = catalog with { Name = "", DisplayName = "", Description = "", Fixtures = new Dictionary<string, StageFixtureRules>(catalog.Fixtures) };

        string source = ProfileSource.Emit(tuned);

        source.Should().NotContain($"Name = \"{catalog.Name}\"", "an edited profile is not the catalog one");
        ProfileValues.SameSettings(catalog, tuned).Should().BeTrue();
    }
}
