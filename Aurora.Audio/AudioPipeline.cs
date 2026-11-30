using Aurora.Audio.Processing;

namespace Aurora.Audio;

/// <summary>
/// The capture-independent half of <see cref="AudioService"/>: sample buffering into 512-sample hops
/// and the full DSP pipeline that turns each hop into an <see cref="AudioSnapshot"/>.
/// </summary>
/// <remarks>
/// <para>
/// Extracted verbatim from <c>AudioService</c> (Stage 0 of the Audio redesign) so that exactly the production
/// processing can be driven without a capture device — by replay tooling and tests. No behaviour changed: the
/// buffering, timestamping, delta computation and the per-hop component order are the code that used to live in
/// <c>AudioService.OnDataAvailable / DrainCaptureBuffer / ProcessFrame</c>.
/// </para>
/// <para>
/// Threading is unchanged: <see cref="PushSamples"/> is called on the capture thread and runs the whole pipeline
/// synchronously. Time is an input (<c>arrival</c>), never read from a clock in here, which is what makes
/// deterministic replay possible.
/// </para>
/// </remarks>
internal sealed class AudioPipeline
{
    // 512 samples @ 44100 Hz = ~11.6 ms per frame = ~86 frames/second.
    internal const int HopSize = 512;
    // 2048-point FFT gives ~21.5 Hz/bin at 44100 Hz — sufficient resolution for bass kick detection.
    internal const int FftSize = 2048;

    private readonly int                   _sampleRate;
    private readonly Action<AudioSnapshot> _onSnapshot;
    private readonly Guid                  _sessionId = Guid.NewGuid();
    private long                           _frameId;
    private DateTimeOffset                 _prevTimestamp;

    private readonly List<float> _captureBuffer = new();
    private readonly object      _captureLock   = new();
    private DateTimeOffset       _captureTimestamp;

    private readonly EnergyAnalyser              _energyAnalyser;
    private readonly LevelMeter                  _levelMeter;
    private readonly QuietTracker                _quietTracker;
    private readonly EnergyEstimator             _energyEstimator;
    private readonly PercussionDetector          _percussionDetector;
    private readonly OnsetDetector               _onsetDetector;
    private readonly BeatTracker                 _beatTracker;
    private readonly OnsetEnvelopeAutocorrelator _detectorB;
    private readonly EnergyPeriodicityDetector   _detectorC;
    private readonly RhythmFusionEngine          _fusionEngine;

    /// <param name="sampleRate">Sample rate of the mono stream that will be pushed.</param>
    /// <param name="onSnapshot">Called once per processed hop, on the pushing thread, in order.</param>
    internal AudioPipeline(int sampleRate, Action<AudioSnapshot> onSnapshot)
    {
        _sampleRate = sampleRate;
        _onSnapshot = onSnapshot;

        _energyAnalyser     = new EnergyAnalyser(sampleRate);
        _levelMeter         = new LevelMeter();
        _quietTracker       = new QuietTracker();
        _energyEstimator    = new EnergyEstimator();
        _percussionDetector = new PercussionDetector(sampleRate, FftSize, HopSize);
        _onsetDetector      = new OnsetDetector(sampleRate, FftSize, HopSize);
        _beatTracker        = new BeatTracker(sampleRate, HopSize);
        _detectorB          = new OnsetEnvelopeAutocorrelator(sampleRate, HopSize);
        _detectorC          = new EnergyPeriodicityDetector(sampleRate, HopSize);
        _fusionEngine       = new RhythmFusionEngine(sampleRate, HopSize);
    }

    internal int SampleRate => _sampleRate;

    /// <summary>
    /// Appends mono samples that arrived at <paramref name="arrival"/> and processes every complete hop.
    /// Every hop drained by this call is stamped with <paramref name="arrival"/> — the production behaviour,
    /// where the timestamp is the capture callback's, not the audio's.
    /// </summary>
    internal void PushSamples(float[] samples, DateTimeOffset arrival)
    {
        lock (_captureLock)
        {
            _captureBuffer.AddRange(samples);
            _captureTimestamp = arrival;
        }
        DrainCaptureBuffer();
    }

    private void DrainCaptureBuffer()
    {
        while (true)
        {
            float[] hop;
            DateTimeOffset capturedAt;
            lock (_captureLock)
            {
                if (_captureBuffer.Count < HopSize) return;
                hop = _captureBuffer.Take(HopSize).ToArray();
                _captureBuffer.RemoveRange(0, HopSize);
                capturedAt = _captureTimestamp;
            }

            float delta = _prevTimestamp == default
                ? (float)HopSize / _sampleRate
                : (float)(capturedAt - _prevTimestamp).TotalSeconds;
            _prevTimestamp = capturedAt;

            ProcessFrame(hop, capturedAt, delta);
        }
    }

    internal void ProcessFrame(float[] samples, DateTimeOffset now, float delta)
    {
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
        var (beat, bpm, reliability, tempo) = _fusionEngine.Fuse(beatA, detOutA, reliabilityA, detOutB, detOutC, now);

        var quiet = _quietTracker.Update(energy.Overall, delta);

        bool isWarmup = _frameId < 16;
        var flags = (isSilent ? FrameFlags.Silence : FrameFlags.None)
                  | (level.IsClipping ? FrameFlags.Clipped : FrameFlags.None)
                  | (isWarmup ? FrameFlags.Warmup : FrameFlags.None);

        float signalQuality = ComputeSignalQuality(level, flags);

        var snapshot = new AudioSnapshot
        {
            CapturedAt = now,
            FrameId    = _frameId++,
            SessionId  = _sessionId,
            Flags      = flags,
            Level      = level,
            Energy     = energy,
            Quiet      = quiet,
            Rhythm     = new RhythmState
            {
                Beat        = beat,
                Bpm         = bpm,
                Reliability = reliability,
                Tempo       = tempo,
                DetectorA   = new RhythmDetectorState { Bpm = detOutA.Bpm,  Confidence = detOutA.Confidence,  IsActive = detOutA.IsActive  },
                DetectorB   = new RhythmDetectorState { Bpm = detOutB.Bpm,  Confidence = detOutB.Confidence,  IsActive = detOutB.IsActive  },
                DetectorC   = new RhythmDetectorState { Bpm = detOutC.Bpm,  Confidence = detOutC.Confidence,  IsActive = detOutC.IsActive  },
            },
            Quality    = new QualityState
            {
                SignalQuality    = signalQuality,
                RhythmConfidence = bpm.Confidence,
            },
        };

        _onSnapshot(snapshot);
    }

    private static float ComputeSignalQuality(LevelState level, FrameFlags flags)
    {
        float q = 1f;
        if ((flags & FrameFlags.Silence) != 0) q -= 0.3f;
        if ((flags & FrameFlags.Clipped) != 0) q -= 0.3f;
        if ((flags & FrameFlags.Warmup)  != 0) q -= 0.2f;
        return Math.Clamp(q, 0f, 1f);
    }
}
