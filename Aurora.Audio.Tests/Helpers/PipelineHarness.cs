using Aurora.Audio.Processing;

namespace Aurora.Audio.Tests.Helpers;

/// <summary>
/// Drives the full Aurora.Audio pipeline with synthetic frames for integration tests.
/// Bypasses WASAPI — feeds float[] samples directly.
/// </summary>
public sealed class PipelineHarness
{
    private const int SampleRate = 44100;
    private const int HopSize    = 512;
    private const int FftSize    = 2048;

    private readonly EnergyAnalyser    _energyAnalyser    = new(SampleRate);
    private readonly LevelMeter        _levelMeter        = new();
    private readonly QuietTracker      _quietTracker      = new();
    private readonly EnergyEstimator   _energyEstimator   = new();
    private readonly PercussionDetector _percussionDetector = new(SampleRate, FftSize, HopSize);
    private readonly OnsetDetector     _onsetDetector     = new(SampleRate, FftSize, HopSize);
    private readonly BeatTracker       _beatTracker       = new(SampleRate, HopSize);
    private readonly OnsetEnvelopeAutocorrelator _detectorB = new(SampleRate, HopSize);
    private readonly EnergyPeriodicityDetector   _detectorC = new(SampleRate, HopSize);
    private readonly RhythmFusionEngine          _fusion    = new(SampleRate, HopSize);

    private long  _frameId;
    private Guid  _sessionId = Guid.NewGuid();
    private DateTimeOffset _prevTimestamp = DateTimeOffset.MinValue;

    public AudioSnapshot ProcessFrame(float[] samples, DateTimeOffset? timestamp = null)
    {
        var now = timestamp ?? SignalFactory.FrameTime((int)_frameId);
        float delta = _prevTimestamp == DateTimeOffset.MinValue
            ? (float)HopSize / SampleRate
            : (float)(now - _prevTimestamp).TotalSeconds;
        _prevTimestamp = now;

        var energy = _energyAnalyser.Analyse(samples, out float[] magnitudes, out float zcr);
        var level  = _levelMeter.Measure(samples);

        _onsetDetector.ProcessFrame(now, magnitudes,
            out float spectralFlux, out float bassFlux, out float normBassFlux,
            out bool isOnset, out float onsetStrength, out float onsetDensity);

        bool isSilent = energy.Overall < 0.015f;
        var perc = _percussionDetector.Process(magnitudes, bassFlux, spectralFlux, zcr, now, isSilent);

        var (bassRatio, midRatio, highRatio, energyDelta, energySlow, section, sectionConf) =
            _energyEstimator.Update(energy, delta);

        energy = energy with
        {
            Percussion        = perc,
            BassRatio         = bassRatio,
            MidRatio          = midRatio,
            HighRatio         = highRatio,
            EnergyDelta       = energyDelta,
            EnergySlow        = energySlow,
            Section           = section,
            SectionConfidence = sectionConf,
        };

        var beatFrame = new BeatFrame
        {
            Timestamp     = now,
            IsOnset       = isOnset,
            OnsetStrength = onsetStrength,
            SpectralFlux  = spectralFlux,
            BassFlux      = bassFlux,
            NormBassFlux  = normBassFlux,
            OverallEnergy = energy.Overall,
            IsSilent      = isSilent,
        };

        var (beatA, bpmA, reliabilityA, detOutA) = _beatTracker.Process(beatFrame);
        var detOutB = _detectorB.Process(beatFrame);
        var detOutC = _detectorC.Process(beatFrame);
        var (beat, bpm, reliability, _) = _fusion.Fuse(beatA, detOutA, reliabilityA, detOutB, detOutC, now);

        var quiet = _quietTracker.Update(energy.Overall, delta);

        bool isWarmup = _frameId < 16;
        var flags = (isSilent ? FrameFlags.Silence : FrameFlags.None)
                  | (level.IsClipping ? FrameFlags.Clipped : FrameFlags.None)
                  | (isWarmup ? FrameFlags.Warmup : FrameFlags.None);

        var snapshot = new AudioSnapshot
        {
            CapturedAt = now,
            FrameId    = _frameId++,
            SessionId  = _sessionId,
            Flags      = flags,
            Level      = level,
            Energy     = energy,
            Quiet      = quiet,
            Rhythm     = new RhythmState { Beat = beat, Bpm = bpm, Reliability = reliability },
            Quality    = new QualityState
            {
                SignalQuality    = 1f,
                RhythmConfidence = bpm.Confidence,
            },
        };
        return snapshot;
    }

    public IReadOnlyList<AudioSnapshot> ProcessFrames(IEnumerable<float[]> frames)
    {
        var results = new List<AudioSnapshot>();
        foreach (var f in frames)
            results.Add(ProcessFrame(f));
        return results;
    }
}
