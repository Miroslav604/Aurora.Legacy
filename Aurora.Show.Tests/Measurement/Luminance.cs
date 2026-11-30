using System.Globalization;

namespace Aurora.Show.Tests.Measurement;

/// <summary>
/// S2 luminance study instruments. Everything here is experimental and lives in the test project: no production code is changed and
/// no correction exists outside this file. The strategies are applied to the <see cref="RigIntent"/> the real <see cref="ShowDirector"/>
/// produced, tick by tick, and measured; the director itself is never altered.
/// </summary>
/// <remarks>
/// <b>Four different things are called "brightness" in Aurora and they are not equivalent:</b>
/// <list type="number">
/// <item><b>HSV value</b> — the largest channel of a commanded colour. What ColorEngine's <c>Brightness</c> sets.</item>
/// <item><b>Linear-light luma (P0 model)</b> — commanded 0–1 treated as sRGB-encoded, decoded, then Rec. 709 weighted.</item>
/// <item><b>Commanded luma (budget model)</b> — Rec. 709 weights on the commanded values themselves, i.e. treating them as already
/// linear. This is what <see cref="RoomBrightnessModel"/> uses. The renderers send the commanded values to DMX with no curve, so this is
/// closer to the wire — but a fixture's own dimming curve is unknown.</item>
/// <item><b>Emitter-weighted luma</b> — the renderer's own RGBLA / RGBWA decomposition, each emitter weighted by an <i>assumed</i> relative
/// efficacy. The weights are guesses (no emitter has been measured) and exist to test sensitivity, not to predict the room.</item>
/// </list>
/// None of these is perceived room brightness. That needs a person and a lux meter.
/// </remarks>
internal static class LumModels
{
    internal static float HsvValue(RgbColor c) => MathF.Max(c.R, MathF.Max(c.G, c.B));

    /// <summary>Model 2 — the P0 proxy.</summary>
    internal static float LinearLight(RgbColor c) =>
        Perceptual.Luma(Perceptual.SrgbToLinear(c.R), Perceptual.SrgbToLinear(c.G), Perceptual.SrgbToLinear(c.B));

    /// <summary>Model 3 — what the room-brightness budget already uses.</summary>
    internal static float Commanded(RgbColor c) => RoomBrightnessModel.Luma(c);

    /// <summary>Assumed relative efficacy per unit drive. ASSUMPTION: Rec. 709 for R/G/B, between G and R for Lime and Amber, White high.</summary>
    internal sealed record Efficacy(float R, float G, float B, float Lime, float Amber, float White)
    {
        internal static readonly Efficacy Assumed = new(0.2126f, 0.7152f, 0.0722f, 0.60f, 0.35f, 0.85f);
        /// <summary>Sensitivity set: green (and lime) twice as efficacious, as the "green looks much brighter" observation suggests.</summary>
        internal static readonly Efficacy GreenHeavy = new(0.2126f, 1.4304f, 0.0722f, 1.00f, 0.35f, 0.85f);
    }

    /// <summary>Model 4 — through the renderer's decomposition for the fixture family.</summary>
    internal static float Emitter(RgbColor c, bool bar, Efficacy e)
    {
        if (bar)
        {
            var p = ColorMath.DecomposeToRgbwa(c);
            return e.R * p.R + e.G * p.G + e.B * p.B + e.White * p.White + e.Amber * p.Amber;
        }
        var m = ColorMath.DecomposeToRgbla(c);
        return e.R * m.R + e.G * m.G + e.B * m.B + e.Lime * m.Lime + e.Amber * m.Amber;
    }

    internal static float HueOf(RgbColor c)
    {
        float max = HsvValue(c), min = MathF.Min(c.R, MathF.Min(c.G, c.B)), d = max - min;
        if (d < 1e-5f) return 0f;
        float h = max == c.R ? ((c.G - c.B) / d) % 6f : max == c.G ? (c.B - c.R) / d + 2f : (c.R - c.G) / d + 4f;
        h *= 60f;
        return h < 0f ? h + 360f : h;
    }

    internal static float SatOf(RgbColor c) { float max = HsvValue(c); return max < 1e-5f ? 0f : (max - MathF.Min(c.R, MathF.Min(c.G, c.B))) / max; }
}

/// <summary>A measured unit: one wash, the spot, one spider, or one Pixel Bar zone (the same 17 units as the P0 harness).</summary>
internal sealed record LumUnit(string Name, Guid FixtureId, int Zone, string Family);

/// <summary>An experimental correction applied to a composed frame. Never used outside the test project.</summary>
internal abstract class LumStrategy
{
    internal string Id { get; }
    internal string Description { get; }
    /// <summary>Sum of |Δ multiplier| per second over the run, for strategies that keep a multiplier (a flutter measure).</summary>
    internal double FlutterSum, FlutterTime;
    protected LumStrategy(string id, string description) { Id = id; Description = description; }
    internal abstract IReadOnlyDictionary<Guid, FixtureIntent> Apply(RigIntent intent, RigDefinition rig, float dt);

    internal static bool Governed(FixtureInstance f) => RoomBrightnessModel.Governs(f);

    /// <summary>The colour luma a fixture is judged by: lens/zone mean for a Spider or the bar, else its colour. Commanded model.</summary>
    internal static float FixtureColourY(FixtureInstance f, FixtureIntent fi)
    {
        if ((f.ProfileId == FixtureProfileStore.SpiderProfileId || f.ProfileId == FixtureProfileStore.PixelBarProfileId) && fi.SegmentColors is { Count: > 0 } seg)
        {
            float n = f.ProfileId == FixtureProfileStore.PixelBarProfileId ? PixelBarPayload.PixelCount : SpiderLensLayout.CellCount;
            float sum = 0f;
            foreach (var c in seg) sum += LumModels.Commanded(c);
            return sum / n;
        }
        return LumModels.Commanded(fi.Color);
    }
}

internal sealed class NoCorrection : LumStrategy
{
    internal NoCorrection() : base("A", "No correction (the control).") { }
    internal override IReadOnlyDictionary<Guid, FixtureIntent> Apply(RigIntent intent, RigDefinition rig, float dt) => intent.Fixtures;
}

/// <summary>
/// B — palette-level compensation, simulated on the final colours: each colour's value is scaled (hue and saturation preserved) toward a
/// reference commanded luma, <c>k = (Lref / Y)^s</c>, never past V = 1. Applied to every colour a governed fixture carries, so it reaches the
/// same consumers a palette-level change would; it differs from a true palette change only in that interpolated colours are corrected after,
/// not before, they are interpolated. Dimmers are untouched.
/// </summary>
internal sealed class ColourScale : LumStrategy
{
    private readonly float _lref, _s;
    internal ColourScale(string id, string description, float lref, float s) : base(id, description) { _lref = lref; _s = s; }

    internal static RgbColor Scale(RgbColor c, float lref, float s)
    {
        float y = LumaCmd(c);
        if (y < 1e-4f) return c;
        float k = MathF.Min(MathF.Pow(lref / y, s), 1f / LumModels.HsvValue(c));
        return new RgbColor(c.R * k, c.G * k, c.B * k);
    }
    private static float LumaCmd(RgbColor c) => LumModels.Commanded(c);

    internal override IReadOnlyDictionary<Guid, FixtureIntent> Apply(RigIntent intent, RigDefinition rig, float dt)
    {
        var o = new Dictionary<Guid, FixtureIntent>(intent.Fixtures);
        foreach (var f in rig.Fixtures)
        {
            if (!Governed(f) || !o.TryGetValue(f.Id, out var fi) || !fi.IsActive || fi.RawChannels is not null) continue;
            o[f.Id] = fi with { Color = Scale(fi.Color, _lref, _s), SegmentColors = fi.SegmentColors?.Select(c => Scale(c, _lref, _s)).ToArray() };
        }
        return o;
    }
}

/// <summary>
/// C — post-Motion dimmer compensation, down-only: <c>m = min(1, (Lref / Y)^s)</c> on each fixture's master dimmer, Y the fixture's commanded colour
/// luma (lens / zone mean for a Spider or the bar, which have one dimmer). Optional smoothing of <c>m</c>: instant, instant attack with a release time,
/// or symmetric. Down-only with instant attack never exceeds Stage's dimmer; symmetric smoothing can overshoot while it follows a colour change.
/// </summary>
internal sealed class DimmerLevel : LumStrategy
{
    internal enum Smoothing { Instant, Release, Symmetric }
    private readonly float _lref, _s, _tau;
    private readonly Smoothing _mode;
    private readonly Dictionary<Guid, float> _m = new();

    internal DimmerLevel(string id, string description, float lref, float s, Smoothing mode, float tau = 0f) : base(id, description) { _lref = lref; _s = s; _mode = mode; _tau = tau; }

    internal override IReadOnlyDictionary<Guid, FixtureIntent> Apply(RigIntent intent, RigDefinition rig, float dt)
    {
        var o = new Dictionary<Guid, FixtureIntent>(intent.Fixtures);
        foreach (var f in rig.Fixtures)
        {
            if (!Governed(f) || !o.TryGetValue(f.Id, out var fi) || !fi.IsActive || fi.RawChannels is not null) continue;
            float y = FixtureColourY(f, fi);
            float target = y < 1e-4f ? 1f : MathF.Min(1f, MathF.Pow(_lref / y, _s));
            float m = _m.TryGetValue(f.Id, out var prev) ? prev : target;
            float a = _tau <= 0f ? 1f : 1f - MathF.Exp(-dt / _tau);
            float next = _mode switch
            {
                Smoothing.Instant   => target,
                Smoothing.Release   => target < m ? target : m + (target - m) * a,
                _                   => m + (target - m) * a,
            };
            FlutterSum += MathF.Abs(next - m); FlutterTime += dt;
            _m[f.Id] = next;
            o[f.Id] = fi with { Dimmer = fi.Dimmer * next };
        }
        return o;
    }
}

/// <summary>X2 — diagnostic only: every lit fixture at full dimmer, so what remains varies with hue, activity and Motion colour but not with Stage or Motion levels.</summary>
internal sealed class FullDimmer : LumStrategy
{
    internal FullDimmer() : base("X2", "Diagnostic: lit fixtures forced to full dimmer (variation from colour and activity only)") { }
    internal override IReadOnlyDictionary<Guid, FixtureIntent> Apply(RigIntent intent, RigDefinition rig, float dt)
    {
        var o = new Dictionary<Guid, FixtureIntent>(intent.Fixtures);
        foreach (var f in rig.Fixtures)
            if (Governed(f) && o.TryGetValue(f.Id, out var fi) && fi.IsActive && fi.Dimmer > 0f && fi.RawChannels is null) o[f.Id] = fi with { Dimmer = 1f };
        return o;
    }
}

/// <summary>D — the existing Room Brightness budget (the real <see cref="RoomBudgetEnforcer"/>) at a fixed cap: a peak limiter that cannot raise anything.</summary>
internal sealed class ExistingBudget : LumStrategy
{
    private readonly RoomBudgetEnforcer _enforcer = new();
    private readonly RoomBrightnessBudget _budget;
    private readonly HashSet<Guid> _none = new();
    internal ExistingBudget(string id, string description, float cap, float releaseSeconds) : base(id, description)
        => _budget = new RoomBrightnessBudget { Enabled = true, MaxBrightness = cap, ReleaseSeconds = releaseSeconds };
    internal override IReadOnlyDictionary<Guid, FixtureIntent> Apply(RigIntent intent, RigDefinition rig, float dt)
        => _enforcer.Apply(intent, rig, _budget, _none, dt).Fixtures;
}

internal sealed record LumRun(string Scenario, string Audio, int Seed, string Strategy, Dictionary<string, double> M, float[] SeriesT1, float[] SeriesT2);

internal static class LumRunner
{
    internal const double Duration = 960.0, Warmup = 60.0, Dt = 0.025, SampleInterval = 0.25;

    internal static List<LumUnit> BuildUnits(RigDefinition rig)
    {
        var units = new List<LumUnit>();
        foreach (var f in rig.Fixtures)
        {
            if (f.ProfileId == FixtureProfileStore.PixelBarProfileId)
                for (int z = 0; z < PixelBarPayload.PixelCount; z++) units.Add(new LumUnit($"PB{z + 1}", f.Id, z, "bar"));
            else if (RoomBrightnessModel.Governs(f))
                units.Add(new LumUnit(f.Name, f.Id, -1, f.ProfileId == FixtureProfileStore.SpiderProfileId ? "spider" : f.ProfileId == FixtureProfileStore.SpotProfileId ? "spot" : "wash"));
        }
        return units;
    }

    /// <summary>Per-unit linear-light output (P0 model) in a frame: colour × master dimmer; a Spider is the mean over its lenses.</summary>
    internal static void UnitY(List<LumUnit> units, IReadOnlyDictionary<Guid, FixtureIntent> fx, float[] y, Func<RgbColor, bool, float> model)
    {
        for (int k = 0; k < units.Count; k++)
        {
            var u = units[k];
            var fi = fx[u.FixtureId];
            if (!fi.IsActive || fi.Dimmer <= 0f) { y[k] = 0f; continue; }
            bool bar = u.Family == "bar";
            if (u.Zone >= 0)
            {
                var c = fi.SegmentColors is { } z ? (u.Zone < z.Count ? z[u.Zone] : RgbColor.Black) : fi.Color;
                y[k] = model(c, bar) * fi.Dimmer;
            }
            else if (u.Family == "spider" && fi.SegmentColors is { Count: > 0 } lenses)
            {
                float s = 0f; foreach (var c in lenses) s += model(c, false);
                y[k] = s / lenses.Count * fi.Dimmer;
            }
            else y[k] = model(fi.Color, false) * fi.Dimmer;
        }
    }

    internal static float Pct(float[] sorted, double p) => sorted.Length == 0 ? 0f : sorted[(int)Math.Clamp(Math.Round(p * (sorted.Length - 1)), 0, sorted.Length - 1)];

    /// <summary>
    /// One director run, many strategies. The director is driven once; each strategy sees the same composed frame each tick and keeps its own state.
    /// </summary>
    internal static List<LumRun> Run(Scenario scenario, AudioCondition audio, int seed, Func<float, IReadOnlyList<LumStrategy>> makeStrategies, Func<float> budgetCap)
    {
        var rig = RigDefinition.CreateDefaultRig();
        var units = BuildUnits(rig);
        var director = new ShowDirector(rig, seed);
        scenario.Setup(director, rig);

        float cap = budgetCap();
        var strategies = makeStrategies(cap);
        int n = strategies.Count, u = units.Count;
        int ticks = (int)Math.Round(Duration / Dt), perSample = (int)Math.Round(SampleInterval / Dt);
        int samples = ticks / perSample;
        var t0 = new DateTimeOffset(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        var defaultBudget = new RoomBrightnessBudget();

        var t1 = new float[n][]; var t2 = new float[n][]; var t3 = new float[n][]; var t3g = new float[n][];
        var spread = new List<float>[n]; var unitL = new float[n][]; var prevL = new float[n][];
        var maxTickDL = new float[n]; var maxTickRel = new float[n]; var tickDLs = new List<float>[n];
        var prevT1 = new float[n]; var ceilingTicks = new int[n]; var maxHue = new float[n]; var satDelta = new double[n]; var satN = new long[n];
        var maxDimmer = new float[n]; var chanOver = new int[n]; var measuredTicks = 0;
        var series1 = new List<float>[n]; var series2 = new List<float>[n]; var barSpread = new List<float>[n]; var lensSpread = new List<float>[n];
        for (int i = 0; i < n; i++)
        {
            t1[i] = new float[samples]; t2[i] = new float[samples]; t3[i] = new float[samples]; t3g[i] = new float[samples];
            barSpread[i] = new(); lensSpread[i] = new(); spread[i] = new(); unitL[i] = new float[u]; prevL[i] = new float[u]; tickDLs[i] = new(); series1[i] = new(); series2[i] = new();
        }
        var y1 = new float[u]; var y3 = new float[u]; var y3g = new float[u];

        for (int tick = 0; tick < ticks; tick++)
        {
            double t = tick * Dt;
            var snapshot = SyntheticAudio.At(audio, t, Dt);
            var intent = director.Tick(new ShowContext { Now = t0.AddTicks((long)(t * TimeSpan.TicksPerSecond)), Audio = snapshot });
            bool measured = t >= Warmup;
            bool sampleTick = tick % perSample == perSample - 1;
            int s = tick / perSample;
            if (measured) measuredTicks++;

            for (int i = 0; i < n; i++)
            {
                var fx = strategies[i].Apply(intent, rig, (float)Dt);
                UnitY(units, fx, y1, (c, bar) => LumModels.LinearLight(c));
                float tot1 = 0f; for (int k = 0; k < u; k++) tot1 += y1[k];

                if (measured)
                {
                    // per-tick continuity: per-unit lightness change and total relative change
                    for (int k = 0; k < u; k++)
                    {
                        float L = Perceptual.LStar(y1[k]);
                        if (tick > 0) { float d = MathF.Abs(L - prevL[i][k]); if (d > maxTickDL[i]) maxTickDL[i] = d; }
                        prevL[i][k] = L;
                    }
                    if (tick > 0) { float rel = MathF.Abs(tot1 - prevT1[i]); if (rel > maxTickRel[i]) maxTickRel[i] = rel; }

                    // ceilings / gamut
                    foreach (var f in rig.Fixtures)
                    {
                        if (!RoomBrightnessModel.Governs(f)) continue;
                        var a = intent.Fixtures[f.Id]; var b = fx[f.Id];
                        if (b.Dimmer > a.Dimmer + 1e-5f) { ceilingTicks[i]++; }
                        if (b.IsActive && b.Dimmer > maxDimmer[i]) maxDimmer[i] = b.Dimmer;
                        if (b.IsActive && (LumModels.HsvValue(b.Color) > 1.0001f || (b.SegmentColors?.Any(c => LumModels.HsvValue(c) > 1.0001f) ?? false))) chanOver[i]++;
                    }
                }
                prevT1[i] = tot1;

                if (sampleTick && s < samples)
                {
                    t1[i][s] = tot1;
                    t2[i][s] = RoomBrightnessModel.Estimate(fx, rig, defaultBudget);
                    UnitY(units, fx, y3, (c, bar) => LumModels.Emitter(c, bar, LumModels.Efficacy.Assumed));
                    UnitY(units, fx, y3g, (c, bar) => LumModels.Emitter(c, bar, LumModels.Efficacy.GreenHeavy));
                    float w3 = 0f, w3g = 0f;
                    for (int k = 0; k < u; k++)
                    {
                        float wgt = RoomBrightnessModel.WeightOf(rig.Fixtures.First(f => f.Id == units[k].FixtureId), defaultBudget) / (units[k].Zone >= 0 ? PixelBarPayload.PixelCount : 1);
                        w3 += y3[k] * wgt; w3g += y3g[k] * wgt;
                    }
                    float totalW = RoomBrightnessModel.TotalWeight(rig, defaultBudget);
                    t3[i][s] = w3 / totalW; t3g[i][s] = w3g / totalW;

                    if (measured)
                    {
                        // per-fixture consistency among lit washes (colour × dimmer), the quantity an observer compares between two similar lamps
                        var lit = new List<float>();
                        for (int k = 0; k < u; k++) if (units[k].Family == "wash" && y1[k] > 1e-3f) lit.Add(y1[k]);
                        if (lit.Count >= 2) spread[i].Add(lit.Max() / lit.Min());
                        var zones = new List<float>(); for (int k = 0; k < u; k++) if (units[k].Family == "bar" && y1[k] > 1e-3f) zones.Add(y1[k]);
                        if (zones.Count >= 2) barSpread[i].Add(zones.Max() / zones.Min());
                        foreach (var sp in rig.Fixtures.Where(q => q.ProfileId == FixtureProfileStore.SpiderProfileId))
                        {
                            var sf = fx[sp.Id];
                            if (!sf.IsActive || sf.Dimmer <= 0f || sf.SegmentColors is not { Count: > 1 } lens) continue;
                            var ly = lens.Select(LumModels.Commanded).Where(v => v > 1e-3f).ToList();
                            if (ly.Count >= 2) lensSpread[i].Add(ly.Max() / ly.Min());
                        }

                        // colour fidelity against the uncorrected frame
                        foreach (var f in rig.Fixtures)
                        {
                            if (!RoomBrightnessModel.Governs(f)) continue;
                            var a = intent.Fixtures[f.Id]; var b = fx[f.Id];
                            if (!a.IsActive || !b.IsActive || a.Dimmer <= 0f || b.Dimmer <= 0f || LumModels.HsvValue(a.Color) < 0.05f || LumModels.HsvValue(b.Color) < 0.05f) continue;
                            float dh = Perceptual.HueDistance(LumModels.HueOf(a.Color), LumModels.HueOf(b.Color));
                            if (LumModels.SatOf(a.Color) > 0.15f && dh > maxHue[i]) maxHue[i] = dh;
                            satDelta[i] += LumModels.SatOf(b.Color) - LumModels.SatOf(a.Color); satN[i]++;
                        }
                        series1[i].Add(tot1); series2[i].Add(t2[i][s]);
                    }
                }
            }
        }

        int first = (int)Math.Ceiling(Warmup / SampleInterval);
        var runs = new List<LumRun>();
        for (int i = 0; i < n; i++)
        {
            var m = new Dictionary<string, double>();
            void Ratio(string key, float[] arr)
            {
                var v = arr.Skip(first).Where(x => x > 1e-4f).OrderBy(x => x).ToArray();
                if (v.Length == 0) { m[key + ".maxOverMin"] = 0; m[key + ".p95OverP5"] = 0; m[key + ".cv"] = 0; m[key + ".mean"] = 0; return; }
                double mean = v.Average(), sd = Math.Sqrt(v.Average(x => (x - mean) * (x - mean)));
                m[key + ".maxOverMin"] = v[^1] / v[0];
                m[key + ".p95OverP5"] = Pct(v, 0.95) / Math.Max(Pct(v, 0.05), 1e-9f);
                m[key + ".cv"] = sd / mean;
                m[key + ".mean"] = mean;
            }
            Ratio("T1", t1[i]); Ratio("T2", t2[i]); Ratio("T3", t3[i]); Ratio("T3g", t3g[i]);
            m["T2.max"] = t2[i].Skip(first).Max();
            var sp = spread[i].OrderBy(x => x).ToArray();
            m["washSpread.median"] = sp.Length == 0 ? 0 : Pct(sp, 0.5); m["washSpread.p90"] = sp.Length == 0 ? 0 : Pct(sp, 0.9);
            var bs = barSpread[i].OrderBy(x => x).ToArray(); var ls = lensSpread[i].OrderBy(x => x).ToArray();
            m["barZoneSpread.median"] = bs.Length == 0 ? 0 : Pct(bs, 0.5); m["lensSpread.median"] = ls.Length == 0 ? 0 : Pct(ls, 0.5);
            m["tick.maxDL"] = maxTickDL[i]; m["tick.maxRel"] = maxTickRel[i];
            var oneSec = new List<float>(); int w = (int)Math.Round(1.0 / SampleInterval);
            double meanT1 = m["T1.mean"];
            for (int k = first; k + w < samples; k++) oneSec.Add((float)(Math.Abs(t1[i][k + w] - t1[i][k]) / Math.Max(meanT1, 1e-9)));
            oneSec.Sort(); m["oneSec.rel.p99"] = oneSec.Count == 0 ? 0 : Pct(oneSec.ToArray(), 0.99); m["oneSec.rel.max"] = oneSec.Count == 0 ? 0 : oneSec[^1];
            m["flutter.perSec"] = strategies[i].FlutterTime > 0 ? strategies[i].FlutterSum / (strategies[i].FlutterTime / Math.Max(1, rig.Fixtures.Count(RoomBrightnessModel.Governs))) : 0;
            m["ceiling.dimmerRaisedTicks"] = ceilingTicks[i]; m["gamut.over1Ticks"] = chanOver[i]; m["maxDimmer"] = maxDimmer[i];
            m["fidelity.maxHueShiftDeg"] = maxHue[i]; m["fidelity.meanSatDelta"] = satN[i] == 0 ? 0 : satDelta[i] / satN[i];
            m["budgetCap"] = cap;
            runs.Add(new LumRun(scenario.Id, audio.ToString(), seed, strategies[i].Id, m, series1[i].ToArray(), series2[i].ToArray()));
        }
        return runs;
    }

    /// <summary>The median uncorrected room estimate for a run — the cap the existing-budget strategy is tried at.</summary>
    internal static float MedianEstimate(Scenario scenario, AudioCondition audio, int seed)
    {
        var rig = RigDefinition.CreateDefaultRig();
        var director = new ShowDirector(rig, seed);
        scenario.Setup(director, rig);
        var t0 = new DateTimeOffset(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        var b = new RoomBrightnessBudget();
        var est = new List<float>();
        int ticks = (int)Math.Round(Duration / Dt), per = (int)Math.Round(SampleInterval / Dt);
        for (int tick = 0; tick < ticks; tick++)
        {
            double t = tick * Dt;
            var intent = director.Tick(new ShowContext { Now = t0.AddTicks((long)(t * TimeSpan.TicksPerSecond)), Audio = SyntheticAudio.At(audio, t, Dt) });
            if (t >= Warmup && tick % per == per - 1) est.Add(RoomBrightnessModel.Estimate(intent.Fixtures, rig, b));
        }
        est.Sort();
        return est.Count == 0 ? 0.05f : est[est.Count / 2];
    }

    internal static IReadOnlyList<LumStrategy> Strategies(float cap) =>
    [
        new NoCorrection(),
        new ColourScale("B1", "Palette-level, equalise: scale colour value toward Lref=0.20 (s=1), never past V=1", 0.20f, 1f),
        new ColourScale("B2", "Palette-level, half-strength: Lref=0.30, s=0.5", 0.30f, 0.5f),
        new DimmerLevel("C1", "Post-Motion dimmer, instant: Lref=0.25, s=1, down-only", 0.25f, 1f, DimmerLevel.Smoothing.Instant),
        new DimmerLevel("C2", "Post-Motion dimmer, instant attack + 2 s release", 0.25f, 1f, DimmerLevel.Smoothing.Release, 2f),
        new DimmerLevel("C3", "Post-Motion dimmer, symmetric 2 s smoothing (can overshoot)", 0.25f, 1f, DimmerLevel.Smoothing.Symmetric, 2f),
        new DimmerLevel("C4", "Post-Motion dimmer, half-strength: Lref=0.30, s=0.5, 2 s release", 0.30f, 0.5f, DimmerLevel.Smoothing.Release, 2f),
        new ColourScale("X1", "Diagnostic: colour luma equalised (Lref=0.05, s=1) so only Stage/Motion levels and activity vary", 0.05f, 1f),
        new FullDimmer(),
        new ExistingBudget("D1", "Existing Room Budget at the uncorrected median estimate, 0.25 s release", cap, 0.25f),
        new ExistingBudget("D2", "Existing Room Budget at the uncorrected median estimate, 2 s release", cap, 2f),
    ];

    internal static string F(double v, string fmt = "0.00") => v.ToString(fmt, CultureInfo.InvariantCulture);
}
