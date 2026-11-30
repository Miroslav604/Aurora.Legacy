using Aurora.Audio;
using Microsoft.UI.Dispatching;

namespace Aurora.UI.Services;

/// <summary>
/// Throttled polling adapter over <see cref="IAudioService"/> for display-only consumers.
/// Polls at ~15 Hz via a DispatcherQueueTimer. Marks the snapshot stale if it has not
/// been updated within 500 ms.
/// </summary>
internal sealed class AudioUiSampler
{
    private const double PollHz           = 15.0;
    private const double StaleThresholdMs = 500.0;

    private readonly IAudioService _audio;
    private DispatcherQueueTimer?  _timer;
    private volatile bool          _stopped;

    private AudioSnapshot? _latest;

    internal AudioUiSampler(IAudioService audio)
    {
        ArgumentNullException.ThrowIfNull(audio);
        _audio = audio;
    }

    /// <summary>
    /// Most recent snapshot, or null when none has been received or the snapshot is stale.
    /// </summary>
    internal AudioSnapshot? Latest => _latest;

    /// <summary>
    /// Starts the polling timer on the caller's DispatcherQueue (must be the UI thread).
    /// </summary>
    internal void Start(DispatcherQueue queue)
    {
        _timer = queue.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1.0 / PollHz);
        _timer.IsRepeating = true;
        _timer.Tick += (_, _) => Poll();
        _timer.Start();
    }

    internal void Stop()
    {
        _stopped = true;
        _timer?.Stop();
        _latest  = null;
    }

    private void Poll()
    {
        if (_stopped) return;
        var snap = _audio.Latest;
        if (snap is null)
        {
            _latest = null;
            return;
        }
        var age = (DateTimeOffset.UtcNow - snap.CapturedAt).TotalMilliseconds;
        _latest = age > StaleThresholdMs ? null : snap;
    }
}
