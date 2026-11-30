using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage1;

/// <summary>
/// Stage 1 must not change what the detectors say: under ideal capture the Stage 1 ingest yields frame-for-frame the same
/// discrete outputs as the Stage 0 baseline ingestion. (Measured over the whole 26-scenario catalogue with
/// <c>Aurora.Audio.Bench s1compat</c>: 0 discrete mismatches; BPM differs only in float noise.)
/// </summary>
public class CompatibilityTests
{
    [Theory]
    [InlineData("kick-128")]
    [InlineData("full-128")]
    [InlineData("full-174")]
    [InlineData("ramp-120-140")]
    [InlineData("step-128-100")]
    [InlineData("breakdown-hats-128")]
    [InlineData("dj-124-140")]
    [InlineData("noise-white")]
    [InlineData("silence-digital")]
    public void IdealCapture_ReproducesTheBaselineDetectorOutputs_FrameForFrame(string id)
    {
        var sc = Scenarios.Catalogue().First(x => x.Id == id);
        var r = CompatChecks.CompareIdeal(sc);
        r.Compared.Should().BeGreaterThan(1000, id);
        r.DiscreteMismatches.Should().Be(0, $"{id}: beat, reliability, tempo state, energy, percussion flags and silence are identical ({string.Join("; ", r.First)})");
        r.MaxBpmDiff.Should().BeLessThan(0.01f, $"{id}: published BPM differs by float noise at most");
        r.ExtraNonSynthetic.Should().Be(0, $"{id}: frames beyond the baseline's last are only the flagged synthetic tail");
    }

    [Fact]
    public void LegacyFrameFlagBits_AreUnchanged_AndNewFlagsAreAdditive()
    {
        ((int)FrameFlags.Silence).Should().Be(1); ((int)FrameFlags.Clipped).Should().Be(2); ((int)FrameFlags.Warmup).Should().Be(4);
        ((int)FrameFlags.Synthetic).Should().Be(8);
        ((int)FrameFlags.DeviceSilent).Should().Be(16);
        var all = Enum.GetValues<FrameFlags>().Select(f => (int)f).Where(v => v != 0).ToList();
        all.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void ExistingPublicSnapshotMembers_StillExist()
    {
        var t = typeof(AudioSnapshot);
        foreach (var name in new[] { "FrameId", "SessionId", "CapturedAt", "Flags", "Level", "Energy", "Rhythm", "Quiet", "Quality" })
            t.GetProperty(name).Should().NotBeNull($"AudioSnapshot.{name} is part of the contract existing consumers use");
    }
}
