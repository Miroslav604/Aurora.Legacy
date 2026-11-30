using System.Text;

namespace Aurora.Show.Tests;

/// <summary>
/// S3 — <see cref="MotionCue"/>: presence as the visibility of Motion's gestures. The contract, each consumer's neutral state, state
/// preservation under a changing cue, and determinism. <see cref="MotionSwitchTests"/> (S1) is untouched and still describes switching with no cue.
/// </summary>
public sealed class MotionCueTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private const float Dt = 0.025f;
    private const float Composed = 0.6f;
    private const float StageMin = 0.3f;

    private static FixtureInstance Fx(string n) => Rig.Fixtures.First(f => f.Name == n);
    private static IEnumerable<FixtureInstance> Washes => Rig.Fixtures.Where(f => f.ProfileId == FixtureProfileStore.WashProfileId);
    private static readonly FixtureInstance Bar = Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);
    private static ColorPalette Palette => new() { Primary = new RgbColor(1f, 0f, 0f), Secondary = new RgbColor(0f, 0f, 1f), Accent = new RgbColor(0f, 1f, 0f) };
    private static readonly RgbColor Grey = new(0.5f, 0.5f, 0.5f);

    /// <summary>Stage's limits: every fixture may light, with a real floor so "Stage Min" and "Stage's level" are different numbers.</summary>
    private static StageProfile Stage() => new()
    {
        Name     = "all",
        Fixtures = Rig.Fixtures.ToDictionary(f => f.Name, _ => new StageFixtureRules { Enabled = true, MinIntensity = StageMin, MaxIntensity = 1f }),
    };

    private static Dictionary<Guid, FixtureIntent> Composition(params string[] inactive) => Rig.Fixtures.ToDictionary(
        f => f.Id,
        f => f.ProfileId == FixtureProfileStore.LaserProfileId || f.ProfileId == FixtureProfileStore.AtmosphereProfileId || inactive.Contains(f.Name)
            ? new FixtureIntent { IsActive = false }
            : new FixtureIntent { IsActive = true, Dimmer = Composed, Color = Grey });

    private static MotionEngine Engine(int seed = 7) => new(new Random(seed));

    private static Dictionary<Guid, FixtureIntent> Tick(MotionEngine e, MotionProfile p, MotionCue? cue, string[]? inactive = null, AudioSnapshot? audio = null)
    {
        var intents = Composition(inactive ?? []);
        if (cue is { } c) e.Evolve(p, audio, Dt, intents, Rig, Palette, Stage(), c);
        else e.Evolve(p, audio, Dt, intents, Rig, Palette, Stage());
        return intents;
    }

    private static string Fingerprint(Dictionary<Guid, FixtureIntent> intents, Func<FixtureInstance, bool>? only = null)
    {
        var sb = new StringBuilder();
        foreach (var f in Rig.Fixtures)
        {
            if (only is not null && !only(f)) continue;
            var i = intents[f.Id];
            sb.Append(f.Name).Append(':').Append(i.IsActive ? 1 : 0).Append(',').Append(i.Dimmer.ToString("R")).Append(',')
              .Append(i.Color.R.ToString("R")).Append('/').Append(i.Color.G.ToString("R")).Append('/').Append(i.Color.B.ToString("R"));
            if (i.SegmentColors is { } s) foreach (var c in s) sb.Append(';').Append(c.R.ToString("R")).Append('/').Append(c.G.ToString("R")).Append('/').Append(c.B.ToString("R"));
            if (i.SpiderMotion is { } m) sb.Append("|t").Append(m.TiltA.ToString("R")).Append('/').Append(m.TiltB.ToString("R"));
            sb.Append('\n');
        }
        return sb.ToString();
    }

    private static RgbColor[] Zones(FixtureIntent bar) =>
        Enumerable.Range(0, PixelBarPayload.PixelCount).Select(z => bar.SegmentColors is { } s ? (z < s.Count ? s[z] : RgbColor.Black) : bar.Color).ToArray();

    private static float Dist(RgbColor a, RgbColor b) => MathF.Max(MathF.Abs(a.R - b.R), MathF.Max(MathF.Abs(a.G - b.G), MathF.Abs(a.B - b.B)));

    // ── The contract ─────────────────────────────────────────────────────

    [Fact]
    public void Default_isFullPresence()
    {
        default(MotionCue).Presence.Should().Be(1f);
        MotionCue.Full.Presence.Should().Be(1f);
        MotionCue.Full.IsFull.Should().BeTrue();
        new MotionCue(0.4f).IsFull.Should().BeFalse();
    }

    [Theory]
    [InlineData(0f, 0f)] [InlineData(0.25f, 0.25f)] [InlineData(0.5f, 0.5f)] [InlineData(0.75f, 0.75f)] [InlineData(1f, 1f)]
    [InlineData(-3f, 0f)] [InlineData(1.0001f, 1f)] [InlineData(42f, 1f)]
    [InlineData(float.NegativeInfinity, 0f)] [InlineData(float.PositiveInfinity, 1f)] [InlineData(float.NaN, 1f)]
    public void Presence_isClampedIntoRange_andNaNReadsAsFull(float given, float expected)
        => new MotionCue(given).Presence.Should().Be(expected);

    [Fact]
    public void TowardNeutralOne_isTheFactorAtFull_oneAtZero_andMonotoneBetween()
    {
        foreach (float factor in new[] { 0f, 0.3f, 0.8f, 1f })
        {
            new MotionCue(1f).TowardNeutralOne(factor).Should().Be(factor, "full presence must not perturb the authored factor");
            new MotionCue(0f).TowardNeutralOne(factor).Should().Be(1f);
            float prev = factor;
            foreach (float p in new[] { 0.75f, 0.5f, 0.25f, 0f })
            {
                float v = new MotionCue(p).TowardNeutralOne(factor);
                v.Should().BeGreaterThanOrEqualTo(prev - 1e-6f);
                prev = v;
            }
        }
    }

    // ── Full presence is the baseline, byte for byte ─────────────────────

    public static IEnumerable<object[]> EveryGestureKind() =>
    [
        [nameof(MotionProfiles.DiscoSparkle)], [nameof(MotionProfiles.CurtainWaveForward)], [nameof(MotionProfiles.CurtainWaveRhythmic)],
        [nameof(MotionProfiles.GrooveWave)], [nameof(MotionProfiles.Pulsation)], [nameof(MotionProfiles.SymphonyGenerative)],
        [nameof(MotionProfiles.KineticBeams)], [nameof(MotionProfiles.ClubLayers)], [nameof(MotionProfiles.UndercurrentSwell)],
    ];

    private static MotionProfile ByName(string name) => MotionProfiles.All.Single(p => p.Name == name);

    [Theory]
    [MemberData(nameof(EveryGestureKind))]
    public void FullCue_isByteIdenticalToNoCue(string profileName)
    {
        var p = ByName(profileName);
        var plain = Engine(); var cued = Engine();
        for (int i = 0; i < 800; i++)
            Fingerprint(Tick(cued, p, new MotionCue(1f))).Should().Be(Fingerprint(Tick(plain, p, null)), $"tick {i}");
    }

    [Fact]
    public void ChangingTheCue_neverChangesRandomConsumption_orSpiderOutput()
    {
        foreach (var name in new[] { nameof(MotionProfiles.SymphonyGenerative), nameof(MotionProfiles.KineticBeams), nameof(MotionProfiles.DiscoSparkle) })
        {
            var p = ByName(name);
            var rngA = new Random(11); var rngB = new Random(11);
            var a = new MotionEngine(rngA); var b = new MotionEngine(rngB);
            for (int i = 0; i < 600; i++)
            {
                var ia = Tick(a, p, new MotionCue((i % 80) / 80f));
                var ib = Tick(b, p, new MotionCue(1f));
                Fingerprint(ia, f => f.ProfileId == FixtureProfileStore.SpiderProfileId).Should().Be(
                    Fingerprint(ib, f => f.ProfileId == FixtureProfileStore.SpiderProfileId), $"{name}: Spiders do not respond to presence (tick {i})");
            }
            rngA.Next().Should().Be(rngB.Next(), $"{name}: a varying cue must not consume extra random numbers");
        }
    }

    [Fact]
    public void SameSeedAndSameCues_giveIdenticalRuns()
    {
        var p = MotionProfiles.ClubLayers;
        var a = Engine(3); var b = Engine(3);
        for (int i = 0; i < 500; i++)
        {
            var cue = new MotionCue(0.5f + 0.5f * MathF.Sin(i * 0.05f));
            Fingerprint(Tick(a, p, cue)).Should().Be(Fingerprint(Tick(b, p, cue)));
        }
    }

    // ── Pixel Bar ────────────────────────────────────────────────────────

    private static MotionProfile BaseOnly(MotionProfile p) => p with { PixelBar = p.PixelBar! with { Animation = null } };

    [Fact]
    public void PixelBar_atZeroPresence_isTheBase_atFullIsTheAnimation_andGradientSurvives()
    {
        var animated = MotionProfiles.GroovePulse;                 // base gradient + beat animation
        var baseOnly = BaseOnly(animated);
        var withCue = Engine(); var plain = Engine();
        bool animationShowed = false;
        for (int i = 0; i < 400; i++)
        {
            var zero = Zones(Tick(withCue, animated, new MotionCue(0f))[Bar.Id]);
            var expected = Zones(Tick(plain, baseOnly, null)[Bar.Id]);
            for (int z = 0; z < zero.Length; z++) Dist(zero[z], expected[z]).Should().BeLessThan(1e-6f, $"tick {i} zone {z}: presence 0 shows the base");
        }
        var full = Engine(); var baseline = Engine();
        for (int i = 0; i < 400; i++)
        {
            var f = Zones(Tick(full, animated, new MotionCue(1f))[Bar.Id]);
            var b = Zones(Tick(baseline, baseOnly, null)[Bar.Id]);
            if (f.Zip(b).Any(t => Dist(t.First, t.Second) > 0.05f)) animationShowed = true;
        }
        animationShowed.Should().BeTrue("at full presence the animation is visible over the base");
    }

    [Fact]
    public void PixelBar_intermediatePresence_interpolatesBaseToAnimation_monotonically()
    {
        var animated = MotionProfiles.GroovePulse; var baseOnly = BaseOnly(animated);
        float[] ps = [0f, 0.25f, 0.5f, 0.75f, 1f];
        var engines = ps.Select(_ => Engine()).ToArray(); var baseEngine = Engine();
        for (int i = 0; i < 300; i++)
        {
            var baseZones = Zones(Tick(baseEngine, baseOnly, null)[Bar.Id]);
            var zs = ps.Select((p, k) => Zones(Tick(engines[k], animated, new MotionCue(p))[Bar.Id])).ToArray();
            var distance = zs.Select(z => z.Zip(baseZones).Sum(t => Dist(t.First, t.Second))).ToArray();
            for (int k = 1; k < ps.Length; k++) distance[k].Should().BeGreaterThanOrEqualTo(distance[k - 1] - 1e-5f, $"tick {i}: more presence is never closer to the base");
            for (int z = 0; z < zs[4].Length; z++)       // linear in presence: zone(p) = Lerp(base, zone(1), p)
            {
                var expect = RgbColor.Lerp(baseZones[z], zs[4][z], 0.5f);
                Dist(zs[2][z], expect).Should().BeLessThan(1e-4f);
            }
        }
    }

    [Fact]
    public void PixelBar_animationKeepsRunningUnderALowCue_soRaisingPresenceRevealsItMidFlight()
    {
        var animated = MotionProfiles.GroovePulse;
        var dipped = Engine(); var steady = Engine();
        for (int i = 0; i < 900; i++)
        {
            float p = i is >= 200 and < 700 ? 0f : 1f;     // hidden for 12.5 s, then back
            var a = Fingerprint(Tick(dipped, animated, new MotionCue(p)));
            var b = Fingerprint(Tick(steady, animated, new MotionCue(1f)));
            if (i >= 700) a.Should().Be(b, $"tick {i}: the animation was never restarted");
        }
    }

    // ── Spatial path ─────────────────────────────────────────────────────

    private static readonly MotionProfile PathForward = MotionProfiles.CurtainWaveForward;

    [Fact]
    public void Path_atZeroPresence_returnsWashesToStageLevel_notStageMin_andTheBarToItsBase()
    {
        var e = Engine();
        for (int i = 0; i < 600; i++)
        {
            var intents = Tick(e, PathForward, new MotionCue(0f));
            foreach (var w in Washes)
            {
                intents[w.Id].IsActive.Should().BeTrue($"tick {i} {w.Name}: no Dark cut at presence 0");
                intents[w.Id].Dimmer.Should().BeApproximately(Composed, 1e-6f, "Stage's composed level, not its Min floor");
                Dist(intents[w.Id].Color, Grey).Should().BeLessThan(1e-6f);
            }
            Zones(intents[Bar.Id]).Should().OnlyContain(c => Dist(c, Grey) < 1e-6f, "no Base: the bar is Stage's solid colour");
        }
    }

    [Fact]
    public void Path_fadingOut_movesEveryWashMonotonicallyTowardStage_neverAboveIt_neverDark()
    {
        float[] ps = [1f, 0.75f, 0.5f, 0.25f, 0f];
        var engines = ps.Select(_ => Engine()).ToArray();
        bool sawDarkAtFull = false;
        for (int i = 0; i < 700; i++)
        {
            var frames = ps.Select((p, k) => Tick(engines[k], PathForward, new MotionCue(p))).ToArray();
            foreach (var w in Washes)
            {
                if (!frames[0][w.Id].IsActive) sawDarkAtFull = true;
                for (int k = 1; k < ps.Length; k++)
                {
                    frames[k][w.Id].IsActive.Should().BeTrue($"tick {i} {w.Name} p={ps[k]}: presence < 1 never cuts to Dark");
                    float prev = frames[k - 1][w.Id].IsActive ? frames[k - 1][w.Id].Dimmer : 0f;
                    frames[k][w.Id].Dimmer.Should().BeGreaterThanOrEqualTo(prev - 1e-5f, "less presence is never further from Stage's level");
                    frames[k][w.Id].Dimmer.Should().BeLessThanOrEqualTo(Composed + 1e-5f, "never above what Stage composed");
                }
            }
        }
        sawDarkAtFull.Should().BeTrue("the scenario does exercise the Dark-background cut at full presence");
    }

    [Fact]
    public void Path_neverActivatesAFixtureStageLeftDark()
    {
        foreach (float p in new[] { 0f, 0.3f, 0.7f, 1f })
        {
            var e = Engine();
            for (int i = 0; i < 300; i++)
            {
                var intents = Tick(e, PathForward, new MotionCue(p), inactive: ["WR", "Spot"]);
                intents[Fx("WR").Id].IsActive.Should().BeFalse($"p={p} tick {i}");
                intents[Fx("Spot").Id].IsActive.Should().BeFalse();
            }
        }
    }

    [Fact]
    public void Path_keepsRunningUnderALowCue_soItsPhaseIsNotLost()
    {
        var dipped = Engine(); var steady = Engine();
        for (int i = 0; i < 1200; i++)
        {
            float p = i is >= 100 and < 900 ? 0f : 1f;
            var a = Fingerprint(Tick(dipped, PathForward, new MotionCue(p)));
            var b = Fingerprint(Tick(steady, PathForward, new MotionCue(1f)));
            if (i >= 900) a.Should().Be(b, $"tick {i}: the wave resumed where it would have been");
        }
    }

    // ── Wash choreography ────────────────────────────────────────────────

    [Fact]
    public void WashChoreography_atZeroPresence_isStagesLevelAndColour_notStageMin()
    {
        var e = Engine();
        for (int i = 0; i < 600; i++)
        {
            var intents = Tick(e, MotionProfiles.IslandsDrift, new MotionCue(0f));
            foreach (var w in Washes)
            {
                intents[w.Id].IsActive.Should().BeTrue();
                intents[w.Id].Dimmer.Should().BeApproximately(Composed, 1e-6f);
                Dist(intents[w.Id].Color, Grey).Should().BeLessThan(1e-6f);
            }
        }
    }

    [Fact]
    public void WashChoreography_interpolatesMonotonically_andNeverBreaksStagesCeiling()
    {
        float[] ps = [1f, 0.75f, 0.5f, 0.25f, 0f];
        var engines = ps.Select(_ => Engine()).ToArray();
        bool dimmedAtFull = false;
        for (int i = 0; i < 700; i++)
        {
            var frames = ps.Select((p, k) => Tick(engines[k], MotionProfiles.IslandsDrift, new MotionCue(p))).ToArray();
            if (Washes.Any(w => !frames[0][w.Id].IsActive || frames[0][w.Id].Dimmer < Composed - 0.05f)) dimmedAtFull = true;
            foreach (var w in Washes)
            for (int k = 0; k < ps.Length; k++)
            {
                var fi = frames[k][w.Id];
                fi.Dimmer.Should().BeLessThanOrEqualTo(Composed + 1e-5f);
                if (fi.IsActive) fi.Dimmer.Should().BeGreaterThanOrEqualTo(MathF.Min(StageMin, Composed) - 1e-5f);
                if (k > 0)
                {
                    float prev = frames[k - 1][w.Id].IsActive ? frames[k - 1][w.Id].Dimmer : 0f;
                    (fi.IsActive ? fi.Dimmer : 0f).Should().BeGreaterThanOrEqualTo(prev - 1e-5f);
                }
            }
        }
        dimmedAtFull.Should().BeTrue("the choreography does dim washes at full presence, so the interpolation is not vacuous");
    }

    // ── Intensity modulation ─────────────────────────────────────────────

    private static MotionProfile Oscillating(float depth) => new()
    {
        Name = "osc",
        Modulation = [new IntensityModulation { Kind = ModulationKind.Oscillate, Depth = depth, Timing = MotionTimingMode.Timer, CycleSeconds = 4f, FixtureNames = ["WL"] }],
    };

    [Fact]
    public void Modulation_depthScalesWithPresence_andZeroIsUnmodulated()
    {
        var p = Oscillating(0.6f);
        var full = Engine(); var half = Engine(); var zero = Engine();
        float maxDev = 0f;
        for (int i = 0; i < 400; i++)
        {
            float d1 = Tick(full, p, new MotionCue(1f))[Fx("WL").Id].Dimmer - Composed;
            float dh = Tick(half, p, new MotionCue(0.5f))[Fx("WL").Id].Dimmer - Composed;
            float d0 = Tick(zero, p, new MotionCue(0f))[Fx("WL").Id].Dimmer - Composed;
            dh.Should().BeApproximately(0.5f * d1, 1e-5f, $"tick {i}");
            d0.Should().BeApproximately(0f, 1e-6f, "presence 0 is exactly Stage's level");
            maxDev = MathF.Max(maxDev, MathF.Abs(d1));
        }
        maxDev.Should().BeGreaterThan(0.05f, "the modulation does move the level at full presence");
    }

    [Fact]
    public void Modulation_phaseStaysContinuousWhilePresenceChanges()
    {
        var p = Oscillating(0.6f);
        var ramped = Engine(); var steady = Engine();
        for (int i = 0; i < 1000; i++)
        {
            float presence = i is >= 100 and < 500 ? MathF.Abs(MathF.Sin(i * 0.02f)) : 1f;
            float a = Tick(ramped, p, new MotionCue(presence))[Fx("WL").Id].Dimmer;
            float b = Tick(steady, p, new MotionCue(1f))[Fx("WL").Id].Dimmer;
            if (i >= 500) a.Should().BeApproximately(b, 1e-6f, $"tick {i}");
            else a.Should().BeApproximately(Composed + presence * (b - Composed), 1e-5f);
        }
    }

    [Fact]
    public void Suppression_fadesItsDarkPhaseIn_andOnlyFullPresenceSwitchesOff()
    {
        var p = new MotionProfile { Name = "sup", Modulation = [new IntensityModulation { Kind = ModulationKind.Suppression, DarkFraction = 1f, FixtureNames = ["WL"] }] };
        Tick(Engine(), p, new MotionCue(1f))[Fx("WL").Id].IsActive.Should().BeFalse();
        var half = Tick(Engine(), p, new MotionCue(0.5f))[Fx("WL").Id];
        half.IsActive.Should().BeTrue(); half.Dimmer.Should().BeApproximately(Composed * 0.5f, 1e-6f);
        var zero = Tick(Engine(), p, new MotionCue(0f))[Fx("WL").Id];
        zero.IsActive.Should().BeTrue(); zero.Dimmer.Should().Be(Composed);
    }
}
