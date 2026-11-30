namespace Aurora.Show.Tests;

/// <summary>
/// Pure spatial-pattern tests for <see cref="SpiderPatternGenerator"/> — no <see cref="MotionEngine"/>,
/// no audio, no timing. Lens index order throughout: 0=A1, 1=A2, 2=A3, 3=A4, 4=B1, 5=B2, 6=B3, 7=B4.
/// </summary>
public sealed class SpiderPatternGeneratorTests
{
    // ── Chase — runs the full 8-lens serpentine path, not two independent 4-lens halves ──

    [Fact]
    public void Chase_AtPhaseZero_LightsA1Only()
    {
        var heat = SpiderPatternGenerator.Heat(MotionPatternKind.Chase, phase: 0f, falloffWidth: 1, trailBehindOnly: false);
        heat[0].Should().Be(1f, "A1 is the serpentine path's first cell");
        heat.Skip(1).Should().AllSatisfy(h => h.Should().Be(0f));
    }

    [Fact]
    public void Chase_AtPhaseOneHalf_LightsB4Only()
    {
        // Serpentine path is [A1,A2,A3,A4,B4,B3,B2,B1] — path index 4 (phase 0.5 of 8 cells) is B4.
        var heat = SpiderPatternGenerator.Heat(MotionPatternKind.Chase, phase: 0.5f, falloffWidth: 1, trailBehindOnly: false);
        heat[7].Should().Be(1f, "lens index 7 = B4");
        heat.Where((_, i) => i != 7).Should().AllSatisfy(h => h.Should().Be(0f));
    }

    [Fact]
    public void Chase_CrossesArmBoundary_AsOneContinuousRunner()
    {
        // Path index 3 = A4 (last of Arm A), path index 4 = B4 (first of Arm A->B crossing).
        // A runner confined to one arm would never light both; the full-path runner does.
        var atA4 = SpiderPatternGenerator.Heat(MotionPatternKind.Chase, phase: 3f / 8f, falloffWidth: 1, trailBehindOnly: false);
        var atB4 = SpiderPatternGenerator.Heat(MotionPatternKind.Chase, phase: 4f / 8f, falloffWidth: 1, trailBehindOnly: false);
        atA4[3].Should().Be(1f, "A4");
        atB4[7].Should().Be(1f, "B4 — the very next cell on the serpentine path after A4");
    }

    [Fact]
    public void Chase_WiderRunner_LightsMoreCellsAroundHead()
    {
        var narrow = SpiderPatternGenerator.Heat(MotionPatternKind.Chase, phase: 0f, falloffWidth: 1, trailBehindOnly: false);
        var wide   = SpiderPatternGenerator.Heat(MotionPatternKind.Chase, phase: 0f, falloffWidth: 3, trailBehindOnly: false);
        wide.Count(h => h > 0f).Should().BeGreaterThan(narrow.Count(h => h > 0f));
    }

    [Fact]
    public void Chase_TrailBehindOnly_DoesNotLightCellsAheadOfHead()
    {
        // Head at path index 2 (A3). "Ahead" on the path is A4/B4/...; trailing-only must leave them dark.
        var heat = SpiderPatternGenerator.Heat(MotionPatternKind.Chase, phase: 2f / 8f, falloffWidth: 3, trailBehindOnly: true);
        heat[3].Should().Be(0f, "A4 is immediately ahead of the head and must stay dark in trail mode");
    }

    // ── Alternating — Arm A and Arm B swap at the half-cycle ──

    [Fact]
    public void Alternating_FirstHalf_ArmAHot()
    {
        var heat = SpiderPatternGenerator.Heat(MotionPatternKind.Alternating, phase: 0.1f, falloffWidth: 1, trailBehindOnly: false);
        heat.Take(4).Should().AllSatisfy(h => h.Should().Be(1f));
        heat.Skip(4).Should().AllSatisfy(h => h.Should().Be(0f));
    }

    [Fact]
    public void Alternating_SecondHalf_ArmBHot()
    {
        var heat = SpiderPatternGenerator.Heat(MotionPatternKind.Alternating, phase: 0.6f, falloffWidth: 1, trailBehindOnly: false);
        heat.Take(4).Should().AllSatisfy(h => h.Should().Be(0f));
        heat.Skip(4).Should().AllSatisfy(h => h.Should().Be(1f));
    }

    // ── Mirror — a column runner, identical on both arms ──

    [Fact]
    public void Mirror_LightsSameColumnOnBothArms()
    {
        var heat = SpiderPatternGenerator.Heat(MotionPatternKind.Mirror, phase: 0f, falloffWidth: 1, trailBehindOnly: false);
        heat[0].Should().Be(1f, "A1 (row 0, col 0)");
        heat[4].Should().Be(1f, "B1 (row 1, col 0) — mirrored onto the same column");
        heat[1].Should().Be(0f);
        heat[5].Should().Be(0f);
    }

    // ── CenterOut — expands from the two center columns outward, symmetric on both arms ──

    [Fact]
    public void CenterOut_AtPhaseZero_OnlyCenterColumnsLit()
    {
        var heat = SpiderPatternGenerator.Heat(MotionPatternKind.CenterOut, phase: 0f, falloffWidth: 1, trailBehindOnly: false);
        heat[0].Should().Be(0f, "A1 — outer column, not yet reached");
        heat[1].Should().Be(1f, "A2 — center column");
        heat[2].Should().Be(1f, "A3 — center column");
        heat[3].Should().Be(0f, "A4 — outer column, not yet reached");
        heat[4].Should().Be(0f, "B1 — outer column");
        heat[7].Should().Be(0f, "B4 — outer column");
    }

    [Fact]
    public void CenterOut_FullyExpanded_AllColumnsLit()
    {
        // Phase wraps to [0,1) (1.0 would wrap back to 0 — "center only"), so 0.5 is the latest
        // representable phase; reach = 0.5 × (Cols/2) = 1.0, which just reaches the outer columns.
        var heat = SpiderPatternGenerator.Heat(MotionPatternKind.CenterOut, phase: 0.5f, falloffWidth: 1, trailBehindOnly: false);
        heat.Should().AllSatisfy(h => h.Should().Be(1f));
    }

    // ── Converging — two runners starting at opposite ends, meeting toward the center ──

    [Fact]
    public void Converging_AtPhaseZero_StartsAtOppositeEnds()
    {
        var heat = SpiderPatternGenerator.Heat(MotionPatternKind.Converging, phase: 0f, falloffWidth: 1, trailBehindOnly: false);
        heat[0].Should().Be(1f, "A1 — Arm A's starting end");
        heat[7].Should().Be(1f, "B4 — Arm B's starting end, the opposite side");
        heat.Where((_, i) => i != 0 && i != 7).Should().AllSatisfy(h => h.Should().Be(0f));
    }

    [Fact]
    public void Converging_AtMidpoint_RunnersAreAdjacent()
    {
        var heat = SpiderPatternGenerator.Heat(MotionPatternKind.Converging, phase: 0.5f, falloffWidth: 1, trailBehindOnly: false);
        heat[2].Should().Be(1f, "A3 — Arm A has traveled halfway across its own 4 columns");
        heat[5].Should().Be(1f, "B2 — Arm B has traveled halfway from the opposite end");
    }

    // ── Determinism — the whole point of a pure function ──

    [Fact]
    public void SamePhaseAndParams_AlwaysProduceIdenticalHeat()
    {
        foreach (var pattern in Enum.GetValues<MotionPatternKind>())
        {
            var a = SpiderPatternGenerator.Heat(pattern, 0.37f, 2, false);
            var b = SpiderPatternGenerator.Heat(pattern, 0.37f, 2, false);
            a.Should().Equal(b, $"{pattern} must be a pure function of its inputs");
        }
    }

    [Fact]
    public void AllPatterns_ProduceExactlyEightCells_InRange()
    {
        foreach (var pattern in Enum.GetValues<MotionPatternKind>())
        {
            var heat = SpiderPatternGenerator.Heat(pattern, 0.42f, 2, false);
            heat.Should().HaveCount(8);
            heat.Should().AllSatisfy(h => h.Should().BeInRange(0f, 1f));
        }
    }
}
