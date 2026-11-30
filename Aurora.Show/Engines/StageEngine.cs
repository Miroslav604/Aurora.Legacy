namespace Aurora.Show;

internal sealed class StageEngine
{
    private readonly Random _rng;

    internal StageEngine() : this(new Random()) { }

    // Seedable overload exists solely so tests can get deterministic, reproducible output —
    // see Aurora.Show.Tests.StageEngineTests. Production code (ShowDirector) always uses the
    // parameterless constructor above.
    internal StageEngine(Random rng) => _rng = rng;

    internal StageComposition Plan(StageProfile profile, RigDefinition rig)
    {
        // Pass 1: every enabled fixture samples its own baseline independently — no group, no
        // shared roll. Keyed by fixture name so Coordination (pass 2) can look up a partner by
        // the same name an author would write in StageFixtureRules.CoordinatesWith.
        var own = new Dictionary<string, (float Value, float Fraction, StageFixtureRules Rules)>();
        foreach (var fixture in rig.Fixtures)
        {
            if (!profile.Fixtures.TryGetValue(fixture.Name, out var rules) || !rules.Enabled) continue;
            var (value, fraction) = SampleOwnBaseline(rules);
            own[fixture.Name] = (value, fraction, rules);
        }

        var fixtures = new Dictionary<Guid, StageFixtureState>();
        foreach (var fixture in rig.Fixtures)
        {
            if (!own.TryGetValue(fixture.Name, out var self))
            {
                fixtures[fixture.Id] = new StageFixtureState { IsActive = false };
                continue;
            }

            float value = self.Value;

            // Pass 2: Synchronized/Opposing override the independently-sampled value using the
            // partner's *fraction within its own envelope*, re-expressed against this fixture's
            // own envelope — so two fixtures with different bands still coordinate sensibly. A
            // missing, disabled, or unset partner falls back to the value pass 1 already sampled
            // — graceful degradation, not an error.
            if (self.Rules.Coordination != StageCoordination.Independent
                && self.Rules.CoordinatesWith is { Length: > 0 } partnerName
                && own.TryGetValue(partnerName, out var partner))
            {
                float lo = Math.Clamp(Math.Min(self.Rules.MinIntensity, self.Rules.MaxIntensity), 0f, 1f);
                float hi = Math.Clamp(Math.Max(self.Rules.MinIntensity, self.Rules.MaxIntensity), 0f, 1f);
                float fraction = self.Rules.Coordination == StageCoordination.Opposing
                    ? 1f - partner.Fraction
                    : partner.Fraction;
                value = lo + fraction * (hi - lo);
            }

            // Individual ceiling — a clamp-down only, independent of the combined room-brightness
            // budget (a separate, cross-fixture concept not yet built — M8).
            value = Math.Min(value, self.Rules.Ceiling);

            fixtures[fixture.Id] = new StageFixtureState
            {
                IsActive     = true,
                Intensity    = value,
                ColorWeights = self.Rules.ColorWeights,
                LensRoles    = self.Rules.LensRoles,
            };
        }

        // Pass 3: each colour-weighted fixture rolls which palette role it wears. The roll is part of the
        // composition, not of the colour map, so it is made when Stage composes and holds for as long as
        // this composition does: a Color layer that regenerates underneath changes what the role looks
        // like, never which role it is. (Same fixtures, same order and same draws the colour map used to
        // make, so a seeded run is unchanged.)
        foreach (var fixture in rig.Fixtures)
        {
            if (fixtures[fixture.Id] is { IsActive: true, LensRoles: null or { Count: 0 } } state)
                fixtures[fixture.Id] = state with { Role = PickRole(state.ColorWeights) };
        }

        return new StageComposition { Fixtures = fixtures };
    }

    // Fixed uses the authored Baseline (or the envelope's own midpoint, if none was authored) —
    // no randomness consumed. Random draws uniformly within [Min,Max], independently per fixture.
    // Fraction is this value's position within [Min,Max] (0 = Min, 1 = Max), used by Coordination
    // to re-express a partner's result against a possibly-different envelope.
    private (float Value, float Fraction) SampleOwnBaseline(StageFixtureRules rules)
    {
        float lo = Math.Clamp(Math.Min(rules.MinIntensity, rules.MaxIntensity), 0f, 1f);
        float hi = Math.Clamp(Math.Max(rules.MinIntensity, rules.MaxIntensity), 0f, 1f);

        float value = rules.Behavior == StageIntensityBehavior.Fixed
            ? Math.Clamp(rules.Baseline ?? (lo + hi) / 2f, lo, hi)
            : lo + (float)_rng.NextDouble() * (hi - lo);

        float fraction = hi > lo ? (value - lo) / (hi - lo) : 0.5f;
        return (value, fraction);
    }

    // Returns per-fixture color map, active set, master-dimmer level, and per-lens colors (for
    // fixtures whose rules set LensRoles) from a composition.
    internal (IReadOnlyDictionary<Guid, RgbColor> Colors,
              IReadOnlySet<Guid> Active,
              IReadOnlyDictionary<Guid, float> Intensities,
              IReadOnlyDictionary<Guid, IReadOnlyList<RgbColor>> SegmentColors) BuildColorMap(
        StageComposition composition, ColorPalette palette, RigDefinition rig)
    {
        var colors        = new Dictionary<Guid, RgbColor>();
        var active        = new HashSet<Guid>();
        var intensities   = new Dictionary<Guid, float>();
        var segmentColors = new Dictionary<Guid, IReadOnlyList<RgbColor>>();

        foreach (var fixture in rig.Fixtures)
        {
            if (!composition.Fixtures.TryGetValue(fixture.Id, out var state) || !state.IsActive) continue;

            active.Add(fixture.Id);
            intensities[fixture.Id] = state.Intensity;

            if (state.LensRoles is { Count: > 0 } roles)
            {
                // LensRoles takes priority over ColorWeights — see its own remarks on
                // StageFixtureRules. Colors still gets a representative entry (the first lens) so
                // anything that only ever reads the single-color map (Studio swatches, etc.)
                // shows something sensible rather than Black.
                var segments = ResolveSegments(roles, palette);
                segmentColors[fixture.Id] = segments;
                colors[fixture.Id]        = segments[0];
            }
            else
            {
                colors[fixture.Id] = ResolveRole(state.Role, palette);
            }
        }

        return (colors, active, intensities, segmentColors);
    }

    /// <summary>A fixture's lens colours from its lens roles — the one place roles become segment colours.</summary>
    internal static IReadOnlyList<RgbColor> ResolveSegments(IReadOnlyList<PaletteRole> roles, ColorPalette palette)
        => roles.Select(r => ResolveRole(r, palette)).ToArray();

    internal static RgbColor ResolveRole(PaletteRole role, ColorPalette palette) => role switch
    {
        PaletteRole.Primary   => palette.Primary,
        PaletteRole.Secondary => palette.Secondary,
        PaletteRole.Accent    => palette.Accent,
        _                     => palette.Primary,
    };

    // Weighted random pick among Primary/Secondary/Accent — the sole color mechanism now; every
    // fixture is independently authored, so a "split" or "alternating" look across a set of
    // fixtures is simply different ColorWeights on each one, not a shared pattern roll.
    private PaletteRole PickRole(ColorWeights cw)
    {
        float total = cw.Primary + cw.Secondary + cw.Accent;
        if (total <= 0f) return PaletteRole.Primary;

        float roll = (float)_rng.NextDouble() * total;
        if (roll < cw.Primary)                return PaletteRole.Primary;
        if (roll < cw.Primary + cw.Secondary) return PaletteRole.Secondary;
        return PaletteRole.Accent;
    }
}
