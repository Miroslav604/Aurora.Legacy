namespace Aurora.Show.Tests;

/// <summary>
/// M10 — Color and Stage as independent layers. Synthetic transition profiles give the two layers different
/// cadences (Color a new palette every 20s blending over 4s; Stage a new composition every 8s blending
/// over 1s), and the tests drive a seeded <see cref="ShowDirector"/> through them. The single-cadence
/// regression bar — all 32 vanilla Vibes byte-identical to the single-clock director — lives in
/// <see cref="GoldenRegressionTests"/>.
/// </summary>
public sealed class LayerCadenceTests
{
    private static readonly RigDefinition Rig = TestRigs.WithRetiredSpiderC();
    private static readonly string[] Washes = ["WL", "WR", "L1", "L2", "R1", "R2"];

    private static Guid Id(string name) => Rig.Fixtures.First(f => f.Name == name).Id;

    private static IReadOnlyList<VibeDefinition> AllVibes =>
        [.. SunsetVibes.All, .. MoonlightVibes.All, .. StarboundVibes.All, .. AfterglowVibes.All];

    // ── Synthetic profiles ─────────────────────────────────────────────────

    private static TimerSettings Every(float seconds) => new() { MinSeconds = seconds, MaxSeconds = seconds };

    private static LayerCadence Timer(float interval, float blend) =>
        new() { Mode = TransitionTriggerMode.Timer, Timer = Every(interval), BlendDuration = blend };

    private static LayerCadence Manual(float blend) => new() { Mode = TransitionTriggerMode.Manual, BlendDuration = blend };

    /// <summary>Color on its own cadence, Stage on its own.</summary>
    private static TransitionProfile Separate(LayerCadence color, LayerCadence stage) => new()
    {
        Name = "synthetic", Mode = color.Mode, BlendDuration = color.BlendDuration, Timer = color.Timer, Music = color.Music,
        StageCadence = stage,
    };

    private static TransitionProfile Linked(LayerCadence both) => new()
    {
        Name = "synthetic-linked", Mode = both.Mode, BlendDuration = both.BlendDuration, Timer = both.Timer, Music = both.Music,
    };

    /// <summary>The cadences the issue describes: Color every 20s over 4s, Stage every 8s over 1s.</summary>
    private static readonly TransitionProfile Differential = Separate(Timer(20f, 4f), Timer(8f, 1f));

    private static readonly ColorProfile VividColor = new()
    {
        Name = "vivid", Saturation = 1f, Brightness = 1f, DriftSpeed = HueStep.Fast, Harmony = ColorHarmony.Triadic,
    };

    private static StageFixtureRules Rules(float lo = 0.8f, float hi = 0.8f, bool random = false, float ceiling = 1f, bool enabled = true) => new()
    {
        Enabled = enabled, MinIntensity = lo, MaxIntensity = hi, Ceiling = ceiling,
        Behavior = random ? StageIntensityBehavior.Random : StageIntensityBehavior.Fixed,
        ColorWeights = new ColorWeights { Primary = 1, Secondary = 1, Accent = 1 },
    };

    /// <summary>Six washes and both Spider bars at a fixed level, each wearing a randomly rolled palette role.</summary>
    private static StageProfile FixedStage(RoomBrightnessBudget? budget = null) => new()
    {
        Name = "fixed-stage", Budget = budget,
        Fixtures = Washes.Concat(["Spider L", "Spider R"]).ToDictionary(n => n, _ => Rules()),
    };

    /// <summary>Washes at random levels, so every new composition really differs from the last.</summary>
    private static StageProfile RandomStage() => new()
    {
        Name = "random-stage",
        Fixtures = Washes.ToDictionary(n => n, _ => Rules(0.2f, 1f, random: true)),
    };

    // Motion profiles with something that moves: Spider arms sweeping, a Spider choreography, a wash chase.
    // The vanilla Vibes carry none of these, so continuity has to be shown on synthetic ones.
    private static MotionProfile SweepingSpiders() => new()
    {
        Name = "sweep",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new SpiderMovementSettings { Mode = SpiderMovementMode.Sweep, Speed = MotionSpeed.Fast, BaseAngle = 0f, SweepRange = 30f },
        },
    };

    private static MotionProfile ChoreographedSpiders() => new()
    {
        Name = "choreo",
        SpiderChoreography = new SpiderChoreographySettings
        {
            Timing = MotionTimingMode.Timer, StepSeconds = 0.5f, RepositionProbability = 0.5f, MoveProbability = 1f,
        },
    };

    private static MotionProfile ChasingWashes() => new()
    {
        Name = "chase",
        WashChoreography = new WashChoreographySettings
        {
            Pattern = WashPattern.Chase, Fixtures = Washes, Colors = WashColorMode.Traveling,
            Timing = MotionTimingMode.Timer, StepSeconds = 0.5f,
        },
    };

    // ── Harness ────────────────────────────────────────────────────────────

    private sealed class Show
    {
        private readonly DateTimeOffset _t0 = new(2026, 3, 1, 21, 0, 0, TimeSpan.Zero);
        private int _tick;

        public ShowDirector Director { get; }
        public RigIntent Intent { get; private set; } = null!;
        public ShowStatus Status { get; private set; } = null!;
        public float Seconds => _tick * Dt;

        public const float Dt = 0.1f;

        public Show(int seed = 1, ColorProfile? color = null, StageProfile? stage = null, MotionProfile? motion = null, TransitionProfile? transition = null)
        {
            Director = new ShowDirector(Rig, seed);
            Director.SetProfileOverrides(new ProfileOverrides
            {
                Color = color ?? VividColor, Stage = stage ?? FixedStage(), Motion = motion ?? new MotionProfile(), Transition = transition,
            });
        }

        public void Tick(AudioSnapshot? audio = null)
        {
            Intent = Director.Tick(new ShowContext { Now = _t0.AddMilliseconds(_tick++ * (long)(Dt * 1000)), Audio = audio });
            Status = Director.BuildStatus(audio);
        }

        public void Run(float seconds, Action? each = null, AudioSnapshot? audio = null)
        {
            int n = (int)MathF.Round(seconds / Dt);
            for (int i = 0; i < n; i++) { Tick(audio); each?.Invoke(); }
        }

        public bool ColorBlending => Status.ColorTransitionProgress > 0f;
        public bool StageBlending => Status.StageTransitionProgress > 0f;

        public ColorPalette Palette => Director.GetCurrentPalette()!.Value.Palette;
        public FixtureIntent Fixture(string name) => Intent.Fixtures[Id(name)];
    }

    /// <summary>Runs <paramref name="seconds"/> and returns how many times each layer started a blend.</summary>
    private static (int Color, int Stage) CountBlendStarts(Show show, float seconds)
    {
        int color = 0, stage = 0;
        bool wasColor = show.ColorBlending, wasStage = show.StageBlending;
        show.Run(seconds, () =>
        {
            if (show.ColorBlending && !wasColor) color++;
            if (show.StageBlending && !wasStage) stage++;
            wasColor = show.ColorBlending;
            wasStage = show.StageBlending;
        });
        return (color, stage);
    }

    private static string Frame(RigIntent i)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var f in Rig.Fixtures)
        {
            var fi = i.Fixtures[f.Id];
            if (fi.Laser is not null || fi.Atmosphere is not null) continue;
            sb.Append(fi.IsActive ? '1' : '0').Append(fi.Dimmer.ToString("R")).Append(fi.Strobe.ToString("R")).Append(fi.UV.ToString("R"));
            sb.Append(fi.Color.R.ToString("R")).Append(fi.Color.G.ToString("R")).Append(fi.Color.B.ToString("R")).Append(fi.SpiderMotion?.ToString()).Append('|');
        }
        return sb.ToString();
    }

    // Level and arm motion only — what Motion and Stage's levels decide, without the colours Color and the rolled roles decide.
    private static string Levels(RigIntent i) => string.Concat(Rig.Fixtures
        .Where(f => i.Fixtures[f.Id].Laser is null && i.Fixtures[f.Id].Atmosphere is null)
        .Select(f => $"{(i.Fixtures[f.Id].IsActive ? 1 : 0)}{i.Fixtures[f.Id].Dimmer:R}{i.Fixtures[f.Id].SpiderMotion}|"));

    // ── Independent timers and blends ──────────────────────────────────────

    [Fact]
    public void ColorAndStage_startBlendsOnTheirOwnTimers()
    {
        var show = new Show(transition: Differential);
        show.Run(15f);   // let the opening forced blend settle

        var (color, stage) = CountBlendStarts(show, 120f);

        color.Should().BeInRange(4, 6, "Color waits 20s and blends 4s: one look about every 24s");
        stage.Should().BeInRange(12, 14, "Stage waits 8s and blends 1s: one composition about every 9s");
        stage.Should().BeGreaterThanOrEqualTo(2 * color);
    }

    [Fact]
    public void EachLayerBlendsForItsOwnDuration()
    {
        var show = new Show(transition: Differential);
        show.Run(15f);

        float longestColor = 0f, longestStage = 0f, runColor = 0f, runStage = 0f;
        show.Run(100f, () =>
        {
            runColor = show.ColorBlending ? runColor + Show.Dt : 0f;
            runStage = show.StageBlending ? runStage + Show.Dt : 0f;
            longestColor = MathF.Max(longestColor, runColor);
            longestStage = MathF.Max(longestStage, runStage);
        });

        longestColor.Should().BeApproximately(4f, 0.3f);
        longestStage.Should().BeApproximately(1f, 0.3f);
    }

    [Fact]
    public void BlendProgress_isIndependent_andReportedPerLayer()
    {
        var show = new Show(transition: Differential);
        show.Run(15f);

        bool sawStageOnly = false, sawColorOnly = false, sawBoth = false;
        show.Run(120f, () =>
        {
            bool c = show.ColorBlending, s = show.StageBlending;
            sawStageOnly |= s && !c;
            sawColorOnly |= c && !s;
            sawBoth      |= c && s;
            if (c || s) show.Status.IsTransitioning.Should().BeTrue();
        });

        sawStageOnly.Should().BeTrue("Stage changes while Color holds still");
        sawColorOnly.Should().BeTrue("Color changes while Stage holds still");
        sawBoth.Should().BeTrue("and the two blends overlap, which is the case that needs the merge");
    }

    // ── One layer regenerating without the other ───────────────────────────

    [Fact]
    public void ColorOnly_regeneration_changesThePalette_andLeavesStageAlone()
    {
        var show = new Show(stage: RandomStage(), transition: Separate(Timer(20f, 4f), Manual(1f)));
        show.Run(15f);

        var hues = new HashSet<int>();
        var levels = new Dictionary<string, float>();
        foreach (var w in Washes) levels[w] = show.Fixture(w).Dimmer;

        show.Run(100f, () =>
        {
            show.StageBlending.Should().BeFalse("Stage is on Manual and nothing forced it");
            hues.Add((int)(show.Palette.PrimaryHue / 10));
            foreach (var w in Washes)
            {
                show.Fixture(w).IsActive.Should().BeTrue();
                show.Fixture(w).Dimmer.Should().Be(levels[w], $"{w}'s composition did not change");
            }
        });

        hues.Count.Should().BeGreaterThan(2, "Color kept generating palettes");
    }

    [Fact]
    public void StageOnly_regeneration_changesTheComposition_andLeavesThePaletteAlone()
    {
        var show = new Show(stage: RandomStage(), transition: Separate(Manual(4f), Timer(8f, 1f)));
        show.Run(15f);

        var palette = show.Palette;
        var seen = new HashSet<string>();

        show.Run(100f, () =>
        {
            show.ColorBlending.Should().BeFalse("Color is on Manual and nothing forced it");
            show.Palette.Should().Be(palette, "no new palette was generated");
            if (!show.StageBlending) seen.Add(string.Join(',', Washes.Select(w => show.Fixture(w).Dimmer)));
        });

        seen.Count.Should().BeGreaterThan(5, "Stage kept composing new levels");
    }

    [Fact]
    public void ARolledPaletteRole_survivesColorRegeneration()
    {
        // Every wash rolls a role once per Stage composition; a new palette changes what the role looks like,
        // never which role the wash wears.
        var show = new Show(transition: Separate(Timer(10f, 2f), Manual(1f)));
        show.Run(10f);

        var roles = new Dictionary<string, int>();
        int Role(string w)
        {
            var c = show.Fixture(w).Color; var p = show.Palette;
            return c == p.Primary ? 0 : c == p.Secondary ? 1 : c == p.Accent ? 2 : -1;
        }

        int palettes = 0; var last = show.Palette;
        show.Run(80f, () =>
        {
            if (show.ColorBlending) return;
            if (show.Palette != last) { palettes++; last = show.Palette; }
            foreach (var w in Washes)
            {
                int r = Role(w);
                r.Should().BeGreaterThanOrEqualTo(0, $"{w} wears one of the palette's three colours when nothing is blending");
                if (!roles.TryAdd(w, r)) roles[w].Should().Be(r, $"{w} keeps its role");
            }
        });

        palettes.Should().BeGreaterThan(2);
    }

    [Fact]
    public void WhileStageBlends_colourStaysOnTheLivePalette()
    {
        var show = new Show(stage: RandomStage(), transition: Separate(Manual(4f), Timer(8f, 2f)));
        show.Run(15f);
        var p = show.Palette;

        show.Run(60f, () =>
        {
            if (!show.StageBlending) return;
            foreach (var w in Washes.Where(w => show.Fixture(w).IsActive))
            {
                var c = show.Fixture(w).Color;
                float max = MathF.Max(c.R, MathF.Max(c.G, c.B));
                max.Should().BeGreaterThan(0.5f, "a Stage blend between two palette colours never goes dark");
            }
        });

        show.Palette.Should().Be(p);
    }

    // ── No half-updated frames ─────────────────────────────────────────────

    [Fact]
    public void OverlappingBlends_neverTearAFrame()
    {
        var show = new Show(stage: RandomStage(), transition: Separate(Timer(5f, 4f), Timer(3f, 1f)));
        show.Run(10f);

        var prevLevel = Washes.ToDictionary(w => w, w => show.Fixture(w).Dimmer);
        float prevHue = show.Palette.PrimaryHue;
        int overlaps = 0;

        show.Run(120f, () =>
        {
            if (show.ColorBlending && show.StageBlending) overlaps++;

            foreach (var w in Washes)
            {
                var d = show.Fixture(w).Dimmer;
                d.Should().BeInRange(0f, 1f);
                MathF.Abs(d - prevLevel[w]).Should().BeLessThan(0.12f, $"{w} moves with the Stage blend, never jumps");
                prevLevel[w] = d;
            }

            float hue = show.Palette.PrimaryHue;
            float step = MathF.Abs(hue - prevHue);
            if (step > 180f) step = 360f - step;
            step.Should().BeLessThan(8f, "the palette moves with the Color blend, never jumps");
            prevHue = hue;
        });

        overlaps.Should().BeGreaterThan(20, "the run really exercised overlapping blends");
    }

    // ── Motion continuity ──────────────────────────────────────────────────

    [Fact]
    public void Motion_isUndisturbed_byColorAndStageRegeneration_onEveryVanillaMotionProfile()
    {
        // Same seeds, same Motion, same Stage limits — once with both layers regenerating on their own
        // clocks, once with neither ever regenerating. Levels and arm movement must match tick for tick.
        List<(string Name, MotionProfile Motion)> motions = [.. AllVibes.Select(v => (v.Name, v.Motion)), ("sweep", SweepingSpiders()), ("choreo", ChoreographedSpiders()), ("chase", ChasingWashes())];

        foreach (var (vibe, index) in motions.Select((m, i) => (m, i)))
        {
            var regenerating = new Show(index + 1, stage: FixedStage(), motion: vibe.Motion, transition: Separate(Timer(5f, 4f), Timer(3f, 1f)));
            var still        = new Show(index + 1, stage: FixedStage(), motion: vibe.Motion, transition: Separate(Manual(4f), Manual(4f)));

            regenerating.Run(15f); still.Run(15f);

            int blends = 0;
            for (int i = 0; i < 600; i++)
            {
                regenerating.Tick(); still.Tick();
                if (regenerating.ColorBlending || regenerating.StageBlending) blends++;
                Levels(regenerating.Intent).Should().Be(Levels(still.Intent), $"{vibe.Name}, tick {i}");
            }
            blends.Should().BeGreaterThan(100, $"{vibe.Name}: the regenerating run really did regenerate");
        }
    }

    [Fact]
    public void SpiderChoreography_doesNotRestart_whenColorChanges()
    {
        var a = new Show(7, motion: ChoreographedSpiders(), transition: Separate(Timer(4f, 2f), Manual(1f)));
        var b = new Show(7, motion: ChoreographedSpiders(), transition: Separate(Manual(2f), Manual(1f)));
        a.Run(10f); b.Run(10f);

        var armsA = new List<string>();
        for (int i = 0; i < 900; i++)
        {
            a.Tick(); b.Tick();
            armsA.Add(Levels(a.Intent));
            Levels(a.Intent).Should().Be(Levels(b.Intent), $"tick {i}");
        }
        armsA.Distinct().Count().Should().BeGreaterThan(10, "the choreography actually moves, so equality means something");
    }

    [Fact]
    public void WashChoreography_doesNotRestart_whenStageRegenerates()
    {
        var a = new Show(8, stage: FixedStage(), motion: ChasingWashes(), transition: Separate(Manual(2f), Timer(2f, 1f)));
        var b = new Show(8, stage: FixedStage(), motion: ChasingWashes(), transition: Separate(Manual(2f), Manual(1f)));
        a.Run(10f); b.Run(10f);

        var seen = new HashSet<string>();
        int stageBlends = 0;
        for (int i = 0; i < 900; i++)
        {
            a.Tick(); b.Tick();
            if (a.StageBlending) stageBlends++;
            seen.Add(Levels(a.Intent));
            Levels(a.Intent).Should().Be(Levels(b.Intent), $"tick {i}");
        }
        seen.Count.Should().BeGreaterThan(3, "the chase actually steps, so equality means something");
        stageBlends.Should().BeGreaterThan(100);
    }

    // ── Vibe handovers and forced blends ───────────────────────────────────

    [Fact]
    public void AHandover_blendsBothLayersAtOnce_andTheCadencesResumeAfterwards()
    {
        var show = new Show(transition: Differential);
        show.Run(30f);
        show.ColorBlending.Should().BeFalse();

        show.Director.SetVibeFromAnyPhase(AllVibes[5].Name);
        show.Tick();
        show.ColorBlending.Should().BeTrue("a handover blends Color …");
        show.StageBlending.Should().BeTrue("… and Stage together");

        // Stage's one-second blend finishes first, Color's four-second blend later.
        float stageDone = 0f, colorDone = 0f;
        for (int i = 0; i < 80 && (stageDone == 0f || colorDone == 0f); i++)
        {
            show.Tick();
            if (stageDone == 0f && !show.StageBlending) stageDone = show.Seconds;
            if (colorDone == 0f && !show.ColorBlending) colorDone = show.Seconds;
        }
        stageDone.Should().BeLessThan(colorDone);

        var (color, stage) = CountBlendStarts(show, 100f);
        color.Should().BeGreaterThan(0, "Color's own cadence resumes");
        stage.Should().BeGreaterThan(color, "and so does Stage's, still faster");
    }

    [Fact]
    public void Status_reportsAHandover_andTheArmHold_onlyWhileAForcedBlendRuns()
    {
        var show = new Show(transition: Differential);
        show.Run(30f);
        show.Status.HandoverActive.Should().BeFalse("nothing forced; ordinary cadence blends are not handovers");
        show.Status.SpiderArmsHeld.Should().BeFalse();

        // An ordinary cadence blend is not a handover.
        int ordinary = 0;
        show.Run(60f, () => { if (show.ColorBlending || show.StageBlending) { ordinary++; show.Status.HandoverActive.Should().BeFalse(); } });
        ordinary.Should().BeGreaterThan(0);

        show.Director.SetVibeFromAnyPhase(AllVibes[5].Name);
        show.Tick();
        show.Status.HandoverActive.Should().BeTrue();
        show.Status.SpiderArmsHeld.Should().BeTrue();

        // Stage settles first; the handover — and the hold — last until Color has too.
        float stageDone = 0f, colorDone = 0f;
        while (colorDone == 0f)
        {
            show.Tick();
            if (stageDone == 0f && !show.StageBlending) stageDone = show.Seconds;
            if (!show.ColorBlending) colorDone = show.Seconds;
            else show.Status.HandoverActive.Should().BeTrue($"still handing over at {show.Seconds:0.0}s");
        }
        show.Tick();
        show.Status.HandoverActive.Should().BeFalse();
        show.Status.SpiderArmsHeld.Should().BeFalse();
    }

    [Fact]
    public void ForceNextLook_blendsBothLayers()
    {
        var show = new Show(transition: Differential);
        show.Run(12f);

        show.Director.ForceNextLook();
        show.Tick();

        show.ColorBlending.Should().BeTrue();
        show.StageBlending.Should().BeTrue();
    }

    [Fact]
    public void ForcedBlend_toTheNextLook_landsOnTheLookItWasHeadingFor()
    {
        // Pressing Next mid-blend settles the destination first (the single-clock behaviour), per layer.
        var show = new Show(stage: RandomStage(), transition: Separate(Timer(5f, 4f), Timer(3f, 2f)));
        show.Run(20f);
        while (!show.ColorBlending || !show.StageBlending) show.Tick();
        show.Run(0.5f);

        show.Director.ForceNextLook();
        show.Tick();

        show.Status.ColorTransitionProgress.Should().BeLessThan(0.1f, "a fresh blend started");
        show.Status.StageTransitionProgress.Should().BeLessThan(0.1f);
    }

    [Fact]
    public void TuningOnlyColor_onSeparateCadences_forcesOnlyTheColorLayer()
    {
        var stage = FixedStage();   // the same instance: a Stage profile's fixture map compares by reference
        var show = new Show(stage: stage, transition: Separate(Manual(3f), Manual(3f)));
        show.Run(12f);
        show.ColorBlending.Should().BeFalse();
        show.StageBlending.Should().BeFalse();

        show.Director.SetProfileOverrides(new ProfileOverrides
        {
            Color = VividColor with { Saturation = 0.6f }, Stage = stage, Motion = new MotionProfile(), Transition = Separate(Manual(3f), Manual(3f)),
        });
        show.Tick();

        show.ColorBlending.Should().BeTrue("the tuned Color profile is blended in");
        show.StageBlending.Should().BeFalse("Stage's profile did not change, so Stage is left alone");
    }

    [Fact]
    public void SpiderArms_stayHeld_untilEveryForcedBlendHasSettled()
    {
        var show = new Show(3, motion: SweepingSpiders(), transition: Differential);
        show.Run(30f);

        string Arms() => show.Fixture("Spider L").SpiderMotion?.ToString() ?? "";

        show.Director.SetVibeFromAnyPhase(AllVibes[9].Name);
        show.Tick();
        string held = Arms();

        float stageDone = 0f, colorDone = 0f;
        while (colorDone == 0f)
        {
            show.Tick();
            if (stageDone == 0f && !show.StageBlending) stageDone = show.Seconds;
            if (!show.ColorBlending) colorDone = show.Seconds;
            else Arms().Should().Be(held, $"arms stay held at {show.Seconds:0.0}s, even after Stage's 1s blend has settled");
        }
        stageDone.Should().BeLessThan(colorDone, "Stage settled well before Color, which is the case being protected");

        var after = new List<string>();
        show.Run(10f, () => after.Add(Arms()));
        after.Distinct().Count().Should().BeGreaterThan(1, "once every forced blend has settled the arms move again");
    }

    [Fact]
    public void AnOrdinaryBlendFinishing_doesNotReleaseAHoldAnotherLayerStillNeeds()
    {
        // Color is mid-way through an ordinary 3s blend when a Stage-only tuning forces a long Stage blend.
        var show = new Show(3, stage: RandomStage(), motion: SweepingSpiders(), transition: Separate(Timer(3f, 3f), Manual(8f)));
        show.Run(12f);
        while (!show.ColorBlending) show.Tick();

        show.Director.SetProfileOverrides(new ProfileOverrides
        {
            Color = VividColor, Stage = RandomStage() with { Name = "tuned" } with
            {
                Fixtures = Washes.ToDictionary(n => n, _ => Rules(0.3f, 0.6f, random: true)),
            },
            Motion = SweepingSpiders(), Transition = Separate(Timer(3f, 3f), Manual(8f)),
        });
        show.Tick();
        string held = show.Fixture("Spider L").SpiderMotion?.ToString() ?? "";

        show.Run(1f);
        while (show.ColorBlending)
        {
            show.Tick();
            if (!show.StageBlending) break;
        }
        // Color's ordinary blend has finished; Stage's forced one has not.
        show.StageBlending.Should().BeTrue();
        (show.Fixture("Spider L").SpiderMotion?.ToString() ?? "").Should().Be(held, "the forced Stage blend still owns the hold");
    }

    // ── Participation, ceilings and the room budget ────────────────────────

    [Fact]
    public void StageParticipation_andIndividualCeilings_holdAcrossOverlappingBlends()
    {
        var stage = new StageProfile
        {
            Name = "ceilings",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = Rules(0.1f, 1f, random: true, ceiling: 0.5f),
                ["WR"] = Rules(0.1f, 1f, random: true, ceiling: 0.35f),
                ["L1"] = Rules(0.1f, 1f, random: true),
                ["R1"] = Rules(enabled: false),
            },
        };
        var show = new Show(stage: stage, transition: Separate(Timer(5f, 4f), Timer(3f, 2f)));
        show.Run(8f);

        show.Run(150f, () =>
        {
            show.Fixture("WL").Dimmer.Should().BeLessThanOrEqualTo(0.5f + 1e-4f);
            show.Fixture("WR").Dimmer.Should().BeLessThanOrEqualTo(0.35f + 1e-4f);
            show.Fixture("R1").IsActive.Should().BeFalse("a disabled fixture is never lit by any blend");
            foreach (var other in new[] { "L2", "R2", "Spot", "Spider L", "Spider R", "Spider C" })
                show.Fixture(other).IsActive.Should().BeFalse($"{other} is not in the Stage profile");
        });
    }

    [Fact]
    public void TheRoomBudget_holdsOnEveryFrame_duringOverlappingBlends()
    {
        var budget = new RoomBrightnessBudget { Enabled = true, MaxBrightness = 0.2f, ReleaseSeconds = 0f };
        var stage  = new StageProfile
        {
            Name = "bright", Budget = budget,
            Fixtures = Washes.ToDictionary(n => n, _ => Rules(0.7f, 1f, random: true)),
        };
        var show = new Show(stage: stage, transition: Separate(Timer(5f, 4f), Timer(3f, 2f)));
        show.Run(6f);

        float peakRaw = 0f; int overlaps = 0;
        var none = new HashSet<Guid>();
        show.Run(120f, () =>
        {
            if (show.ColorBlending && show.StageBlending) overlaps++;
            peakRaw = MathF.Max(peakRaw, show.Status.RoomBrightness);
            RoomBrightnessModel.Estimate(show.Intent.Fixtures, Rig, budget, none).Should().BeLessThanOrEqualTo(0.2f + 1e-3f);
        });

        peakRaw.Should().BeGreaterThan(0.2f, "the composed output really did exceed the budget, so it really was enforced");
        overlaps.Should().BeGreaterThan(20);
    }

    // ── Effects and Blackout ───────────────────────────────────────────────

    [Fact]
    public void Blackout_winsOverBothLayers_andTheLayersCarryOn()
    {
        var show = new Show(stage: RandomStage(), transition: Separate(Timer(5f, 4f), Timer(3f, 2f)));
        show.Run(10f);
        while (!show.ColorBlending || !show.StageBlending) show.Tick();

        show.Director.TriggerEffect(new LiveEffectRequest { Effect = LiveEffectType.Blackout });
        for (int i = 0; i < 20; i++)
        {
            show.Tick();
            show.Intent.Fixtures.Values.Where(f => f.Laser is null && f.Atmosphere is null).Should().OnlyContain(f => !f.IsActive, $"tick {i}");
        }

        var (color, stage) = CountBlendStarts(show, 60f);
        (color + stage).Should().BeGreaterThan(0, "the layers kept their cadences underneath the blackout");
        Washes.Any(w => show.Fixture(w).IsActive).Should().BeTrue("and the show came back");
    }

    [Fact]
    public void ManualUv_isUnchanged_bySeparateCadences()
    {
        var uv = UvProfiles.All.First(p => p.FixtureNames.Contains("WL"));
        var with    = new Show(5, stage: RandomStage(), transition: Differential);
        var without = new Show(5, stage: RandomStage(), transition: Differential);
        with.Run(12f); without.Run(12f);

        with.Director.SetUvProfile(uv);
        bool sawUv = false;
        for (int i = 0; i < 600; i++)
        {
            with.Tick(); without.Tick();
            sawUv |= with.Fixture("WL").UV > 0f;
            foreach (var w in Washes)
            {
                with.Fixture(w).Dimmer.Should().Be(without.Fixture(w).Dimmer, $"UV rides on {w}; it does not change the show's level");
                with.Fixture(w).Color.Should().Be(without.Fixture(w).Color);
            }
        }
        sawUv.Should().BeTrue();
    }

    // ── Determinism ────────────────────────────────────────────────────────

    [Fact]
    public void SeparateCadences_areDeterministicForASeed()
    {
        static List<string> Run(int seed)
        {
            var show = new Show(seed, stage: RandomStage(), transition: Differential);
            var frames = new List<string>();
            show.Run(150f, () => frames.Add(Frame(show.Intent)));
            return frames;
        }

        Run(11).Should().Equal(Run(11));
        Run(11).Should().NotEqual(Run(12));
    }

    // ── Timer and music cadences ───────────────────────────────────────────

    private static AudioSnapshot Beat(bool isBeat) => new()
    {
        Rhythm = new RhythmState
        {
            Reliability = RhythmReliability.Stable,
            Tempo       = TempoState.Locked,
            Bpm         = new BpmState { Bpm = 120f },
            Beat        = new BeatState { IsBeat = isBeat },
        },
    };

    [Fact]
    public void Stage_onMusic_changesOnTheBeat_whileColorKeepsItsTimer()
    {
        var music = new LayerCadence
        {
            Mode = TransitionTriggerMode.Music, BlendDuration = 1f, Timer = Every(8f),
            Music = new MusicSettings { Triggers = MusicTriggerType.Beat, Cooldown = 6f, MinReliability = RhythmReliability.Approximate },
        };
        var show = new Show(stage: RandomStage(), transition: Separate(Timer(20f, 4f), music));
        show.Run(12f, audio: Beat(false));
        show.StageBlending.Should().BeFalse();

        // No beat for 15s: Stage (music) stays put, Color (timer) goes on.
        int stageStarts = 0, colorStarts = 0; bool wasS = false, wasC = false;
        show.Run(15f, () =>
        {
            if (show.StageBlending && !wasS) stageStarts++;
            if (show.ColorBlending && !wasC) colorStarts++;
            wasS = show.StageBlending; wasC = show.ColorBlending;
        }, audio: Beat(false));
        stageStarts.Should().Be(0, "no music trigger has fired");
        colorStarts.Should().BeGreaterThan(0, "Color's timer is independent of the music");

        show.Tick(Beat(true));
        show.Tick(Beat(false));
        show.StageBlending.Should().BeTrue("a beat triggers Stage");
    }

    [Fact]
    public void BothLayers_canBeMusicDriven_onDifferentSettings()
    {
        LayerCadence Music(float cooldown, float blend) => new()
        {
            Mode = TransitionTriggerMode.Music, BlendDuration = blend, Timer = Every(60f),
            Music = new MusicSettings { Triggers = MusicTriggerType.Beat, Cooldown = cooldown, MinReliability = RhythmReliability.Approximate },
        };

        var show = new Show(stage: RandomStage(), transition: Separate(Music(12f, 3f), Music(3f, 1f)));
        show.Run(10f, audio: Beat(false));

        int c = 0, s = 0; bool wasS = false, wasC = false;
        for (int i = 0; i < 1200; i++)
        {
            show.Tick(Beat(i % 5 == 0));   // a beat every half second
            if (show.StageBlending && !wasS) s++;
            if (show.ColorBlending && !wasC) c++;
            wasS = show.StageBlending; wasC = show.ColorBlending;
        }

        s.Should().BeGreaterThan(c, "Stage's shorter cooldown lets it change more often");
        c.Should().BeGreaterThan(2);
    }

    [Fact]
    public void WithNoAudio_aMusicLayer_waitsRatherThanFiring()
    {
        var music = new LayerCadence
        {
            Mode = TransitionTriggerMode.Music, BlendDuration = 1f,
            Music = new MusicSettings { Triggers = MusicTriggerType.Beat },
        };
        var show = new Show(transition: Separate(Timer(5f, 1f), music));
        show.Run(12f);

        var (color, stage) = CountBlendStarts(show, 60f);
        stage.Should().Be(0);
        color.Should().BeGreaterThan(5);
    }

    // ── Linked (the default) ───────────────────────────────────────────────

    [Fact]
    public void Linked_layersShareOneClock()
    {
        var show = new Show(stage: RandomStage(), transition: Linked(Timer(6f, 2f)));
        show.Run(10f);

        int both = 0;
        show.Run(120f, () =>
        {
            show.Status.StageTransitionProgress.Should().Be(show.Status.ColorTransitionProgress);
            if (show.ColorBlending) both++;
        });
        both.Should().BeGreaterThan(20);
    }

    [Fact]
    public void EveryCatalogProfile_isLinked()
    {
        // Catalog V1 deliberately runs Colour and Stage on independent cadences: every Vibe binds a profile with its own
        // Stage cadence. The profiles no Vibe binds (the pre-V1 pool) stay linked, as they always were.
        AllVibes.Should().OnlyContain(v => v.Transition.StageCadence != null);
        var bound = AllVibes.Select(v => v.Transition.Name).ToHashSet();
        TransitionProfiles.All.Where(p => !bound.Contains(p.Name)).Should().OnlyContain(p => p.StageCadence == null);
    }

    [Fact]
    public void MovingBetweenLinkedAndSeparate_settlesBothLayersAndStartsAFreshBlend()
    {
        var show = new Show(transition: Linked(Timer(10f, 2f)));
        show.Run(15f);
        show.ColorBlending.Should().BeFalse();

        show.Director.SetProfileOverrides(new ProfileOverrides
        {
            Color = VividColor, Stage = FixedStage(), Motion = new MotionProfile(), Transition = Differential,
        });
        show.Tick();
        show.ColorBlending.Should().BeTrue();
        show.StageBlending.Should().BeTrue();

        show.Run(8f);
        // Back to a linked profile. (Clearing the overrides would fall back to the Vibe's own transition, which in
        // Catalog V1 is itself a separate-cadence profile.)
        show.Director.SetProfileOverrides(new ProfileOverrides
        {
            Color = VividColor, Stage = FixedStage(), Motion = new MotionProfile(), Transition = Linked(Timer(10f, 2f)),
        });
        show.Tick();
        show.Status.StageTransitionProgress.Should().Be(show.Status.ColorTransitionProgress, "linked again");
        show.Run(60f);   // and nothing is left half-driven
        show.Status.StageTransitionProgress.Should().Be(show.Status.ColorTransitionProgress);
    }

    // ── Profile model and source emission ──────────────────────────────────

    [Fact]
    public void StageTimings_areTheStageCadence_andLinkedProfilesAreTheirOwn()
    {
        var profile = Separate(Timer(20f, 4f), new LayerCadence { Mode = TransitionTriggerMode.Manual, BlendDuration = 0.5f }) with { QuietSuppressionMinDuration = 7f };

        var stage = profile.StageTimings();
        stage.Mode.Should().Be(TransitionTriggerMode.Manual);
        stage.BlendDuration.Should().Be(0.5f);
        stage.QuietSuppressionMinDuration.Should().Be(7f, "the quiet window is shared");
        stage.StageCadence.Should().BeNull();

        var linked = Linked(Timer(9f, 2f));
        linked.StageTimings().Should().BeSameAs(linked);
    }

    [Fact]
    public void ProfileSource_emitsAStageCadence_andDescribesBothLayers()
    {
        string emitted = ProfileSource.Emit(Differential);
        string flat = string.Join(' ', emitted.Split('\n', '\r').Select(l => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries))));

        flat.Should().Contain("StageCadence = new LayerCadence");
        flat.Should().Contain("BlendDuration = 1.0f");
        emitted.Should().Contain("Color: Timer 20–20s. 4s blend. Stage: Timer 8–8s. 1s blend.");

        string linked = ProfileSource.Emit(Linked(Timer(9f, 2f)));
        linked.Should().NotContain("StageCadence", "a linked profile writes nothing extra");
        linked.Should().Contain("Timer 9–9s. 2s blend.");
    }

    [Fact]
    public void ProfileEquality_includesTheStageCadence()
    {
        // The Studio tab and the director both compare transition profiles by value.
        Separate(Timer(20f, 4f), Timer(8f, 1f)).Should().Be(Separate(Timer(20f, 4f), Timer(8f, 1f)));
        Separate(Timer(20f, 4f), Timer(8f, 1f)).Should().NotBe(Separate(Timer(20f, 4f), Timer(9f, 1f)));
        Separate(Timer(20f, 4f), Timer(8f, 1f)).Should().NotBe(Linked(Timer(20f, 4f)));
    }
}
