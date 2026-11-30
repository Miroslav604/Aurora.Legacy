using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Aurora.Audio.Internal;

/// <summary>
/// Thread-safe event bus backed by a bounded <see cref="Channel{T}"/>.
/// </summary>
/// <remarks>
/// The audio capture thread calls <see cref="Publish{T}"/> synchronously; events are enqueued
/// and dispatched to subscribers on a single dedicated background task. This decoupling
/// ensures capture-thread jitter is not caused by slow subscribers.
///
/// Handler exceptions are caught and discarded — the bus must remain stable regardless of
/// subscriber behaviour.
/// </remarks>
internal sealed class AudioEventBus : IAudioEventBus, IDisposable
{
    private readonly ConcurrentDictionary<Type, List<Delegate>> _handlers = new();
    private readonly Channel<IAudioEvent> _channel;
    private readonly Task _dispatchTask;
    private long _droppedEventCount;
    private bool _disposed;

    public long DroppedEventCount => Volatile.Read(ref _droppedEventCount);

    /// <param name="channelCapacity">
    /// Maximum queued events before drops start. 256 is enough for ~3 seconds of events at
    /// typical publish rates (beat + energy + percussion ≈ 5–10 events/s).
    /// </param>
    public AudioEventBus(int channelCapacity = 256)
    {
        // Wait mode: TryWrite returns false when full (non-blocking), so we can count drops.
        // DropWrite silently discards but TryWrite still returns true, so drops can't be counted.
        // DropOldest silently discards older events without any return signal.
        // WriteAsync is never called here, so Wait's async-blocking behaviour never applies.
        _channel = Channel.CreateBounded<IAudioEvent>(new BoundedChannelOptions(channelCapacity)
        {
            FullMode     = BoundedChannelFullMode.Wait,
            SingleWriter = false,
            SingleReader = true,
        });
        _dispatchTask = Task.Run(DispatchLoopAsync);
    }

    public void Subscribe<T>(Action<T> handler) where T : IAudioEvent
    {
        var list = _handlers.GetOrAdd(typeof(T), _ => new List<Delegate>());
        lock (list) list.Add(handler);
    }

    public void Unsubscribe<T>(Action<T> handler) where T : IAudioEvent
    {
        if (_handlers.TryGetValue(typeof(T), out var list))
            lock (list) list.Remove(handler);
    }

    public void Publish<T>(T audioEvent) where T : IAudioEvent
    {
        if (_disposed) return;
        if (!_channel.Writer.TryWrite(audioEvent))
            Interlocked.Increment(ref _droppedEventCount);
    }

    private async Task DispatchLoopAsync()
    {
        await foreach (var evt in _channel.Reader.ReadAllAsync())
        {
            if (!_handlers.TryGetValue(evt.GetType(), out var list)) continue;
            // Snapshot the handler list under lock to avoid holding the lock during dispatch.
            Delegate[] snapshot;
            lock (list) snapshot = [.. list];
            foreach (var d in snapshot)
            {
                try { d.DynamicInvoke(evt); }
                catch { /* handler exceptions must not propagate to the dispatch loop */ }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _channel.Writer.TryComplete();
        _dispatchTask.Wait(TimeSpan.FromSeconds(2));
    }
}
