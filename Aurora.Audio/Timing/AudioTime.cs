using System.Diagnostics;

namespace Aurora.Audio;

/// <summary>
/// A point on the process-wide monotonic timeline: <see cref="Stopwatch"/> ticks (QPC), immune to wall-clock
/// adjustments. This is the one time representation shared by Audio, and by Show and DMX when they synchronise to
/// it. It is a <i>position on a timeline</i>, not a duration: subtract two of them with <see cref="SecondsSince"/>.
/// </summary>
/// <remarks>
/// Times published by Aurora.Audio for musical events and beats are positions on the <b>device presentation
/// timeline</b> of the audio stream (see <c>Specs.Reference/Audio/09-Stage1-Foundation.md</c>): a sound is expected to be
/// rendered by the endpoint at its <see cref="AudioTime"/>. That timeline runs a fixed small lead ahead of the
/// moment the data reaches the application (≈20 ms measured on the reference machine), so an event's time may be
/// slightly in the future of <see cref="Now"/> when it is first published. No compensation is applied.
/// </remarks>
public readonly record struct AudioTime(long Ticks) : IComparable<AudioTime>
{
    public static long TicksPerSecond => Stopwatch.Frequency;

    /// <summary>The current monotonic time.</summary>
    public static AudioTime Now => new(Stopwatch.GetTimestamp());

    public double Seconds => (double)Ticks / TicksPerSecond;

    public static AudioTime FromSeconds(double seconds) => new((long)Math.Round(seconds * TicksPerSecond));

    /// <summary>Seconds from <paramref name="earlier"/> to this time (negative if this time is earlier).</summary>
    public double SecondsSince(AudioTime earlier) => (double)(Ticks - earlier.Ticks) / TicksPerSecond;

    public AudioTime AddSeconds(double seconds) => new(Ticks + (long)Math.Round(seconds * TicksPerSecond));

    public int CompareTo(AudioTime other) => Ticks.CompareTo(other.Ticks);

    public static bool operator <(AudioTime a, AudioTime b) => a.Ticks < b.Ticks;
    public static bool operator >(AudioTime a, AudioTime b) => a.Ticks > b.Ticks;
    public static bool operator <=(AudioTime a, AudioTime b) => a.Ticks <= b.Ticks;
    public static bool operator >=(AudioTime a, AudioTime b) => a.Ticks >= b.Ticks;

    public override string ToString() => $"{Seconds:0.000000}s";
}

/// <summary>A source of <see cref="AudioTime"/>. Injectable so that tests and replay run on virtual time.</summary>
public interface IMonotonicClock
{
    AudioTime Now { get; }
}

/// <summary>The real clock: <see cref="Stopwatch.GetTimestamp"/>.</summary>
public sealed class SystemMonotonicClock : IMonotonicClock
{
    public static SystemMonotonicClock Instance { get; } = new();
    public AudioTime Now => AudioTime.Now;
}
