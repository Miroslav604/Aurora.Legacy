namespace Aurora.Show;

/// <summary>
/// The limits Motion must respect while Stage is mid-blend: for each fixture, the stricter of the two looks' rules. Motion modulates within a
/// fixture's Min/Max/Ceiling, so while one look blends into another it may not exceed what either permits.
/// </summary>
internal static class StageLimits
{
    /// <summary>
    /// Pointwise stricter limits of the look on stage (<paramref name="current"/>) and the one blending in (<paramref name="next"/>): the lower Max and
    /// Ceiling, the higher Min. A fixture only one of them lights keeps that one's rules (the other lights nothing there to limit). Coordination — which
    /// decides whether Motion inverts a fixture's waveform — follows the look on stage. The room budget is not a limit and is dropped.
    /// </summary>
    internal static StageProfile Stricter(StageProfile current, StageProfile next)
    {
        var fixtures = new Dictionary<string, StageFixtureRules>(current.Fixtures);
        foreach (var (name, n) in next.Fixtures)
        {
            if (!fixtures.TryGetValue(name, out var c)) { fixtures[name] = n; continue; }
            fixtures[name] = c with
            {
                MinIntensity = MathF.Max(c.MinIntensity, n.MinIntensity),
                MaxIntensity = MathF.Min(c.MaxIntensity, n.MaxIntensity),
                Ceiling      = MathF.Min(c.Ceiling, n.Ceiling),
                Enabled      = c.Enabled || n.Enabled,
            };
        }
        return current with { Name = current.Name + "|" + next.Name, Fixtures = fixtures, Budget = null };
    }
}
