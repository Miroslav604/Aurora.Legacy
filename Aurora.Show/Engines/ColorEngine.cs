namespace Aurora.Show;

/// <summary>
/// Generates a <see cref="ColorPalette"/> for each look, from one of two sources.
/// <b>Procedural</b> owns a seed hue and moves it once per look across the whole wheel — Drift advances it by a
/// Hue Step, Random jumps to an unpredictable hue at least a Hue Step away — then a harmony turns it into three
/// colours. <b>Curated</b> picks an exact palette from the catalog. Holds no clock: it moves exactly once per
/// <see cref="Generate"/> call, and when that happens is Transition's decision.
/// </summary>
internal sealed class ColorEngine
{
    private readonly Random _rng;
    private float _seedHue = -1f; // -1 = not yet initialised

    // Curated: the last palette picked, so it is not picked twice running.
    private string? _lastPaletteId;

    internal ColorEngine() : this(Random.Shared) { }

    // Seedable so tests can pin every draw; production uses Random.Shared.
    internal ColorEngine(Random rng) => _rng = rng;

    internal float SeedHue => _seedHue < 0f ? 0f : _seedHue;

    internal ColorPalette Generate(ColorProfile profile)
    {
        if (profile.Generation == PaletteGeneration.Curated)
            return GenerateCurated(profile);

        _seedHue = _seedHue < 0f
            ? _rng.NextSingle() * 360f
            : AdvanceSeed(_seedHue, profile, _rng);

        return BuildPalette(_seedHue, profile);
    }

    // -----------------------------------------------------------------------

    /// <summary>
    /// The one place a seed hue plus a profile becomes a palette. <see cref="Generate"/> and
    /// <see cref="Simulate"/> must agree exactly — Simulate's whole purpose is to show the operator
    /// the palettes Generate is about to produce — and they cannot agree if each builds its own.
    /// </summary>
    private static ColorPalette BuildPalette(float seedHue, ColorProfile profile)
    {
        var (hPrimary, hSecondary, hAccent) = DeriveHues(seedHue, profile.Harmony);

        float s = Math.Clamp(profile.Saturation, 0f, 1f);
        float v = Math.Clamp(profile.Brightness, 0f, 1f);

        // Monochrome has one hue for all three slots, so saturation is the only axis left to separate
        // them by; every other harmony already separates by hue and keeps sat/bri uniform.
        float sSecondary = profile.Harmony == ColorHarmony.Monochrome ? s * 0.6f : s;
        float sAccent    = profile.Harmony == ColorHarmony.Monochrome ? s * 0.3f : s;

        return new ColorPalette
        {
            Primary      = HsvToRgb(hPrimary,   s,          v),
            Secondary    = HsvToRgb(hSecondary, sSecondary, v),
            Accent       = HsvToRgb(hAccent,    sAccent,    v),
            PrimaryHue   = hPrimary,
            SecondaryHue = hSecondary,
            AccentHue    = hAccent,
        };
    }

    // -----------------------------------------------------------------------
    // Curated generation
    // -----------------------------------------------------------------------

    /// <summary>
    /// A catalog palette from the enabled set, used exactly. Whenever the set offers a choice the one used last
    /// time is left out, so the same palette never plays twice running; among the rest every palette is equally
    /// likely. A single enabled palette is simply that palette.
    /// </summary>
    private ColorPalette GenerateCurated(ColorProfile profile)
    {
        var palette = PickPalette(CuratedPalettes.Resolve(profile.Palettes));

        // Keeps SeedHue agreeing with the palette just produced, so a later switch to Procedural carries on from it.
        var result = BuildCurated(palette);
        _seedHue = result.PrimaryHue;
        return result;
    }

    private CuratedPalette PickPalette(IReadOnlyList<CuratedPalette> pool)
    {
        var candidates = pool.Count > 1 ? pool.Where(p => p.Id != _lastPaletteId).ToList() : pool.ToList();
        var chosen     = candidates[_rng.Next(candidates.Count)];
        _lastPaletteId = chosen.Id;
        return chosen;
    }

    /// <summary>A curated palette exactly as authored.</summary>
    internal static ColorPalette BuildCurated(CuratedPalette palette)
    {
        static (RgbColor Color, float Hue) Role(HsvColor c)
        {
            float hue = Wrap(c.Hue);
            return (HsvToRgb(hue, Math.Clamp(c.Saturation, 0f, 1f), c.Value), hue);
        }

        var (primary, hPrimary)     = Role(palette.Primary);
        var (secondary, hSecondary) = Role(palette.Secondary);
        var (accent, hAccent)       = Role(palette.Accent);

        return new ColorPalette
        {
            Primary = primary, Secondary = secondary, Accent = accent,
            PrimaryHue = hPrimary, SecondaryHue = hSecondary, AccentHue = hAccent,
        };
    }

    // -----------------------------------------------------------------------
    // Procedural hue progression — always across the whole wheel
    // -----------------------------------------------------------------------

    private static (float MinDeg, float MaxDeg) StepBand(HueStep step) => step switch
    {
        HueStep.Slow => (10f,  30f),
        HueStep.Fast => (90f, 180f),
        _            => (30f,  90f),  // Medium
    };

    private static float StepDegrees(HueStep step, Random rng)
    {
        var (minDeg, maxDeg) = StepBand(step);
        return minDeg + rng.NextSingle() * (maxDeg - minDeg);
    }

    private static float AdvanceSeed(float current, ColorProfile p, Random rng)
        => p.Progression == HueProgression.Random
            ? NextRandomHue(current, p.DriftSpeed, rng)
            : (current + StepDegrees(p.DriftSpeed, rng)) % 360f;

    /// <summary>
    /// A uniform draw over the wheel excluding an arc around the current hue, so consecutive looks are never the
    /// same colour or an imperceptible nudge apart. The excluded distance is the Hue Step's minimum (10° / 30° /
    /// 90°), capped at 150° so the draw always has room. One draw per call.
    /// </summary>
    private static float NextRandomHue(float current, HueStep step, Random rng)
    {
        float d = Math.Min(StepBand(step).MinDeg, 150f);
        return Wrap(current + d + rng.NextSingle() * (360f - 2f * d));
    }

    private static (float primary, float secondary, float accent) DeriveHues(float seed, ColorHarmony harmony)
        => harmony switch
        {
            ColorHarmony.Analogous          => (seed, Wrap(seed + 30f),  Wrap(seed - 30f)),
            ColorHarmony.Complementary      => (seed, Wrap(seed + 180f), Wrap(seed + 90f)),
            ColorHarmony.Triadic            => (seed, Wrap(seed + 120f), Wrap(seed + 240f)),
            ColorHarmony.SplitComplementary => (seed, Wrap(seed + 150f), Wrap(seed + 210f)),
            _                               => (seed, seed,              seed),   // Monochrome
        };

    private static float Wrap(float h) => ((h % 360f) + 360f) % 360f;

    /// <summary>
    /// Simulates N future palette generations from a given seed without mutating engine state.
    /// Used by UI to preview how the palette could evolve over the next several looks.
    /// </summary>
    /// <remarks>
    /// Random (and a curated pick) is inherently a sample, not a forecast.
    /// </remarks>
    internal static IReadOnlyList<ColorPalette> Simulate(
        float seedHue, ColorProfile profile, int count, Random? rng = null)
    {
        rng ??= Random.Shared;

        if (profile.Generation == PaletteGeneration.Curated) return SimulateCurated(profile, count, rng);

        var results = new ColorPalette[count];
        // Advance once before the first future look — seedHue was already used
        // to generate the current "Now" palette, so +1 must start from the next advance.
        float hue = seedHue;
        for (int i = 0; i < count; i++)
        {
            hue = AdvanceSeed(hue, profile, rng);
            results[i] = BuildPalette(hue, profile);
        }
        return results;
    }

    private static IReadOnlyList<ColorPalette> SimulateCurated(ColorProfile profile, int count, Random rng)
    {
        var pool = CuratedPalettes.Resolve(profile.Palettes);
        var results = new ColorPalette[count];
        string? last = null;

        for (int i = 0; i < count; i++)
        {
            var candidates = pool.Count > 1 ? pool.Where(p => p.Id != last).ToList() : pool.ToList();
            var chosen = candidates[rng.Next(candidates.Count)];
            last = chosen.Id;
            results[i] = BuildCurated(chosen);
        }
        return results;
    }

    // Exposed internal for unit tests.
    internal static RgbColor HsvToRgb(float h, float s, float v)
    {
        h = Wrap(h);
        s = Math.Clamp(s, 0f, 1f);
        v = Math.Clamp(v, 0f, 1f);

        if (s < 1e-6f) return new RgbColor(v, v, v);

        float sector = h / 60f;
        int   i      = (int)sector;
        float f      = sector - i;
        float p      = v * (1f - s);
        float q      = v * (1f - s * f);
        float t      = v * (1f - s * (1f - f));

        return i switch
        {
            0 => new RgbColor(v, t, p),
            1 => new RgbColor(q, v, p),
            2 => new RgbColor(p, v, t),
            3 => new RgbColor(p, q, v),
            4 => new RgbColor(t, p, v),
            _ => new RgbColor(v, p, q),
        };
    }
}
