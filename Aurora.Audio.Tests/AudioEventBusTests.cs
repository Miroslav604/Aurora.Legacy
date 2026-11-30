using Aurora.Audio.Internal;

namespace Aurora.Audio.Tests;

public class AudioEventBusTests
{
    private static BeatEvent MakeBeat() =>
        new(DateTimeOffset.UtcNow, 128f, 0.9f, 0.5f, 1, false);

    [Fact]
    public async Task EventBus_Subscribe_ReceivesPublishedEvent()
    {
        using var bus = new AudioEventBus();
        BeatEvent? received = null;
        bus.Subscribe<BeatEvent>(e => received = e);
        var evt = MakeBeat();
        bus.Publish(evt);
        await Task.Delay(100);
        received.Should().NotBeNull();
        received!.Bpm.Should().Be(128f);
    }

    [Fact]
    public async Task EventBus_Unsubscribe_NoLongerReceivesEvents()
    {
        using var bus = new AudioEventBus();
        int count = 0;
        Action<BeatEvent> handler = _ => count++;
        bus.Subscribe(handler);
        bus.Unsubscribe(handler);
        bus.Publish(MakeBeat());
        await Task.Delay(100);
        count.Should().Be(0);
    }

    [Fact]
    public async Task EventBus_MultipleSubscribers_AllReceive()
    {
        using var bus = new AudioEventBus();
        int count = 0;
        bus.Subscribe<BeatEvent>(_ => count++);
        bus.Subscribe<BeatEvent>(_ => count++);
        bus.Publish(MakeBeat());
        await Task.Delay(100);
        count.Should().Be(2);
    }

    [Fact]
    public async Task EventBus_SlowSubscriber_DroppedEventCountIncrements()
    {
        using var bus = new AudioEventBus(channelCapacity: 4);
        bus.Subscribe<BeatEvent>(_ => Thread.Sleep(500)); // very slow; synchronous sleep in handler is intentional
        for (int i = 0; i < 20; i++)
            bus.Publish(MakeBeat());
        await Task.Delay(50);
        bus.DroppedEventCount.Should().BeGreaterThan(0);
    }

    [Fact]
    public void EventBus_PublishAfterDispose_DoesNotThrow()
    {
        var bus = new AudioEventBus();
        bus.Dispose();
        var act = () => bus.Publish(MakeBeat());
        act.Should().NotThrow();
    }

    [Fact]
    public async Task EventBus_HandlerException_DoesNotPropagateToPublisher()
    {
        using var bus = new AudioEventBus();
        int secondHandlerCount = 0;
        bus.Subscribe<BeatEvent>(_ => throw new InvalidOperationException("handler error"));
        bus.Subscribe<BeatEvent>(_ => secondHandlerCount++);
        bus.Publish(MakeBeat());
        await Task.Delay(200);
        secondHandlerCount.Should().Be(1);
    }
}
