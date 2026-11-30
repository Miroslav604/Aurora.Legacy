namespace Aurora.Audio.Tests.Stage1;

/// <summary>The production event journal: sequence, cursors, staleness, overrun accounting, concurrency.</summary>
public class EventJournalTests
{
    private static AudioTime T(double s) => AudioTime.FromSeconds(1000 + s);
    private static readonly TimeSpan Age = TimeSpan.FromMilliseconds(250);

    private static long Add(AudioEventJournal j, double eventS, AudioEventKind k = AudioEventKind.Kick, AudioEventRetention r = AudioEventRetention.Perishable, int epoch = 1, double producedS = -1, int detail = 0)
        => j.Append(epoch, k, r, T(eventS), T(producedS < 0 ? eventS : producedS), 1f, detail);

    [Fact]
    public void Sequences_AreMonotonic_AndEventTimeIsKeptSeparateFromPublicationTime()
    {
        var j = new AudioEventJournal(16);
        Add(j, 1.00, producedS: 1.03);
        Add(j, 1.10, producedS: 1.13);
        var buf = new AudioEvent[4];
        var cur = j.CreateCursorAtOldest();
        j.Read(ref cur, buf, T(1.2), Age).Delivered.Should().Be(2);
        buf[0].Sequence.Should().Be(0); buf[1].Sequence.Should().Be(1);
        buf[0].EventTime.Should().Be(T(1.00));
        buf[0].ProducedAt.Should().Be(T(1.03));
        buf[0].ProducedAt.SecondsSince(buf[0].EventTime).Should().BeApproximately(0.03, 1e-9);
    }

    [Fact]
    public void ACursorCreatedNow_SeesOnlyWhatIsPublishedAfterIt()
    {
        var j = new AudioEventJournal(16);
        Add(j, 1); Add(j, 2);
        var cur = j.CreateCursor();
        var buf = new AudioEvent[4];
        j.Read(ref cur, buf, T(3), Age).Delivered.Should().Be(0);
        Add(j, 3);
        j.Read(ref cur, buf, T(3.05), Age).Delivered.Should().Be(1);
    }

    [Fact]
    public void Reads_AreNonDestructive_AndEveryConsumerHasItsOwnCursor()
    {
        var j = new AudioEventJournal(64);
        var a = j.CreateCursorAtOldest(); var b = j.CreateCursorAtOldest();
        var bufA = new AudioEvent[64]; var bufB = new AudioEvent[64];
        for (int i = 0; i < 30; i++) Add(j, i * 0.01);
        var ra = j.Read(ref a, bufA, T(0.3), TimeSpan.FromSeconds(10));
        for (int i = 30; i < 40; i++) Add(j, i * 0.01);
        var rb = j.Read(ref b, bufB, T(0.4), TimeSpan.FromSeconds(10));     // b was idle meanwhile
        ra.Delivered.Should().Be(30);
        rb.Delivered.Should().Be(40);
        j.Read(ref a, bufA, T(0.4), TimeSpan.FromSeconds(10)).Delivered.Should().Be(10);
        bufB.Take(40).Select(e => e.Sequence).Should().Equal(Enumerable.Range(0, 40).Select(i => (long)i));
    }

    [Fact]
    public void ReadingTwice_NeverDeliversTheSameEventTwice()
    {
        var j = new AudioEventJournal(64);
        var c = j.CreateCursorAtOldest(); var buf = new AudioEvent[64];
        for (int i = 0; i < 10; i++) Add(j, i * 0.01);
        j.Read(ref c, buf, T(0.2), Age).Delivered.Should().Be(10);
        j.Read(ref c, buf, T(0.2), Age).Delivered.Should().Be(0);
        j.Read(ref c, buf, T(0.2), Age).Delivered.Should().Be(0);
    }

    [Fact]
    public void ObsoletePerishableEvents_AreSkippedAndCounted_NotReplayedAfterAStall()
    {
        var j = new AudioEventJournal(256);
        var c = j.CreateCursorAtOldest(); var buf = new AudioEvent[256];
        for (int i = 0; i < 100; i++) Add(j, i * 0.05);            // 5 s of kicks the consumer did not read
        Add(j, 5.0);                                                // and one fresh
        var r = j.Read(ref c, buf, T(5.05), Age);
        r.Delivered.Should().BeInRange(5, 7);
        r.SkippedStale.Should().BeGreaterThan(90);
        (r.Delivered + r.SkippedStale + r.Missed).Should().Be(101);
        buf.Take(r.Delivered).Should().OnlyContain(e => T(5.05).SecondsSince(e.EventTime) <= 0.25 + 1e-9);
    }

    [Fact]
    public void RetainedEvents_AreAlwaysDelivered_InOrder_HoweverOld()
    {
        var j = new AudioEventJournal(256);
        var c = j.CreateCursorAtOldest(); var buf = new AudioEvent[256];
        Add(j, 0.0, AudioEventKind.AvailabilityChanged, AudioEventRetention.Retained, detail: (int)AudioAvailability.Live);
        for (int i = 1; i < 50; i++) Add(j, i * 0.1);
        Add(j, 5.0, AudioEventKind.AvailabilityChanged, AudioEventRetention.Retained, detail: (int)AudioAvailability.Silent);
        Add(j, 5.1, AudioEventKind.EpochChanged, AudioEventRetention.Retained, epoch: 2, detail: 2);
        var r = j.Read(ref c, buf, T(60), Age);                      // a minute later
        var retained = buf.Take(r.Delivered).Where(e => e.Retention == AudioEventRetention.Retained).ToList();
        retained.Select(e => e.Kind).Should().Equal(AudioEventKind.AvailabilityChanged, AudioEventKind.AvailabilityChanged, AudioEventKind.EpochChanged);
        retained.Select(e => e.Sequence).Should().BeInAscendingOrder();
        r.EpochChanged.Should().BeTrue();
    }

    [Fact]
    public void AnOverrun_IsCountedAsMissed_AndTheSurvivorsAreDelivered()
    {
        var j = new AudioEventJournal(16);
        var c = j.CreateCursorAtOldest(); var buf = new AudioEvent[64];
        for (int i = 0; i < 100; i++) Add(j, i * 0.001, epoch: 1);
        var r = j.Read(ref c, buf, T(0.2), TimeSpan.FromSeconds(10));
        r.Missed.Should().Be(84);
        r.Delivered.Should().Be(16);
        buf[0].Sequence.Should().Be(84);
        (r.Delivered + r.SkippedStale + r.Missed).Should().Be(100);
    }

    [Fact]
    public void NoRetainedEventIsLost_WithinTheJournalsCapacity()
    {
        var j = new AudioEventJournal(128);
        var c = j.CreateCursor(); var buf = new AudioEvent[256];
        int retained = 0;
        for (int i = 0; i < 100; i++)
        {
            if (i % 9 == 0) { Add(j, i * 0.1, AudioEventKind.GridStateChanged, AudioEventRetention.Retained); retained++; }
            else Add(j, i * 0.1);
        }
        var r = j.Read(ref c, buf, T(100), TimeSpan.Zero);
        r.Missed.Should().Be(0);
        buf.Take(r.Delivered).Count(e => e.Retention == AudioEventRetention.Retained).Should().Be(retained);
    }

    [Fact]
    public void ASmallDestination_ResumesWhereItStopped_WithoutLossOrDuplication()
    {
        var j = new AudioEventJournal(256);
        var c = j.CreateCursorAtOldest();
        for (int i = 0; i < 50; i++) Add(j, i * 0.001);
        var all = new List<long>();
        var buf = new AudioEvent[8];
        AudioEventReadResult r;
        int calls = 0;
        do { r = j.Read(ref c, buf, T(0.1), TimeSpan.FromSeconds(10)); all.AddRange(buf.Take(r.Delivered).Select(e => e.Sequence)); calls++; }
        while (r.DestinationFull);
        all.Should().Equal(Enumerable.Range(0, 50).Select(i => (long)i));
        calls.Should().BeGreaterThan(5);
    }

    [Fact]
    public void ConcurrentWriterAndReaders_NeverSeeTornEvents_DuplicatesOrBrokenAccounting()
    {
        var j = new AudioEventJournal(512);
        const int total = 300_000;
        var done = false;
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();

        var writer = new Thread(() =>
        {
            for (int i = 0; i < total; i++)
                j.Append(1, AudioEventKind.Kick, AudioEventRetention.Perishable, T(i), T(i), (float)i, detail: i * 2);
            Volatile.Write(ref done, true);
        });

        Thread Reader(int id, int delayEvery)
        {
            var cur = j.CreateCursorAtOldest();          // created before the writer starts, so every event is this reader's to account for
            return new Thread(() =>
        {
            var buf = new AudioEvent[64];
            long delivered = 0, missed = 0, last = -1;
            int n = 0;
            while (true)
            {
                bool finishing = Volatile.Read(ref done);
                var r = j.Read(ref cur, buf, T(0), TimeSpan.FromDays(1));       // "now" before every event time: nothing is stale
                delivered += r.Delivered; missed += r.Missed;
                for (int i = 0; i < r.Delivered; i++)
                {
                    var e = buf[i];
                    if (e.Detail != (int)(e.Sequence * 2) || e.Strength != (float)e.Sequence) failures.Add($"reader {id}: torn event at {e.Sequence}");
                    if (e.Sequence <= last) failures.Add($"reader {id}: out of order/duplicate {e.Sequence} after {last}");
                    last = e.Sequence;
                }
                if (delayEvery > 0 && ++n % delayEvery == 0) Thread.Sleep(1);
                if (finishing && cur.Next >= j.Head) break;
            }
            if (delivered + missed != total) failures.Add($"reader {id}: delivered {delivered} + missed {missed} != {total}");
        });
        }

        var readers = new[] { Reader(0, 0), Reader(1, 50), Reader(2, 5) };
        foreach (var r in readers) r.Start();
        writer.Start();
        writer.Join(); foreach (var r in readers) r.Join();
        failures.Should().BeEmpty();
    }
}
