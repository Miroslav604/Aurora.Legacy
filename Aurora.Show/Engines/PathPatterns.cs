namespace Aurora.Show;

/// <summary>
/// The path wave as pure functions: where the head is, how bright each node is under it, and what colour each node
/// takes. Like <see cref="WashPatterns"/> and <see cref="PixelBarPatterns"/> it knows positions 0..n−1 and nothing else —
/// no fixture, no clock, no Stage — so each piece is testable alone. <see cref="PathRunner"/> holds the state between ticks.
/// </summary>
internal static class PathPatterns
{
    /// <summary>
    /// Clamps a wave to what its parameters can mean. PingPong cannot wrap (it turns instead), so the flag is dropped;
    /// width and tail are held to the path. The one place that rule lives.
    /// </summary>
    internal static PathChoreographySettings Normalize(PathChoreographySettings s)
    {
        int nodes = Math.Max(1, s.Path.Nodes.Count);

        // A Ping-Pong turns instead of wrapping. The symmetric gestures restart from the outside (or the middle) and read
        // their own direction from the gesture, so only Ping-Pong survives of the three; call and response runs one way.
        bool symmetric = s.Gesture is PathGesture.Converge or PathGesture.Diverge;
        var direction = s.Direction;
        if (symmetric && direction == ProgressionMode.Reverse) direction = ProgressionMode.Forward;
        if (s.Gesture == PathGesture.CallResponse && direction == ProgressionMode.PingPong) direction = ProgressionMode.Forward;

        return s with
        {
            Direction     = direction,
            Wrap          = s.Wrap && direction != ProgressionMode.PingPong && s.Gesture == PathGesture.Wave,
            Width         = Math.Clamp(s.Width, 1, nodes),
            Tail          = Math.Clamp(s.Tail, 0, nodes),
            ResponseDelay = Math.Clamp(s.ResponseDelay, 0, 8),
            ResponseLevel = Math.Clamp(s.ResponseLevel, 0f, 1f),
        };
    }

    /// <summary>
    /// The head's position among <paramref name="n"/> nodes after <paramref name="phase"/> node-steps, and which way it is
    /// travelling (+1 toward the last node, −1 toward the first). A whole <paramref name="phase"/> puts the head on a whole
    /// node; a fractional one is between two. Forward runs 0 → n, Reverse n−1 → −1, PingPong 0 → n−1 → 0 without repeating the ends.
    /// </summary>
    internal static (float Head, int Sign) Head(float phase, int n, ProgressionMode direction)
    {
        if (n <= 1) return (0f, 1);

        switch (direction)
        {
            case ProgressionMode.Reverse:
                return ((n - 1) - Mod(phase, n), -1);

            case ProgressionMode.PingPong:
            {
                int period = 2 * (n - 1);
                float m = Mod(phase, period);
                return m <= n - 1 ? (m, 1) : (period - m, -1);
            }

            default:
                return (Mod(phase, n), 1);
        }
    }

    /// <summary>
    /// Brightness [0,1] of each of <paramref name="n"/> nodes under a runner whose front edge is at <paramref name="head"/>
    /// and which is <paramref name="width"/> nodes long behind it. A node's brightness is how much of it the runner covers,
    /// so a head between two nodes shares itself between them and a whole-node head lights exactly <paramref name="width"/> nodes.
    /// With <paramref name="wrap"/> the runner is on a ring and may straddle the last and first nodes.
    /// </summary>
    internal static float[] Heat(int n, float head, int sign, int width, bool wrap)
    {
        var heat = new float[Math.Max(0, n)];
        float w = Math.Clamp(width, 1, Math.Max(1, n));

        for (int i = 0; i < n; i++)
        {
            float d = (head - i) * sign;   // nodes behind the front edge; negative = ahead of it
            float h = Cover(d, w);
            if (wrap) h += Cover(d - n, w) + Cover(d + n, w);
            heat[i] = Math.Clamp(h, 0f, 1f);
        }
        return heat;
    }

    // ── Symmetric gestures: nodes nested in pairs ──

    /// <summary>Rings of a path of <paramref name="n"/> nodes: the outermost pair is ring 0 and the middle one (a pair, or for an odd count a single node) is the last.</summary>
    internal static int Rings(int n) => (Math.Max(0, n) + 1) / 2;

    /// <summary>Which ring node <paramref name="i"/> belongs to: its distance from the nearer end. The two nodes of a pair always share a ring, so the result is symmetric by construction.</summary>
    internal static int RingOf(int i, int n) => Math.Min(i, n - 1 - i);

    /// <summary>
    /// Brightness of each of <paramref name="n"/> nodes for a runner moving over the rings. <paramref name="head"/> and <paramref name="sign"/> are a
    /// position over <see cref="Rings"/> rings (see <see cref="Head"/>), ring 0 first. <paramref name="inward"/> false reads the rings from the middle
    /// out, which turns a converging runner into a diverging one. Always exactly <paramref name="n"/> values and mirror-symmetric.
    /// </summary>
    internal static float[] SymmetricHeat(int n, float head, int sign, int width, bool inward)
    {
        int rings = Rings(n);
        var ring = Heat(rings, head, sign, width, wrap: false);
        var heat = new float[Math.Max(0, n)];
        for (int i = 0; i < n; i++)
        {
            int r = RingOf(i, n);
            heat[i] = ring[inward ? r : rings - 1 - r];
        }
        return heat;
    }

    // ── Call and response ──

    /// <summary>Nodes in the calling region: the first half of the path, the odd one out (if any) going to the caller.</summary>
    internal static int CallCount(int n) => (Math.Max(0, n) + 1) / 2;

    /// <summary>
    /// Steps in one call-and-response cycle: the call, the silence, the answer, the silence. Sequential regions sweep node by node
    /// (so a region lasts its node count plus the hold); alternating regions light as one block (so a region lasts the hold).
    /// </summary>
    internal static int CallResponseCycle(int n, int width, int delay, CallResponseOrder order)
    {
        var (_, _, cycle) = CallResponseTimeline(n, width, delay, order);
        return Math.Max(1, cycle);
    }

    private static (int CallStart, int ResponseStart, int Cycle) CallResponseTimeline(int n, int width, int delay, CallResponseOrder order)
    {
        int calls = CallCount(n), answers = n - calls;
        int callSpan   = order == CallResponseOrder.Sequential ? calls   - 1 + width : width;
        int answerSpan = order == CallResponseOrder.Sequential ? answers - 1 + width : width;
        int responseStart = callSpan + delay;
        return (0, responseStart, responseStart + Math.Max(answerSpan, 1) + delay);
    }

    /// <summary>
    /// Brightness of each node at <paramref name="phase"/> steps into the cycle. Every node is triggered at a time (its place in its region
    /// for a sequential sweep, the region's start for a block) and covered by the same runner shape as the wave, so the call and the
    /// answer are one pattern on one clock. The answer is scaled by <paramref name="responseLevel"/>. <paramref name="reversed"/> makes the
    /// far end the caller and runs both sweeps toward the start.
    /// </summary>
    internal static float[] CallResponseHeat(int n, float phase, int width, int delay, CallResponseOrder order, float responseLevel, bool reversed)
    {
        var heat = new float[Math.Max(0, n)];
        if (n <= 0) return heat;

        var (_, responseStart, cycle) = CallResponseTimeline(n, width, delay, order);
        phase = Mod(phase, Math.Max(1, cycle));
        int calls = CallCount(n);

        for (int i = 0; i < n; i++)
        {
            int place = reversed ? n - 1 - i : i;        // position along the direction the conversation runs
            bool call = place < calls;
            int local = call ? place : place - calls;
            float trigger = (call ? 0 : responseStart) + (order == CallResponseOrder.Sequential ? local : 0);
            float w = Math.Clamp(width, 1, Math.Max(1, n));
            float h = Cover(phase - trigger, w) + Cover(phase - trigger - cycle, w);   // the second term: the next cycle's leading edge
            heat[i] = Math.Clamp(call ? h : h * responseLevel, 0f, 1f);
        }
        return heat;
    }

    /// <summary>Whether node <paramref name="i"/> of <paramref name="n"/> is in the answering region.</summary>
    internal static bool IsResponse(int i, int n, bool reversed) => (reversed ? n - 1 - i : i) >= CallCount(n);

    // The runner occupies [−½, w−½] in "behind the head" space; a node is the unit interval around d.
    private static float Cover(float d, float w) =>
        Math.Max(0f, Math.Min(d + 0.5f, w - 0.5f) - Math.Max(d - 0.5f, -0.5f));

    /// <summary>
    /// Where node <paramref name="j"/> (of <paramref name="n"/>, counted over the nodes actually present) sits on a
    /// cyclic gradient of <paramref name="anchors"/> colours, in [0, anchors). The gradient is pinned to the head by
    /// <paramref name="rate"/>: at 1 the head always sees the same colour, at 0 the gradient is fixed to the path.
    /// </summary>
    internal static float GradientPosition(int j, int n, float head, float rate, int anchors)
    {
        float u = (j - rate * head) / Math.Max(1, n);
        u -= MathF.Floor(u);
        return u * anchors;
    }

    /// <summary>The anchor a position falls nearest — what a wash, which can show only a whole palette role, takes.</summary>
    internal static int NearestAnchor(float position, int anchors) => (int)MathF.Round(position, MidpointRounding.AwayFromZero) % anchors;

    private static float Mod(float v, float m) => v - m * MathF.Floor(v / m);
}
