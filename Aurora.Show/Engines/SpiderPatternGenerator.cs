namespace Aurora.Show;

/// <summary>
/// Pure spatial pattern functions over <see cref="SpiderLensLayout"/>: given a pattern kind, a
/// continuous phase in [0, 1) and a falloff width, produce per-lens heat in [0, 1]. No mutable
/// state, no audio, no timing — <c>MotionEngine</c> owns advancing phase and turning heat into
/// color; this class only answers "which lenses are hot right now, and how hot." Each function is
/// independently unit-testable without any engine machinery.
/// </summary>
internal static class SpiderPatternGenerator
{
    /// <param name="trailBehindOnly">
    /// When true, falloff only trails behind the direction of travel (for the runner-shaped
    /// patterns — Chase, Mirror, Converging); cells ahead of the head read 0 rather than glowing
    /// symmetrically. <see cref="MotionPatternKind.Alternating"/> and
    /// <see cref="MotionPatternKind.CenterOut"/> have no "direction of travel" concept and ignore
    /// this flag — they fall back to their own binary shape.
    /// </param>
    internal static float[] Heat(MotionPatternKind pattern, float phase, int falloffWidth, bool trailBehindOnly)
    {
        phase = Wrap01(phase);
        falloffWidth = Math.Clamp(falloffWidth, 1, SpiderLensLayout.CellCount);

        return pattern switch
        {
            MotionPatternKind.Chase       => Chase(phase, falloffWidth, trailBehindOnly),
            MotionPatternKind.Alternating => Alternating(phase),
            MotionPatternKind.Mirror      => Mirror(phase, falloffWidth, trailBehindOnly),
            MotionPatternKind.CenterOut   => CenterOut(phase),
            MotionPatternKind.Converging  => Converging(phase, falloffWidth, trailBehindOnly),
            _                              => Uniform(),
        };
    }

    private static float[] Uniform()
    {
        var h = new float[SpiderLensLayout.CellCount];
        Array.Fill(h, 1f);
        return h;
    }

    /// <summary>
    /// A single runner traveling the full 8-lens serpentine path (both arms as one continuous
    /// loop, not two independent 4-lens halves) — A1→A2→A3→A4→B4→B3→B2→B1→(loop).
    /// </summary>
    private static float[] Chase(float phase, int width, bool trailBehindOnly) =>
        PathChase(SpiderLensLayout.SerpentinePath, SpiderLensLayout.CellCount, phase, width, trailBehindOnly);

    /// <summary>
    /// A runner traveling an arbitrary ordered path of cells, looping. <see cref="Chase"/> is this over
    /// the serpentine path of one fixture; a global choreography is this over any order of up to 16
    /// lenses across both fixtures — one function, so the two cannot drift apart.
    /// </summary>
    internal static float[] PathChase(int[] path, int cellCount, float phase, int width, bool trailBehindOnly)
    {
        var h = new float[cellCount];
        int n = path.Length;
        if (n == 0) return h;

        phase = Wrap01(phase);
        width = Math.Clamp(width, 1, n);

        // The epsilon keeps a phase built from repeated 1/n steps (not exact in binary for most n)
        // from reading one cell short.
        int head = Math.Min(n - 1, (int)MathF.Floor(phase * n + 1e-4f));

        for (int pathIdx = 0; pathIdx < n; pathIdx++)
        {
            int distance = trailBehindOnly
                ? Mod(head - pathIdx, n)
                : Math.Min(Mod(head - pathIdx, n), Mod(pathIdx - head, n));
            h[path[pathIdx]] = Math.Max(0f, 1f - (float)distance / width);
        }
        return h;
    }

    /// <summary>Arm A carries one group, Arm B the complementary group; swaps at the half-cycle.</summary>
    private static float[] Alternating(float phase)
    {
        var h = new float[SpiderLensLayout.CellCount];
        bool armAHot = phase < 0.5f;
        for (int row = 0; row < SpiderLensLayout.Rows; row++)
            for (int col = 0; col < SpiderLensLayout.Cols; col++)
                h[SpiderLensLayout.IndexOf(row, col)] = (row == 0) == armAHot ? 1f : 0f;
        return h;
    }

    /// <summary>A runner confined to the 4 columns, mirrored identically onto both arms.</summary>
    private static float[] Mirror(float phase, int width, bool trailBehindOnly)
    {
        var h = new float[SpiderLensLayout.CellCount];
        int n = SpiderLensLayout.Cols;
        int head = (int)(phase * n);

        for (int col = 0; col < n; col++)
        {
            int distance = trailBehindOnly
                ? Mod(head - col, n)
                : Math.Min(Mod(head - col, n), Mod(col - head, n));
            float heat = Math.Max(0f, 1f - (float)distance / width);
            h[SpiderLensLayout.IndexOf(0, col)] = heat;
            h[SpiderLensLayout.IndexOf(1, col)] = heat;
        }
        return h;
    }

    /// <summary>
    /// Heat falls off with distance from the pair of center columns (1, 2), identically on both
    /// arms — expands outward as phase advances from 0 (center only) to 1 (full width).
    /// </summary>
    private static float[] CenterOut(float phase)
    {
        var h = new float[SpiderLensLayout.CellCount];
        float reach = phase * (SpiderLensLayout.Cols / 2f); // 0..2
        float center = (SpiderLensLayout.Cols - 1) / 2f;    // 1.5 for 4 columns

        for (int row = 0; row < SpiderLensLayout.Rows; row++)
            for (int col = 0; col < SpiderLensLayout.Cols; col++)
            {
                float distFromCenter = Math.Abs(col - center) - 0.5f; // 0 at cols 1&2, 1 at cols 0&3
                h[SpiderLensLayout.IndexOf(row, col)] = distFromCenter <= reach ? 1f : 0f;
            }
        return h;
    }

    /// <summary>
    /// Two single-row runners traveling toward each other: Arm A left → right, Arm B right →
    /// left, starting from opposite ends and meeting (then crossing) at the center as phase advances.
    /// </summary>
    private static float[] Converging(float phase, int width, bool trailBehindOnly)
    {
        var h = new float[SpiderLensLayout.CellCount];
        int n = SpiderLensLayout.Cols;
        int headA = (int)(phase * n);      // Arm A: increasing column
        int headB = n - 1 - headA;         // Arm B: decreasing column, mirrored start

        for (int col = 0; col < n; col++)
        {
            int distA = trailBehindOnly
                ? Mod(headA - col, n)
                : Math.Min(Mod(headA - col, n), Mod(col - headA, n));
            int distB = trailBehindOnly
                ? Mod(col - headB, n)
                : Math.Min(Mod(headB - col, n), Mod(col - headB, n));

            h[SpiderLensLayout.IndexOf(0, col)] = Math.Max(0f, 1f - (float)distA / width);
            h[SpiderLensLayout.IndexOf(1, col)] = Math.Max(0f, 1f - (float)distB / width);
        }
        return h;
    }

    private static float Wrap01(float v) => v - MathF.Floor(v);
    private static int   Mod(int v, int m) => ((v % m) + m) % m;
}
