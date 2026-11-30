namespace Aurora.Audio;

public enum AudioEventKind
{
    // ── perishable: only worth acting on while fresh ──
    Kick = 1,
    Snare,
    HiHat,
    Impact,
    /// <summary>A broad spectral-flux rise (<c>Transient.IsHit</c>).</summary>
    Transient,

    // ── retained: state changes a consumer must not lose ──
    AvailabilityChanged = 100,
    /// <summary>The stream began a new epoch (start, restart, recovery, or a gap too long to bridge). Sequence and beat numbering restart.</summary>
    EpochChanged,
    GridStateChanged,
}

public enum AudioEventRetention
{
    /// <summary>Delivered only while younger than the consumer's age limit; older ones are skipped, never replayed.</summary>
    Perishable,
    /// <summary>Always delivered, in order, however old, unless the journal's capacity was overrun.</summary>
    Retained,
}

/// <summary>
/// One entry of the event journal. <see cref="EventTime"/> is when the event occurred on the stream timeline;
/// <see cref="ProducedAt"/> is when Audio published it. They are never conflated: their difference is the detection and
/// publication delay, and a consumer that is late compares <see cref="EventTime"/> with its own clock to decide whether
/// an event is still worth acting on.
/// </summary>
public readonly record struct AudioEvent(
    long Sequence,
    int Epoch,
    AudioEventKind Kind,
    AudioEventRetention Retention,
    AudioTime EventTime,
    AudioTime ProducedAt,
    float Strength,
    int Detail)
{
    /// <summary>Kind-specific: for <c>AvailabilityChanged</c> the new <see cref="AudioAvailability"/>, for <c>GridStateChanged</c> the new <see cref="GridState"/>, for <c>EpochChanged</c> the new epoch.</summary>
    public int Detail { get; init; } = Detail;
}

/// <summary>A consumer's position in the journal. Independent per consumer; copy-safe; zero value reads from the beginning of retained history.</summary>
public struct AudioEventCursor
{
    /// <summary>The next sequence number this consumer has not yet been shown.</summary>
    public long Next;
    internal int LastEpoch;
    internal bool Initialised;
}

/// <summary>What one <see cref="IAudioEventStream.Read"/> call did. Delivered + SkippedStale + Missed always accounts for every event between the old and new cursor.</summary>
public readonly record struct AudioEventReadResult(
    int Delivered,
    int SkippedStale,
    int Missed,
    bool EpochChanged,
    bool DestinationFull);

/// <summary>
/// Read side of the sequenced event journal. Reads are non-destructive; any number of consumers may read at any rate.
/// </summary>
public interface IAudioEventStream
{
    /// <summary>Sequence number the next published event will receive.</summary>
    long Head { get; }
    int Capacity { get; }

    /// <summary>A cursor positioned at the present: only events published after this call will be returned.</summary>
    AudioEventCursor CreateCursor();

    /// <summary>A cursor positioned at the oldest event still held.</summary>
    AudioEventCursor CreateCursorAtOldest();

    /// <summary>
    /// Copies events newer than <paramref name="cursor"/> into <paramref name="destination"/> and advances the cursor past
    /// every event examined. Perishable events whose <see cref="AudioEvent.EventTime"/> is older than
    /// <paramref name="maxAge"/> before <paramref name="now"/> are skipped (counted, not delivered); retained events are
    /// always delivered. If <paramref name="destination"/> fills, the cursor stops there and the rest is returned next call.
    /// Events lost because the journal wrapped past the cursor are counted in <c>Missed</c>.
    /// </summary>
    AudioEventReadResult Read(ref AudioEventCursor cursor, Span<AudioEvent> destination, AudioTime now, TimeSpan maxAge);
}
