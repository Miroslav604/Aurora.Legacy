namespace Aurora.Audio;

/// <summary>
/// Entry point for the Aurora audio analysis pipeline.
/// </summary>
/// <remarks>
/// Call <see cref="StartAsync"/> to begin WASAPI loopback capture on the system default output device.
/// Poll <see cref="Latest"/> for the most recent analysis result, or subscribe to <see cref="Events"/>
/// for beat and energy notifications.
/// </remarks>
public interface IAudioService
{
    /// <summary>Most recent analysis snapshot, or <c>null</c> before the first hop is processed.</summary>
    AudioSnapshot? Latest { get; }

    /// <summary>Operator-facing health summary: connection state, device name, dropped counts.</summary>
    AudioStatus Status { get; }

    /// <summary>Subscribe to typed audio events (beats, BPM changes, percussion hits, etc.).</summary>
    IAudioEventBus Events { get; }

    /// <summary>Whether the stream is delivering usable audio; distinguishes genuine silence from missing audio and capture failure.</summary>
    AudioAvailability Availability { get; }
    /// <summary>The sequenced, timestamped event journal: independent cursors, non-destructive reads, explicit staleness and overrun accounting.</summary>
    IAudioEventStream EventStream { get; }
    /// <summary>The beat timeline: one coherent tempo/phase model with position and crossing queries.</summary>
    IAudioTimeline Timeline { get; }
    /// <summary>The monotonic clock musical times are expressed in.</summary>
    AudioTime Now { get; }
    /// <summary>Start WASAPI loopback capture on the system default output device.</summary>
    Task StartAsync();

    /// <summary>Stop capture and release resources.</summary>
    Task StopAsync();
}
