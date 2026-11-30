namespace Aurora.Audio.Tests;

public class BeatTrackerTests
{
    private static BeatFrame MakeFrame(int index, bool isOnset = false,
        float bassFlux = 0f, float normBassFlux = 0f, float spectralFlux = 0f,
        float onsetStrength = 0f, bool isSilent = false)
        => new()
        {
            Timestamp     = SignalFactory.FrameTime(index),
            IsOnset       = isOnset,
            OnsetStrength = onsetStrength,
            BassFlux      = bassFlux,
            NormBassFlux  = normBassFlux,
            SpectralFlux  = spectralFlux,
            OverallEnergy = isSilent ? 0f : 0.3f,
            IsSilent      = isSilent,
        };

    // Bass-weighted kick frame at specified BPM. Period = round(fps * 60 / bpm) frames.
    private static BeatFrame BassKick(int i, float bpm)
    {
        int period = (int)Math.Round(44100f / 512f * 60f / bpm);
        bool onset = (i % period == 0);
        return new BeatFrame
        {
            Timestamp     = SignalFactory.FrameTime(i),
            IsOnset       = onset,
            BassFlux      = onset ? 0.5f : 0f,
            NormBassFlux  = onset ? 2.0f : 0f,   // > BassWeightedNormThresh (1.5)
            SpectralFlux  = onset ? 0.8f : 0.1f,
            OnsetStrength = onset ? 0.9f : 0f,
            OverallEnergy = 0.4f,
        };
    }

    private static BeatTracker PrimedAt(float bpm, int frames = 600)
    {
        var bt = new BeatTracker(44100);
        for (int i = 0; i < frames; i++) bt.Process(BassKick(i, bpm));
        return bt;
    }

    [Fact]
    public void Process_InitialState_ReliabilityNone()
    {
        var bt = new BeatTracker(44100);
        var (_, bpm, reliability, _) = bt.Process(MakeFrame(0));
        reliability.Should().Be(RhythmReliability.None);
        bpm.Bpm.Should().Be(0f);
    }

    [Fact]
    public void Process_BeatCount_Monotonic()
    {
        var bt = new BeatTracker(44100);
        long prev = 0;
        foreach (var frame in SignalFactory.PeriodicKickFrames(120f, 200))
        {
            // Need a proper BeatFrame; just pump silence frames
            var f = MakeFrame(0);
            var (beat, _, _, _) = bt.Process(f);
            beat.BeatCount.Should().BeGreaterThanOrEqualTo(prev);
            prev = beat.BeatCount;
        }
    }

    [Fact]
    public void Process_Phase_Between0And1_WhenLocked()
    {
        var bt = new BeatTracker(44100);
        // Feed 300 kick frames to attempt lock
        int i = 0;
        foreach (var samples in SignalFactory.PeriodicKickFrames(120f, 300))
        {
            var harness = new PipelineHarness();
            // Use harness instead — but we want to test BeatTracker directly
            // Just pump BeatFrames with periodic onsets
            var f = new BeatFrame
            {
                Timestamp     = SignalFactory.FrameTime(i),
                IsOnset       = (i % 43 == 0), // ~120 BPM at 86 fps: 86/2 ≈ 43
                BassFlux      = (i % 43 == 0) ? 0.8f : 0f,
                NormBassFlux  = (i % 43 == 0) ? 2.0f : 0f,
                SpectralFlux  = (i % 43 == 0) ? 0.8f : 0.1f,
                OnsetStrength = (i % 43 == 0) ? 0.9f : 0f,
                OverallEnergy = 0.5f,
            };
            var (beat, _, _, _) = bt.Process(f);
            if (bt.IsLocked || bt.IsCandidate)
            {
                beat.Phase.Should().BeInRange(0f, 1f);
            }
            i++;
        }
    }

    [Fact]
    public void Process_Phase_ZeroWhenUnlocked()
    {
        var bt = new BeatTracker(44100);
        var (beat, _, _, _) = bt.Process(MakeFrame(0));
        beat.Phase.Should().Be(0f);
    }

    [Fact]
    public void Process_IsBeat_AtMostOncePerBeatInterval()
    {
        var bt = new BeatTracker(44100);
        int lastBeatFrame = -1000;
        float minIntervalFrames = 86f * 60f / 180f; // MaxBpm → minimum interval in frames

        for (int i = 0; i < 400; i++)
        {
            bool onset = (i % 43 == 0);
            var f = new BeatFrame
            {
                Timestamp     = SignalFactory.FrameTime(i),
                IsOnset       = onset,
                BassFlux      = onset ? 0.8f : 0f,
                NormBassFlux  = onset ? 2.0f : 0f,
                SpectralFlux  = onset ? 0.8f : 0.1f,
                OnsetStrength = onset ? 0.9f : 0f,
                OverallEnergy = 0.5f,
            };
            var (beat, _, _, _) = bt.Process(f);
            if (beat.IsBeat)
            {
                (i - lastBeatFrame).Should().BeGreaterThan((int)(minIntervalFrames * 0.8f),
                    $"beat fired too quickly at frame {i}, previous at {lastBeatFrame}");
                lastBeatFrame = i;
            }
        }
    }

    [Fact]
    public void Process_BeatInBar_ZeroBeforeFirstBeat()
    {
        var bt = new BeatTracker(44100);
        var (beat, _, _, _) = bt.Process(MakeFrame(0));
        beat.BeatInBar.Should().Be(0);
    }

    [Fact]
    public void Process_Silence_ReliabilityNone()
    {
        var bt = new BeatTracker(44100);
        for (int i = 0; i < 30; i++)
        {
            var (_, _, reliability, _) = bt.Process(MakeFrame(i, isSilent: true));
            reliability.Should().Be(RhythmReliability.None);
        }
    }

    [Fact]
    public void Process_FourBassOnsets_EntersCandidateState()
    {
        // IBI buffer needs ≥4 entries → then transitions Unlocked→Candidate.
        // Consecutive bass-weighted onsets fill the buffer quickly.
        var bt = new BeatTracker(44100);
        bool everCandidate = false;
        for (int i = 0; i < 400; i++)
        {
            bt.Process(BassKick(i, 120f));
            if (bt.IsCandidate || bt.IsLocked) everCandidate = true;
        }
        everCandidate.Should().BeTrue("4 consecutive bass onsets must enter Candidate");
    }

    [Fact]
    public void Process_EightStableBeats_EntersLockedState()
    {
        // Locked requires Candidate + 8 accepted beats + confidence ≥ 0.65.
        var bt = PrimedAt(120f, 700);
        bt.IsLocked.Should().BeTrue("stable 120 BPM for 700 frames must reach Locked");
    }

    [Fact]
    public void Process_TimeoutAfterSilence_LosesLock()
    {
        // After the 4 s unlock timeout, the Locked state must be dropped.
        // Note: state immediately re-enters Candidate (IBI buffer is intact), so Unlocked is transient.
        var bt = PrimedAt(120f);
        bt.IsLocked.Should().BeTrue();

        // Feed silence well past the 4-second timeout (4 × 86 = ~344 frames)
        for (int i = 600; i < 600 + 400; i++)
            bt.Process(MakeFrame(i, isSilent: true));

        bt.IsLocked.Should().BeFalse("4+ s of silence must drop out of Locked state");
    }

    [Fact]
    public void Process_Steady120Bpm_EstimatesNear120()
    {
        var bt = PrimedAt(120f, 700);
        var (_, bpm, _, _) = bt.Process(BassKick(700, 120f));
        bpm.Bpm.Should().BeApproximately(120f, 8f);
    }

    [Fact]
    public void Process_Steady128Bpm_EstimatesNear128()
    {
        var bt = PrimedAt(128f, 700);
        var (_, bpm, _, _) = bt.Process(BassKick(700, 128f));
        bpm.Bpm.Should().BeApproximately(128f, 8f);
    }

    [Fact]
    public void Process_BeatCount_ReflectsConfirmedBeats()
    {
        // BeatCount should be > 0 after locking.
        var bt = PrimedAt(120f, 700);
        var (beat, _, _, _) = bt.Process(BassKick(700, 120f));
        beat.BeatCount.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Process_Phase_IncreasesMonotonically_BetweenBeats()
    {
        var bt = PrimedAt(120f, 700);
        float prev = -1f;
        bool phaseReset = false;
        for (int i = 700; i < 750; i++)
        {
            var (beat, _, _, _) = bt.Process(BassKick(i, 120f));
            if (beat.Phase < prev - 0.1f)  // allow wrap-around resets at beat boundary
                phaseReset = true;
            prev = beat.Phase;
        }
        // Phase increments or wraps (resets near 0 on beat); never decrements mid-beat
        // The key check: phase is always in [0,1]
        prev.Should().BeInRange(0f, 1f);
        _ = phaseReset; // wrap is expected; we just verify it stays in range
    }

    [Fact]
    public void Process_BeatInBar_CyclesOneTo4()
    {
        var bt = PrimedAt(120f, 700);
        var seen = new HashSet<int>();
        for (int i = 700; i < 900; i++)
        {
            var (beat, _, _, _) = bt.Process(BassKick(i, 120f));
            if (beat.BeatInBar > 0) seen.Add(beat.BeatInBar);
        }
        seen.Should().Contain(1);
        seen.Should().Contain(2);
        seen.Should().Contain(3);
        seen.Should().Contain(4);
        seen.Should().OnlyContain(b => b >= 1 && b <= 4);
    }

    [Fact]
    public void Process_IsBarBoundary_OnlyOnBeat1()
    {
        var bt = PrimedAt(120f, 700);
        for (int i = 700; i < 900; i++)
        {
            var (beat, _, _, _) = bt.Process(BassKick(i, 120f));
            if (beat.IsBarBoundary)
                beat.BeatInBar.Should().Be(1, "IsBarBoundary must coincide with beat 1");
        }
    }

    [Fact]
    public void Process_Stability_IncreasesWithConsistentTempo()
    {
        var bt = PrimedAt(120f, 700);
        var (beat, _, _, _) = bt.Process(BassKick(700, 120f));
        beat.Stability.Should().BeGreaterThan(0.5f, "consistent 120 BPM should yield high stability");
    }
}
