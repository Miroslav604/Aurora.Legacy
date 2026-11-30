using System.Reflection;

namespace Aurora.Show.Tests;

/// <summary>
/// Procedural hue progression — Drift and Random, both across the whole wheel. Drift is pinned bit-for-bit
/// against the original algorithm; Random is pinned by invariants (separation, coverage) and by a
/// hand-computed scripted-RNG trace. See Specs.Reference/Planning/Aurora-Engine-Implementation-Plan.md, M3.
/// </summary>
public sealed class ColorEngineProgressionTests
{
    /// <summary>Returns scripted NextSingle values in order, then repeats the last one.</summary>
    private sealed class ScriptedRandom(params float[] values) : Random
    {
        private int _next;
        public override float NextSingle() => values[Math.Min(_next++, values.Length - 1)];
    }

    private static ColorProfile Profile(
        HueProgression progression = HueProgression.Drift,
        HueStep step = HueStep.Medium,
        ColorHarmony harmony = ColorHarmony.Analogous,
        float saturation = 0.8f,
        float brightness = 0.85f) => new()
    {
        Name          = "Test",
        Progression   = progression,
        DriftSpeed    = step,
        Harmony       = harmony,
        Saturation    = saturation,
        Brightness    = brightness,
    };

    private static float Wrap(float h) => ((h % 360f) + 360f) % 360f;

    /// <summary>Shortest angular distance between two hues, [0..180].</summary>
    private static float CircularDistance(float a, float b)
    {
        float d = Math.Abs(Wrap(a) - Wrap(b));
        return d > 180f ? 360f - d : d;
    }

    private static (float Min, float Max) Band(HueStep step) => step switch
    {
        HueStep.Slow => (10f, 30f),
        HueStep.Fast => (90f, 180f),
        _            => (30f, 90f),
    };

    private static List<float> Seeds(ColorEngine engine, ColorProfile profile, int looks)
    {
        var seeds = new List<float>();
        for (int i = 0; i < looks; i++)
        {
            engine.Generate(profile);
            seeds.Add(engine.SeedHue);
        }
        return seeds;
    }

    /// <summary>How many of the twelve 30° sectors of the wheel the hues land in.</summary>
    private static int SectorsVisited(IEnumerable<float> hues) =>
        hues.Select(h => (int)(Wrap(h) / 30f)).Distinct().Count();

    // ── Drift: backward compatibility ──────────────────────────────────────

    [Theory]
    [InlineData(HueStep.Slow)]
    [InlineData(HueStep.Medium)]
    [InlineData(HueStep.Fast)]
    public void Drift_matchesTheOriginalAlgorithmDrawForDraw(HueStep step)
    {
        // The pre-M3 engine: one NextSingle()*360 to seed, then (hue + min + NextSingle()*(max-min)) % 360.
        var reference = new Random(1234);
        var (min, max) = Band(step);
        float expected = reference.NextSingle() * 360f;

        var engine  = new ColorEngine(new Random(1234));
        var profile = Profile(HueProgression.Drift, step);

        engine.Generate(profile);
        engine.SeedHue.Should().Be(expected);

        for (int i = 0; i < 100; i++)
        {
            float advance = min + reference.NextSingle() * (max - min);   // grouped as the original: advance first
            expected = (expected + advance) % 360f;
            engine.Generate(profile);
            engine.SeedHue.Should().Be(expected, $"look {i + 1} must be identical to the pre-M3 drift");
        }
    }

    [Theory]
    [InlineData(HueStep.Slow)]
    [InlineData(HueStep.Medium)]
    [InlineData(HueStep.Fast)]
    public void Drift_travelsTheFullWheel_forwardByTheHueStep(HueStep step)
    {
        var seeds = Seeds(new ColorEngine(new Random(9)), Profile(HueProgression.Drift, step), 400);
        var (min, max) = Band(step);

        SectorsVisited(seeds).Should().Be(12, "Drift is not confined to any part of the wheel");

        for (int i = 1; i < seeds.Count; i++)
        {
            float advance = Wrap(seeds[i] - seeds[i - 1]);
            advance.Should().BeInRange(min - 0.01f, max + 0.01f, $"look {i}: always forward by one Hue Step");
        }
    }

    [Fact]
    public void ColorProfile_defaultsToDrift_vividAndFullValue()
    {
        var profile = new ColorProfile();

        profile.Progression.Should().Be(HueProgression.Drift);
        profile.Saturation.Should().Be(0.9f);
        profile.Brightness.Should().Be(1f);
    }

    [Fact]
    public void EveryCatalogColorProfile_isDrift()
    {
        foreach (var profile in ColorProfiles.All.Where(p => p.Name != "FastRandomTriadic"))   // Catalog V1: Color Explosion alone jumps
            profile.Progression.Should().Be(HueProgression.Drift, profile.Name);
    }

    [Fact]
    public void EveryVanillaVibe_usesADriftColorProfile()
    {
        var vibes = SunsetVibes.All.Concat(MoonlightVibes.All).Concat(StarboundVibes.All).Concat(AfterglowVibes.All).ToList();

        vibes.Should().HaveCount(32);
        // Catalog V1 mixes curated and procedural generation; only Color Explosion leaves Drift.
        vibes.Where(v => v.Name != "ColorExplosion").Should().OnlyContain(v => v.Color.Progression == HueProgression.Drift);
        vibes.Single(v => v.Name == "ColorExplosion").Color.Progression.Should().Be(HueProgression.Random);
    }

    [Fact]
    public void ProgressionAndHueStep_participateInProfileEquality()
    {
        // ShowDirector decides "same look" by record equality, so a changed mode or step must read as a change.
        Profile().Should().Be(Profile());
        Profile().Should().NotBe(Profile(HueProgression.Random));
        Profile(step: HueStep.Slow).Should().NotBe(Profile(step: HueStep.Fast));
    }

    // ── Random ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(HueStep.Slow)]
    [InlineData(HueStep.Medium)]
    [InlineData(HueStep.Fast)]
    public void Random_neverRepeatsOrNudgesWithinTheStepMinimum(HueStep step)
    {
        var profile = Profile(HueProgression.Random, step);
        var seeds   = Seeds(new ColorEngine(new Random(33)), profile, 2000);
        float min   = Math.Min(Band(step).Min, 150f);

        for (int i = 1; i < seeds.Count; i++)
            CircularDistance(seeds[i], seeds[i - 1]).Should().BeGreaterThanOrEqualTo(min - 0.01f, $"look {i}");
    }

    [Theory]
    [InlineData(HueStep.Slow)]
    [InlineData(HueStep.Medium)]
    [InlineData(HueStep.Fast)]
    public void Random_reachesTheWholeWheel_roughlyUniformly(HueStep step)
    {
        var seeds = Seeds(new ColorEngine(new Random(55)), Profile(HueProgression.Random, step), 12000);

        // Twelve 30° sectors. The exclusion around the previous hue skews them only slightly, so every
        // sector should land near the 1/12 share.
        var bins = new int[12];
        foreach (float hue in seeds) bins[(int)(Wrap(hue) / 30f)]++;

        foreach (int count in bins)
            ((double)count / seeds.Count).Should().BeInRange(0.06, 0.11);
    }

    [Fact]
    public void Random_scriptedDraw_landsWhereTheArithmeticSays()
    {
        // Seeding draw 0.5 → hue 180. Slow → minimum separation 10°.
        // Next draw 0.25: 180 + 10 + 0.25 × (360 − 20) = 275.
        var engine  = new ColorEngine(new ScriptedRandom(0.5f, 0.25f));
        var profile = Profile(HueProgression.Random, HueStep.Slow);

        engine.Generate(profile);
        engine.SeedHue.Should().BeApproximately(180f, 0.001f);

        engine.Generate(profile);
        engine.SeedHue.Should().BeApproximately(275f, 0.001f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1f)]
    public void Random_extremeDraws_stillKeepTheMinimumSeparation(float draw)
    {
        var engine  = new ColorEngine(new ScriptedRandom(0.5f, draw));
        var profile = Profile(HueProgression.Random, HueStep.Fast);

        engine.Generate(profile);
        float before = engine.SeedHue;
        engine.Generate(profile);

        CircularDistance(engine.SeedHue, before).Should().BeGreaterThanOrEqualTo(90f - 0.01f);
    }

    // ── Switching progression under a running engine ───────────────────────

    [Fact]
    public void SwitchingProgression_carriesOnFromTheCurrentHue()
    {
        var engine = new ColorEngine(new Random(5));
        Seeds(engine, Profile(HueProgression.Drift), 10);
        float before = engine.SeedHue;

        engine.Generate(Profile(HueProgression.Random, HueStep.Fast));

        CircularDistance(engine.SeedHue, before).Should().BeGreaterThanOrEqualTo(90f - 0.01f);
    }

    // ── Harmony, saturation and brightness ─────────────────────────────────

    public static TheoryData<HueProgression, ColorHarmony> ModeByHarmony()
    {
        var data = new TheoryData<HueProgression, ColorHarmony>();
        foreach (var mode in Enum.GetValues<HueProgression>())
            foreach (var harmony in Enum.GetValues<ColorHarmony>())
                data.Add(mode, harmony);
        return data;
    }

    [Theory]
    [MemberData(nameof(ModeByHarmony))]
    public void Harmony_relationshipsHoldForEveryProgressionMode(HueProgression mode, ColorHarmony harmony)
    {
        var (secondary, accent) = harmony switch
        {
            ColorHarmony.Analogous          => (30f, -30f),
            ColorHarmony.Complementary      => (180f, 90f),
            ColorHarmony.Triadic            => (120f, 240f),
            ColorHarmony.SplitComplementary => (150f, 210f),
            _                               => (0f, 0f),
        };

        var engine  = new ColorEngine(new Random(99));
        var profile = Profile(mode, HueStep.Medium, harmony);

        for (int i = 0; i < 100; i++)
        {
            var palette = engine.Generate(profile);

            palette.PrimaryHue.Should().BeApproximately(engine.SeedHue, 0.001f);
            CircularDistance(palette.SecondaryHue, engine.SeedHue + secondary).Should().BeLessThan(0.001f);
            CircularDistance(palette.AccentHue,    engine.SeedHue + accent).Should().BeLessThan(0.001f);
        }
    }

    [Theory]
    [MemberData(nameof(ModeByHarmony))]
    public void SaturationAndBrightness_areHonouredForEveryProgressionMode(HueProgression mode, ColorHarmony harmony)
    {
        const float s = 0.7f, v = 0.6f;
        var engine  = new ColorEngine(new Random(101));
        var profile = Profile(mode, HueStep.Medium, harmony, s, v);

        for (int i = 0; i < 100; i++)
        {
            var p = engine.Generate(profile);

            float max = Math.Max(p.Primary.R, Math.Max(p.Primary.G, p.Primary.B));
            float min = Math.Min(p.Primary.R, Math.Min(p.Primary.G, p.Primary.B));

            max.Should().BeApproximately(v, 0.001f);
            ((max - min) / max).Should().BeApproximately(s, 0.001f);
        }
    }

    [Theory]
    [InlineData(0.60f)]
    [InlineData(0.75f)]
    [InlineData(0.95f)]
    public void CatalogSaturationsBelowTheStudioRange_areHonouredNotClamped(float saturation)
    {
        // Studio offers 80–100%, but a profile may hold — and the engine must render — any value, such as the
        // catalog's 60–95%.
        var p = new ColorEngine(new Random(7)).Generate(Profile(saturation: saturation, brightness: 0.85f));

        float max = Math.Max(p.Primary.R, Math.Max(p.Primary.G, p.Primary.B));
        float min = Math.Min(p.Primary.R, Math.Min(p.Primary.G, p.Primary.B));
        ((max - min) / max).Should().BeApproximately(saturation, 0.001f);
    }

    [Theory]
    [InlineData(HueProgression.Drift)]
    [InlineData(HueProgression.Random)]
    public void SaturationAndBrightness_outOfRangeValuesStillClamp(HueProgression mode)
    {
        var engine  = new ColorEngine(new Random(3));
        var profile = Profile(mode, saturation: 1.7f, brightness: -0.4f);

        var p = engine.Generate(profile);

        new[] { p.Primary.R, p.Primary.G, p.Primary.B }.Should().OnlyContain(c => c >= 0f && c <= 1f);
        p.Primary.R.Should().Be(0f);
        p.Primary.G.Should().Be(0f);
        p.Primary.B.Should().Be(0f);
    }

    [Theory]
    [InlineData(HueProgression.Drift)]
    [InlineData(HueProgression.Random)]
    public void SaturationAndBrightness_doNotChangeTheHueSequence(HueProgression mode)
    {
        // Same seed, same movement settings: the colours differ, the hue walk must not.
        var a = Seeds(new ColorEngine(new Random(8)), Profile(mode, saturation: 0.3f, brightness: 0.4f), 50);
        var b = Seeds(new ColorEngine(new Random(8)), Profile(mode, saturation: 0.9f, brightness: 1.0f), 50);

        a.Should().Equal(b);
    }

    // ── Determinism ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(HueProgression.Drift)]
    [InlineData(HueProgression.Random)]
    public void SameSeed_givesTheSamePalettes_andDifferentSeedsDiffer(HueProgression mode)
    {
        var profile = Profile(mode, HueStep.Medium);

        var first  = Seeds(new ColorEngine(new Random(2024)), profile, 60);
        var second = Seeds(new ColorEngine(new Random(2024)), profile, 60);
        var other  = Seeds(new ColorEngine(new Random(2025)), profile, 60);

        second.Should().Equal(first);
        other.Should().NotEqual(first);
    }

    // ── Simulate (Studio preview) ──────────────────────────────────────────

    [Fact]
    public void Simulate_forDrift_predictsTheEnginesNextLooks()
    {
        var profile = Profile(HueProgression.Drift, HueStep.Medium, ColorHarmony.Triadic);

        var engine = new ColorEngine(new Random(5));
        engine.Generate(profile);                       // consumes the one seeding draw
        float seed = engine.SeedHue;

        var skipSeeding = new Random(5);
        skipSeeding.NextSingle();
        var predicted = ColorEngine.Simulate(seed, profile, 8, rng: skipSeeding);

        for (int i = 0; i < 8; i++)
            engine.Generate(profile).Should().Be(predicted[i], $"future look {i + 1}");
    }

    [Fact]
    public void Simulate_forRandom_predictsTheEnginesNextLooks()
    {
        var profile = Profile(HueProgression.Random, HueStep.Fast, ColorHarmony.Complementary);

        var engine = new ColorEngine(new Random(6));
        engine.Generate(profile);
        float seed = engine.SeedHue;

        var skipSeeding = new Random(6);
        skipSeeding.NextSingle();
        var predicted = ColorEngine.Simulate(seed, profile, 8, rng: skipSeeding);

        for (int i = 0; i < 8; i++)
            engine.Generate(profile).Should().Be(predicted[i], $"future look {i + 1}");
    }

    // ── Scope: Color generates colours only ────────────────────────────────

    [Fact]
    public void ColorEngine_holdsNoClockAndNoIntensityState()
    {
        var banned = new[] { typeof(DateTime), typeof(DateTimeOffset), typeof(TimeSpan), typeof(System.Diagnostics.Stopwatch) };
        var flags  = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        foreach (var field in typeof(ColorEngine).GetFields(flags))
            banned.Should().NotContain(field.FieldType, $"ColorEngine.{field.Name} would be a second timing mechanism");

        foreach (var method in typeof(ColorEngine).GetMethods(flags).Where(m => m.DeclaringType == typeof(ColorEngine)))
            method.GetParameters().Select(p => p.ParameterType).Should().NotIntersectWith(banned, method.Name);

        typeof(ColorEngine).GetMembers(flags)
            .Select(m => m.Name)
            .Should().NotContain(n => n.Contains("Intensity") || n.Contains("Dimmer") || n.Contains("Interval") || n.Contains("Seconds"));
    }

    [Fact]
    public void ColorProfile_carriesNoTimingOrIntensityFields()
    {
        var names = typeof(ColorProfile).GetProperties().Select(p => p.Name).ToList();

        names.Should().NotContain(n => n.Contains("Intensity") || n.Contains("Dimmer") || n.Contains("Interval") || n.Contains("Seconds") || n.Contains("Beat"));
    }

    [Fact]
    public void RemovedFeatures_leaveNothingBehind()
    {
        // Hybrid, Oscillate and Hue Range are gone outright — no hidden compatibility scaffolding.
        Enum.GetNames<PaletteGeneration>().Should().Equal("Procedural", "Curated");
        Enum.GetNames<HueProgression>().Should().Equal("Drift", "Random");

        var props = typeof(ColorProfile).GetProperties().Select(p => p.Name).ToList();
        props.Should().NotContain(n => n.StartsWith("HueRange") || n.Contains("Variation") || n.Contains("Reseed"));

        typeof(ColorEngine).GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Select(m => m.Name)
            .Should().NotContain(n => n.Contains("Hybrid") || n.Contains("Oscillat") || n.Contains("HueDirection"));
    }

    // ── Studio promote path ────────────────────────────────────────────────

    [Fact]
    public void ProfileSource_emitsTheProgression_soATunedProfileSurvivesPromotion()
    {
        string emitted = ProfileSource.Emit(Profile(HueProgression.Random, HueStep.Slow, ColorHarmony.Analogous, 0.7f, 0.85f));
        string collapsed = string.Join(' ', emitted.Split('\n', '\r').Select(l => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries))));

        collapsed.Should().Contain("Progression = HueProgression.Random,")
                 .And.Contain("DriftSpeed = HueStep.Slow,");
        emitted.Should().Contain("Random hue jumps (Slow minimum)");
        emitted.Should().NotContain("HueRange").And.NotContain("Oscillate");
    }

    [Fact]
    public void ProfileSource_describesDriftExactlyAsTheCatalogAlwaysHas()
    {
        string emitted = ProfileSource.Emit(Profile(HueProgression.Drift, HueStep.Slow, ColorHarmony.Analogous));

        emitted.Should().Contain("Slow drift. Analogous.");
    }
}
