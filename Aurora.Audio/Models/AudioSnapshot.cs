namespace Aurora.Audio;

/// <summary>
/// Immutable point-in-time analysis result produced once per audio hop (~86 times/second at 44100 Hz / 512 hop).
/// </summary>
/// <remarks>
/// All consumers — Aurora.Show, Aurora.UI, tests — read from this record. It is never mutated
/// after publication. Fields that require multiple pipeline stages are assembled in
/// <c>AudioPipeline.ProcessFrame</c> before the snapshot is written to the store.
/// </remarks>
public sealed record AudioSnapshot
{
    /// <summary>Wall-clock time of the last sample in the hop that produced this snapshot.</summary>
    public DateTimeOffset CapturedAt { get; init; }

    /// <summary>Monotonically increasing frame counter, reset to 0 on <c>StartAsync</c>.</summary>
    public long FrameId { get; init; }

    /// <summary>Session identifier, regenerated on each <c>StartAsync</c> call.</summary>
    public Guid SessionId { get; init; }

    /// <summary>Per-frame status flags: silence, clipping, warmup.</summary>
    public FrameFlags Flags { get; init; }

    /// <summary>RMS and peak level in dBFS, clipping indicator.</summary>
    public LevelState Level { get; init; }

    /// <summary>
    /// Spectral energy, band ratios, transient, percussion, section classification, and energy delta.
    /// </summary>
    public EnergyState Energy { get; init; }

    /// <summary>Silence and quiet detection with elapsed duration.</summary>
    public QuietState Quiet { get; init; }

    /// <summary>Fused BPM, beat phase, bar position, and reliability tier from the three-detector ensemble.</summary>
    public RhythmState Rhythm { get; init; }

    /// <summary>Composite signal quality and rhythm confidence scores for operator display.</summary>
    public QualityState Quality { get; init; }

    /// <summary>
    /// The stream epoch: increments on start, restart, recovery and any gap too long to bridge. Frame, beat and event numbering
    /// that depend on stream continuity restart with it.
    /// </summary>
    public int Epoch { get; init; }

    /// <summary>
    /// End of the hop on the stream timeline (monotonic, derived from sample position and device timestamps — not read from
    /// a clock at callback time). <see cref="CapturedAt"/> is the same instant projected to wall-clock time.
    /// </summary>
    public AudioTime AudioTime { get; init; }

    /// <summary>When Audio published this snapshot (monotonic). <c>ProducedAt − AudioTime</c> is the processing and batching delay (negative when the stream timeline is ahead).</summary>
    public AudioTime ProducedAt { get; init; }

    /// <summary>Availability of the stream when this snapshot was produced.</summary>
    public AudioAvailability Availability { get; init; }

    /// <summary>Seconds from the snapshot's stream time to <paramref name="now"/>: how old it is to a consumer reading at <paramref name="now"/>.</summary>
    public double AgeAt(AudioTime now) => now.SecondsSince(ProducedAt);
}
