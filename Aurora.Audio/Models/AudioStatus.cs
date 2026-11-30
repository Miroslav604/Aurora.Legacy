namespace Aurora.Audio;

/// <summary>
/// Operator-facing health summary for the audio pipeline.
/// Polled by the UI status bar; not used by Aurora.Show for artistic decisions.
/// </summary>
public sealed record AudioStatus
{
    /// <summary><c>true</c> while the pipeline is running (after <c>StartAsync</c>, before <c>StopAsync</c>).</summary>
    public bool IsRunning { get; init; }

    /// <summary><c>true</c> while a capture device is actively delivering audio. Currently mirrors <see cref="IsRunning"/>.</summary>
    public bool IsConnected { get; init; }

    /// <summary>Display name of the active capture device, or <c>null</c> if unknown.</summary>
    public string? DeviceName { get; init; }

    /// <summary>Fused BPM from the latest snapshot, or 0 if no snapshot exists yet.</summary>
    public float CurrentBpm { get; init; }

    /// <summary>Composite signal quality [0, 1] from the latest snapshot.</summary>
    public float SignalQuality { get; init; }

    /// <summary>Total events dropped by the event bus because the dispatch queue was full.</summary>
    public long DroppedEventCount { get; init; }

    // ── Stage 1 additions (all optional for existing consumers) ──

    public AudioAvailability Availability { get; init; }
    public SilenceSource SilenceSource { get; init; }
    public int Epoch { get; init; }
    public int SampleRate { get; init; }
    /// <summary>Capture restarts attempted since start (bounded-backoff recovery).</summary>
    public int RecoveryAttempts { get; init; }
    public string? LastFault { get; init; }
    public long PacketsAccepted { get; init; }
    /// <summary>Packets the capture thread had to drop because the analysis thread fell behind.</summary>
    public long PacketsDropped { get; init; }
    /// <summary>Seconds of synthetic zeros inserted to bridge missing audio since start.</summary>
    public double SyntheticSeconds { get; init; }
    /// <summary>Samples discarded because a packet's timestamp overlapped audio already processed.</summary>
    public long OverlapSamplesTrimmed { get; init; }
    public ClockSource ClockSource { get; init; }
    /// <summary>Fitted drift of the device clock against the monotonic clock, parts per million.</summary>
    public double ClockDriftPpm { get; init; }
    /// <summary>RMS residual of the clock fit, microseconds.</summary>
    public double ClockResidualMicros { get; init; }
    /// <summary>Smoothed (packet-end device timestamp − packet arrival), seconds. Positive: the stream timeline runs ahead of arrival. Diagnostic of the timestamp semantics; never subtracted from any time.</summary>
    public double StampLeadSeconds { get; init; }
    public bool UsesDeviceTimestamps { get; init; }
}
