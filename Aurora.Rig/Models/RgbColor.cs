namespace Aurora.Rig;

/// <summary>
/// Normalised RGB triple. All channels are <see cref="float"/> in [0, 1].
/// This is the canonical color representation crossing the Show → Rig boundary inside
/// <see cref="FixtureIntent"/>. Windows.UI.Color is never used in Aurora.Rig contracts.
/// </summary>
public readonly record struct RgbColor(float R, float G, float B)
{
    public static RgbColor Black => new(0f, 0f, 0f);
    public static RgbColor White => new(1f, 1f, 1f);

    /// <summary>
    /// Saturation at or below which a colour is treated as having no hue. Black qualifies too —
    /// <see cref="ToHsv"/> reports saturation 0 for it.
    /// </summary>
    private const float AchromaticSaturation = 0.01f;

    /// <summary>Divides by 255 and clamps to [0, 1].</summary>
    public static RgbColor FromBytes(byte r, byte g, byte b) =>
        new(Math.Clamp(r / 255f, 0f, 1f),
            Math.Clamp(g / 255f, 0f, 1f),
            Math.Clamp(b / 255f, 0f, 1f));

    /// <summary>Linear interpolation in RGB space; t clamped to [0, 1].</summary>
    public static RgbColor Lerp(RgbColor a, RgbColor b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return new(a.R + (b.R - a.R) * t,
                   a.G + (b.G - a.G) * t,
                   a.B + (b.B - a.B) * t);
    }

    /// <summary>
    /// Interpolation through HSV space with shortest-path hue. Preserves saturation
    /// and value throughout the blend, avoiding the desaturated midpoints of RGB lerp.
    /// t clamped to [0, 1].
    /// </summary>
    /// <remarks>
    /// White, grey and black have no hue: <see cref="ToHsv"/> reports 0° for them because it has to
    /// report something, and 0° is red. Interpolating from that fabricated angle sends a blend the
    /// long way round the wheel through hues neither endpoint contains — a white-to-blue fade
    /// arrives via pink and magenta. An achromatic endpoint therefore borrows the other end's hue
    /// and travels no angular distance at all, which is what "fading white into blue" means.
    /// If both ends are achromatic there is no hue anywhere and the value is unused.
    /// </remarks>
    public static RgbColor LerpHsv(RgbColor a, RgbColor b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        var (ha, sa, va) = ToHsv(a);
        var (hb, sb, vb) = ToHsv(b);

        if (sa <= AchromaticSaturation) ha = hb;
        if (sb <= AchromaticSaturation) hb = ha;

        float h = LerpHue(ha, hb, t);
        float s = sa + (sb - sa) * t;
        float v = va + (vb - va) * t;

        return FromHsv(h, s, v);
    }

    /// <summary>
    /// Interpolates two hue angles the short way around the wheel. Inputs are degrees in
    /// [0, 360); the result is normalised back into that range. t clamped to [0, 1].
    /// </summary>
    /// <remarks>
    /// Hue is an angle, so plain linear interpolation is wrong whenever a blend crosses 0°:
    /// 350° to 10° is a 20° step, but subtracting gives -340° and walks the value backwards
    /// through the entire wheel, passing through every hue it was supposed to avoid. Anything
    /// blending hue angles in Aurora goes through here so that crossing is handled once.
    /// </remarks>
    public static float LerpHue(float a, float b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);

        float delta = b - a;
        if (delta > 180f)  delta -= 360f;
        if (delta < -180f) delta += 360f;

        return (a + delta * t + 360f) % 360f;
    }

    // Converts [0,1] RGB to HSV. H is in [0, 360), S and V in [0, 1].
    public static (float H, float S, float V) ToHsv(RgbColor c)
    {
        float max = MathF.Max(c.R, MathF.Max(c.G, c.B));
        float min = MathF.Min(c.R, MathF.Min(c.G, c.B));
        float d   = max - min;

        float h = 0f;
        if (d > 0f)
        {
            if (max == c.R)      h = 60f * (((c.G - c.B) / d + 6f) % 6f);
            else if (max == c.G) h = 60f * (((c.B - c.R) / d) + 2f);
            else                 h = 60f * (((c.R - c.G) / d) + 4f);
        }

        float s = max > 0f ? d / max : 0f;
        return (h, s, max);
    }

    // Converts HSV (H in [0,360), S and V in [0,1]) to RGB.
    public static RgbColor FromHsv(float h, float s, float v)
    {
        if (s <= 0f) return new(v, v, v);
        float sector = h / 60f;
        int   i      = (int)sector % 6;
        float f      = sector - MathF.Floor(sector);
        float p      = v * (1f - s);
        float q      = v * (1f - s * f);
        float t2     = v * (1f - s * (1f - f));
        return i switch
        {
            0 => new(v,  t2, p),
            1 => new(q,  v,  p),
            2 => new(p,  v,  t2),
            3 => new(p,  q,  v),
            4 => new(t2, p,  v),
            _ => new(v,  p,  q),
        };
    }

    /// <summary>Multiplies R/G/B by <paramref name="intensity"/> and clamps result to [0, 1].</summary>
    public RgbColor Scale(float intensity) =>
        new(Math.Clamp(R * intensity, 0f, 1f),
            Math.Clamp(G * intensity, 0f, 1f),
            Math.Clamp(B * intensity, 0f, 1f));

    /// <summary>Clamps each channel to [0, 1].</summary>
    public RgbColor Clamp() =>
        new(Math.Clamp(R, 0f, 1f),
            Math.Clamp(G, 0f, 1f),
            Math.Clamp(B, 0f, 1f));
}
