namespace Aurora.Show;

/// <summary>
/// The physical 2×4 coordinate space of one Spider's eight lenses — Row 0 = Arm A (A1–A4),
/// Row 1 = Arm B (B1–B4), Col 0..3 = position within the arm. A small, reusable concept so
/// pattern generators reason about "row"/"column" once rather than each hand-rolling an
/// 8-slot lens-index table. Index 0..7 matches <see cref="Aurora.Rig.FixtureIntent.SegmentColors"/>
/// / <c>SpiderRenderer</c>'s lens order exactly: A1,A2,A3,A4,B1,B2,B3,B4.
/// </summary>
internal readonly record struct LensCoord(int Row, int Col);

internal static class SpiderLensLayout
{
    internal const int Rows = 2;
    internal const int Cols = 4;
    internal const int CellCount = Rows * Cols;

    internal static LensCoord CoordOf(int index) => new(index / Cols, index % Cols);

    internal static int IndexOf(int row, int col) => row * Cols + col;

    /// <summary>
    /// A traversal order across the full 8-lens space rather than two independent 4-lens halves:
    /// A1→A2→A3→A4→B4→B3→B2→B1, so a single runner can travel across both arms as one continuous
    /// path instead of resetting at the arm boundary.
    /// </summary>
    internal static readonly int[] SerpentinePath = [0, 1, 2, 3, 7, 6, 5, 4];
}
