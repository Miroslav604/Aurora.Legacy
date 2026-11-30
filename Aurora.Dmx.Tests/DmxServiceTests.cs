namespace Aurora.Dmx.Tests;

/// <summary>
/// Unit tests for <see cref="DmxService"/>: state forwarding, start/stop delegation,
/// and DisposeAsync lifecycle including idempotency.
/// </summary>
public sealed class DmxServiceTests
{
    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    /// <summary>Polls until worker reaches the target state or timeout elapses.</summary>
    private static async Task WaitForState(IDmxService service, DmxServiceState target, int maxMs = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(maxMs);
        while (DateTime.UtcNow < deadline && service.State != target)
            await Task.Delay(20);
        service.State.Should().Be(target, $"expected service state {target} within {maxMs}ms");
    }

    /// <summary>Creates a DmxService backed by a FakeDmxTransport and simple wash rig renderer.</summary>
    private static (DmxService service, FakeDmxTransport transport, DmxServiceWorker worker) CreateService(
        bool autoConnect = false)
    {
        var transport = new FakeDmxTransport();
        if (autoConnect)
            transport.OpenResults.Enqueue(DmxOpenResult.Success);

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
        var worker   = new DmxServiceWorker(transport, renderer, () => null);
        var service  = new DmxService(worker);
        return (service, transport, worker);
    }

    // -------------------------------------------------------------------------
    // State_ForwardsWorkerState
    // -------------------------------------------------------------------------

    [Fact]
    public async Task State_ForwardsWorkerState()
    {
        // DmxService.State must mirror the worker's state.
        var (service, _, worker) = CreateService();

        service.State.Should().Be(DmxServiceState.Stopped, "initial state is Stopped");

        await service.StartAsync();

        try
        {
            // After starting, both service and worker must report the same state.
            service.State.Should().Be(worker.State, "DmxService.State must forward worker.State");
        }
        finally
        {
            await service.StopAsync();
            service.State.Should().Be(DmxServiceState.Stopped, "after StopAsync, state is Stopped");
        }
    }

    // -------------------------------------------------------------------------
    // StartAsync_ForwardsToWorker
    // -------------------------------------------------------------------------

    [Fact]
    public async Task StartAsync_ForwardsToWorker()
    {
        // StartAsync on DmxService → worker transitions away from Stopped.
        var (service, _, _) = CreateService();

        await service.StartAsync();

        try
        {
            service.State.Should().NotBe(DmxServiceState.Stopped, "StartAsync must advance the worker beyond Stopped");
        }
        finally
        {
            await service.StopAsync();
        }
    }

    // -------------------------------------------------------------------------
    // StopAsync_ForwardsToWorker
    // -------------------------------------------------------------------------

    [Fact]
    public async Task StopAsync_ForwardsToWorker()
    {
        // StopAsync on DmxService → worker reaches Stopped.
        var (service, _, _) = CreateService();

        await service.StartAsync();
        await WaitForState(service, DmxServiceState.Preview);
        await service.StopAsync();

        service.State.Should().Be(DmxServiceState.Stopped, "StopAsync must result in Stopped state");
    }

    // -------------------------------------------------------------------------
    // DisposeAsync_WhenRunning_CallsStopAsync
    // -------------------------------------------------------------------------

    [Fact]
    public async Task DisposeAsync_WhenRunning_CallsStopAsync()
    {
        // await using → DisposeAsync calls StopAsync → state is Stopped after disposal.
        var (service, _, _) = CreateService();

        await service.StartAsync();
        await WaitForState(service, DmxServiceState.Preview);

        await service.DisposeAsync();

        service.State.Should().Be(DmxServiceState.Stopped, "DisposeAsync must stop the worker");
    }

    // -------------------------------------------------------------------------
    // DisposeAsync_IsIdempotent
    // -------------------------------------------------------------------------

    [Fact]
    public async Task DisposeAsync_IsIdempotent()
    {
        // Disposing twice must not throw.
        var (service, _, _) = CreateService();

        await service.StartAsync();
        await WaitForState(service, DmxServiceState.Preview);
        await service.DisposeAsync();

        var act = async () => await service.DisposeAsync();
        await act.Should().NotThrowAsync("DisposeAsync must be idempotent");

        service.State.Should().Be(DmxServiceState.Stopped, "state remains Stopped after second dispose");
    }
}
