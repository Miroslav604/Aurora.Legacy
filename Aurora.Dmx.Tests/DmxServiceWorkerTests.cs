namespace Aurora.Dmx.Tests;

/// <summary>
/// Unit tests for <see cref="DmxServiceWorker"/>: state lifecycle, hardware state machine
/// (Preview/Connected/Faulted), reconnect backoff, shutdown safety frame, idempotent start,
/// and catastrophic exception handling.
/// </summary>
public sealed class DmxServiceWorkerTests
{
    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    /// <summary>Polls until worker reaches the target state or timeout elapses.</summary>
    private static async Task WaitForState(DmxServiceWorker worker, DmxServiceState target, int maxMs = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(maxMs);
        while (DateTime.UtcNow < deadline && worker.State != target)
            await Task.Delay(20);
        worker.State.Should().Be(target, $"expected state {target} within {maxMs}ms");
    }

    /// <summary>Creates a real DmxRenderer with all four mappers and a single-wash rig at address 1.</summary>
    private static (DmxRenderer renderer, RigDefinition rig) CreateRenderer()
    {
        var fixtureId = Guid.NewGuid();
        var rig = new RigDefinition
        {
            Id       = "TestRig",
            Name     = "Test Rig",
            Fixtures = [new FixtureInstance { Id = fixtureId, Name = "WL", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 1 }],
            Groups   = [],
        };
        var lib      = new DmxMapperLibrary([new WashDmxMapper(), new SpotDmxMapper(), new SpiderDmxMapper(), new LaserDmxMapper()]);
        var renderer = new DmxRenderer(rig, lib);
        return (renderer, rig);
    }

    // -------------------------------------------------------------------------
    // StartAsync_SetsStateStarting_BeforeReturning
    // -------------------------------------------------------------------------

    [Fact]
    public async Task StartAsync_SetsStateStarting_BeforeReturning()
    {
        // After StartAsync returns, state must not be Stopped (must be Starting or later).
        var transport = new FakeDmxTransport();
        var (renderer, _) = CreateRenderer();
        var worker    = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();

        try
        {
            worker.State.Should().NotBe(DmxServiceState.Stopped, "after StartAsync, state must have advanced beyond Stopped");
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // StartAsync_EventuallyReachesPreview
    // -------------------------------------------------------------------------

    [Fact]
    public async Task StartAsync_EventuallyReachesPreview()
    {
        // DeviceNotFound → state eventually becomes Preview.
        var transport = new FakeDmxTransport();
        // Leave OpenResults empty → TryOpen returns DeviceNotFound.
        var (renderer, _) = CreateRenderer();
        var worker    = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();

        try
        {
            await WaitForState(worker, DmxServiceState.Preview);
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // CopyUniverseSnapshot_ReflectsLatestRenderedFrame
    // -------------------------------------------------------------------------

    [Fact]
    public async Task CopyUniverseSnapshot_ReflectsLatestRenderedFrame()
    {
        // The Rig page's Channels editor reads this for live inspection — it must be the actual
        // rendered bytes, not an approximation, so this pins it against a known raw-channel frame.
        var transport = new FakeDmxTransport();
        var (renderer, rig) = CreateRenderer();
        var wash = rig.Fixtures.First(f => f.Name == "WL");

        byte[] raw = [11, 22, 33, 44, 55, 66, 77, 88, 0, 0];
        RigFrame? Frame() => new RigFrameBuilder()
            .AddWash(wash.Id, new WashPayload { RawChannels = raw }, dimmer: 0f, strobe: 0f)
            .Build();

        var worker = new DmxServiceWorker(transport, renderer, Frame);

        await worker.StartAsync();
        try
        {
            await WaitForState(worker, DmxServiceState.Preview);

            Span<byte> snapshot = stackalloc byte[512];
            worker.CopyUniverseSnapshot(snapshot);

            for (int i = 0; i < 10; i++)
                snapshot[wash.StartAddress - 1 + i].Should().Be(raw[i], $"CH{i + 1}");
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // CopyUniverseSnapshot_AfterStop_IsAllZero
    // -------------------------------------------------------------------------

    [Fact]
    public async Task CopyUniverseSnapshot_AfterStop_IsAllZero()
    {
        // The shutdown safety sequence clears the universe so fixtures go dark; the published
        // snapshot a diagnostic reader sees must follow it there rather than keep showing the
        // last live frame after Aurora has stopped.
        var transport = new FakeDmxTransport();
        var (renderer, rig) = CreateRenderer();
        var wash = rig.Fixtures.First(f => f.Name == "WL");

        byte[] raw = [1, 2, 3, 4, 5, 6, 7, 8, 0, 0];
        RigFrame? Frame() => new RigFrameBuilder()
            .AddWash(wash.Id, new WashPayload { RawChannels = raw }, dimmer: 0f, strobe: 0f)
            .Build();

        var worker = new DmxServiceWorker(transport, renderer, Frame);

        await worker.StartAsync();
        await WaitForState(worker, DmxServiceState.Preview);
        await worker.StopAsync();

        Span<byte> snapshot = stackalloc byte[512];
        worker.CopyUniverseSnapshot(snapshot);

        foreach (byte b in snapshot)
            b.Should().Be(0);
    }

    // -------------------------------------------------------------------------
    // StartAsync_EventuallyReachesConnected
    // -------------------------------------------------------------------------

    [Fact]
    public async Task StartAsync_EventuallyReachesConnected()
    {
        // Success → state eventually becomes Connected.
        var transport = new FakeDmxTransport();
        transport.OpenResults.Enqueue(DmxOpenResult.Success);
        var (renderer, _) = CreateRenderer();
        var worker    = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();

        try
        {
            await WaitForState(worker, DmxServiceState.Connected);
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // StopAsync_StateIsStopped
    // -------------------------------------------------------------------------

    [Fact]
    public async Task StopAsync_StateIsStopped()
    {
        // Start → wait for Preview → stop → state == Stopped.
        var transport = new FakeDmxTransport();
        var (renderer, _) = CreateRenderer();
        var worker    = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();
        await WaitForState(worker, DmxServiceState.Preview);
        await worker.StopAsync();

        worker.State.Should().Be(DmxServiceState.Stopped, "StopAsync must result in Stopped state");
    }

    // -------------------------------------------------------------------------
    // DllMissing_StateIsPreview_NoRetry
    // -------------------------------------------------------------------------

    [Fact]
    public async Task DllMissing_StateIsPreview_NoRetry()
    {
        // DllMissing → state becomes Preview; TryOpen is not called again (session-terminal).
        var transport = new FakeDmxTransport();
        transport.OpenResults.Enqueue(DmxOpenResult.DllMissing);
        var (renderer, _) = CreateRenderer();
        var worker    = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();

        try
        {
            await WaitForState(worker, DmxServiceState.Preview);

            // Wait briefly to confirm no further TryOpen calls.
            await Task.Delay(200);
            transport.OpenCallCount.Should().Be(1, "DllMissing is session-terminal; TryOpen must not be retried");
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // DeviceNotFound_StateIsPreview_Retries
    // -------------------------------------------------------------------------

    [Fact]
    public async Task DeviceNotFound_StateIsPreview_Retries()
    {
        // DeviceNotFound → Preview; retries over time; never Faulted.
        var transport = new FakeDmxTransport();
        // All attempts return DeviceNotFound (default when queue exhausted).
        var (renderer, _) = CreateRenderer();
        var clock     = new ManualClock();   // retries are paced by the clock; see ReconnectTests for the timing cases
        var worker    = new DmxServiceWorker(transport, renderer, () => null, clock.Now);

        await worker.StartAsync();

        try
        {
            await WaitForState(worker, DmxServiceState.Preview);

            clock.Advance(TimeSpan.FromSeconds(1.1));
            await Task.Delay(300);

            transport.OpenCallCount.Should().BeGreaterThan(1, "DeviceNotFound retries once the interval has elapsed");
            worker.State.Should().Be(DmxServiceState.Preview, "DeviceNotFound must stay in Preview, never Faulted");
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // OpenFailed_BeforeAnySuccess_StateIsPreview
    // -------------------------------------------------------------------------

    [Fact]
    public async Task OpenFailed_BeforeAnySuccess_StateIsPreview()
    {
        // OpenFailed before any success → Preview, not Faulted.
        var transport = new FakeDmxTransport();
        transport.OpenResults.Enqueue(DmxOpenResult.OpenFailed);
        // Queue exhausted → DeviceNotFound → stays Preview.
        var (renderer, _) = CreateRenderer();
        var worker    = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();

        try
        {
            await WaitForState(worker, DmxServiceState.Preview);
            worker.State.Should().Be(DmxServiceState.Preview, "OpenFailed before first connection must be Preview not Faulted");
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // PreviouslyConnected_SendFails_StateIsFaulted
    // -------------------------------------------------------------------------

    [Fact]
    public async Task PreviouslyConnected_SendFails_StateIsFaulted()
    {
        // Connect successfully, then fail sends → state becomes Faulted.
        var transport = new FakeDmxTransport();
        transport.OpenResults.Enqueue(DmxOpenResult.Success);
        var (renderer, _) = CreateRenderer();
        var worker    = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();

        try
        {
            await WaitForState(worker, DmxServiceState.Connected);

            // Now cause send failures.
            transport.SendFails = true;

            await WaitForState(worker, DmxServiceState.Faulted);
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // Faulted_BackoffElapses_TransportRetried
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Faulted_BackoffElapses_TransportRetried()
    {
        // After Faulted + backoff elapses, TryOpen is called again.
        var transport = new FakeDmxTransport();
        // First open succeeds (establishes _hasEverConnected), then later calls return DeviceNotFound.
        transport.OpenResults.Enqueue(DmxOpenResult.Success);
        // Subsequent opens return DeviceNotFound (queue exhausted) — so Faulted → Connecting → Preview.
        var (renderer, _) = CreateRenderer();
        var worker    = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();

        try
        {
            await WaitForState(worker, DmxServiceState.Connected);

            int openCountAfterConnect = transport.OpenCallCount;

            // Cause send failure → Faulted.
            transport.SendFails = true;
            await WaitForState(worker, DmxServiceState.Faulted, maxMs: 2000);

            // Wait for backoff (1 second) plus some buffer.
            await Task.Delay(1500);

            // TryOpen should have been called at least once more after the initial connect.
            transport.OpenCallCount.Should().BeGreaterThan(openCountAfterConnect,
                "after backoff elapses, TryOpen is retried");
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // ShutdownSendsAllZeroFrame
    // -------------------------------------------------------------------------

    [Fact]
    public async Task ShutdownSendsAllZeroFrame()
    {
        // After StopAsync, the last frame sent to the transport must be all zeros.
        var transport = new FakeDmxTransport();
        transport.OpenResults.Enqueue(DmxOpenResult.Success);
        var (renderer, _) = CreateRenderer();

        // Provide a non-null frame so the worker sends actual DMX data.
        var rig       = RigDefinition.CreateDefaultRig();
        var washId    = rig.Fixtures.First(f => f.Name == "WL").Id;
        var rigFrame  = new RigFrameBuilder()
            .AddWash(washId, new WashPayload { R = 1f }, dimmer: 1f)
            .Build();

        var worker = new DmxServiceWorker(transport, renderer, () => rigFrame);

        await worker.StartAsync();
        await WaitForState(worker, DmxServiceState.Connected);

        // Let it send a few frames.
        await Task.Delay(100);

        await worker.StopAsync();

        var lastFrame = transport.LastSentFrame;
        lastFrame.Should().NotBeNull("at least one frame must have been sent");
        lastFrame!.Should().AllBeEquivalentTo((byte)0, "shutdown safety frame must be all zeros");
    }

    // -------------------------------------------------------------------------
    // StartAsync_Idempotent
    // -------------------------------------------------------------------------

    [Fact]
    public async Task StartAsync_Idempotent()
    {
        // Calling StartAsync twice must not create two loops or cause errors.
        var transport = new FakeDmxTransport();
        var (renderer, _) = CreateRenderer();
        var worker    = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();
        await worker.StartAsync(); // second call is a no-op

        try
        {
            await WaitForState(worker, DmxServiceState.Preview);
            // Normal operation — state is Preview (DeviceNotFound from empty queue).
            worker.State.Should().Be(DmxServiceState.Preview);
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // CatastrophicWorkerException_StateIsStopped
    // -------------------------------------------------------------------------

    [Fact]
    public async Task CatastrophicWorkerException_StateIsStopped()
    {
        // A renderer that throws catastrophically on every render call should cause
        // the outer catch to fire; the worker should end in Stopped state.
        // We simulate this by having a renderer whose rig and null frames don't cause issues
        // but by using a throwing transport to provoke the outer exception path.
        //
        // Alternative: pass a getLatestRigFrame delegate that throws.
        var transport = new FakeDmxTransport();
        var (renderer, _) = CreateRenderer();

        int callCount = 0;
        RigFrame? GetFrame()
        {
            callCount++;
            if (callCount > 3) throw new InvalidOperationException("catastrophic test fault");
            return null;
        }

        string? errorMessage = null;
        var worker = new DmxServiceWorker(transport, renderer, GetFrame, error: msg => errorMessage = msg);

        await worker.StartAsync();

        // Wait for the worker to crash and reach Stopped.
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < deadline && worker.State != DmxServiceState.Stopped)
            await Task.Delay(20);

        worker.State.Should().Be(DmxServiceState.Stopped, "catastrophic exception must result in Stopped state");
        errorMessage.Should().NotBeNull("error callback must have been invoked");
    }
}
