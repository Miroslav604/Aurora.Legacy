namespace Aurora.Show.Tests;

/// <summary>
/// M6 — the Spider L/R multi-stage choreography: <b>[Reposition] → Build → (Hold | Move)* → Release →
/// Regenerate</b>. The machine is clock-independent (it is advanced one step at a time), so most of
/// these drive it directly with seeded randomness; the engine-level tests at the end cover the shared
/// clock, the M0 hold, Spider C, Stage's constraints and the templates.
/// </summary>
public sealed class SpiderChoreographyMachineTests
{
    // ── Builders ───────────────────────────────────────────────────────────

    /// <summary>A fully pinned execution: every range collapsed, every pool a single choice.</summary>
    private static SpiderChoreographySettings Pinned() => new()
    {
        Timing        = MotionTimingMode.Timer,
        StepSeconds   = 1f,
        Families      = [ChoreographyFamily.ArmToArm],
        Colors        = [LensRole.Primary],
        ColorModes    = [ChoreographyColorMode.Uniform],
        DensityMin    = 4, DensityMax = 4,
        BuildStyles   = [RevealStyle.Progressive],
        ReleaseStyles = [RevealStyle.Progressive],
        GroupSize     = 2,
        RepositionProbability = 0f,
        MoveProbability = 1f,
        HoldStepsMin  = 2, HoldStepsMax = 2,
        MoveStepsMin  = 3, MoveStepsMax = 3,
        LifetimeMin   = 3, LifetimeMax = 3,
        LensMotion    = false,
        Groupings     = [ArmGrouping.AllFour],
        Relationships = [ArmRelationship.Identical],
        StepSize      = 0.1f, StepMin = -0.5f, StepMax = 0.5f,
    };

    private static SpiderChoreographyMachine Machine(int seed = 1) => new(new Random(seed));

    private static int LitCount(SpiderChoreographyMachine m) => m.Field().Heat.Count(h => h > 0f);

    private static HashSet<int> LitSet(SpiderChoreographyMachine m) =>
        m.Field().Heat.Select((h, i) => (h, i)).Where(t => t.h > 0f).Select(t => t.i).ToHashSet();

    private record Snapshot(ChoreographyStage Stage, int Lit, int Executions, float P0, float P1);

    private static List<Snapshot> Run(SpiderChoreographyMachine m, SpiderChoreographySettings s, int steps)
    {
        var trace = new List<Snapshot>();
        for (int i = 0; i < steps; i++)
        {
            m.Step(s);
            trace.Add(new Snapshot(m.Stage, LitCount(m), m.Executions, m.Position0, m.Position1));
        }
        return trace;
    }

    private static T[] Distinct<T>(IEnumerable<T> items) => items.Distinct().ToArray();

    // ── Lifecycle ──────────────────────────────────────────────────────────

    [Fact]
    public void Lifecycle_buildsHoldsMovesReleasesAndRegenerates_inOrder()
    {
        var m = Machine();
        var trace = Run(m, Pinned(), 11);

        // Build reveals one lens a step (4 steps), the pinned Move runs 3 steps, Release removes one a step.
        trace.Select(t => t.Stage).Should().Equal(
            ChoreographyStage.Build, ChoreographyStage.Build, ChoreographyStage.Build,   // 1,2,3 lit
            ChoreographyStage.Move,  ChoreographyStage.Move,  ChoreographyStage.Move,    // 4th reveal enters the middle; 4 lit throughout
            ChoreographyStage.Release, ChoreographyStage.Release, ChoreographyStage.Release, ChoreographyStage.Release,
            ChoreographyStage.Build);                                                    // Regenerate: the next execution begins, dark

        trace.Select(t => t.Lit).Should().Equal(1, 2, 3, 4, 4, 4, 4, 3, 2, 1, 0);
        trace.Select(t => t.Executions).Should().Equal(1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2);
    }

    [Fact]
    public void Lifecycle_includesRepositionWhenPlanned_andHoldWhenChosen()
    {
        var s = Pinned() with { RepositionProbability = 1f, MoveProbability = 0f };
        var stages = Distinct(Run(Machine(), s, 40).Select(t => t.Stage));

        stages.Should().BeEquivalentTo(new[]
        {
            ChoreographyStage.Reposition, ChoreographyStage.Build, ChoreographyStage.Hold, ChoreographyStage.Release,
        }, "every stage but Move, which the pinned probabilities rule out");
    }

    [Fact]
    public void Lifecycle_transitionsAreReachedFromTheirPredecessorsOnly()
    {
        var s = Pinned() with { RepositionProbability = 1f, MoveProbability = 0.5f, HoldStepsMax = 2, HoldStepsMin = 1 };
        var stages = Run(Machine(7), s, 400).Select(t => t.Stage).ToList();

        var allowed = new Dictionary<ChoreographyStage, ChoreographyStage[]>
        {
            [ChoreographyStage.Reposition] = [ChoreographyStage.Reposition, ChoreographyStage.Build],
            [ChoreographyStage.Build]      = [ChoreographyStage.Build, ChoreographyStage.Hold, ChoreographyStage.Move, ChoreographyStage.Release],
            [ChoreographyStage.Hold]       = [ChoreographyStage.Hold, ChoreographyStage.Move, ChoreographyStage.Release],
            [ChoreographyStage.Move]       = [ChoreographyStage.Hold, ChoreographyStage.Move, ChoreographyStage.Release],
            [ChoreographyStage.Release]    = [ChoreographyStage.Release, ChoreographyStage.Reposition],
        };
        for (int i = 1; i < stages.Count; i++)
            allowed[stages[i - 1]].Should().Contain(stages[i], $"step {i}: {stages[i - 1]} → {stages[i]}");
    }

    // ── Optional stages ────────────────────────────────────────────────────

    [Fact]
    public void RepositionIsOptional_neverOccursAtProbabilityZero() =>
        Run(Machine(), Pinned(), 300).Should().NotContain(t => t.Stage == ChoreographyStage.Reposition);

    [Fact]
    public void HoldAndMove_areEachOptional()
    {
        var holdOnly = Run(Machine(), Pinned() with { MoveProbability = 0.5f, MoveStepsMax = 0 }, 300);
        holdOnly.Should().NotContain(t => t.Stage == ChoreographyStage.Move);
        holdOnly.Should().Contain(t => t.Stage == ChoreographyStage.Hold);

        var moveOnly = Run(Machine(), Pinned() with { MoveProbability = 0.5f, HoldStepsMax = 0 }, 300);
        moveOnly.Should().NotContain(t => t.Stage == ChoreographyStage.Hold);
        moveOnly.Should().Contain(t => t.Stage == ChoreographyStage.Move);
    }

    [Fact]
    public void AnExecutionWithNoMiddle_goesStraightFromBuildToRelease()
    {
        var stages = Distinct(Run(Machine(), Pinned() with { LifetimeMin = 0, LifetimeMax = 0 }, 100).Select(t => t.Stage));

        stages.Should().BeEquivalentTo(new[] { ChoreographyStage.Build, ChoreographyStage.Release });
    }

    [Fact]
    public void BuildAndRelease_canBeInstant()
    {
        var m = Machine();
        m.Step(Pinned() with { BuildStyles = [RevealStyle.Instant] });
        LitCount(m).Should().Be(4, "everything is on by the very first step: an instant Build takes no steps of its own");

        var stages = Run(Machine(), Pinned() with { ReleaseStyles = [RevealStyle.Instant] }, 200).Select(t => t.Stage);
        stages.Should().NotContain(ChoreographyStage.Release, "an instant Release is never observed as a stage");
    }

    // ── Reveal styles ──────────────────────────────────────────────────────

    [Fact]
    public void Build_comesOnInPoolOrder_andReleaseGoesOutInTheSameOrder()
    {
        var m = Machine();
        m.Step(Pinned());
        var pool = m.Plan!.Pool;

        LitSet(m).Should().BeEquivalentTo(pool.Take(1));
        m.Step(Pinned()); LitSet(m).Should().BeEquivalentTo(pool.Take(2));
        m.Step(Pinned()); LitSet(m).Should().BeEquivalentTo(pool.Take(3));
        m.Step(Pinned()); LitSet(m).Should().BeEquivalentTo(pool.Take(4));

        for (int i = 0; i < 3; i++) m.Step(Pinned());          // the 3-step Move
        m.Stage.Should().Be(ChoreographyStage.Release);

        m.Step(Pinned()); LitSet(m).Should().BeEquivalentTo(pool.Skip(1).Take(3), "the first lens to come on is the first to go");
        m.Step(Pinned()); LitSet(m).Should().BeEquivalentTo(pool.Skip(2).Take(2));
    }

    [Fact]
    public void GroupedReveal_movesGroupSizeLensesPerStep()
    {
        var s = Pinned() with { BuildStyles = [RevealStyle.Grouped], ReleaseStyles = [RevealStyle.Grouped], GroupSize = 2 };

        Run(Machine(), s, 9).Select(t => t.Lit).Should().Equal(2, 4, 4, 4, 4, 2, 0, 2, 4);   // the last two are the next execution coming on
    }

    // ── Pattern lifetime and natural cycles ────────────────────────────────

    [Fact]
    public void Lifetime_isASoftTarget_theSegmentInProgressAlwaysFinishes()
    {
        // Lifetime 5 with 3-step Moves: the first segment ends at 3 (< 5), the second at 6 (≥ 5) — so the
        // middle runs 6 steps, not 5. It is never cut off at the target.
        var trace = Run(Machine(), Pinned() with { LifetimeMin = 5, LifetimeMax = 5 }, 12);

        trace.Count(t => t.Stage == ChoreographyStage.Move).Should().Be(6);
    }

    [Fact]
    public void Lifetime_aTargetEqualToTheSegment_endsExactlyThere()
    {
        var trace = Run(Machine(), Pinned() with { LifetimeMin = 3, LifetimeMax = 3 }, 12);

        trace.Count(t => t.Stage == ChoreographyStage.Move).Should().Be(3);
    }

    [Fact]
    public void ASlidingMove_finishesWholeRevolutions_whateverLengthWasAsked()
    {
        var s = Pinned() with { LensMotion = true, MoveStepsMin = 3, MoveStepsMax = 3, LifetimeMin = 3, LifetimeMax = 3 };
        var m = Machine();
        int moves = 0;
        for (int i = 0; i < 60 && m.Stage != ChoreographyStage.Release; i++)
        {
            m.Step(s);
            if (m.Stage == ChoreographyStage.Move) moves++;
        }

        moves.Should().Be(SpiderChoreographyMachine.PoolSize, "a 3-step Move rounds up to the window's whole revolution");
        m.Head.Should().Be(0, "and ends with the window back where it started");
    }

    [Fact]
    public void ASlidingMove_travelsTheWindowRoundThePool()
    {
        var s = Pinned() with { LensMotion = true };
        var m = Machine();
        for (int i = 0; i < 4; i++) m.Step(s);               // Build
        var pool = m.Plan!.Pool;

        m.Step(s);
        m.Head.Should().Be(1);
        LitSet(m).Should().BeEquivalentTo(Enumerable.Range(1, 4).Select(k => pool[k % 16]), "a window of four, one entry on");
    }

    [Fact]
    public void ASlidingMove_doesNothingToAFullOrEmptyComposition()
    {
        foreach (int density in new[] { 0, 16 })
        {
            var m = Machine();
            var s = Pinned() with { LensMotion = true, DensityMin = density, DensityMax = density };
            Run(m, s, 40);
            m.Head.Should().Be(0, $"density {density}: sliding a window over nothing, or over everything, changes nothing");
        }
    }

    [Fact]
    public void Regeneration_happensOnlyWhenReleaseCompletes_andNeverMidCycle()
    {
        var m = Machine(3);
        var s = Pinned() with { LifetimeMin = 6, LifetimeMax = 6 };
        var plan = (ChoreographyPlan?)null;
        int executions = 0;

        for (int i = 0; i < 80; i++)
        {
            var before = m.Stage;
            m.Step(s);

            if (m.Executions != executions)
            {
                if (executions > 0)
                    before.Should().Be(ChoreographyStage.Release, "a new plan appears only as Release finishes");
                executions = m.Executions;
                plan = m.Plan;
            }
            else if (plan is not null)
            {
                m.Plan.Should().BeSameAs(plan, "the plan is untouched for the whole execution");
            }
        }
        executions.Should().BeGreaterThan(2);
    }

    // ── Generative variation ───────────────────────────────────────────────

    /// <summary>Plans that fly past: every stage collapsed, so one step is nearly one execution.</summary>
    private static SpiderChoreographySettings Churn() => new()
    {
        BuildStyles = [RevealStyle.Instant], ReleaseStyles = [RevealStyle.Instant],
        HoldStepsMin = 1, HoldStepsMax = 1, MoveStepsMax = 0,
        LifetimeMin = 1, LifetimeMax = 1,
        DensityMin = 0, DensityMax = 16,
    };

    private static List<ChoreographyPlan> Plans(int seed, SpiderChoreographySettings s, int count)
    {
        var m = Machine(seed);
        var plans = new List<ChoreographyPlan>();
        int seen = 0;
        for (int i = 0; i < count * 60 && plans.Count < count; i++)
        {
            m.Step(s);
            if (m.Executions != seen) { seen = m.Executions; plans.Add(m.Plan!); }
        }
        plans.Should().HaveCount(count);
        return plans;
    }

    [Fact]
    public void Families_areEquallyLikelyByDefault()
    {
        var plans = Plans(11, Churn(), 700);

        foreach (var family in Enum.GetValues<ChoreographyFamily>())
            plans.Count(p => p.Family == family).Should().BeInRange(70, 130, $"{family}: 100 expected of 700");
    }

    [Fact]
    public void Families_canBeRestrictedToTheEnabledOnes()
    {
        var plans = Plans(12, Churn() with { Families = [ChoreographyFamily.Ripple, ChoreographyFamily.Scatter] }, 200);

        plans.Select(p => p.Family).Distinct().Should().BeEquivalentTo(new[] { ChoreographyFamily.Ripple, ChoreographyFamily.Scatter });
    }

    [Fact]
    public void EveryFamily_ordersAllSixteenLensExactlyOnce()
    {
        foreach (var family in Enum.GetValues<ChoreographyFamily>())
            foreach (var plan in Plans(21, Churn() with { Families = [family] }, 40))
                plan.Pool.Order().Should().Equal(Enumerable.Range(0, 16), $"{family}'s pool must be a permutation of the topology");
    }

    [Fact]
    public void Density_staysInItsRange_includingZeroAndSixteen()
    {
        var plans = Plans(13, Churn(), 600);

        plans.Select(p => p.Density).Should().OnlyContain(d => d >= 0 && d <= 16);
        plans.Select(p => p.Density).Distinct().Should().Contain(new[] { 0, 16 }, "both ends of the range are reachable");

        Plans(14, Churn() with { DensityMin = 5, DensityMax = 7 }, 200).Select(p => p.Density).Distinct()
            .Should().BeEquivalentTo(new[] { 5, 6, 7 });
    }

    [Fact]
    public void Colors_comeOnlyFromThePermittedRoles()
    {
        var plans = Plans(15, Churn() with { Colors = [LensRole.Secondary, LensRole.Accent, LensRole.Off] }, 200);

        plans.SelectMany(p => p.Roles).Distinct().Should().BeEquivalentTo(new[] { LensRole.Secondary, LensRole.Accent },
            "Primary was not permitted and Off is not a colour");
    }

    [Theory]
    [InlineData(ChoreographyColorMode.Uniform)]
    [InlineData(ChoreographyColorMode.PerFixture)]
    [InlineData(ChoreographyColorMode.PerArm)]
    [InlineData(ChoreographyColorMode.PerLens)]
    public void ColorModes_dealRolesAsTheyPromise(ChoreographyColorMode mode)
    {
        foreach (var plan in Plans(16, Churn() with { ColorModes = [mode] }, 60))
        {
            var byCell = plan.Pool.Select((cell, i) => (cell, role: plan.Roles[i])).ToDictionary(t => t.cell, t => t.role);

            switch (mode)
            {
                case ChoreographyColorMode.Uniform:
                    plan.Roles.Distinct().Should().HaveCount(1);
                    break;
                case ChoreographyColorMode.PerFixture:
                    byCell.Where(kv => kv.Key < 8).Select(kv => kv.Value).Distinct().Should().HaveCount(1);
                    byCell.Where(kv => kv.Key >= 8).Select(kv => kv.Value).Distinct().Should().HaveCount(1);
                    break;
                case ChoreographyColorMode.PerArm:
                    for (int arm = 0; arm < 4; arm++)
                        byCell.Where(kv => kv.Key / 4 == arm).Select(kv => kv.Value).Distinct().Should().HaveCount(1, $"arm {arm}");
                    break;
                default:
                    plan.Roles.Distinct().Should().HaveCountGreaterThan(1);
                    break;
            }
        }
    }

    [Fact]
    public void Reveals_andArmChoices_comeFromTheirPools()
    {
        var s = Churn() with
        {
            BuildStyles = [RevealStyle.Grouped], ReleaseStyles = [RevealStyle.Progressive],
            Groupings = [ArmGrouping.ByArm, ArmGrouping.Crossed], Relationships = [ArmRelationship.Opposing],
        };
        // Churn collapses Build/Release to Instant; restore the pools under test.
        s = s with { BuildStyles = [RevealStyle.Grouped], ReleaseStyles = [RevealStyle.Progressive] };

        var plans = Plans(17, s, 80);

        plans.Select(p => p.Build).Distinct().Should().BeEquivalentTo(new[] { RevealStyle.Grouped });
        plans.Select(p => p.Release).Distinct().Should().BeEquivalentTo(new[] { RevealStyle.Progressive });
        plans.Select(p => p.Grouping).Distinct().Should().BeEquivalentTo(new[] { ArmGrouping.ByArm, ArmGrouping.Crossed });
        plans.Select(p => p.Relationship).Distinct().Should().BeEquivalentTo(new[] { ArmRelationship.Opposing });
    }

    [Fact]
    public void HoldAndMove_followTheConfiguredProbability()
    {
        var s = Pinned() with { MoveProbability = 0.3f, HoldStepsMin = 1, HoldStepsMax = 1, MoveStepsMin = 1, MoveStepsMax = 1, LifetimeMin = 1, LifetimeMax = 1 };
        var m = Machine(18);
        int holds = 0, moves = 0;
        var previous = ChoreographyStage.Release;

        // Lifetime 1 with one-step segments: every execution's middle is exactly one segment.
        for (int i = 0; i < 4000; i++)
        {
            m.Step(s);
            if (m.Stage != previous)
            {
                if (m.Stage == ChoreographyStage.Hold) holds++;
                if (m.Stage == ChoreographyStage.Move) moves++;
            }
            previous = m.Stage;
        }

        double moveShare = moves / (double)(holds + moves);
        (holds + moves).Should().BeGreaterThan(300);
        moveShare.Should().BeInRange(0.22, 0.38, "30% of segments are Moves");
    }

    [Fact]
    public void IndependentArms_areUncommon_andOnlyWhenAsked()
    {
        var never  = Plans(19, Churn() with { Groupings = [ArmGrouping.ByFixture] }, 200);
        never.Should().OnlyContain(p => !p.IndependentArms);

        var sometimes = Plans(19, Churn() with { Groupings = [ArmGrouping.ByFixture], IndependentProbability = 0.1f }, 600);
        sometimes.Count(p => p.IndependentArms).Should().BeInRange(30, 90, "about one in ten");

        var allFour = Plans(19, Churn() with { Groupings = [ArmGrouping.AllFour], IndependentProbability = 1f }, 100);
        allFour.Should().OnlyContain(p => !p.IndependentArms, "four arms moving together have no second group to be independent");
    }

    // ── Determinism ────────────────────────────────────────────────────────

    private static string Trace(int seed, SpiderChoreographySettings s, int steps)
    {
        var m = Machine(seed);
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < steps; i++)
        {
            m.Step(s);
            sb.Append(m.Stage).Append(m.Executions).Append(m.Plan!.Family).Append(m.Plan.Density)
              .Append(string.Join(',', LitSet(m).Order())).Append(m.Position0.ToString("F4")).Append(m.Position1.ToString("F4")).Append(';');
        }
        return sb.ToString();
    }

    private static SpiderChoreographySettings Generative() => new()
    {
        DensityMin = 0, DensityMax = 16, RepositionProbability = 0.5f, MoveProbability = 0.5f,
        HoldStepsMin = 1, HoldStepsMax = 4, MoveStepsMin = 1, MoveStepsMax = 4, LifetimeMin = 2, LifetimeMax = 8,
        IndependentProbability = 0.3f, LensMotion = true,
    };

    [Fact]
    public void SameSeed_givesTheSameChoreography_stepForStep()
    {
        Trace(42, Generative(), 800).Should().Be(Trace(42, Generative(), 800));
        Trace(42, Generative(), 800).Should().NotBe(Trace(43, Generative(), 800));
    }

    // ── 16 lenses, zero lenses, cross-fixture ──────────────────────────────

    [Fact]
    public void AllSixteenLenses_canBeLitAtOnce()
    {
        var m = Machine();
        Run(m, Pinned() with { DensityMin = 16, DensityMax = 16 }, 16 + 1);

        m.Stage.Should().Be(ChoreographyStage.Move);
        LitSet(m).Should().BeEquivalentTo(Enumerable.Range(0, 16));
    }

    [Fact]
    public void ZeroLenses_isAFullyDarkExecution_butTheArmsStillMove()
    {
        var m = Machine();
        var trace = Run(m, Pinned() with { DensityMin = 0, DensityMax = 0 }, 60);

        trace.Should().OnlyContain(t => t.Lit == 0, "dark through every stage");
        trace.Select(t => t.P0).Distinct().Count().Should().BeGreaterThan(3, "a dark composition can still reposition and move");
    }

    [Fact]
    public void ArmToArm_buildsAcrossBothFixturesAndAllFourArms()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var m = Machine(seed);
            Run(m, Pinned(), 4);

            var arms = LitSet(m).Select(c => (SpiderTopology.Decompose(c).Fixture, SpiderTopology.Decompose(c).Arm)).Distinct().ToList();
            arms.Should().HaveCount(4, $"seed {seed}: one lens on each of L-A, L-B, R-A, R-B");
            arms.Select(a => a.Fixture).Distinct().Should().HaveCount(2);
        }
    }

    [Fact]
    public void Lenses_areOnlyEverPaletteRoles_colourGenerationStaysWithColor()
    {
        var m = Machine(5);
        for (int i = 0; i < 300; i++)
        {
            m.Step(Generative());
            m.Field().Source.Should().OnlyContain(src =>
                src.Kind == SpiderLensColorSourceKind.Palette || src.Kind == SpiderLensColorSourceKind.Off);
        }
    }

    // ── Dark repositioning ─────────────────────────────────────────────────

    [Fact]
    public void DarkRepositioning_keepsEveryLensOff_untilTheArmsHaveArrived()
    {
        var s = Pinned() with { RepositionProbability = 1f, StepSize = 0.02f };   // small steps, so the trip spans several
        var m = Machine(4);
        m.Prepare(s);
        m.Stage.Should().Be(ChoreographyStage.Reposition);

        var trace = Run(m, s, 80);
        int repositionSteps = trace.FindIndex(t => t.Stage != ChoreographyStage.Reposition);   // the first execution's repositioning
        int firstLit        = trace.FindIndex(t => t.Lit > 0);

        repositionSteps.Should().BeGreaterThan(0);
        trace.Take(repositionSteps).Should().OnlyContain(t => t.Lit == 0, "dark for the whole repositioning");
        firstLit.Should().BeGreaterThanOrEqualTo(repositionSteps, "illumination begins only after the movement phase completes");
    }

    [Fact]
    public void DarkRepositioning_movesTheArmsInStepsNoLargerThanStepSize_thenHoldsStill()
    {
        var s = Pinned() with { RepositionProbability = 1f, StepSize = 0.1f, MoveProbability = 0f };
        var m = Machine(4);
        m.Prepare(s);
        float previous = m.Position0;
        bool left = false;
        var afterwards = new List<float>();

        for (int i = 0; i < 40; i++)
        {
            m.Step(s);
            Math.Abs(m.Position0 - previous).Should().BeLessThanOrEqualTo(0.1f + 1e-4f);
            if (m.Stage != ChoreographyStage.Reposition) left = true;
            if (left && m.Executions == 1) afterwards.Add(m.Position0);   // Build and Hold of the first execution
            previous = m.Position0;
        }

        afterwards.Distinct().Count().Should().Be(1, "the arms are stationary while the lenses come on");
    }

    [Fact]
    public void DarkRepositioning_neverStalls_whenThereIsNoStepSizeToTravelWith()
    {
        var trace = Run(Machine(), Pinned() with { RepositionProbability = 1f, StepSize = 0f }, 40);

        trace.Should().Contain(t => t.Lit > 0, "an immobile arm cannot reposition, so the stage must not wait for it forever");
    }

    // ── Mechanical limits ──────────────────────────────────────────────────

    [Fact]
    public void ArmPositions_neverLeaveTheHardwareRange_orJump()
    {
        var s = Generative() with
        {
            StepSize = 0.7f, StepMin = -3f, StepMax = 3f, MoveProbability = 1f,
            RepositionProbability = 0.5f, IndependentProbability = 0.5f,
        };
        var m = Machine(9);
        float p0 = 0f, p1 = 0f;

        for (int i = 0; i < 1500; i++)
        {
            m.Step(s);
            m.Position0.Should().BeInRange(-1f, 1f);
            m.Position1.Should().BeInRange(-1f, 1f);
            Math.Abs(m.Position0 - p0).Should().BeLessThanOrEqualTo(0.7f + 1e-3f, $"step {i}: first group");
            Math.Abs(m.Position1 - p1).Should().BeLessThanOrEqualTo(0.7f + 1e-3f, $"step {i}: second group");
            (p0, p1) = (m.Position0, m.Position1);
        }
    }

    [Fact]
    public void TheSecondGroup_settlesTowardANewRelationship_ratherThanJumping()
    {
        // Relationships rotate between executions; the arm that is suddenly meant to be mirrored must
        // walk there, never exceeding one step per step.
        var s = Generative() with { Relationships = [], Groupings = [ArmGrouping.ByFixture], StepSize = 0.1f, MoveProbability = 1f, IndependentProbability = 0f };
        var m = Machine(10);
        float p1 = 0f;

        for (int i = 0; i < 2000; i++)
        {
            m.Step(s);
            Math.Abs(m.Position1 - p1).Should().BeLessThanOrEqualTo(0.1f + 1e-4f, $"step {i}");
            p1 = m.Position1;
        }
    }

    [Fact]
    public void ArmGroups_placeTheSecondGroupByRelationship()
    {
        SpiderArmGroups.Follow(ArmRelationship.Identical, 0.3f, -0.2f, 0.6f).Should().BeApproximately(0.3f, 1e-6f);
        SpiderArmGroups.Follow(ArmRelationship.Mirrored,  0.3f, -0.2f, 0.6f).Should().BeApproximately(-0.3f, 1e-6f);
        SpiderArmGroups.Follow(ArmRelationship.Opposing,  0.3f, -0.2f, 0.6f).Should().BeApproximately(0.1f, 1e-6f);
    }

    // ── Templates ──────────────────────────────────────────────────────────

    [Fact]
    public void Templates_arePlayableThroughTheSameMachine()
    {
        SpiderChoreographyTemplates.All.Should().HaveCountGreaterThan(2);
        SpiderChoreographyTemplates.All.Select(t => t.Name).Should().OnlyHaveUniqueItems();

        foreach (var template in SpiderChoreographyTemplates.All)
        {
            var m = Machine(1);
            var trace = Run(m, template.Settings, 400);

            trace.Select(t => t.Executions).Max().Should().BeGreaterThan(1, $"{template.Name} completes whole executions");
            trace.Should().Contain(t => t.Lit > 0, template.Name);
            foreach (var t in trace) { t.P0.Should().BeInRange(-1f, 1f); t.P1.Should().BeInRange(-1f, 1f); }
        }
    }

    [Fact]
    public void ArmToArmStoryTemplate_isTheRequirementsWorkedExample()
    {
        var template = SpiderChoreographyTemplates.All.Single(t => t.Name == "Arm to Arm Story");
        var m = Machine(2);
        var stages = new List<ChoreographyStage>();

        for (int i = 0; i < 40; i++) { m.Step(template.Settings); stages.Add(m.Stage); }

        m.Plan!.Family.Should().Be(ChoreographyFamily.ArmToArm);
        m.Plan.Density.Should().Be(4);
        stages.Should().NotContain(ChoreographyStage.Hold, "the story is build, step the arms, release");
        stages.Should().Contain(ChoreographyStage.Move);
    }

    [Fact]
    public void DarkRepositionTemplate_startsDark_andComesOnTwoAtATime()
    {
        var template = SpiderChoreographyTemplates.All.Single(t => t.Name == "Dark Reposition");
        var m = Machine(3);
        var trace = Run(m, template.Settings, 60);

        trace.First().Stage.Should().Be(ChoreographyStage.Reposition);
        trace.Select(t => t.Lit).Where(l => l > 0).Take(4).Should().Equal(2, 4, 6, 8);
    }
}
