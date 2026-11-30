using Aurora.Audio.Internal;

namespace Aurora.Audio.Tests;

public class AudioSnapshotStoreTests
{
    [Fact]
    public void Store_InitialState_ReturnsNull()
    {
        var store = new AudioSnapshotStore();
        store.Latest.Should().BeNull();
    }

    [Fact]
    public void Store_AfterWrite_ReturnsSnapshot()
    {
        var store    = new AudioSnapshotStore();
        var snapshot = new AudioSnapshot { FrameId = 1 };
        store.Write(snapshot);
        store.Latest.Should().BeSameAs(snapshot);
    }

    [Fact]
    public void Store_SecondWrite_ReturnsLatest()
    {
        var store = new AudioSnapshotStore();
        var a = new AudioSnapshot { FrameId = 1 };
        var b = new AudioSnapshot { FrameId = 2 };
        store.Write(a);
        store.Write(b);
        store.Latest.Should().BeSameAs(b);
    }

    [Fact]
    public async Task Store_WriteFromOneThread_ReadFromAnother_NeverTears()
    {
        var store  = new AudioSnapshotStore();
        var cts    = new CancellationTokenSource();
        var errors = new System.Collections.Concurrent.ConcurrentBag<string>();
        long lastFrameId = -1;

        var writer = Task.Run(() =>
        {
            long id = 0;
            while (!cts.Token.IsCancellationRequested)
                store.Write(new AudioSnapshot { FrameId = id++ });
        });

        var reader = Task.Run(() =>
        {
            while (!cts.Token.IsCancellationRequested)
            {
                var snap = store.Latest;
                if (snap == null) continue;
                if (snap.FrameId < lastFrameId)
                    errors.Add($"FrameId went backwards: {snap.FrameId} < {lastFrameId}");
                lastFrameId = snap.FrameId;
            }
        });

        await Task.Delay(500);
        cts.Cancel();
        await Task.WhenAll(writer, reader).WaitAsync(TimeSpan.FromSeconds(2));

        errors.Should().BeEmpty();
    }
}
