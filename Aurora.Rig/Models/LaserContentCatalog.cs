namespace Aurora.Rig;

/// <summary>Named motion levels for laser transform channels. Resolved to bytes by <see cref="LaserContentCatalog"/>.</summary>
public enum LaserMotion { Off, Slow, Medium, Fast }

/// <summary>
/// Named colour treatments for a laser bank. Resolved to bytes by <see cref="LaserContentCatalog"/>.
/// <para>
/// A laser is not a wash. Its diodes produce a small set of discrete colours — the seven solid
/// colours below are the entire gamut for a single-colour shape, and there is nothing in between
/// them. Callers name one of these; they cannot ask for an arbitrary <c>RgbColor</c>.
/// </para>
/// </summary>
public enum LaserColorTreatment
{
    Native,      // the content's own authored palette

    // ── The seven solid colours the fixture can produce ──
    Red,
    Lime,
    Green,
    Cyan,
    Blue,
    Pink,
    White,

    // ── Animated palettes ──
    Cycle,       // full RGB cycle
    PastelCycle, // pink / lime / cyan cycle — softer than Cycle, not faster
}

/// <summary>How a <see cref="LaserClip"/> was authored to be played.</summary>
public enum LaserClipPlayback { ForwardLoop, PingPong, OnceAndHold }

/// <summary>
/// One named movie-frame sequence in the laser's animation content bank.
/// </summary>
/// <param name="Name">Operator-facing name; also how Aurora.Show refers to the clip.</param>
/// <param name="Group">Content bank selector byte (movie bank).</param>
/// <param name="FirstFrame">Frame selector of the first frame.</param>
/// <param name="FrameCount">Frames in the sequence; 1 = static symbol.</param>
/// <param name="Recommended">Playback style the content was authored for.</param>
/// <param name="ComposesWith">
/// Name of another clip this one was authored to share a fixture with, if any — the running
/// ostrich was drawn to stand on the ground lines. A hint for the operator, nothing more: the
/// two banks are authored independently, so nothing enforces or applies this pairing.
/// Most clips have nothing.
/// </param>
public sealed record LaserClip(
    string            Name,
    byte              Group,
    byte              FirstFrame,
    int               FrameCount,
    LaserClipPlayback Recommended,
    string?           ComposesWith = null);

/// <summary>
/// One named shape in the laser's static geometry bank.
/// </summary>
/// <param name="Name">Operator-facing name; also how Aurora.Show would refer to the shape.</param>
/// <param name="Select">Pattern selector byte within the geometry bank.</param>
public sealed record LaserGeometryPattern(string Name, byte Select);

/// <summary>
/// Every content byte this fixture family understands, named once. Aurora.Show and Aurora.UI author
/// laser output by name and let this catalog supply the bytes — see Specs.Reference/Rig/07-Laser.md.
/// Frames 235–255 of the movie bank are hold/buffer and are deliberately not exposed.
/// </summary>
public static class LaserContentCatalog
{
    /// <summary>Content bank selector for movie-frame content (0–239 all select the movie bank).</summary>
    public const byte MovieGroup = 0;

    /// <summary>Content bank selector for static geometry content (240–255 all select the geometry bank).</summary>
    public const byte GeometryGroup = 240;

    public static IReadOnlyList<LaserClip> Clips { get; } =
    [
        new("Dolphin",          MovieGroup,   0, 31, LaserClipPlayback.ForwardLoop),
        // Frame 32 is the ground lines the running ostrich was drawn to stand on. It is a clip like
        // any other single-frame symbol — putting it on the second bank is ordinary authoring, not a
        // mechanism, which is why no companion-frame field survives on LaserClip.
        new("Ground Lines",     MovieGroup,  32,  1, LaserClipPlayback.ForwardLoop),
        new("Ostrich Run",      MovieGroup,  33, 15, LaserClipPlayback.ForwardLoop, "Ground Lines"),
        new("Pooh & Butterfly", MovieGroup,  48,  8, LaserClipPlayback.OnceAndHold),
        new("Butterfly",        MovieGroup,  56,  1, LaserClipPlayback.ForwardLoop),
        new("Flower",           MovieGroup,  57,  1, LaserClipPlayback.ForwardLoop),
        new("Pearl Dancer",     MovieGroup,  58, 16, LaserClipPlayback.PingPong),
        new("Winged Hearts",    MovieGroup,  75, 54, LaserClipPlayback.ForwardLoop),
        new("Girl Dancing",     MovieGroup, 129, 20, LaserClipPlayback.ForwardLoop),
        new("Belly Dancer",     MovieGroup, 149, 48, LaserClipPlayback.ForwardLoop),
        new("Breakdancer",      MovieGroup, 197, 38, LaserClipPlayback.ForwardLoop),
        new("Cell Division",    GeometryGroup, 80, 17, LaserClipPlayback.ForwardLoop),
        new("Tunnel",           GeometryGroup, 97, 24, LaserClipPlayback.ForwardLoop),
    ];

    /// <summary>
    /// The clips an operator picks from: every clip that is not some other clip's support layer.
    /// </summary>
    /// <remarks>
    /// A support layer is defined by being named in another clip's <see cref="LaserClip.ComposesWith"/>,
    /// not by a flag of its own. Derived rather than declared so the two cannot contradict each other —
    /// a flag would let a clip be marked support while nothing composes with it, or the reverse.
    /// <para>
    /// Ground Lines stays in <see cref="Clips"/>, because it is real content the catalog has to be able
    /// to resolve by name when a composition asks for it. What it is not is a standalone look: bare
    /// ground lines with nothing standing on them is a stray horizontal line, which is why no picker
    /// offers it.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<LaserClip> SelectableClips { get; } = BuildSelectableClips();

    /// <summary>
    /// The selectable clips that actually animate — <see cref="LaserClip.FrameCount"/> above one.
    /// </summary>
    /// <remarks>
    /// Derived from the frame count rather than listed by hand, so it cannot disagree with the clips
    /// beside it and cannot go stale when the catalog grows. Today this is every selectable clip except
    /// Butterfly and Flower, the two single-frame symbols; Ground Lines is a third but is already out of
    /// <see cref="SelectableClips"/> as Ostrich Run's support layer.
    /// <para>
    /// Single-frame symbols are real content and stay available to a bank that names one outright. What
    /// they are not is material for a shuffle: a "playlist" that lands on a still frame reads as the
    /// animation having crashed.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<LaserClip> AnimatedClips { get; } =
        [.. SelectableClips.Where(c => c.FrameCount > 1)];

    /// <summary>
    /// Steps of playback that make up one complete cycle of a clip, under the playback style it was
    /// authored for. This is what lets a shuffle count in whole loops instead of in seconds.
    /// </summary>
    /// <remarks>
    /// Loops, not seconds, because a clip cut off mid-cycle reads as broken rather than as brief — the
    /// ostrich stops mid-stride. Static geometry has no cycle to truncate, which is why
    /// <c>ShapeHoldSeconds</c> is free to be a plain duration and this has no geometry counterpart.
    /// <para>
    /// PingPong runs the triangle wave's full period, matching the engine's own frame maths. OnceAndHold
    /// counts the run to the final frame; a budget of more than one "loop" therefore holds that last
    /// frame for the remainder, which is exactly the behaviour that style wants and never had — a
    /// OnceAndHold clip authored on its own parks forever, while in a shuffle it lands, sits, and hands
    /// over.
    /// </para>
    /// </remarks>
    public static int StepsPerLoop(LaserClip clip) => clip.Recommended switch
    {
        LaserClipPlayback.PingPong => Math.Max(1, (clip.FrameCount - 1) * 2),
        _                          => Math.Max(1, clip.FrameCount),
    };

    private static IReadOnlyList<LaserClip> BuildSelectableClips()
    {
        var supports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var clip in Clips)
        {
            if (clip.ComposesWith is { } name) supports.Add(name);
        }

        var selectable = new List<LaserClip>();
        foreach (var clip in Clips)
        {
            if (!supports.Contains(clip.Name)) selectable.Add(clip);
        }
        return selectable;
    }

    /// <summary>
    /// Verified-usable shapes from the static geometry bank. The bank is not semantically ordered and
    /// its upper range is empty, so this is a curated subset rather than a range.
    /// </summary>
    /// <remarks>
    /// Names come from the observed-output table in
    /// <c>Specs.Reference/Fixtures/Ehaho-L2600-Behavioral-Model.md</c>, "Selected Static Geometry Observations",
    /// which describes every one of these 25 — the same table the curation was drawn from. Kept in
    /// selector order rather than sorted by name: the Rig page steps through this list, and reordering
    /// it would move shapes out from under an operator who has learned where they sit, and it would
    /// change which shape the show's own geometry cycling lands on at each step. Naming is not
    /// reordering.
    /// <para>
    /// The nine circle variants are named <c>Circle …</c> rather than <c>… Circle</c>, against the
    /// natural reading, because nine names all ending in the same word are indistinguishable at a
    /// glance in a stepper readout. Prefixing puts the word that actually differs in a consistent
    /// place.
    /// </para>
    /// <para>
    /// Lines marked <c>unconfirmed</c> are the circle family, which the observations separate only by
    /// segment count, size and brightness — enough to confirm an identity, not enough to be sure the
    /// name reads right at a wall. Those nine are what the commissioning session is for; the other
    /// sixteen the table settles. There is no <c>Provisional</c> field because the distinction stops
    /// existing after that session, and nothing in the system behaves differently on it.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<LaserGeometryPattern> GeometryPatterns { get; } =
    [
        new("Circle Segmented",    0),  // segmented multicolour circle          — unconfirmed
        new("Star",                1),  // segmented multicolour star
        new("Circle Quartered",    2),  // four colour segments                  — unconfirmed
        new("Circle Dotted",       3),  // dotted, in colour groupings           — unconfirmed
        new("Ellipse Wide",        4),  // horizontally stretched green ellipse
        new("Ellipse Tall",        5),  // vertically stretched green ellipse
        new("Circle Fine",         6),  // many alternating segments             — unconfirmed
        new("Circle Solid",        7),  // solid green                           — unconfirmed
        new("Backslash",           8),  // two-colour diagonal
        new("Diagonal Pair",       9),  // two small circles, top-right and bottom-left
        new("Circle Bright",      10),  // large and bright                      — unconfirmed
        new("Circle Bright Fine", 11),  // as Bright, more segments              — unconfirmed
        new("Decagon",            13),  // polygonal circle outline
        new("Dot Ring",           14),  // eight dots around a circle
        new("Dot Corners",        15),  // four dots at square corners
        new("Circle Small",       18),  // small, white                          — unconfirmed
        new("Rainbow Bar",        19),  // horizontal multicolour segmented line
        new("Spiral",             21),  // static white spiral
        new("Dash Bar",           22),  // horizontal two-colour alternating line
        new("Circle Sixths",      25),  // six segments                          — unconfirmed
        new("Heart Wheel",        29),  // twelve heart-like primitives, radial
        new("Square",             30),  // white square
        new("Sine Wave",          51),
        new("Zig-Zag",            55),  // M-like waveform
        new("Figure Eight",       72),  // crossing X topology
    ];

    /// <summary>
    /// The curated shape at a selector byte, or null if the byte is not one of them. Null is the normal
    /// answer for most of the range: the bank holds far more working selectors than the 25 listed, so
    /// the Rig page's free selector slider spends much of its travel on unnamed content.
    /// </summary>
    public static LaserGeometryPattern? FindGeometryPattern(byte select)
    {
        foreach (var pattern in GeometryPatterns)
        {
            if (pattern.Select == select) return pattern;
        }
        return null;
    }

    /// <summary>
    /// The curated shape with a given name, or null if nothing is named that. The by-name counterpart to
    /// the by-byte overload: Aurora.Show authors geometry by name and never by selector.
    /// </summary>
    public static LaserGeometryPattern? FindGeometryPattern(string name)
    {
        foreach (var pattern in GeometryPatterns)
        {
            if (string.Equals(pattern.Name, name, StringComparison.OrdinalIgnoreCase)) return pattern;
        }
        return null;
    }

    public static LaserClip? FindClip(string name)
    {
        foreach (var clip in Clips)
        {
            if (string.Equals(clip.Name, name, StringComparison.OrdinalIgnoreCase)) return clip;
        }
        return null;
    }

    /// <summary>
    /// The highest selector byte that addresses content in a given bank. Above it the fixture emits
    /// nothing at all.
    /// </summary>
    /// <remarks>
    /// The two banks have different ceilings, so this is a function of the group and not a constant: the
    /// geometry bank is empty from 128 (hardware-confirmed 2026-09-30, matching the behavioral model's
    /// "128-255 no visible output"), while the movie bank addresses frames up to 234 and holds/buffers
    /// above that. A control that lets the operator move the group has to ask rather than assume — the
    /// Rig page's Shape slider takes its maximum from here.
    /// </remarks>
    public static byte LastAddressableSelect(byte group) => group >= GeometryGroup ? (byte)127 : (byte)234;

    /// <summary>
    /// Frame selector for a position within a clip. Positions outside the clip are clamped, and the
    /// result never leaves addressable content.
    /// </summary>
    public static byte FrameSelect(LaserClip clip, int frame)
    {
        int position = clip.FirstFrame + Math.Clamp(frame, 0, clip.FrameCount - 1);
        return (byte)Math.Clamp(position, 0, LastAddressableSelect(clip.Group));
    }

    /// <summary>CH6/CH23 — true geometric rotation.</summary>
    public static byte RotationByte(LaserMotion motion) => motion switch
    {
        LaserMotion.Slow   => 144,
        LaserMotion.Medium => 160,
        LaserMotion.Fast   => 192,
        _                  => 0,
    };

    /// <summary>
    /// The inverse of <see cref="RotationByte"/>. Exact, not nearest-match: Aurora.Show never emits a
    /// rotation byte any other way than through <see cref="RotationByte"/> itself, so any value this
    /// does not recognise is content this catalog did not author — <see cref="LaserIntent.RawChannels"/>
    /// or a future caller — and reads as <see cref="LaserMotion.Off"/> rather than as a guess.
    /// </summary>
    public static LaserMotion MotionFromRotationByte(byte b) => b switch
    {
        144 => LaserMotion.Slow,
        160 => LaserMotion.Medium,
        192 => LaserMotion.Fast,
        _   => LaserMotion.Off,
    };

    /// <summary>CH5/CH22 — 0–127 is a static scale, 192+ is autonomous zoom in/out.</summary>
    public static byte ZoomByte(LaserMotion motion) => motion switch
    {
        LaserMotion.Slow   => 192,
        LaserMotion.Medium => 208,
        LaserMotion.Fast   => 224,
        _                  => 0,
    };

    /// <summary>The inverse of <see cref="ZoomByte"/>. Same exactness guarantee as <see cref="MotionFromRotationByte"/>.</summary>
    public static LaserMotion MotionFromZoomByte(byte b) => b switch
    {
        192 => LaserMotion.Slow,
        208 => LaserMotion.Medium,
        224 => LaserMotion.Fast,
        _   => LaserMotion.Off,
    };

    /// <summary>CH7/CH24 — 0–127 is a static offset, 192+ moves; higher values move faster.</summary>
    public static byte DriftByte(LaserMotion motion) => motion switch
    {
        LaserMotion.Slow   => 200,
        LaserMotion.Medium => 216,
        LaserMotion.Fast   => 232,
        _                  => 0,
    };

    /// <summary>The inverse of <see cref="DriftByte"/>. Same exactness guarantee as <see cref="MotionFromRotationByte"/>.</summary>
    public static LaserMotion MotionFromDriftByte(byte b) => b switch
    {
        200 => LaserMotion.Slow,
        216 => LaserMotion.Medium,
        232 => LaserMotion.Fast,
        _   => LaserMotion.Off,
    };

    /// <summary>
    /// CH12/CH29. The solid colours each own an 8-value band and are centred in it — the byte
    /// selects an identity, so the middle is the safest place to sit. The cycles span wide bands
    /// where the byte also sets speed, so they sit at the bottom: the slowest, most ambient rate.
    /// </summary>
    public static byte ColorByte(LaserColorTreatment treatment) => treatment switch
    {
        LaserColorTreatment.Red         => 12,   // 8–15
        LaserColorTreatment.Lime        => 20,   // 16–23
        LaserColorTreatment.Green       => 28,   // 24–31
        LaserColorTreatment.Cyan        => 36,   // 32–39
        LaserColorTreatment.Blue        => 44,   // 40–47
        LaserColorTreatment.Pink        => 52,   // 48–55
        LaserColorTreatment.White       => 60,   // 56–63
        LaserColorTreatment.Cycle       => 64,   // 64–95,  slowest RGB cycle
        LaserColorTreatment.PastelCycle => 96,   // 96–127, slowest pastel cycle
        _                               => 0,    // native palette
    };

    /// <summary>
    /// The inverse of <see cref="ColorByte"/>, exact for the same reason <see cref="MotionFromRotationByte"/>
    /// is: Aurora.Show only ever emits CH12/CH29 through <see cref="ColorByte"/>. An unrecognised byte —
    /// a <see cref="LaserIntent.RawChannels"/> override, or any of CH12's unnamed bands above 127 — reads
    /// as <see cref="LaserColorTreatment.Native"/> rather than as a guess at which solid colour it meant.
    /// </summary>
    public static LaserColorTreatment ColorTreatmentFromByte(byte b) => b switch
    {
        12 => LaserColorTreatment.Red,
        20 => LaserColorTreatment.Lime,
        28 => LaserColorTreatment.Green,
        36 => LaserColorTreatment.Cyan,
        44 => LaserColorTreatment.Blue,
        52 => LaserColorTreatment.Pink,
        60 => LaserColorTreatment.White,
        64 => LaserColorTreatment.Cycle,
        96 => LaserColorTreatment.PastelCycle,
        _  => LaserColorTreatment.Native,
    };

    /// <summary>
    /// The fixture's entire solid-colour gamut, in CH12 order. There are no colours between these.
    /// </summary>
    public static IReadOnlyList<LaserColorTreatment> SolidColors { get; } =
    [
        LaserColorTreatment.Red,
        LaserColorTreatment.Lime,
        LaserColorTreatment.Green,
        LaserColorTreatment.Cyan,
        LaserColorTreatment.Blue,
        LaserColorTreatment.Pink,
        LaserColorTreatment.White,
    ];
}
