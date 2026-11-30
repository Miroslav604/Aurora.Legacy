namespace Aurora.Audio;

/// <summary>Per-frame status flags set by the pipeline before the snapshot is published.</summary>
[Flags]
public enum FrameFlags
{
    None    = 0,

    /// <summary>Overall RMS energy is below the silence threshold (0.015 linear).</summary>
    Silence = 1,

    /// <summary>At least one sample in the hop exceeded ±1.0 (digital full scale).</summary>
    Clipped = 2,

    /// <summary>
    /// The pipeline has processed fewer than 16 frames since the last <c>StartAsync</c>.
    /// Detectors may not yet have meaningful state; downstream consumers should treat
    /// rhythm and energy values as unreliable during warmup.
    /// </summary>
    Warmup  = 4,

    /// <summary>The hop contains samples Audio fabricated (zeros) to bridge missing packets. Not musical evidence.</summary>
    Synthetic = 8,

    /// <summary>The device flagged the packets of this hop as silence.</summary>
    DeviceSilent = 16,
}
