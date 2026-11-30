using NAudio.Wave;

namespace Aurora.Audio;

internal sealed record AudioIngestOptions
{
    /// <summary>A packet that starts more than this after the audio processed so far leaves a gap that is filled with synthetic zeros.</summary>
    public double GapToleranceSeconds { get; init; } = 0.005;
    /// <summary>A packet whose timestamp overlaps audio already processed by more than this has its overlapping head dropped.</summary>
    public double OverlapToleranceSeconds { get; init; } = 0.005;
    /// <summary>No packet for this long (with the capture alive) and the analysis thread starts supplying synthetic hops.</summary>
    public double IdleBeforeFillSeconds { get; init; } = 0.050;
    /// <summary>Synthetic fill stays this far behind real time so a resumed packet can never overlap it.</summary>
    public double FillHoldOffSeconds { get; init; } = 0.060;
    /// <summary>The longest gap bridged inside one epoch. A longer one ends the epoch (detectors and numbering restart).</summary>
    public double MaxGapFillSeconds { get; init; } = 1.0;
    /// <summary>Signal (genuine, above the silence threshold) within this long keeps the stream <c>Live</c>.</summary>
    public double LiveHoldSeconds { get; init; } = 0.5;
    /// <summary>Time after start before an idle stream is declared <c>Silent</c> rather than <c>Starting</c>.</summary>
    public double StartingGraceSeconds { get; init; } = 0.5;
    public int MaxFillHopsPerPump { get; init; } = 256;
    public const float SilenceRms = 0.015f;
}

/// <summary>
/// The analysis-thread half of the capture path: turns packets (with device timestamps) into hops with sample-derived
/// times, bridges gaps with explicitly synthetic samples, tracks the stream epoch and availability, runs the DSP
/// pipeline, and publishes snapshots, journal events and the beat grid.
/// </summary>
/// <remarks>
/// <para>Deterministic and clock-injected: it owns no thread and reads no wall clock except once, at construction, to
/// project monotonic time to <see cref="AudioSnapshot.CapturedAt"/> for compatibility. Production drives it from the
/// analysis thread; replay and tests drive it with virtual time.</para>
/// <para><b>Time.</b> Every hop's time is <c>AudioClock.TimeOf(sample position of its end)</c>, never a clock read at
/// callback time, so packet batching and arrival jitter cannot reach the detectors.</para>
/// <para><b>Synthetic samples.</b> Zeros inserted for missing audio are flagged on the hop
/// (<see cref="FrameFlags.Synthetic"/>), counted, and never advance the clock's fit. They are fed to the detectors as
/// silence — which is what missing audio is — but no percussion event is ever journalled for them.</para>
/// </remarks>
internal sealed class AudioIngest
{
    private enum Origin { Genuine, DeviceSilent, Synthetic }

    private readonly int _fs;
    private readonly double _hopSeconds;
    private readonly IMonotonicClock _clock;
    private readonly AudioIngestOptions _o;
    private readonly AudioEventJournal _journal;
    private readonly BeatTimeline _timeline;
    private readonly GridAdapter _grid;
    private readonly Action<AudioSnapshot> _publish;
    private readonly Guid _sessionId = Guid.NewGuid();
    private readonly DateTimeOffset _wallBase;
    private readonly AudioTime _monoBase;
    private readonly AudioTime _startedAt;
    private AudioTime _epochStartedAt;          // the starting grace is measured per epoch: a restarted epoch waits for its own first packet

    private AudioClock _audioClock;
    private AudioPipeline _pipeline;
    private int _epoch;
    private long _frameCounter;

    // position bookkeeping (per epoch)
    private bool _anchored;
    private long _pos;                      // samples appended this epoch (genuine + synthetic)
    private long _synthRunSamples;          // consecutive synthetic samples since genuine audio
    private AudioTime _lastArrival;
    private AudioTime _prevHopEnd;
    private bool _hasPrevHop;

    // hop assembly
    private readonly float[] _hop = new float[AudioPipeline.HopSize];
    private int _hopFill;
    private int _hopGenuine, _hopSilent, _hopSynth;
    private AudioTime _currentHopEnd;
    private bool _currentHopSynthetic, _currentHopDeviceSilent;

    // decode
    private WaveFormat? _srcFormat;
    private WaveFormat? _format;
    private float[] _scratch = new float[4096];

    // availability
    private AudioAvailability _availability = AudioAvailability.Starting;
    private SilenceSource _silenceSource;
    private AudioTime _lastSignal;
    private bool _hasSignal;
    private bool _anyHop;
    private int _synthRunHops, _silentRunHops;
    private int _epochPackets;                  // packets accepted in this epoch
    private volatile bool _interrupted;
    private volatile bool _stopped;
    private int _pendingEpochRequest;

    public AudioIngestStats Stats { get; } = new();

    public AudioIngest(int sampleRate, IMonotonicClock clock, AudioEventJournal journal, BeatTimeline timeline,
        Action<AudioSnapshot> publish, AudioIngestOptions? options = null, int startEpoch = 0, int startGridEpoch = 0)
    {
        _fs = sampleRate;
        _hopSeconds = (double)AudioPipeline.HopSize / sampleRate;
        _clock = clock;
        _o = options ?? new AudioIngestOptions();
        _journal = journal;
        _timeline = timeline;
        _publish = publish;
        _wallBase = DateTimeOffset.UtcNow;            // the only wall-clock read: projection base for CapturedAt
        _monoBase = clock.Now;
        _startedAt = _monoBase;
        _audioClock = new AudioClock(sampleRate);
        _pipeline = new AudioPipeline(sampleRate, OnPipelineSnapshot);
        _epoch = startEpoch;
        _grid = new GridAdapter(timeline, OnGridState, startGridEpoch);
        BeginEpoch(EpochReason.Start);
    }

    internal enum EpochReason { Start, Restart, LongGap }

    public int SampleRate => _fs;
    public int Epoch => _epoch;
    public AudioAvailability Availability => _availability;
    public SilenceSource SilenceSource => _silenceSource;
    public AudioClock Clock => _audioClock;

    // ── control from other threads ─────────────────────────────────────────

    /// <summary>The capture failed or is being re-established.</summary>
    public void SetInterrupted(bool interrupted) => _interrupted = interrupted;
    public void SetStopped() => _stopped = true;
    /// <summary>The next call on the analysis thread begins a new epoch (capture was restarted).</summary>
    public void RequestRestartEpoch() => Interlocked.Exchange(ref _pendingEpochRequest, 1);

    // ── analysis thread ────────────────────────────────────────────────────

    public void Accept(AudioPacket p)
    {
        if (Interlocked.Exchange(ref _pendingEpochRequest, 0) == 1) BeginEpoch(EpochReason.Restart);

        // A long run of synthetic audio ends the epoch when real audio returns.
        if (_anchored && _synthRunSamples > _o.MaxGapFillSeconds * _fs) BeginEpoch(EpochReason.LongGap);

        Stats.PacketsAccepted++; _epochPackets++;
        _lastArrival = p.Arrival;
        if (!ReferenceEquals(_srcFormat, p.Format)) { _srcFormat = p.Format; _format = PcmDecoder.Normalise(p.Format); }

        bool stamped = p.HasStamp && (p.Flags & PacketFlags.TimestampError) == 0;
        // Silent and discontinuous packets arrive in late bursts on a stopping stream (measured, Specs.Reference/Audio/09): their
        // stamps are sound but their arrival is not representative, so they do not contribute to the lead diagnostic.
        bool representativeArrival = (p.Flags & (PacketFlags.Silent | PacketFlags.Discontinuity)) == 0;
        if (!p.HasStamp) Stats.UnstampedPackets++;
        int skip = 0;

        if (stamped)
        {
            if (representativeArrival)
            {
                double lead = p.Stamp.SecondsSince(p.Arrival) + (double)p.Frames / _fs;
                Stats.StampLeadSeconds = Stats.StampLeadObservations++ == 0 ? lead : Stats.StampLeadSeconds + 0.05 * (lead - Stats.StampLeadSeconds);
            }

            if (_anchored)
            {
                double gap = p.Stamp.SecondsSince(_audioClock.TimeOf(_pos));
                // Tolerances exist to ignore stamp jitter against genuine audio. After synthetic audio (bridged by Pump in
                // whole hops) any difference is real missing or surplus time and is accounted exactly, otherwise every late
                // burst leaves up to a tolerance's worth of error in the sample count, which the clock fit would read as drift.
                bool afterSynthetic = _synthRunSamples > 0;
                double gapTol = afterSynthetic ? 0.5 / _fs : _o.GapToleranceSeconds;
                if (gap > gapTol)
                {
                    if (gap > _o.MaxGapFillSeconds) { BeginEpoch(EpochReason.LongGap); }
                    else Fill((long)Math.Round(gap * _fs));
                }
                // Overlap with samples we already supplied (a late packet we had bridged): its head is dropped.
                else if (gap < (afterSynthetic ? -0.5 / _fs : -_o.OverlapToleranceSeconds))
                {
                    skip = (int)Math.Round(-gap * _fs);
                    if (skip >= p.Frames) { Stats.OverlapSamplesTrimmed += p.Frames; return; }
                    Stats.OverlapSamplesTrimmed += skip;
                }
            }
            _audioClock.ObserveStamp(_pos, p.Stamp.AddSeconds((double)skip / _fs));
        }
        else
        {
            _audioClock.ObserveArrival(_pos + p.Frames - skip, p.Arrival);
        }
        _anchored = true;

        int frames = p.Frames - skip;
        if (_scratch.Length < frames) _scratch = new float[Math.Max(frames, _scratch.Length * 2)];
        bool silent = (p.Flags & PacketFlags.Silent) != 0;
        if (silent) Array.Clear(_scratch, 0, frames);
        else PcmDecoder.ToMono(p.Data.AsSpan(skip * _format!.BlockAlign, frames * _format!.BlockAlign), frames, _format, _scratch);

        Append(_scratch, frames, silent ? Origin.DeviceSilent : Origin.Genuine);
    }

    /// <summary>Called regularly on the analysis thread: bridges the absence of packets with synthetic hops and refreshes availability.</summary>
    public void Pump(AudioTime now)
    {
        if (Interlocked.Exchange(ref _pendingEpochRequest, 0) == 1) BeginEpoch(EpochReason.Restart);

        // A device that has never delivered a packet (an idle loopback endpoint) still gets a timeline once the starting
        // grace is over, so consumers see advancing, explicitly synthetic silence rather than a stalled stream.
        if (!_anchored && !_interrupted && !_stopped && now.SecondsSince(_epochStartedAt) >= _o.StartingGraceSeconds)
        {
            _audioClock.ObserveArrival(0, now);
            _anchored = true;
            _lastArrival = _epochStartedAt;
        }

        if (_anchored && now.SecondsSince(_lastArrival) > _o.IdleBeforeFillSeconds)
        {
            var horizon = now.AddSeconds(-_o.FillHoldOffSeconds);
            int hops = 0;
            while (hops < _o.MaxFillHopsPerPump && _audioClock.TimeOf(_pos + AudioPipeline.HopSize - _hopFill) <= horizon)
            {
                Fill(AudioPipeline.HopSize - _hopFill);        // completes the current hop (or a whole one)
                hops++;
            }
        }
        if (_interrupted || _stopped || !_anyHop) RefreshAvailability(now);
    }

    // ── internals ──────────────────────────────────────────────────────────

    private float[] _zeros = new float[AudioPipeline.HopSize];

    private void Fill(long samples)
    {
        if (samples <= 0) return;
        Stats.SyntheticSamples += samples;
        while (samples > 0)
        {
            int n = (int)Math.Min(samples, _zeros.Length);
            Append(_zeros, n, Origin.Synthetic);
            samples -= n;
        }
    }

    private void Append(float[] src, int count, Origin origin)
    {
        int i = 0;
        if (origin == Origin.Genuine || origin == Origin.DeviceSilent) _synthRunSamples = 0;
        else _synthRunSamples += count;

        while (i < count)
        {
            int take = Math.Min(count - i, _hop.Length - _hopFill);
            Array.Copy(src, i, _hop, _hopFill, take);
            _hopFill += take; i += take; _pos += take;
            switch (origin) { case Origin.Genuine: _hopGenuine += take; break; case Origin.DeviceSilent: _hopSilent += take; break; default: _hopSynth += take; break; }
            if (_hopFill == _hop.Length) EmitHop();
        }
    }

    private void EmitHop()
    {
        var end = _audioClock.TimeOf(_pos);
        _currentHopEnd = end;
        _currentHopSynthetic = _hopSynth > 0;
        _currentHopDeviceSilent = _hopSynth == 0 && _hopGenuine == 0 && _hopSilent > 0;
        _hopFill = 0; _hopGenuine = _hopSilent = _hopSynth = 0;

        double delta = _hasPrevHop ? Math.Clamp(end.SecondsSince(_prevHopEnd), _hopSeconds * 0.5, _hopSeconds * 2) : _hopSeconds;
        _prevHopEnd = end; _hasPrevHop = true;

        var capturedAt = _wallBase + TimeSpan.FromSeconds(end.SecondsSince(_monoBase));
        _pipeline.ProcessFrame(_hop, capturedAt, (float)delta);
    }

    private void OnPipelineSnapshot(AudioSnapshot snap)
    {
        var end = _currentHopEnd;
        bool genuineHop = !_currentHopSynthetic && !_currentHopDeviceSilent;
        _anyHop = true;

        if (genuineHop && snap.Energy.Overall >= AudioIngestOptions.SilenceRms) { _lastSignal = end; _hasSignal = true; }
        _synthRunHops = _currentHopSynthetic ? _synthRunHops + 1 : 0;
        _silentRunHops = _currentHopDeviceSilent ? _silentRunHops + 1 : 0;
        var availability = ComputeAvailability(end);
        SetAvailability(availability, end);

        var flags = snap.Flags;
        if (_currentHopSynthetic) flags |= FrameFlags.Synthetic;
        if (_currentHopDeviceSilent) flags |= FrameFlags.DeviceSilent;

        var now = _clock.Now;
        var decorated = snap with
        {
            FrameId = _frameCounter++, SessionId = _sessionId, Flags = flags,
            Epoch = _epoch, AudioTime = end, ProducedAt = now, Availability = availability,
        };

        if (!_currentHopSynthetic) PublishEvents(decorated, end);
        _grid.Observe(decorated, end, _hopSeconds);
        _publish(decorated);
    }

    private void PublishEvents(AudioSnapshot s, AudioTime hopEnd)
    {
        var when = hopEnd.AddSeconds(-0.5 * _hopSeconds);        // the hop's centre: the event lies within ±half a hop of it
        var now = s.ProducedAt;
        if (s.Energy.Percussion is { } p)
        {
            if (p.IsKick)   _journal.Append(_epoch, AudioEventKind.Kick,   AudioEventRetention.Perishable, when, now, p.KickStrength);
            if (p.IsSnare)  _journal.Append(_epoch, AudioEventKind.Snare,  AudioEventRetention.Perishable, when, now, p.SnareStrength);
            if (p.IsHiHat)  _journal.Append(_epoch, AudioEventKind.HiHat,  AudioEventRetention.Perishable, when, now, p.HiHatStrength);
            if (p.IsImpact) _journal.Append(_epoch, AudioEventKind.Impact, AudioEventRetention.Perishable, when, now, p.ImpactStrength);
        }
        if (s.Energy.Transient.IsHit) _journal.Append(_epoch, AudioEventKind.Transient, AudioEventRetention.Perishable, when, now, s.Energy.Transient.Strength);
    }

    private void OnGridState(GridState state, AudioTime at) =>
        _journal.Append(_epoch, AudioEventKind.GridStateChanged, AudioEventRetention.Retained, at, _clock.Now, 0, (int)state);

    private AudioAvailability ComputeAvailability(AudioTime streamNow)
    {
        if (_stopped) return AudioAvailability.Stopped;
        if (_interrupted) { _silenceSource = SilenceSource.None; return AudioAvailability.Interrupted; }
        if (_hasSignal && streamNow.SecondsSince(_lastSignal) <= _o.LiveHoldSeconds) { _silenceSource = SilenceSource.None; return AudioAvailability.Live; }
        if (!_hasSignal && _clock.Now.SecondsSince(_startedAt) < _o.StartingGraceSeconds) return AudioAvailability.Starting;

        _silenceSource = (_synthRunHops > 0 || _synthRunSamples > 0 || _epochPackets == 0) ? SilenceSource.NoPackets
                       : _silentRunHops > 0 ? SilenceSource.DeviceFlag
                       : SilenceSource.DigitalZeros;
        return AudioAvailability.Silent;
    }

    private void RefreshAvailability(AudioTime now)
    {
        var a = ComputeAvailability(now);
        SetAvailability(a, now);
    }

    private void SetAvailability(AudioAvailability a, AudioTime at)
    {
        if (a == _availability) return;
        _availability = a;
        _journal.Append(_epoch, AudioEventKind.AvailabilityChanged, AudioEventRetention.Retained, at, _clock.Now, 0, (int)a);
    }

    private void BeginEpoch(EpochReason reason)
    {
        _epoch++;
        Stats.Epochs++;
        _audioClock.Reset();
        _pipeline = new AudioPipeline(_fs, OnPipelineSnapshot);
        _pos = 0; _hopFill = 0; _hopGenuine = _hopSilent = _hopSynth = 0;
        _anchored = false; _hasPrevHop = false;
        _synthRunSamples = 0; _synthRunHops = 0; _silentRunHops = 0; _epochPackets = 0;
        _hasSignal = false;
        var now = _clock.Now;
        _epochStartedAt = now;
        _journal.Append(_epoch, AudioEventKind.EpochChanged, AudioEventRetention.Retained, now, now, 0, _epoch);
        _grid.ResetForEpoch(_epoch, now);
    }
}

internal sealed class AudioIngestStats
{
    public long PacketsAccepted, UnstampedPackets, SyntheticSamples, OverlapSamplesTrimmed, StampLeadObservations;
    public int Epochs;
    public double StampLeadSeconds;
}
