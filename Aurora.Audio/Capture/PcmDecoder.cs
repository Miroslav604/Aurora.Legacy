using NAudio.Wave;

namespace Aurora.Audio;

/// <summary>
/// Converts interleaved capture bytes to a mono float stream (the mean of the channels). Handles the formats a
/// Windows shared-mode mix can take: 32/64-bit IEEE float and 16/24/32-bit PCM, including their
/// <c>WaveFormatExtensible</c> forms. Behaviour for the two formats the previous code handled (float32, PCM16) is identical.
/// </summary>
internal static class PcmDecoder
{
    /// <summary>The format reduced to a plain encoding (float or PCM) a decoder can switch on; throws for compressed formats.</summary>
    public static WaveFormat Normalise(WaveFormat fmt)
    {
        if (fmt is WaveFormatExtensible ext) fmt = ext.ToStandardWaveFormat();
        if (fmt.Encoding is WaveFormatEncoding.IeeeFloat && fmt.BitsPerSample is 32 or 64) return fmt;
        if (fmt.Encoding is WaveFormatEncoding.Pcm && fmt.BitsPerSample is 16 or 24 or 32) return fmt;
        throw new NotSupportedException($"Unsupported capture format: {fmt.Encoding} {fmt.BitsPerSample}-bit.");
    }

    public static bool IsSupported(WaveFormat fmt)
    {
        try { Normalise(fmt); return true; } catch { return false; }
    }

    /// <summary>Decodes <paramref name="frames"/> frames into <paramref name="mono"/> (which must hold at least that many).</summary>
    public static void ToMono(ReadOnlySpan<byte> data, int frames, WaveFormat fmt, Span<float> mono)
    {
        int ch = fmt.Channels, bytes = fmt.BitsPerSample / 8;
        bool isFloat = fmt.Encoding == WaveFormatEncoding.IeeeFloat;
        for (int i = 0; i < frames; i++)
        {
            float sum = 0f;
            int o = i * ch * bytes;
            for (int c = 0; c < ch; c++, o += bytes)
            {
                if (isFloat) sum += bytes == 4 ? BitConverter.ToSingle(data.Slice(o, 4)) : (float)BitConverter.ToDouble(data.Slice(o, 8));
                else sum += bytes switch
                {
                    2 => BitConverter.ToInt16(data.Slice(o, 2)) / 32768f,
                    3 => (((data[o + 2] << 24) | (data[o + 1] << 16) | (data[o] << 8)) >> 8) / 8388608f,
                    _ => BitConverter.ToInt32(data.Slice(o, 4)) / 2147483648f,
                };
            }
            mono[i] = sum / ch;
        }
    }
}
