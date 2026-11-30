namespace Aurora.Audio;

/// <summary>
/// Bounded, single-writer, multi-reader journal of <see cref="AudioEvent"/>s with monotonic sequence numbers.
/// </summary>
/// <remarks>
/// <para><b>Writer</b> (the analysis thread) appends; <b>readers</b> (any thread) copy out under a per-slot seqlock, so
/// a reader never sees a torn event and never blocks the writer. A reader that falls more than <see cref="Capacity"/>
/// events behind loses the overwritten ones, which are counted, never hidden.</para>
/// <para>Sequence numbers are global for the life of the journal (they continue across stream epochs), so a consumer's
/// cursor never becomes ambiguous; the epoch is carried on each event.</para>
/// </remarks>
internal sealed class AudioEventJournal : IAudioEventStream
{
    private readonly AudioEvent[] _ring;
    private readonly long[] _slotSeq;     // sequence stored in the slot; -1 while being written
    private long _head;                   // next sequence to assign

    public AudioEventJournal(int capacity = 1024)
    {
        _ring = new AudioEvent[capacity];
        _slotSeq = new long[capacity];
        Array.Fill(_slotSeq, -1L);
    }

    public long Head => Volatile.Read(ref _head);
    public int Capacity => _ring.Length;

    /// <summary>Total events ever appended.</summary>
    public long Published => Volatile.Read(ref _head);

    /// <summary>Writer only.</summary>
    public long Append(int epoch, AudioEventKind kind, AudioEventRetention retention, AudioTime eventTime, AudioTime producedAt, float strength = 0, int detail = 0)
    {
        long seq = _head;                                   // single writer
        int i = (int)(seq % _ring.Length);
        Volatile.Write(ref _slotSeq[i], -1L);
        Interlocked.MemoryBarrier();
        _ring[i] = new AudioEvent(seq, epoch, kind, retention, eventTime, producedAt, strength, detail);
        Volatile.Write(ref _slotSeq[i], seq);
        Volatile.Write(ref _head, seq + 1);
        return seq;
    }

    public AudioEventCursor CreateCursor() => new() { Next = Head, Initialised = false };

    public AudioEventCursor CreateCursorAtOldest() => new() { Next = Math.Max(0, Head - _ring.Length), Initialised = false };

    public AudioEventReadResult Read(ref AudioEventCursor cursor, Span<AudioEvent> destination, AudioTime now, TimeSpan maxAge)
    {
        long head = Head;
        long oldest = Math.Max(0, head - _ring.Length);
        int delivered = 0, stale = 0, missed = 0;
        bool epochChanged = false, full = false;

        if (cursor.Next < oldest) { missed += (int)(oldest - cursor.Next); cursor.Next = oldest; }

        double maxAgeS = maxAge.TotalSeconds;
        long seq = cursor.Next;
        for (; seq < head; seq++)
        {
            int i = (int)(seq % _ring.Length);
            long s1 = Volatile.Read(ref _slotSeq[i]);
            AudioEvent e = default;
            bool ok = s1 == seq;
            if (ok)
            {
                e = _ring[i];
                Interlocked.MemoryBarrier();
                ok = Volatile.Read(ref _slotSeq[i]) == seq;     // overwritten while copying → treat as overrun
            }
            if (!ok) { missed++; continue; }

            bool deliver = e.Retention == AudioEventRetention.Retained || now.SecondsSince(e.EventTime) <= maxAgeS;
            if (!deliver) { stale++; continue; }
            if (delivered == destination.Length) { full = true; break; }

            if (!cursor.Initialised) { cursor.LastEpoch = e.Epoch; cursor.Initialised = true; }
            else if (e.Epoch != cursor.LastEpoch) { epochChanged = true; cursor.LastEpoch = e.Epoch; }
            destination[delivered++] = e;
        }
        cursor.Next = seq;
        return new AudioEventReadResult(delivered, stale, missed, epochChanged, full);
    }
}
