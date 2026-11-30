namespace Aurora.Show;

/// <summary>
/// The unified logical topology of Spider L and Spider R: sixteen lenses in a flat, indexed space
/// [L-A1..A4, L-B1..B4, R-A1..A4, R-B1..B4]. A cell's index inside one fixture (its
/// <see cref="LocalIndex"/>) is exactly the index <see cref="Aurora.Rig.FixtureIntent.SegmentColors"/>,
/// <c>SpiderRenderer</c> and <c>SpiderDmxMapper</c> already use (A1..A4, B1..B4), so splitting a
/// 16-cell result into the two fixtures is a plain slice.
/// </summary>
/// <remarks>
/// This is a <b>logical</b> ordering, deliberately. The specs fix the order of lenses within one
/// fixture (renderer, DMX mapper and <c>Specs.Reference/Rig/02-Models.md</c> agree), but they do not record how
/// Spider L's lenses sit physically relative to Spider R's — which end is outermost, or how each unit's
/// REV and tilt-inverse settings are set. Nothing here assumes it: cell order is only the addressing
/// scheme, every spatial claim (Mirrored, "first arm") is expressed as an operation on those indices,
/// and the physical reading is a rig check, not a code assumption.
/// </remarks>
public static class SpiderTopology
{
    internal const int Fixtures        = 2;
    internal const int Arms            = SpiderLensLayout.Rows;
    internal const int LensesPerArm    = SpiderLensLayout.Cols;
    internal const int CellsPerFixture = SpiderLensLayout.CellCount;
    internal const int CellCount       = Fixtures * CellsPerFixture;

    internal static int CellOf(int fixture, int arm, int position) =>
        fixture * CellsPerFixture + SpiderLensLayout.IndexOf(arm, position);

    internal static (int Fixture, int Arm, int Position) Decompose(int cell)
    {
        var c = SpiderLensLayout.CoordOf(LocalIndex(cell));
        return (cell / CellsPerFixture, c.Row, c.Col);
    }

    /// <summary>The cell's index within its own fixture's eight lenses (A1..A4, B1..B4).</summary>
    internal static int LocalIndex(int cell) => cell % CellsPerFixture;

    internal static bool IsCell(int cell) => cell >= 0 && cell < CellCount;

    /// <summary>"L-A1" … "R-B4".</summary>
    public static string Label(int cell)
    {
        var (fixture, arm, position) = Decompose(cell);
        return $"{(fixture == 0 ? 'L' : 'R')}-{(arm == 0 ? 'A' : 'B')}{position + 1}";
    }

    /// <summary>Accepts "L-A1", "la1", "RB4" — case-insensitive, hyphen optional.</summary>
    public static bool TryParseLabel(string text, out int cell)
    {
        cell = -1;
        var s = text.Replace("-", "").Trim().ToUpperInvariant();
        if (s.Length != 3 || (s[0] != 'L' && s[0] != 'R') || (s[1] != 'A' && s[1] != 'B') || s[2] < '1' || s[2] > '4')
            return false;

        cell = CellOf(s[0] == 'L' ? 0 : 1, s[1] == 'A' ? 0 : 1, s[2] - '1');
        return true;
    }

    /// <summary>
    /// Point reflection within one fixture: the lens at the opposite arm and the opposite end
    /// (A1 ↔ B4, A2 ↔ B3, …). An involution, so applying it twice is the identity.
    /// </summary>
    internal static int MirrorLocal(int local)
    {
        var c = SpiderLensLayout.CoordOf(local);
        return SpiderLensLayout.IndexOf(SpiderLensLayout.Rows - 1 - c.Row, SpiderLensLayout.Cols - 1 - c.Col);
    }

    /// <summary>
    /// Sanitizes an authored order: drops out-of-range and repeated cells (first occurrence wins),
    /// keeping each surviving entry's role aligned with it.
    /// </summary>
    internal static (int[] Cells, LensRole?[] Roles) Sanitize(GlobalLensPattern pattern)
    {
        var cells = new List<int>();
        var roles = new List<LensRole?>();
        var seen  = new HashSet<int>();

        for (int i = 0; i < pattern.Order.Count; i++)
        {
            int cell = pattern.Order[i];
            if (!IsCell(cell) || !seen.Add(cell)) continue;

            cells.Add(cell);
            roles.Add(pattern.Roles is not null && i < pattern.Roles.Count ? pattern.Roles[i] : null);
        }
        return (cells.ToArray(), roles.ToArray());
    }
}

/// <summary>
/// The one output shape every lens producer fills in: per lens, how hot it is and what colour it
/// takes when hot. Relationship-derived patterns and global choreographies both produce one of these
/// (16 cells for Spider L/R, 8 for Spider C), and one consumer turns it into colours — so a new pattern
/// family is a new producer, never a new consumer contract.
/// </summary>
internal sealed class SpiderLensField
{
    internal float[] Heat { get; }
    internal SpiderLensColorSource[] Source { get; }

    internal SpiderLensField(int cells, SpiderLensColorSource fill)
    {
        Heat   = new float[cells];
        Source = new SpiderLensColorSource[cells];
        Array.Fill(Source, fill);
    }

    internal SpiderLensField(float[] heat, SpiderLensColorSource[] source)
    {
        Heat   = heat;
        Source = source;
    }

    /// <summary>Each lens blends from the background toward its own source by its heat; a cold lens is the background.</summary>
    internal RgbColor[] ToColors(Func<SpiderLensColorSource, RgbColor> resolve, SpiderLensColorSource background)
    {
        var bg     = resolve(background);
        var colors = new RgbColor[Heat.Length];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = RgbColor.Lerp(bg, resolve(Source[i]), Heat[i]);
        return colors;
    }
}

/// <summary>
/// How Spider R's lens activation and lens colours derive from Spider L's. Pure functions over
/// 8-cell arrays (fixture-local order), unit-testable without any engine; the engine decides which
/// side is "the base". Activation and colour are independent — each takes its own
/// <see cref="LensRelationship"/>.
/// </summary>
internal static class SpiderLensRelationships
{
    /// <param name="offsetHeat">The base pattern evaluated at its shifted phase — only called for Offset.</param>
    /// <param name="independentHeat">Spider R's own pattern — only called for Independent.</param>
    internal static float[] Activation(
        LensRelationship relationship, float[] baseHeat, Func<float[]> offsetHeat, Func<float[]> independentHeat) =>
        relationship switch
        {
            LensRelationship.Mirrored      => Mirror(baseHeat),
            LensRelationship.Complementary => baseHeat.Select(h => 1f - h).ToArray(),
            LensRelationship.Offset        => offsetHeat(),
            LensRelationship.Independent   => independentHeat(),
            _                              => (float[])baseHeat.Clone(),
        };

    internal static SpiderLensColorSource[] Colors(
        LensRelationship relationship, SpiderLensColorSource[] baseSource, int offsetSteps,
        SpiderLensColorSource[] independentSource) =>
        relationship switch
        {
            LensRelationship.Mirrored      => Mirror(baseSource),
            LensRelationship.Complementary => baseSource.Select(Complement).ToArray(),
            LensRelationship.Offset        => baseSource.Select(s => Rotate(s, offsetSteps)).ToArray(),
            LensRelationship.Independent   => independentSource,
            _                              => (SpiderLensColorSource[])baseSource.Clone(),
        };

    internal static T[] Mirror<T>(T[] cells)
    {
        var mirrored = new T[cells.Length];
        for (int i = 0; i < cells.Length; i++)
            mirrored[i] = cells[SpiderTopology.MirrorLocal(i)];
        return mirrored;
    }

    /// <summary>Primary ↔ Secondary (the pair a Complementary harmony puts opposite), Accent → Primary. Off and explicit colours are unchanged.</summary>
    internal static SpiderLensColorSource Complement(SpiderLensColorSource source) =>
        source.Kind != SpiderLensColorSourceKind.Palette
            ? source
            : SpiderLensColorSource.FromRole(source.Role switch
            {
                PaletteRole.Primary   => PaletteRole.Secondary,
                PaletteRole.Secondary => PaletteRole.Primary,
                _                     => PaletteRole.Primary,
            });

    /// <summary>Advances a palette role around Primary → Secondary → Accent → Primary. Off and explicit colours are unchanged.</summary>
    internal static SpiderLensColorSource Rotate(SpiderLensColorSource source, int steps) =>
        source.Kind != SpiderLensColorSourceKind.Palette
            ? source
            : SpiderLensColorSource.FromRole((PaletteRole)((((int)source.Role + steps) % 3 + 3) % 3));
}

/// <summary>
/// Reflecting walk of a scalar between two ends: a straight-line move of <c>delta</c> folded back at
/// each end (a triangle wave), so position is continuous through every reversal and a step larger than
/// the span still lands inside it. Direction is carried through the fold.
/// </summary>
internal static class TriangleWalk
{
    internal static (float Offset, int Direction) Step(float offset, int direction, float delta, float span)
    {
        if (span <= 0f) return (0f, direction);

        float period   = 2f * span;
        float unfolded = Math.Clamp(offset, 0f, span) + direction * delta;
        float m        = ((unfolded % period) + period) % period;

        bool reflected = m > span;
        return (reflected ? period - m : m, reflected ? -direction : direction);
    }
}
