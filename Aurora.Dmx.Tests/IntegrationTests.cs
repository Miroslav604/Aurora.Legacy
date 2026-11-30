namespace Aurora.Dmx.Tests;

/// <summary>
/// End-to-end integration tests exercising the full Aurora.Dmx stack:
/// DmxServiceWorker + DmxRenderer + real mappers + FakeDmxTransport.
/// Tests validate that bytes produced in the transport match expectations for given RigFrames.
/// </summary>
public sealed class IntegrationTests
{
    // -------------------------------------------------------------------------
    // Stack factory helpers
    // -------------------------------------------------------------------------

    /// <summary>Float-to-byte matching the mapper formula.</summary>
    private static byte F(float v) => (byte)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);

    private static DmxMapperLibrary AllMappers() =>
        new([new WashDmxMapper(), new SpotDmxMapper(), new SpiderDmxMapper(), new LaserDmxMapper()]);

    /// <summary>Creates a rig with a single wash fixture at address 1.</summary>
    private static (RigDefinition rig, Guid washId) SingleWashRig()
    {
        var washId = Guid.NewGuid();
        var rig = new RigDefinition
        {
            Id       = "IntegrationRig",
            Name     = "Integration Test Rig",
            Fixtures = [new FixtureInstance { Id = washId, Name = "WL", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 1 }],
            Groups   = [],
        };
        return (rig, washId);
    }

    /// <summary>Polls until service reaches the target state.</summary>
    private static async Task WaitForState(DmxServiceWorker worker, DmxServiceState target, int maxMs = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(maxMs);
        while (DateTime.UtcNow < deadline && worker.State != target)
            await Task.Delay(20);
        worker.State.Should().Be(target, $"expected state {target} within {maxMs}ms");
    }

    // -------------------------------------------------------------------------
    // WashFixture_CorrectBytesReachTransport
    // -------------------------------------------------------------------------

    [Fact]
    public async Task WashFixture_CorrectBytesReachTransport()
    {
        // Wash fixture at address 1 with full red → correct bytes in transport.
        var (rig, washId) = SingleWashRig();
        var transport  = new FakeDmxTransport();
        transport.OpenResults.Enqueue(DmxOpenResult.Success);

        var payload  = new WashPayload { R = 1f };
        var rigFrame = new RigFrameBuilder()
            .AddWash(washId, payload, dimmer: 1f)
            .Build();

        RigFrame? GetFrame() => rigFrame;

        var renderer = new DmxRenderer(rig, AllMappers());
        var worker   = new DmxServiceWorker(transport, renderer, GetFrame);

        await worker.StartAsync();
        await WaitForState(worker, DmxServiceState.Connected);

        // Wait for at least one frame to be sent.
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < deadline && transport.SendCallCount == 0)
            await Task.Delay(20);

        await worker.StopAsync();

        // Find the first non-zero frame (i.e., not the shutdown all-zero frame).
        var frames = transport.SentFrames;
        frames.Should().NotBeEmpty("at least one frame should have been sent");

        // The last frame is the shutdown all-zero frame; look for any earlier non-zero frame.
        var dataFrame = frames.FirstOrDefault(f => f.Any(b => b != 0));
        dataFrame.Should().NotBeNull("at least one data frame with wash bytes should have been sent");

        // Address 1 (index 0) = dimmer = 255
        dataFrame![0].Should().Be(255, "CH1 = master dimmer = 255 at full dimmer");
        // Address 2 (index 1) = R = 255
        dataFrame[1].Should().Be(255, "CH2 = R = 255 for full red");
        // Address 3 (index 2) = G = 0
        dataFrame[2].Should().Be(0, "CH3 = G = 0");
    }

    // -------------------------------------------------------------------------
    // NullFrame_TransportReceivesAllZeros
    // -------------------------------------------------------------------------

    [Fact]
    public async Task NullFrame_TransportReceivesAllZeros()
    {
        // Null frame → renderer produces all-zero universe → transport receives 512 zeros.
        var (rig, _) = SingleWashRig();
        var transport = new FakeDmxTransport();
        transport.OpenResults.Enqueue(DmxOpenResult.Success);

        var renderer = new DmxRenderer(rig, AllMappers());
        var worker   = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();
        await WaitForState(worker, DmxServiceState.Connected);

        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < deadline && transport.SendCallCount == 0)
            await Task.Delay(20);

        await worker.StopAsync();

        // All sent frames should be all-zero (null frame → black universe).
        var frames = transport.SentFrames;
        frames.Should().NotBeEmpty();
        foreach (var frame in frames)
            frame.Should().AllBeEquivalentTo((byte)0, "null RigFrame must produce all-zero DMX output");
    }

    // -------------------------------------------------------------------------
    // ShutdownAllZeros_BeforeDispose
    // -------------------------------------------------------------------------

    [Fact]
    public async Task ShutdownAllZeros_BeforeDispose()
    {
        // Stop → last sent frame must be all zeros (shutdown safety frame).
        var (rig, washId) = SingleWashRig();
        var transport  = new FakeDmxTransport();
        transport.OpenResults.Enqueue(DmxOpenResult.Success);

        var payload  = new WashPayload { R = 1f, G = 0.5f };
        var rigFrame = new RigFrameBuilder().AddWash(washId, payload, dimmer: 1f).Build();

        var renderer = new DmxRenderer(rig, AllMappers());
        var worker   = new DmxServiceWorker(transport, renderer, () => rigFrame);

        await worker.StartAsync();
        await WaitForState(worker, DmxServiceState.Connected);

        // Let it send some data frames.
        await Task.Delay(100);

        await worker.StopAsync();

        var lastFrame = transport.LastSentFrame;
        lastFrame.Should().NotBeNull("at least one frame must have been sent");
        lastFrame!.Should().AllBeEquivalentTo((byte)0, "last sent frame after StopAsync must be all zeros");
    }

    // -------------------------------------------------------------------------
    // NeverConnected_StateIsPreview_NotFaulted
    // -------------------------------------------------------------------------

    [Fact]
    public async Task NeverConnected_StateIsPreview_NotFaulted()
    {
        // DeviceNotFound → state stays Preview, never becomes Faulted.
        var (rig, _) = SingleWashRig();
        var transport = new FakeDmxTransport();
        // Leave queue empty → returns DeviceNotFound indefinitely.

        var renderer = new DmxRenderer(rig, AllMappers());
        var worker   = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();

        try
        {
            await WaitForState(worker, DmxServiceState.Preview);

            // Observe for some time that state never becomes Faulted.
            await Task.Delay(300);
            worker.State.Should().Be(DmxServiceState.Preview, "DeviceNotFound never transitions to Faulted");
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
        // Was connected, TrySend starts failing → state becomes Faulted.
        var (rig, _) = SingleWashRig();
        var transport = new FakeDmxTransport();
        transport.OpenResults.Enqueue(DmxOpenResult.Success);

        var renderer = new DmxRenderer(rig, AllMappers());
        var worker   = new DmxServiceWorker(transport, renderer, () => null);

        await worker.StartAsync();
        await WaitForState(worker, DmxServiceState.Connected);

        transport.SendFails = true;
        await WaitForState(worker, DmxServiceState.Faulted, maxMs: 2000);

        await worker.StopAsync();
    }

    // -------------------------------------------------------------------------
    // AdjacentFixtures_NoChannelCorruption
    // -------------------------------------------------------------------------

    [Fact]
    public void AdjacentFixtures_NoChannelCorruption()
    {
        // Two adjacent wash fixtures (10 channels each, addr 1 and 11).
        // Rendering both with different colors must not cross-contaminate channels.
        var idA = Guid.NewGuid();
        var idB = Guid.NewGuid();

        var rig = new RigDefinition
        {
            Id       = "AdjacentRig",
            Name     = "Adjacent Test Rig",
            Fixtures =
            [
                new FixtureInstance { Id = idA, Name = "A", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 1 },
                new FixtureInstance { Id = idB, Name = "B", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 11 },
            ],
            Groups = [],
        };

        var renderer = new DmxRenderer(rig, AllMappers());
        var universe = new DmxUniverse();

        // Fixture A: pure red; Fixture B: pure green.
        var frame = new RigFrameBuilder()
            .AddWash(idA, new WashPayload { R = 1f, G = 0f }, dimmer: 1f)
            .AddWash(idB, new WashPayload { R = 0f, G = 1f }, dimmer: 1f)
            .Build();

        renderer.Render(universe, frame);

        // Fixture A at CH1–10: dimmer=255, R=255, G=0, rest=0, safety=0,0
        universe.GetChannel(1).Should().Be(255, "A: master dimmer");
        universe.GetChannel(2).Should().Be(255, "A: R=255");
        universe.GetChannel(3).Should().Be(0,   "A: G must be 0 (pure red)");

        // Fixture B at CH11–20: dimmer=255, R=0, G=255, rest=0, safety=0,0
        universe.GetChannel(11).Should().Be(255, "B: master dimmer");
        universe.GetChannel(12).Should().Be(0,   "B: R must be 0 (pure green)");
        universe.GetChannel(13).Should().Be(255, "B: G=255");

        // No channel from B should appear in A's range (CH1–10) and vice versa.
        // Specifically: CH3 (A's green) and CH12 (B's red) must both be 0.
        universe.GetChannel(3).Should().Be(0,  "A's green channel must not be contaminated by B");
        universe.GetChannel(12).Should().Be(0, "B's red channel must not be contaminated by A");
    }
}
