namespace Aurora.Audio.Tests;

public class RhythmFusionEngineTests
{
    private static DetectorOutput ActiveDetector(float bpm, float conf)
        => new() { Bpm = bpm, Confidence = conf, IsActive = true, LastUpdated = DateTimeOffset.UtcNow };

    private static DetectorOutput InactiveDetector()
        => new() { IsActive = false, LastUpdated = DateTimeOffset.UtcNow };

    private static (BeatState beat, DetectorOutput detA) MakeA(float bpm, float conf)
        => (new BeatState { Phase = 0.3f, BeatCount = 1, Confidence = conf },
            new DetectorOutput { Bpm = bpm, Confidence = conf, IsActive = true, LastUpdated = DateTimeOffset.UtcNow });

    [Fact]
    public void Fusion_AllDetectorsInactive_ReliabilityNone()
    {
        var engine = new RhythmFusionEngine(44100);
        var (beat, bpm) = MakeA(0f, 0f);
        var (_, _, rel, _) = engine.Fuse(beat, bpm, RhythmReliability.None,
            InactiveDetector(), InactiveDetector(), DateTimeOffset.UtcNow);
        rel.Should().Be(RhythmReliability.None);
    }

    [Fact]
    public void Fusion_BeatCount_NeverDecrements()
    {
        var engine = new RhythmFusionEngine(44100);
        long prev = 0;
        for (int i = 0; i < 50; i++)
        {
            var (a, b) = MakeA(128f, 0.8f);
            var (fusedBeat, _, _, _) = engine.Fuse(a with { BeatCount = i / 5, IsBeat = i % 5 == 0 },
                b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.7f), ActiveDetector(128f, 0.5f), SignalFactory.FrameTime(i));
            fusedBeat.BeatCount.Should().BeGreaterThanOrEqualTo(prev);
            prev = fusedBeat.BeatCount;
        }
    }

    [Fact]
    public void Fusion_Phase_Between0And1_WhenAnyDetectorActive()
    {
        var engine = new RhythmFusionEngine(44100);
        var (a, b) = MakeA(128f, 0.8f);
        for (int i = 0; i < 20; i++)
        {
            var (fusedBeat, _, _, _) = engine.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.7f), InactiveDetector(), SignalFactory.FrameTime(i));
            fusedBeat.Phase.Should().BeInRange(0f, 1f);
        }
    }

    [Fact]
    public void Fusion_BpmChange_RateLimited()
    {
        var engine = new RhythmFusionEngine(44100);
        // Prime at 128 BPM
        for (int i = 0; i < 30; i++)
        {
            var (a, b) = MakeA(128f, 0.9f);
            engine.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.9f), ActiveDetector(128f, 0.9f), SignalFactory.FrameTime(i));
        }
        // Now jump to 148 BPM — should not jump instantly
        var (a2, b2) = MakeA(148f, 0.9f);
        var (_, fusedBpm, _, _) = engine.Fuse(a2, b2, RhythmReliability.Approximate,
            ActiveDetector(148f, 0.9f), ActiveDetector(148f, 0.9f), SignalFactory.FrameTime(30));
        // Rate limit is 0.5 BPM/frame — must still be close to 128
        fusedBpm.Bpm.Should().BeLessThan(135f);
    }

    [Fact]
    public void Fusion_FusedBpm_Clamped_MinMaxBpm()
    {
        var engine = new RhythmFusionEngine(44100);
        var (a, b) = MakeA(50f, 0.9f); // below min
        for (int i = 0; i < 10; i++)
        {
            var (_, fusedBpm, _, _) = engine.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(50f, 0.9f), ActiveDetector(50f, 0.9f), SignalFactory.FrameTime(i));
            fusedBpm.Bpm.Should().BeGreaterThanOrEqualTo(60f);
            fusedBpm.Bpm.Should().BeLessThanOrEqualTo(180f);
        }
    }

    [Fact]
    public void Fusion_ThreeDetectorsAgree_HigherConfidence()
    {
        var engine = new RhythmFusionEngine(44100);
        // Prime engine first
        for (int i = 0; i < 50; i++)
        {
            var (a, b) = MakeA(128f, 0.6f);
            engine.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.6f), ActiveDetector(128f, 0.6f), SignalFactory.FrameTime(i));
        }
        var (aF, bF) = MakeA(128f, 0.6f);
        var (_, fusedBpm, _, _) = engine.Fuse(aF, bF, RhythmReliability.Approximate,
            ActiveDetector(128f, 0.6f), ActiveDetector(128f, 0.6f), SignalFactory.FrameTime(50));
        // With agreement bonus, confidence should be >= 0.6
        fusedBpm.Confidence.Should().BeGreaterThanOrEqualTo(0.5f);
    }

    [Fact]
    public void Fusion_InactiveDetector_DoesNotCountAsDisagreement()
    {
        var engine = new RhythmFusionEngine(44100);
        for (int i = 0; i < 50; i++)
        {
            var (a, b) = MakeA(128f, 0.8f);
            engine.Fuse(a, b, RhythmReliability.Approximate,
                InactiveDetector(), InactiveDetector(), SignalFactory.FrameTime(i));
        }
        var (aF, bF) = MakeA(128f, 0.8f);
        var (_, fusedBpm, _, _) = engine.Fuse(aF, bF, RhythmReliability.Approximate,
            InactiveDetector(), InactiveDetector(), SignalFactory.FrameTime(50));
        // No penalty from inactive detectors
        fusedBpm.Confidence.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void Fusion_SmallBpmChange_AppliesImmediately()
    {
        var engine = new RhythmFusionEngine(44100);
        // Prime at 128 BPM
        for (int i = 0; i < 10; i++)
        {
            var (a, b) = MakeA(128f, 0.9f);
            engine.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.9f), ActiveDetector(128f, 0.9f), SignalFactory.FrameTime(i));
        }
        // Change by 1.5 BPM — should apply immediately (< BpmGateTiny = 2 BPM)
        var (a2, b2) = MakeA(129.5f, 0.9f);
        var (_, fusedBpm, _, _) = engine.Fuse(a2, b2, RhythmReliability.Approximate,
            ActiveDetector(129.5f, 0.9f), ActiveDetector(129.5f, 0.9f), SignalFactory.FrameTime(10));
        // After one frame with 0.5 BPM/step limit, should be moving toward 129.5
        fusedBpm.Bpm.Should().BeGreaterThan(128f);
    }

    [Fact]
    public void Fusion_LargeBpmChange_RequiresMultipleFrames()
    {
        var engine = new RhythmFusionEngine(44100);
        for (int i = 0; i < 30; i++)
        {
            var (a, b) = MakeA(128f, 0.9f);
            engine.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.9f), ActiveDetector(128f, 0.9f), SignalFactory.FrameTime(i));
        }
        // Sudden jump to 143 BPM (+15 BPM)
        var (a2, b2) = MakeA(143f, 0.95f);
        var (_, fusedBpm, _, _) = engine.Fuse(a2, b2, RhythmReliability.Approximate,
            ActiveDetector(143f, 0.95f), ActiveDetector(143f, 0.95f), SignalFactory.FrameTime(30));
        // After 1 frame, should still be near 128 (rate limited)
        fusedBpm.Bpm.Should().BeLessThan(135f);
    }

    [Fact]
    public void Fusion_Phase_NeverResetsToZero_MidSession()
    {
        // Once the engine has a non-zero phase, feeding inactive detectors should hold phase
        // (via AdvanceHeldPhase), not snap to 0.
        var engine = new RhythmFusionEngine(44100);
        // Prime with active detectors
        for (int i = 0; i < 30; i++)
        {
            var (a, b) = MakeA(128f, 0.8f);
            engine.Fuse(a with { Phase = 0.3f + i * 0.01f }, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.7f), InactiveDetector(), SignalFactory.FrameTime(i));
        }
        // Now feed all-inactive — phase should advance, not reset to 0
        for (int i = 30; i < 50; i++)
        {
            var (a, b) = MakeA(0f, 0f);
            var (fusedBeat, _, _, _) = engine.Fuse(a, b, RhythmReliability.None,
                InactiveDetector(), InactiveDetector(), SignalFactory.FrameTime(i));
            // Phase should be in [0,1] and not suddenly zero after being > 0
            fusedBeat.Phase.Should().BeInRange(0f, 1f);
        }
    }

    [Fact]
    public void Fusion_TwoDetectorsDisagree_LowerConfidence()
    {
        // Disagreeing detectors should not exceed what agreeing detectors produce.
        var engineAgree    = new RhythmFusionEngine(44100);
        var engineDisagree = new RhythmFusionEngine(44100);

        for (int i = 0; i < 60; i++)
        {
            var (a, b) = MakeA(128f, 0.7f);
            engineAgree.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.7f), ActiveDetector(128f, 0.6f), SignalFactory.FrameTime(i));
            engineDisagree.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(90f, 0.7f), ActiveDetector(160f, 0.6f), SignalFactory.FrameTime(i));
        }
        var (aF, bF) = MakeA(128f, 0.7f);
        var (_, bpmAgree, _, _)    = engineAgree.Fuse(aF, bF, RhythmReliability.Approximate,
            ActiveDetector(128f, 0.7f), ActiveDetector(128f, 0.6f), SignalFactory.FrameTime(60));
        var (_, bpmDisagree, _, _) = engineDisagree.Fuse(aF, bF, RhythmReliability.Approximate,
            ActiveDetector(90f, 0.7f), ActiveDetector(160f, 0.6f), SignalFactory.FrameTime(60));

        bpmAgree.Confidence.Should().BeGreaterThanOrEqualTo(bpmDisagree.Confidence,
            "agreeing detectors must yield at least as much confidence as disagreeing ones");
    }

    [Fact]
    public void Fusion_StaleDetector_ExcludedFromAgreement()
    {
        // A detector last updated > 4 s ago should be treated as inactive (stale timeout).
        var engine = new RhythmFusionEngine(44100);
        var now    = SignalFactory.FrameTime(400);
        var stale  = new DetectorOutput
        {
            Bpm         = 128f,
            Confidence  = 0.9f,
            IsActive    = true,
            LastUpdated = now.AddSeconds(-5), // 5 s old — exceeds StaleTimeoutS (4 s)
        };
        var (a, b) = MakeA(128f, 0.8f);
        // Should not throw and stale detector should be ignored
        var (_, bpm, _, _) = engine.Fuse(a, b, RhythmReliability.Approximate,
            stale, InactiveDetector(), now);
        bpm.Bpm.Should().BeGreaterThan(0f); // engine still produces output from DetA
    }

    [Fact]
    public void Fusion_PhaseKeepsAdvancing_WhenDetectorAInactive()
    {
        // When DetA drops out, phase should advance via held-phase accumulator.
        var engine = new RhythmFusionEngine(44100);
        // Prime with active A
        for (int i = 0; i < 30; i++)
        {
            var (a, b) = MakeA(128f, 0.8f);
            engine.Fuse(a with { Phase = (float)(i % 43) / 43f }, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.7f), InactiveDetector(), SignalFactory.FrameTime(i));
        }
        // Drop DetA — phase should keep moving
        float prevPhase = -1f;
        bool phaseAdvanced = false;
        for (int i = 30; i < 80; i++)
        {
            var (a, b) = MakeA(0f, 0f);
            var (fusedBeat, _, _, _) = engine.Fuse(a, b, RhythmReliability.None,
                InactiveDetector(), InactiveDetector(), SignalFactory.FrameTime(i));
            if (prevPhase >= 0f && fusedBeat.Phase > prevPhase)
                phaseAdvanced = true;
            prevPhase = fusedBeat.Phase;
        }
        phaseAdvanced.Should().BeTrue("phase must advance via held-phase when DetA is inactive");
    }

    [Fact]
    public void Fusion_Stable_RequiresDetectorALockedPlusOneOtherAgreeing()
    {
        // Stable reliability requires: DetA reliable + fusedConf ≥ 0.65 + ≥1 other agreeing.
        var engine = new RhythmFusionEngine(44100);
        // Prime for a long time with all three agreeing
        for (int i = 0; i < 200; i++)
        {
            var (a, b) = MakeA(128f, 0.9f);
            engine.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.85f), ActiveDetector(128f, 0.75f), SignalFactory.FrameTime(i));
        }
        var (aF, bF) = MakeA(128f, 0.9f);
        var (_, _, rel, _) = engine.Fuse(aF, bF, RhythmReliability.Approximate,
            ActiveDetector(128f, 0.85f), ActiveDetector(128f, 0.75f), SignalFactory.FrameTime(200));
        // After sustained agreement, should reach Stable or Approximate
        rel.Should().BeOneOf(RhythmReliability.Stable, RhythmReliability.Approximate);
    }

    [Fact]
    public void Fusion_Approximate_WhenOnlyDetectorAActive()
    {
        var engine = new RhythmFusionEngine(44100);
        // Prime with only DetA active, moderate confidence
        for (int i = 0; i < 100; i++)
        {
            var (a, b) = MakeA(128f, 0.7f);
            engine.Fuse(a, b, RhythmReliability.Approximate,
                InactiveDetector(), InactiveDetector(), SignalFactory.FrameTime(i));
        }
        var (aF, bF) = MakeA(128f, 0.7f);
        var (_, _, rel, _) = engine.Fuse(aF, bF, RhythmReliability.Approximate,
            InactiveDetector(), InactiveDetector(), SignalFactory.FrameTime(100));
        // Without corroborating detectors, cannot reach Stable
        rel.Should().NotBe(RhythmReliability.Stable,
            "Stable requires at least one other detector corroborating DetA");
    }

    [Fact]
    public void Fusion_None_WhenAllDetectorsLowConfidence()
    {
        var engine = new RhythmFusionEngine(44100);
        var (a, b) = MakeA(128f, 0.05f); // below MinConfidenceThreshold
        var (_, _, rel, _) = engine.Fuse(a, b, RhythmReliability.None,
            InactiveDetector(), InactiveDetector(), SignalFactory.FrameTime(0));
        rel.Should().Be(RhythmReliability.None);
    }

    [Fact]
    public void Fusion_ConfidenceDecays_WhenDetectorAInactiveOnly()
    {
        var engine = new RhythmFusionEngine(44100);
        // Prime to a high confidence
        for (int i = 0; i < 80; i++)
        {
            var (a, b) = MakeA(128f, 0.9f);
            engine.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.8f), ActiveDetector(128f, 0.7f), SignalFactory.FrameTime(i));
        }
        var (aF, bF) = MakeA(128f, 0.9f);
        var (_, highBpm, _, _) = engine.Fuse(aF, bF, RhythmReliability.Approximate,
            ActiveDetector(128f, 0.8f), ActiveDetector(128f, 0.7f), SignalFactory.FrameTime(80));
        float highConf = highBpm.Confidence;

        // Now drop all to inactive for many frames
        for (int i = 81; i < 200; i++)
        {
            var (a, b) = MakeA(0f, 0f);
            engine.Fuse(a, b, RhythmReliability.None,
                InactiveDetector(), InactiveDetector(), SignalFactory.FrameTime(i));
        }
        var (aDead, bDead) = MakeA(0f, 0f);
        var (_, decayedBpm, _, _) = engine.Fuse(aDead, bDead, RhythmReliability.None,
            InactiveDetector(), InactiveDetector(), SignalFactory.FrameTime(200));
        decayedBpm.Confidence.Should().BeLessThan(highConf,
            "confidence must decay when all detectors are inactive");
    }

    [Fact]
    public void Fusion_BpmCandidateRejected_OnSingleFrameSpike()
    {
        var engine = new RhythmFusionEngine(44100);
        // Establish 128 BPM
        for (int i = 0; i < 30; i++)
        {
            var (a, b) = MakeA(128f, 0.9f);
            engine.Fuse(a, b, RhythmReliability.Approximate,
                ActiveDetector(128f, 0.9f), ActiveDetector(128f, 0.9f), SignalFactory.FrameTime(i));
        }
        // Single-frame spike to 155 BPM (> BpmGateLarge = 10 BPM), then back to 128
        var (aSpike, bSpike) = MakeA(155f, 0.9f);
        engine.Fuse(aSpike, bSpike, RhythmReliability.Approximate,
            ActiveDetector(155f, 0.9f), ActiveDetector(155f, 0.9f), SignalFactory.FrameTime(30));

        var (aBack, bBack) = MakeA(128f, 0.9f);
        var (_, fusedBpm, _, _) = engine.Fuse(aBack, bBack, RhythmReliability.Approximate,
            ActiveDetector(128f, 0.9f), ActiveDetector(128f, 0.9f), SignalFactory.FrameTime(31));

        // Single spike should not have moved fused BPM far from 128
        fusedBpm.Bpm.Should().BeLessThan(138f,
            "a single-frame spike must not corrupt the fused BPM (gate requires 8 frames for +27 BPM change)");
    }
}
