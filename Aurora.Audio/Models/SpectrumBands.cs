using System.Runtime.CompilerServices;

namespace Aurora.Audio;

/// <summary>
/// 64-element inline array of log-spaced spectrum band energies, covering 20 Hz – 20 kHz.
/// Each element is normalised to [0, 1]. Accessed by index: band 0 = lowest frequency, band 63 = highest.
/// Band boundaries are computed logarithmically so each band spans an equal perceptual width.
/// </summary>
[InlineArray(64)]
public struct SpectrumBands
{
    private float _element0;
}
