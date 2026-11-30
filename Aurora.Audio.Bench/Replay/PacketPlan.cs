namespace Aurora.Audio.Bench.Replay;

/// <summary>Wire format of the simulated capture packets (what <c>WasapiLoopbackCapture</c> would hand over).</summary>
public sealed record CaptureFormat(int SampleRate, int Channels = 2, bool Float32 = true)
{
    public static CaptureFormat Default(int sampleRate) => new(sampleRate, 2, true);
}

/// <summary>A stretch of the source during which the device delivers nothing; the source samples in it are lost.</summary>
public sealed record Interruption(double StartSeconds, double DurationSeconds);

/// <summary>
/// How the source is cut into capture callbacks and when each callback arrives. Arrival time of a packet is
/// <c>end of its last sample + LatencyMs + jitter</c>, with jitter only ever delaying (a callback cannot arrive
/// before its data exists) and arrival order preserved.
/// </summary>
public sealed record PacketPlan(
    string Name,
    int FramesPerPacket,
    double LatencyMs = 0,
    double JitterSigmaMs = 0,
    IReadOnlyList<Interruption>? Interruptions = null,
    ulong Seed = 1,
    double StampLeadMs = 20,
    double DriftPpm = 0,
    double StampJitterMicros = 0)
{
    /// <summary>One hop (512 samples) per callback, arriving the instant its last sample exists. Algorithm-only baseline.</summary>
    public static PacketPlan Ideal { get; } = new("ideal-512", 512);

    /// <summary>10 ms event-driven packets (480 frames @ 48 kHz) — the shared-mode engine period.</summary>
    public static PacketPlan Wasapi10ms { get; } = new("event-10ms", 480);

    /// <summary>
    /// What production gets today, measured on this machine (WasapiProbe): NAudio WasapiLoopbackCapture() delivered a callback
    /// every 62 ms (p95 65, max 70) carrying 2880 frames at 48 kHz (min 2400, max 3360) — about 5.6 hops per callback.
    /// </summary>
    public static PacketPlan NaudioDefault { get; } = new("naudio-default-60ms", 2880, JitterSigmaMs: 3);

    public static PacketPlan Polled100ms { get; } = new("polled-100ms", 4800, JitterSigmaMs: 4);

    /// <summary>10 ms packets with scheduler jitter (σ = 3 ms) — a busy machine.</summary>
    public static PacketPlan Jittery { get; } = new("event-10ms-jitter", 480, JitterSigmaMs: 3);

    /// <summary>Stage 1 replay only: the device stamps packets this far ahead of the moment their data exists (measured ≈20 ms on the reference machine), and its clock is off from the monotonic one by <paramref name="ppm"/>.</summary>
    public PacketPlan WithDevice(double stampLeadMs, double ppm = 0) => this with { StampLeadMs = stampLeadMs, DriftPpm = ppm, Name = Name + (ppm != 0 ? $"+{ppm:0}ppm" : "") };

    /// <summary>Stage 1 replay: Gaussian noise on each packet's device timestamp (real hardware: ≈50–80 µs p95 measured).</summary>
    public PacketPlan WithStampJitter(double micros) => this with { StampJitterMicros = micros };

    public PacketPlan WithInterruptions(params Interruption[] gaps) => this with { Name = Name + "+gap", Interruptions = gaps };
}
