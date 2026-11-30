namespace Aurora.Audio.Bench.Experimental;

// EXPERIMENTAL MODEL — not production code and not wired to Aurora.Audio. It exists to demonstrate and test the
// delivery semantics proposed for the future Audio-to-Show event contract before anything is built.

public enum Retention
{
    /// <summary>Only worth acting on while fresh (onsets, kicks, snares...). Beyond the consumer's max age it is skipped, never replayed.</summary>
    Perishable,
    /// <summary>State changes a consumer must not lose (epoch change, silence start/end...). Delivered in order however old, unless the ring overran.</summary>
    Retained,
}

public readonly record struct JournalEvent(long Sequence, int Epoch, double Time, string Kind, Retention Retention);

/// <summary>A consumer's position: the next sequence number it has not yet been shown. Independent per consumer.</summary>
public struct EventCursor
{
    public long Next;
    public int LastEpoch;
}

public sealed record JournalRead(int Delivered, int SkippedStale, int Missed, bool EpochChanged);

/// <summary>
/// Bounded, single-writer, multi-reader event journal with sequence numbers, non-destructive reads and age-based
/// staleness. A consumer that falls more than <c>capacity</c> events behind loses the overrun events (counted as
/// <c>Missed</c>); a consumer that is merely late skips perishable events older than its <c>maxAge</c> (counted as
/// <c>SkippedStale</c>) but still receives every retained one.
/// </summary>
public sealed class EventJournal
{
    private readonly JournalEvent[] _ring;
    private long _head;   // next sequence to be assigned

    public EventJournal(int capacity = 1024) => _ring = new JournalEvent[capacity];

    public long Head => _head;
    public int Capacity => _ring.Length;

    public long Append(double time, string kind, Retention retention, int epoch = 0)
    {
        long seq = _head++;
        _ring[seq % _ring.Length] = new JournalEvent(seq, epoch, time, kind, retention);
        return seq;
    }

    public EventCursor CreateCursor(int epoch = 0) => new() { Next = _head, LastEpoch = epoch };

    public JournalRead Read(ref EventCursor cursor, List<JournalEvent> destination, double now, double maxAge)
    {
        int delivered = 0, stale = 0, missed = 0;
        bool epochChanged = false;

        long oldest = Math.Max(0, _head - _ring.Length);
        if (cursor.Next < oldest) { missed = (int)(oldest - cursor.Next); cursor.Next = oldest; }

        for (long seq = cursor.Next; seq < _head; seq++)
        {
            var e = _ring[seq % _ring.Length];
            if (e.Epoch != cursor.LastEpoch) { epochChanged = true; cursor.LastEpoch = e.Epoch; }
            if (e.Retention == Retention.Retained || now - e.Time <= maxAge) { destination.Add(e); delivered++; }
            else stale++;
        }
        cursor.Next = _head;
        return new JournalRead(delivered, stale, missed, epochChanged);
    }
}
