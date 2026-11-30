namespace Aurora.Show.Tests.Measurement;

/// <summary>One thing to simulate: how to put a <see cref="ShowDirector"/> into the state under test. Setup uses only the director's own
/// entry points (<c>SetVibeFromAnyPhase</c>, <c>SetProfileOverrides</c>); it changes no production code or catalog.</summary>
internal sealed record Scenario(
    string Id, string Name, string Group, Action<ShowDirector, RigDefinition> Setup,
    IReadOnlySet<string>? Permitted, float DimmerCap, string Description);

/// <summary>
/// What a run records, flat and preallocated: per sample (default 4 Hz) each measured unit's linear luminance and the OKLab of its undimmed
/// colour, the two layers' blend progress, the live palette's hues, the budget model's room estimate; and per-tick continuity and compliance
/// counters. Built from the composed <see cref="RigIntent"/> the director returns — never from profile settings.
/// </summary>
internal sealed class RunRecord
{
    public string Scenario = "", Audio = "";
    public int    Seed;
    public double Dt, SampleInterval, WarmupSeconds;
    public int    Samples, Units;
    public string[] UnitNames = [];

    public float[] Y = [];            // [Samples * Units]  relative luminance of the unit's output (colour × dimmer, linear light)
    public float[] Lab = [];          // [Samples * Units * 3] OKLab of the unit's undimmed colour
    public float[] ColorProgress = [], StageProgress = [], Estimate = [], PrimaryHue = [], SecondaryHue = [];
    public bool[]  Handover = [];

    // Per tick, after warm-up.
    public int   Ticks, SnapTicks;
    public float MaxTickDL, MaxTickDE;
    // Compliance, after warm-up.
    public long  ForbiddenActiveTicks, EffectTicks;
    public int   ForcedBlendSamples;
    public float MaxDimmer, MaxEstimate;
    public ulong Hash;
}

/// <summary>Runs a scenario headless through the real <see cref="ShowDirector"/> and records its output.</summary>
internal static class Recorder
{
    /// <summary>Per-tick continuity thresholds (provisional): a lightness jump larger than this, or a colour step larger than this OKLab distance, within one tick, counts as a snap.</summary>
    internal const float SnapLStar = 4f, SnapDeltaE = 0.02f;

    private sealed record Unit(string Name, Guid FixtureId, int Zone, string Profile);

    internal static RunRecord Run(
        Scenario scenario, AudioCondition audio, int seed,
        double durationSeconds = 960.0, double sampleInterval = 0.25, double dt = 0.025, double warmupSeconds = 60.0)
    {
        var rig       = RigDefinition.CreateDefaultRig();
        var units     = BuildUnits(rig);
        int u         = units.Count;
        int perSample = (int)Math.Round(sampleInterval / dt);
        int ticks     = (int)Math.Round(durationSeconds / dt);
        int samples   = ticks / perSample;

        var rec = new RunRecord
        {
            Scenario = scenario.Id, Audio = audio.ToString(), Seed = seed, Dt = dt, SampleInterval = sampleInterval,
            WarmupSeconds = warmupSeconds, Samples = samples, Units = u, UnitNames = [.. units.Select(x => x.Name)],
            Y = new float[samples * u], Lab = new float[samples * u * 3],
            ColorProgress = new float[samples], StageProgress = new float[samples], Estimate = new float[samples],
            PrimaryHue = new float[samples], SecondaryHue = new float[samples], Handover = new bool[samples],
        };

        var director = new ShowDirector(rig, seed);
        scenario.Setup(director, rig);

        var y = new float[u]; var yPrev = new float[u]; var lab = new float[u * 3]; var labPrev = new float[u * 3];
        bool havePrev = false;
        var t0 = new DateTimeOffset(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        ulong hash = 14695981039346656037UL;
        var budget   = new RoomBrightnessBudget();
        var governed = rig.Fixtures.Where(RoomBrightnessModel.Governs).ToList();

        for (int i = 0; i < ticks; i++)
        {
            double t = i * dt;
            var snapshot = SyntheticAudio.At(audio, t, dt);
            var intent   = director.Tick(new ShowContext { Now = t0.AddTicks((long)(t * TimeSpan.TicksPerSecond)), Audio = snapshot });

            Capture(intent, units, y, lab);
            bool measured = t >= warmupSeconds;

            if (measured)
            {
                rec.Ticks++;
                if (havePrev)
                {
                    bool snap = false;
                    for (int k = 0; k < u; k++)
                    {
                        float dl = MathF.Abs(Perceptual.LStar(y[k]) - Perceptual.LStar(yPrev[k]));
                        if (dl > rec.MaxTickDL) rec.MaxTickDL = dl;
                        if (dl > SnapLStar) snap = true;
                        if (y[k] > 1e-3f && yPrev[k] > 1e-3f)
                        {
                            float de = Perceptual.DeltaE(lab[k * 3], lab[k * 3 + 1], lab[k * 3 + 2], labPrev[k * 3], labPrev[k * 3 + 1], labPrev[k * 3 + 2]);
                            if (de > rec.MaxTickDE) rec.MaxTickDE = de;
                            if (de > SnapDeltaE) snap = true;
                        }
                    }
                    if (snap) rec.SnapTicks++;
                }

                // Compliance on the composed intent.
                foreach (var f in governed)
                {
                    var fi = intent.Fixtures[f.Id];
                    if (!fi.IsActive) continue;
                    if (scenario.Permitted is { } allowed && !allowed.Contains(f.Name)) rec.ForbiddenActiveTicks++;
                    if (fi.Dimmer > rec.MaxDimmer) rec.MaxDimmer = fi.Dimmer;
                }
                foreach (var f in rig.Fixtures)
                {
                    var fi = intent.Fixtures[f.Id];
                    if (fi.Laser is not null || (fi.Atmosphere?.Pump ?? 0f) > 0f || fi.UV > 0f || fi.Strobe > 0f) { rec.EffectTicks++; break; }
                }
            }

            if (i % perSample == perSample - 1)
            {
                int s = i / perSample;
                if (s < samples)
                {
                    Array.Copy(y, 0, rec.Y, s * u, u);
                    Array.Copy(lab, 0, rec.Lab, s * u * 3, u * 3);

                    var status = director.BuildStatus(snapshot);
                    rec.ColorProgress[s] = status.ColorTransitionProgress;
                    rec.StageProgress[s] = status.StageTransitionProgress;
                    rec.Handover[s]      = status.HandoverActive;
                    if (measured && status.HandoverActive) rec.ForcedBlendSamples++;
                    if (measured && status.ActiveEffects.Count > 0) rec.EffectTicks++;

                    float est = RoomBrightnessModel.Estimate(intent.Fixtures, rig, budget);
                    rec.Estimate[s] = est;
                    if (measured && est > rec.MaxEstimate) rec.MaxEstimate = est;

                    if (director.GetCurrentPalette() is { } pal)
                    {
                        rec.PrimaryHue[s]   = pal.Palette.PrimaryHue;
                        rec.SecondaryHue[s] = pal.Palette.SecondaryHue;
                    }
                    for (int k = 0; k < u; k++) hash = Mix(Mix(hash, y[k]), lab[k * 3]);
                }
            }

            (y, yPrev) = (yPrev, y);
            (lab, labPrev) = (labPrev, lab);
            havePrev = true;
        }

        rec.Hash = hash;
        return rec;
    }

    private static ulong Mix(ulong h, float f) { h ^= (uint)BitConverter.SingleToInt32Bits(f); return h * 1099511628211UL; }

    private static List<Unit> BuildUnits(RigDefinition rig)
    {
        var units = new List<Unit>();
        foreach (var f in rig.Fixtures)
        {
            if (f.ProfileId == FixtureProfileStore.PixelBarProfileId)
                for (int z = 0; z < PixelBarPayload.PixelCount; z++) units.Add(new Unit($"PB{z + 1}", f.Id, z, f.ProfileId));
            else if (RoomBrightnessModel.Governs(f))
                units.Add(new Unit(f.Name, f.Id, -1, f.ProfileId));
        }
        return units;
    }

    /// <summary>One unit's linear radiance and undimmed colour: a wash/spot by its colour, a Spider by the mean of its lenses, a Pixel Bar zone by its segment.</summary>
    private static void Capture(RigIntent intent, List<Unit> units, float[] y, float[] lab)
    {
        for (int k = 0; k < units.Count; k++)
        {
            var unit = units[k];
            var fi = intent.Fixtures[unit.FixtureId];
            if (!fi.IsActive || fi.Dimmer <= 0f) { y[k] = 0f; lab[k * 3] = lab[k * 3 + 1] = lab[k * 3 + 2] = 0f; continue; }

            float r = 0, g = 0, b = 0;
            if (unit.Zone >= 0 && fi.SegmentColors is { } zones)
            {
                var c = unit.Zone < zones.Count ? zones[unit.Zone] : RgbColor.Black;
                (r, g, b) = (Perceptual.SrgbToLinear(c.R), Perceptual.SrgbToLinear(c.G), Perceptual.SrgbToLinear(c.B));
            }
            else if (unit.Zone < 0 && unit.Profile == FixtureProfileStore.SpiderProfileId && fi.SegmentColors is { Count: > 0 } lenses)
            {
                foreach (var c in lenses) { r += Perceptual.SrgbToLinear(c.R); g += Perceptual.SrgbToLinear(c.G); b += Perceptual.SrgbToLinear(c.B); }
                (r, g, b) = (r / lenses.Count, g / lenses.Count, b / lenses.Count);
            }
            else if (unit.Zone < 0 || fi.SegmentColors is null)
            {
                var c = fi.Color;
                (r, g, b) = (Perceptual.SrgbToLinear(c.R), Perceptual.SrgbToLinear(c.G), Perceptual.SrgbToLinear(c.B));
            }

            y[k] = Perceptual.Luma(r, g, b) * fi.Dimmer;
            var (l, a, bb) = Perceptual.OkLab(r, g, b);
            lab[k * 3] = l; lab[k * 3 + 1] = a; lab[k * 3 + 2] = bb;
        }
    }
}
