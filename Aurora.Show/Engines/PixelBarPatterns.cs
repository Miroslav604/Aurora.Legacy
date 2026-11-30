namespace Aurora.Show;

/// <summary>
/// The Pixel Bar's eight zones as pure functions: a <see cref="PixelBarBase"/> sampled at the zone centres, a
/// per-zone heat from one parametric runner, and the single composition that lays one over the other. Like
/// <see cref="WashPatterns"/> it knows positions 0..7 and nothing else — no fixture, no clock, no palette
/// beyond what it is handed — so every piece is testable in isolation. The stateful runner that feeds it a
/// step lives in <see cref="PixelBarRunner"/>.
/// </summary>
internal static class PixelBarPatterns
{
    internal const int Zones = PixelBarPayload.PixelCount;

    // -----------------------------------------------------------------------
    // Base
    // -----------------------------------------------------------------------

    /// <summary>
    /// The base layer's eight colours. <paramref name="phase"/> is the drift position in [0,1); it only matters
    /// for a drifting gradient. <paramref name="stageColor"/> stands in for a null first anchor, so Stage's
    /// per-look colour keeps varying the base from look to look.
    /// </summary>
    internal static RgbColor[] BaseColors(PixelBarBase b, ColorPalette? palette, RgbColor stageColor, float phase)
    {
        var colors = new RgbColor[Zones];
        if (b.Source == PixelBarBaseSource.Off) return colors;

        float level = Math.Clamp(b.Level, 0f, 1f);
        var anchors = Anchors(b, palette, stageColor);

        if (b.Source == PixelBarBaseSource.Solid || anchors.Length < 2)
        {
            Array.Fill(colors, Dim(anchors[0], level));
            return colors;
        }

        float spread   = Math.Max(0f, b.SpreadZones);
        bool  drifting = b.DriftSeconds > 0f;
        float eff      = EffectivePhase(phase, b.DriftDirection);
        int   k        = anchors.Length;

        for (int z = 0; z < Zones; z++)
        {
            RgbColor c;
            if (!drifting)
            {
                if (spread <= 0f)
                {
                    c = anchors[0];
                }
                else
                {
                    // Open ramp: anchor A at zone 0, the last anchor at zone Spread − 1.
                    float pos = Math.Clamp(z / Math.Max(spread - 1f, 0.001f), 0f, 1f) * (k - 1);
                    int   seg = Math.Min((int)pos, k - 2);
                    c = Mix(anchors[seg], anchors[seg + 1], pos - seg, b.Blend);
                }
            }
            else
            {
                // Cyclic: A → B → (C →) A, so the drift has no seam.
                float u = (spread <= 0f ? 0f : z / spread) - eff;
                u -= MathF.Floor(u);
                float pos = u * k;
                int   seg = Math.Min((int)pos, k - 1);
                c = Mix(anchors[seg], anchors[(seg + 1) % k], pos - seg, b.Blend);
            }

            colors[z] = Dim(c, level);
        }

        return colors;
    }

    /// <summary>The drift position after <paramref name="deltaSeconds"/>; unchanged when the base is static.</summary>
    internal static float AdvancePhase(float phase, float driftSeconds, float deltaSeconds)
    {
        if (driftSeconds <= 0f) return phase;
        phase += deltaSeconds / driftSeconds;
        return phase - MathF.Floor(phase);
    }

    private static float EffectivePhase(float phase, ProgressionMode direction) => direction switch
    {
        ProgressionMode.Reverse  => -phase,
        ProgressionMode.PingPong => phase < 0.5f ? phase * 2f : 2f - phase * 2f,
        _                        => phase,
    };

    private static RgbColor[] Anchors(PixelBarBase b, ColorPalette? palette, RgbColor stageColor)
    {
        RgbColor first = b.RoleA is { } a ? Role(a, palette) : stageColor;
        if (b.Source == PixelBarBaseSource.Solid) return [first];

        return b.RoleC is { } c
            ? [first, Role(b.RoleB, palette), Role(c, palette)]
            : [first, Role(b.RoleB, palette)];
    }

    private static RgbColor Role(PaletteRole role, ColorPalette? palette) =>
        palette is null
            ? RgbColor.Black
            : role switch
            {
                PaletteRole.Secondary => palette.Secondary,
                PaletteRole.Accent    => palette.Accent,
                _                     => palette.Primary,
            };

    private static RgbColor Mix(RgbColor a, RgbColor b, float t, PixelBarBlend blend) =>
        blend == PixelBarBlend.Rgb ? RgbColor.Lerp(a, b, t) : RgbColor.LerpHsv(a, b, t);

    private static RgbColor Dim(RgbColor c, float level) => RgbColor.Lerp(RgbColor.Black, c, level);

    // -----------------------------------------------------------------------
    // Composition
    // -----------------------------------------------------------------------

    /// <summary>
    /// <c>out = Lerp(base, X, heat × Strength)</c> per zone, where X is the animation colour (black for
    /// <see cref="PixelBarColour.Dark"/>). Where heat is zero the base is untouched, so the background stays
    /// visible wherever the animation is inactive. Always exactly eight colours.
    /// </summary>
    internal static RgbColor[] Compose(RgbColor[] baseColors, float[] heat, RgbColor x, float strength)
    {
        strength = Math.Clamp(strength, 0f, 1f);
        var output = new RgbColor[Zones];
        for (int z = 0; z < Zones; z++)
            output[z] = RgbColor.Lerp(baseColors[z], x, Math.Clamp(heat[z], 0f, 1f) * strength);
        return output;
    }

    /// <summary>The animation colour, resolved against the live palette. A missing palette reads as black, like the lens colours do.</summary>
    internal static RgbColor AnimationColor(PixelBarColour colour, ColorPalette? palette) => colour switch
    {
        PixelBarColour.Dark      => RgbColor.Black,
        PixelBarColour.Secondary => Role(PaletteRole.Secondary, palette),
        PixelBarColour.Accent    => Role(PaletteRole.Accent, palette),
        _                        => Role(PaletteRole.Primary, palette),
    };

    // -----------------------------------------------------------------------
    // Traversal
    // -----------------------------------------------------------------------

    /// <summary>
    /// Clamps an animation to what its parameters can mean, and removes combinations that have no defined
    /// look: a build has no heads to oppose, no random cursor, and no bounce. The one place that rule lives,
    /// so the engine and Studio can never disagree about it.
    /// </summary>
    internal static PixelBarAnimation Normalize(PixelBarAnimation a)
    {
        bool build = a.Occupancy != PixelBarOccupancy.Head;
        int  m     = Positions(a.Mirror);

        var order = a.Order;
        var dir   = a.Direction;
        int heads = Math.Clamp(a.Heads, 1, 4);

        if (build)
        {
            heads = 1;
            if (order is PixelBarOrder.Random or PixelBarOrder.RandomWalk) order = PixelBarOrder.Sequential;
            if (dir == ProgressionMode.PingPong) dir = ProgressionMode.Forward;
        }

        return a with
        {
            Heads    = heads,
            Width    = Math.Clamp(a.Width, 1, m),
            Decay    = Math.Clamp(a.Decay, 0f, 16f),
            Strength = Math.Clamp(a.Strength, 0f, 1f),
            Order    = order,
            Direction = dir,
            Opposed  = a.Opposed && !build && heads >= 2,
        };
    }

    /// <summary>Cursor positions along the bar: eight, or four mirrored pairs (outermost pair first).</summary>
    internal static int Positions(bool mirror) => mirror ? Zones / 2 : Zones;

    /// <summary>
    /// The visiting order of the positions. AlternatingEnds is 1 → 8 → 2 → 7 → 3 → 6 → 4 → 5, i.e. zero-based
    /// 0, 7, 1, 6, 2, 5, 3, 4 — the two ends, then the next pair in. It is a different sequence from
    /// PingPong (which sweeps) and from Opposed (two heads), so it is its own order.
    /// </summary>
    internal static int[] Sequence(PixelBarOrder order, int m)
    {
        var seq = new int[m];
        for (int i = 0; i < m; i++)
            seq[i] = order == PixelBarOrder.AlternatingEnds
                ? (i % 2 == 0 ? i / 2 : m - 1 - i / 2)
                : i;
        return seq;
    }

    /// <summary>
    /// Membership (1 = lit) of the cursors' zones at <paramref name="step"/> for the orders that are a pure
    /// function of the step: Sequential and AlternatingEnds. <paramref name="a"/> must be normalised.
    /// </summary>
    internal static float[] HeadSet(PixelBarAnimation a, long step)
    {
        int m     = Positions(a.Mirror);
        var seq   = Sequence(a.Order, m);
        var set   = new float[Zones];
        bool opp  = a.Opposed && a.Heads >= 2;
        int lanes = opp ? (a.Heads + 1) / 2 : a.Heads;
        int gap   = Math.Max(1, m / lanes);

        for (int h = 0; h < a.Heads; h++)
        {
            int lane = opp ? h / 2 : h;
            int idx  = WashPatterns.Index(step + (long)lane * gap, m, a.Direction);
            if (opp && h % 2 == 1) idx = m - 1 - idx;

            for (int k = 0; k < a.Width; k++)
                Light(set, seq[(idx + k) % m], a.Mirror);
        }

        return set;
    }

    /// <summary>
    /// Membership after <paramref name="step"/> steps of a build. <paramref name="order"/> lists the positions in
    /// the order they are claimed; Reverse claims it back to front. A <c>Build</c> climbs from dark to full and
    /// starts over; a <c>BuildRelease</c> then releases in the same order and ends dark.
    /// </summary>
    internal static float[] BuildSet(PixelBarAnimation a, long step, int[] order)
    {
        int m     = order.Length;
        int units = (m + a.Width - 1) / a.Width;
        bool rel  = a.Occupancy == PixelBarOccupancy.BuildRelease;
        int cycle = rel ? 2 * units : units + 1;
        int k     = (int)(step % cycle);

        int from, to; // entries [from, to) are lit
        if (!rel)               { from = 0; to = Math.Min(m, k * a.Width); }
        else if (k < units)     { from = 0; to = Math.Min(m, (k + 1) * a.Width); }
        else                    { from = Math.Min(m, (k - units + 1) * a.Width); to = m; }

        var set = new float[Zones];
        for (int e = from; e < to; e++)
        {
            int idx = a.Direction == ProgressionMode.Reverse ? m - 1 - e : e;
            Light(set, order[idx], a.Mirror);
        }
        return set;
    }

    /// <summary>Steps in one build cycle, so a caller can tell when a Shuffle's permutation should be redrawn.</summary>
    internal static int BuildCycle(PixelBarAnimation a)
    {
        int m     = Positions(a.Mirror);
        int units = (m + a.Width - 1) / a.Width;
        return a.Occupancy == PixelBarOccupancy.BuildRelease ? 2 * units : units + 1;
    }

    /// <summary>Lights a window of <paramref name="width"/> consecutive positions from <paramref name="start"/>, wrapping.</summary>
    internal static void LightWindow(float[] set, int start, int width, bool mirror)
    {
        int m = Positions(mirror);
        for (int k = 0; k < width; k++)
            Light(set, (start + k) % m, mirror);
    }

    private static void Light(float[] set, int position, bool mirror)
    {
        set[position] = 1f;
        if (mirror) set[Zones - 1 - position] = 1f;
    }

    // -----------------------------------------------------------------------
    // Heat
    // -----------------------------------------------------------------------

    /// <summary>
    /// What the cursors light at this instant. Stepped shows the current set; Smooth glides to the next one,
    /// so a head that is on a zone at a step boundary has moved on to its neighbour by the following one.
    /// </summary>
    internal static float[] Kernel(float[] current, float[] next, float progress, bool smooth)
    {
        var kernel = new float[Zones];
        float t = smooth ? Math.Clamp(progress, 0f, 1f) : 0f;
        for (int z = 0; z < Zones; z++)
            kernel[z] = current[z] + (next[z] - current[z]) * t;
        return kernel;
    }
}
