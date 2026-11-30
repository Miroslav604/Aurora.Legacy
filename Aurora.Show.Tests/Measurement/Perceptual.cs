namespace Aurora.Show.Tests.Measurement;

/// <summary>
/// The colour and brightness maths behind the P0 proxies. Pure functions, no Show types beyond <see cref="RgbColor"/>.
/// <b>Provisional and uncalibrated:</b> inputs are Aurora's commanded 0–1 colours treated as sRGB-encoded, which is not what the
/// rig's RGBWA/Lime emitters, the room or an observer do. These numbers rank and compare compositions; they do not predict perception.
/// </summary>
internal static class Perceptual
{
    internal static float SrgbToLinear(float c) =>
        c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);

    /// <summary>Rec. 709 relative luminance of a linear-light colour.</summary>
    internal static float Luma(float r, float g, float b) => 0.2126f * r + 0.7152f * g + 0.0722f * b;

    /// <summary>OKLab of a linear-light colour (Ottosson). White is L = 1, a = b = 0.</summary>
    internal static (float L, float A, float B) OkLab(float r, float g, float b)
    {
        float l = MathF.Cbrt(0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * b);
        float m = MathF.Cbrt(0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * b);
        float s = MathF.Cbrt(0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * b);
        return (0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s,
                1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s,
                0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s);
    }

    internal static float DeltaE(float l1, float a1, float b1, float l2, float a2, float b2)
    {
        float dl = l1 - l2, da = a1 - a2, db = b1 - b2;
        return MathF.Sqrt(dl * dl + da * da + db * db);
    }

    /// <summary>CIE lightness L* (0–100) from relative luminance Y (0–1).</summary>
    internal static float LStar(float y) =>
        y <= 0.008856f ? 903.3f * Math.Max(0f, y) : 116f * MathF.Cbrt(y) - 16f;

    /// <summary>Hue angle in degrees [0,360) of an OKLab a/b pair.</summary>
    internal static float HueDegrees(float a, float b)
    {
        float h = MathF.Atan2(b, a) * 180f / MathF.PI;
        return h < 0f ? h + 360f : h;
    }

    /// <summary>Shortest angular distance between two hue angles, [0,180].</summary>
    internal static float HueDistance(float h1, float h2)
    {
        float d = MathF.Abs(h1 - h2) % 360f;
        return d > 180f ? 360f - d : d;
    }

    /// <summary>Signed shortest rotation from <paramref name="from"/> to <paramref name="to"/>, (−180,180].</summary>
    internal static float HueDelta(float from, float to)
    {
        float d = (to - from) % 360f;
        if (d > 180f) d -= 360f;
        if (d <= -180f) d += 360f;
        return d;
    }
}
