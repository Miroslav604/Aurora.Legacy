namespace Aurora.Dmx.Tests;

/// <summary>A clock the test advances by hand; the worker loop itself still runs at real 44 Hz.</summary>
internal sealed class ManualClock
{
    private long _ticks = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

    public DateTimeOffset Now() => new(Volatile.Read(ref _ticks), TimeSpan.Zero);

    public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);
}

/// <summary>
/// Reconnect timing and state transitions of <see cref="DmxServiceWorker"/>: one 1-second retry
/// interval for every kind of failure, Preview before the first connection, Faulted after it,
/// Connecting only for the attempt itself, DllMissing terminal, and the transport closed after a
/// failed send. Time is driven by a <see cref="ManualClock"/>, so nothing here waits a real second.
/// </summary>
public sealed class ReconnectTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Past     = TimeSpan.FromSeconds(1.1);

    private static DmxRenderer CreateRenderer()
    {
        var rig = new RigDefinition
        {
            Id = "TestRig", Name = "Test Rig", Groups = [],
            Fixtures = [new FixtureInstance { Id = Guid.NewGuid(), Name = "WL", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 1 }],
        };
        return new DmxRenderer(rig, new DmxMapperLibrary([new WashDmxMapper()]));
    }

    private static async Task Until(Func<bool> condition, string because, int maxMs = 3000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(maxMs);
        while (DateTime.UtcNow < deadline && !condition()) await Task.Delay(10);
        condition().Should().BeTrue(because);
    }

    /// <summary>Lets the loop run a number of ticks without the clock moving.</summary>
    private static Task Settle() => Task.Delay(250);

    private static (DmxServiceWorker worker, FakeDmxTransport transport, ManualClock clock) Start(params DmxOpenResult[] opens)
    {
        var transport = new FakeDmxTransport();
        foreach (var o in opens) transport.OpenResults.Enqueue(o);
        var clock  = new ManualClock();
        var worker = new DmxServiceWorker(transport, CreateRenderer(), () => null, clock.Now);
        return (worker, transport, clock);
    }

    // ── Never connected ──────────────────────────────────────────────────────

    [Fact]
    public async Task NeverConnected_FirstAttemptIsImmediate_ThenOnePerInterval()
    {
        var (worker, transport, clock) = Start();   // every open: DeviceNotFound
        await worker.StartAsync();
        try
        {
            await Until(() => transport.OpenCallCount == 1, "the first attempt does not wait");
            await Settle();
            transport.OpenCallCount.Should().Be(1, "the clock has not moved, so no second attempt (not one per 44 Hz tick)");

            clock.Advance(Past);
            await Until(() => transport.OpenCallCount == 2, "one attempt once the interval has elapsed");
            await Settle();
            transport.OpenCallCount.Should().Be(2);

            clock.Advance(TimeSpan.FromSeconds(0.5));
            await Settle();
            transport.OpenCallCount.Should().Be(2, "half an interval is not enough");
            clock.Advance(TimeSpan.FromSeconds(0.6));
            await Until(() => transport.OpenCallCount == 3, "the interval is measured from the previous attempt");
            worker.State.Should().Be(DmxServiceState.Preview, "never connected: Preview, not Faulted");
        }
        finally { await worker.StopAsync(); }
    }

    [Fact]
    public async Task NeverConnected_OpenFailed_IsPreview_AndPaced()
    {
        var (worker, transport, clock) = Start(DmxOpenResult.OpenFailed, DmxOpenResult.OpenFailed);
        await worker.StartAsync();
        try
        {
            await Until(() => transport.OpenCallCount == 1, "first attempt");
            await Settle();
            transport.OpenCallCount.Should().Be(1);
            worker.State.Should().Be(DmxServiceState.Preview);

            clock.Advance(Past);
            await Until(() => transport.OpenCallCount == 2, "second attempt after the interval");
            worker.State.Should().Be(DmxServiceState.Preview, "OpenFailed before any success never reports Faulted");
        }
        finally { await worker.StopAsync(); }
    }

    [Fact]
    public async Task NeverConnected_DeviceAppears_ConnectsAfterTheInterval()
    {
        var (worker, transport, clock) = Start(DmxOpenResult.DeviceNotFound, DmxOpenResult.Success);
        await worker.StartAsync();
        try
        {
            await Until(() => transport.OpenCallCount == 1, "first attempt");
            await Settle();
            worker.State.Should().Be(DmxServiceState.Preview);

            clock.Advance(Past);
            await Until(() => worker.State == DmxServiceState.Connected, "connects on the next attempt");
        }
        finally { await worker.StopAsync(); }
    }

    // ── DLL missing ──────────────────────────────────────────────────────────

    [Fact]
    public async Task DllMissing_IsTerminal_EvenWhenTheClockAdvances()
    {
        var (worker, transport, clock) = Start(DmxOpenResult.DllMissing);
        await worker.StartAsync();
        try
        {
            await Until(() => transport.OpenCallCount == 1, "one attempt");
            clock.Advance(TimeSpan.FromSeconds(30));
            await Settle();
            clock.Advance(TimeSpan.FromSeconds(30));
            await Settle();
            transport.OpenCallCount.Should().Be(1, "a missing FTD2XX.dll is never retried");
            worker.State.Should().Be(DmxServiceState.Preview);
        }
        finally { await worker.StopAsync(); }
    }

    // ── After a connection ───────────────────────────────────────────────────

    private static async Task<(DmxServiceWorker, FakeDmxTransport, ManualClock)> ConnectedThenSendFails(params DmxOpenResult[] afterwards)
    {
        var (worker, transport, clock) = Start([DmxOpenResult.Success, .. afterwards]);
        await worker.StartAsync();
        await Until(() => worker.State == DmxServiceState.Connected, "connected");
        transport.SendFails = true;
        await Until(() => worker.State == DmxServiceState.Faulted, "faulted after the send failure");
        return (worker, transport, clock);
    }

    [Fact]
    public async Task SendFailure_NoRetryUntilTheIntervalHasElapsed()
    {
        var (worker, transport, clock) = await ConnectedThenSendFails();
        try
        {
            await Settle();
            transport.OpenCallCount.Should().Be(1, "only the original connect; the retry is still inside the interval");
            worker.State.Should().Be(DmxServiceState.Faulted);

            clock.Advance(TimeSpan.FromSeconds(0.9));
            await Settle();
            transport.OpenCallCount.Should().Be(1);

            clock.Advance(TimeSpan.FromSeconds(0.2));
            await Until(() => transport.OpenCallCount == 2, "retried once the interval elapsed");
        }
        finally { await worker.StopAsync(); }
    }

    [Theory]
    [InlineData(false)]   // DeviceNotFound
    [InlineData(true)]    // OpenFailed
    public async Task AfterConnection_FailedRetry_RemainsFaulted_NeverPreview(bool openFailed)
    {
        var failure = openFailed ? DmxOpenResult.OpenFailed : DmxOpenResult.DeviceNotFound;
        var (worker, transport, clock) = await ConnectedThenSendFails(failure, failure, failure);
        try
        {
            for (int round = 2; round <= 4; round++)
            {
                clock.Advance(Past);
                await Until(() => transport.OpenCallCount == round, $"retry {round - 1}");

                // The state is observed for a while after each failed attempt: it must settle on Faulted
                // and never drop to Preview (the old DeviceNotFound behaviour).
                var end = DateTime.UtcNow.AddMilliseconds(150);
                while (DateTime.UtcNow < end)
                {
                    worker.State.Should().NotBe(DmxServiceState.Preview, "a connection was made once, so failure means Faulted");
                    await Task.Delay(5);
                }
                worker.State.Should().Be(DmxServiceState.Faulted);
            }
        }
        finally { await worker.StopAsync(); }
    }

    [Fact]
    public async Task AfterConnection_RetriesArePaced_NotPerTick()
    {
        var (worker, transport, clock) = await ConnectedThenSendFails(DmxOpenResult.DeviceNotFound, DmxOpenResult.DeviceNotFound);
        try
        {
            clock.Advance(Past);
            await Until(() => transport.OpenCallCount == 2, "first retry");
            await Settle();
            transport.OpenCallCount.Should().Be(2, "the failed retry reschedules one interval ahead; no per-tick retries");
        }
        finally { await worker.StopAsync(); }
    }

    [Fact]
    public async Task Connecting_IsReportedOnlyDuringTheRetryAttempt()
    {
        var (worker, transport, clock) = await ConnectedThenSendFails(DmxOpenResult.DeviceNotFound);
        var seenDuringAttempt = new List<DmxServiceState>();
        transport.OnTryOpen = () => seenDuringAttempt.Add(worker.State);
        try
        {
            await Settle();
            seenDuringAttempt.Should().BeEmpty();

            clock.Advance(Past);
            await Until(() => seenDuringAttempt.Count == 1, "one retry attempt");
            seenDuringAttempt[0].Should().Be(DmxServiceState.Connecting, "the attempt itself is Connecting");
            await Until(() => worker.State == DmxServiceState.Faulted, "back to Faulted after the failed attempt");
        }
        finally { await worker.StopAsync(); }
    }

    [Fact]
    public async Task NeverConnected_AttemptIsReportedAsPreview_NotConnecting()
    {
        var (worker, transport, _) = Start();
        var seen = new List<DmxServiceState>();
        transport.OnTryOpen = () => seen.Add(worker.State);
        await worker.StartAsync();
        try
        {
            await Until(() => seen.Count == 1, "first attempt");
            seen[0].Should().Be(DmxServiceState.Preview);
        }
        finally { await worker.StopAsync(); }
    }

    [Fact]
    public async Task Recovery_ReconnectSucceeds_AndFramesFlowAgain()
    {
        var (worker, transport, clock) = await ConnectedThenSendFails(DmxOpenResult.Success);
        try
        {
            transport.SendFails = false;
            int sentBefore = transport.SentFrames.Count;
            clock.Advance(Past);
            await Until(() => worker.State == DmxServiceState.Connected, "reconnected");
            await Until(() => transport.SentFrames.Count > sentBefore, "frames are sent again");
        }
        finally { await worker.StopAsync(); }
    }

    // ── Handle cleanup ───────────────────────────────────────────────────────

    [Fact]
    public async Task SendFailure_ClosesTheTransport_BeforeAnyReconnect()
    {
        var (worker, transport, _) = await ConnectedThenSendFails();
        try
        {
            transport.CloseCallCount.Should().BeGreaterThan(0, "the worker releases the transport as soon as a send fails");
            transport.IsOpen.Should().BeFalse();
            transport.OpenCallCount.Should().Be(1, "closed first, reopened only later");
        }
        finally { await worker.StopAsync(); }
    }

    [Fact]
    public async Task Shutdown_AfterAFault_StillClosesAndStops()
    {
        var (worker, transport, _) = await ConnectedThenSendFails();
        int closesBefore = transport.CloseCallCount;
        await worker.StopAsync();

        worker.State.Should().Be(DmxServiceState.Stopped);
        transport.CloseCallCount.Should().BeGreaterThan(closesBefore, "shutdown still closes the transport (idempotently)");
    }
}
