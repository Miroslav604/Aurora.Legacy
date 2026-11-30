namespace Aurora.Show;

/// <summary>
/// The weighted approximation of how much light a rig's output puts in the room. Pure functions, no
/// state: a rough, explainable estimate, deliberately not a photometric simulation.
/// </summary>
/// <remarks>
/// A fixture contributes <c>weight × master dimmer × light carried by its colours</c>; a Spider (lens by lens) and the Pixel Bar (zone by zone) do that
/// lens by lens. The result is normalised by the rig's total weight, so a whole rig at full white is 1.0.
/// Lasers and the haze machine are outside the model (a laser's brightness lives in its bank bytes, not a
/// dimmer; the hazer emits no light) and are never scaled.
/// </remarks>
public static class RoomBrightnessModel
{
    // Rec. 709 relative luminance: how much visible light each colour channel carries. Green is most of it
    // and blue least, so a saturated blue or red wash counts for far less than a white one.
    private const float LumaR = 0.2126f, LumaG = 0.7152f, LumaB = 0.0722f;

    /// <summary>Visible light carried by a colour, [0..1] for a colour in range.</summary>
    internal static float Luma(RgbColor c) => LumaR * c.R + LumaG * c.G + LumaB * c.B;

    /// <summary>True for the families the budget governs: the ones that emit controllable room light on a master dimmer.</summary>
    public static bool Governs(FixtureInstance fixture) =>
        fixture.ProfileId is FixtureProfileStore.WashProfileId
                          or FixtureProfileStore.SpotProfileId
                          or FixtureProfileStore.SpiderProfileId
                          or FixtureProfileStore.PixelBarProfileId;

    public static float WeightOf(FixtureInstance fixture, RoomBrightnessBudget budget)
    {
        if (budget.FixtureWeights.TryGetValue(fixture.Name, out var overridden))
            return Math.Max(0f, overridden);

        return Math.Max(0f, fixture.ProfileId switch
        {
            FixtureProfileStore.WashProfileId   => budget.WashWeight,
            FixtureProfileStore.SpotProfileId   => budget.SpotWeight,
            FixtureProfileStore.SpiderProfileId => budget.SpiderWeight,
            FixtureProfileStore.PixelBarProfileId => budget.PixelBarWeight,
            _                                   => 0f,
        });
    }

    /// <summary>The weight of the whole rig — what "everything at full white" adds up to.</summary>
    internal static float TotalWeight(RigDefinition rig, RoomBrightnessBudget budget) =>
        rig.Fixtures.Where(Governs).Sum(f => WeightOf(f, budget));

    /// <summary>One fixture's un-normalised contribution. Inactive, dark, or zero-dimmer fixtures contribute exactly zero.</summary>
    internal static float Contribution(FixtureInstance fixture, FixtureIntent intent, RoomBrightnessBudget budget)
    {
        if (!intent.IsActive || !Governs(fixture)) return 0f;

        float dimmer = Math.Clamp(intent.Dimmer, 0f, 1f);
        if (dimmer <= 0f) return 0f;

        float weight = WeightOf(fixture, budget);

        switch (fixture.ProfileId)
        {
            case FixtureProfileStore.SpiderProfileId:
            {
                // Per lens: eight small sources, each an eighth of the fixture's weight. A lens the
                // fixture has no colour for is dark.
                float lit = 0f;
                for (int i = 0; i < SpiderLensLayout.CellCount; i++)
                {
                    var lens = intent.SegmentColors is { } segments
                        ? (i < segments.Count ? segments[i] : RgbColor.Black)
                        : intent.Color;
                    lit += Math.Max(0f, Luma(lens));
                }
                return weight * dimmer * lit / SpiderLensLayout.CellCount;
            }

            case FixtureProfileStore.PixelBarProfileId:
            {
                // Per zone, like the Spider's lenses: eight sources, each an eighth of the fixture's weight, lit by the
                // colour the zone actually carries - so one lit zone counts for an eighth of a solid bar and a dark zone
                // for nothing. UV rides the same master dimmer and adds a little visible light of its own, as the Wash's
                // does, per zone because the Rig page can set it per zone (SegmentUv).
                float lit = 0f, uv = 0f;
                for (int i = 0; i < PixelBarPayload.PixelCount; i++)
                {
                    var zone = intent.SegmentColors is { } segments
                        ? (i < segments.Count ? segments[i] : RgbColor.Black)
                        : intent.Color;
                    lit += Math.Max(0f, Luma(zone));
                    uv  += Math.Clamp(intent.SegmentUv is { } zoneUv && i < zoneUv.Count ? zoneUv[i] : intent.UV, 0f, 1f);
                }
                return weight * dimmer * (lit + budget.UvWeight * uv) / PixelBarPayload.PixelCount;
            }

            case FixtureProfileStore.WashProfileId:
                // UV rides the same master dimmer and adds a little visible light of its own.
                return weight * dimmer * (Math.Max(0f, Luma(intent.Color)) + budget.UvWeight * Math.Clamp(intent.UV, 0f, 1f));

            default:
                return weight * dimmer * Math.Max(0f, Luma(intent.Color));
        }
    }

    /// <summary>
    /// The estimated combined brightness of <paramref name="fixtures"/>, as a fraction of the whole rig at
    /// full white. Fixtures in <paramref name="exempt"/> are not counted.
    /// </summary>
    internal static float Estimate(
        IReadOnlyDictionary<Guid, FixtureIntent> fixtures, RigDefinition rig, RoomBrightnessBudget budget,
        IReadOnlySet<Guid>? exempt = null)
    {
        float total = TotalWeight(rig, budget);
        if (total <= 0f) return 0f;

        float sum = 0f;
        foreach (var fixture in rig.Fixtures)
        {
            if (exempt?.Contains(fixture.Id) == true) continue;
            if (fixtures.TryGetValue(fixture.Id, out var intent) && intent.RawChannels is null)
                sum += Contribution(fixture, intent, budget);
        }
        return sum / total;
    }
}

/// <summary>
/// The one place the room budget is enforced. <c>ShowDirector</c> runs it on the final output of each tick —
/// after Stage, Color and Motion have composed it and Effects have been applied — and what it returns is what
/// reaches Rig. It only ever scales master dimmers <i>down</i>, all by the same factor, so it keeps each
/// fixture's colours, patterns, suppression and arms, and never lights anything.
/// </summary>
/// <remarks>
/// <para>
/// <b>Exemptions, stated rather than implied.</b> Three kinds of output are neither counted nor scaled:
/// (1) fixtures a manual effect <i>forces</i> — a white strobe burst, or UV lighting a wash Stage left dark —
/// because that light belongs to the operator's action, not to the show; (2) fixtures carrying a raw-channel
/// override, which the renderer ignores the dimmer for; (3) lasers and haze, outside the model entirely.
/// Blackout needs no exemption: it is already all dark. UV that rides a wash the show lit shares that wash's
/// master dimmer, so it is reduced with it when over budget.
/// </para>
/// <para>
/// The scale is computed from the composed output each tick, never from the previous scaled output, so it
/// cannot feed back on itself. It drops at once (the budget is never exceeded) and eases back up over
/// <see cref="RoomBrightnessBudget.ReleaseSeconds"/>.
/// </para>
/// </remarks>
internal sealed class RoomBudgetEnforcer
{
    private float _scale = 1f;

    /// <summary>The factor applied on the last tick; 1 means untouched.</summary>
    internal float Scale => _scale;

    /// <summary>The estimate of the last tick's output before scaling. Zero while the budget is off.</summary>
    internal float Estimate { get; private set; }

    internal RigIntent Apply(
        RigIntent intent, RigDefinition rig, RoomBrightnessBudget? budget,
        IReadOnlySet<Guid> exempt, float deltaSeconds)
    {
        if (budget is not { Enabled: true })
        {
            _scale   = 1f;
            Estimate = 0f;
            return intent;
        }

        Estimate = RoomBrightnessModel.Estimate(intent.Fixtures, rig, budget, exempt);

        float max    = Math.Clamp(budget.MaxBrightness, 0f, 1f);
        float target = Estimate <= max || Estimate <= 0f ? 1f : max / Estimate;

        if (target <= _scale || budget.ReleaseSeconds <= 0f)
            _scale = target;
        else
            _scale = Math.Min(target, _scale + Math.Max(0f, deltaSeconds) / budget.ReleaseSeconds);

        if (_scale >= 1f) return intent;

        var scaled = new Dictionary<Guid, FixtureIntent>(intent.Fixtures);
        foreach (var fixture in rig.Fixtures)
        {
            if (!RoomBrightnessModel.Governs(fixture) || exempt.Contains(fixture.Id)) continue;
            if (!scaled.TryGetValue(fixture.Id, out var fi) || !fi.IsActive || fi.RawChannels is not null) continue;

            scaled[fixture.Id] = fi with { Dimmer = fi.Dimmer * _scale };
        }
        return intent with { Fixtures = scaled };
    }
}
