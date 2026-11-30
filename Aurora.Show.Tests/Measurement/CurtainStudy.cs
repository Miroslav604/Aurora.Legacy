namespace Aurora.Show.Tests.Measurement;

/// <summary>What the Pixel Bar and the walls did during a Curtain Atmosphere run, measured from the composed output every 0.1 s after the warm-up.</summary>
internal sealed class CurtainProbeResult
{
    public double BarMean, WallMean;                         // mean level: bar zone luma × bar dimmer; wall dimmer
    public double BarMax, MaxBarDimmer;
    public long ColorMismatchTicks, EstablishedSamples;      // established samples whose Color look on stage is not the profile the composition planned
    public double MaxZoneStep;                               // largest 0.1 s change of any zone's level (continuity of the curtain)
    public string MaxZoneStepAt = "";
    public double MaxBridgeError, MeanBridgeError;           // distance between the bar's end zones and the colours WL / WR wear, while Home is established
    public long BridgeSamples;

    // Per composition, over the visits long enough to measure (≥ 30 s established). "Deviation" = how far a zone's colour is from its own average over the visit,
    // so a gesture that shifts colour (as a Floor-background path does) registers as readily as one that changes brightness.
    public Dictionary<string, (int Up, int Down)> HeadSteps = new();                                     // steps of the most-deviating zone toward a higher / lower index
    public Dictionary<string, (double CentreLeads, double Samples)> Convergence = new();                 // samples where the centre zones deviate more than the edge zones
    public Dictionary<string, (int Flips, double Samples)> Exchange = new();                             // times emphasis passed between the left half (WL + zones 0–3) and the right half
    public Dictionary<string, (double Sum, int N)> Activity = new();                                     // mean deviation over zones
}

internal static class CurtainStudy
{
    internal static readonly string[] Allowed = ["WL", "WR", "Pixel Bar"];

    internal static readonly Dictionary<string, (float WL, float WR)> Periods = new()
    {
        ["home"] = (17f, 23f), ["breath"] = (16f, 16f),
    };

    internal static (WallRun Run, CurtainProbeResult Probe) Run(AudioCondition audio, int seed, Character? character = null, string vibe = "ImmersiveGlow", bool withEvents = true)
    {
        var rig = RigDefinition.CreateDefaultRig();
        var bar = rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);
        var wl = rig.Fixtures.Single(f => f.Name == "WL"); var wr = rig.Fixtures.Single(f => f.Name == "WR");
        var r = new CurtainProbeResult();
        var vibeColor = VibeCatalog.FindAnyPhase(vibe)!.Value.Vibe.Color;

        float[]? prev = null;
        double barSum = 0, wallSum = 0; long n = 0; double bridgeSum = 0;

        // The current composition's established samples: 24 zone channels, then WL and WR levels.
        string? curId = null; var buffer = new List<float[]>();

        void Analyse()
        {
            if (curId is null || buffer.Count < 300) { buffer.Clear(); return; }
            var mean = new double[26];   // zone channels are already deviations from the ramp, so the reference is zero; walls keep their own visit mean
            foreach (var s in buffer) for (int k = 24; k < 26; k++) mean[k] += s[k];
            for (int k = 24; k < 26; k++) mean[k] /= buffer.Count;

            double act = 0; int lastArg = -1, lastSign = 0; int up = 0, down = 0, flips = 0; double lead = 0;
            foreach (var s in buffer)
            {
                var dev = new double[8];
                for (int z = 0; z < 8; z++)
                    dev[z] = Math.Abs(s[z * 3] - mean[z * 3]) + Math.Abs(s[z * 3 + 1] - mean[z * 3 + 1]) + Math.Abs(s[z * 3 + 2] - mean[z * 3 + 2]);
                act += dev.Average();

                double max = dev.Max();
                if (max > 0.02)
                {
                    int arg = Array.IndexOf(dev, max);
                    if (lastArg >= 0 && arg != lastArg && Math.Abs(arg - lastArg) <= 3) { if (arg > lastArg) up++; else down++; }
                    lastArg = arg;
                }
                if ((dev[3] + dev[4]) / 2 > (dev[0] + dev[7]) / 2) lead++;

                double left  = (dev[0] + dev[1] + dev[2] + dev[3]) / 4 + Math.Abs(s[24] - mean[24]);
                double right = (dev[4] + dev[5] + dev[6] + dev[7]) / 4 + Math.Abs(s[25] - mean[25]);
                int sign = Math.Abs(left - right) < 0.01 ? 0 : left > right ? 1 : -1;
                if (sign != 0) { if (lastSign != 0 && sign != lastSign) flips++; lastSign = sign; }
            }

            var h = r.HeadSteps.GetValueOrDefault(curId); r.HeadSteps[curId] = (h.Up + up, h.Down + down);
            var c = r.Convergence.GetValueOrDefault(curId); r.Convergence[curId] = (c.CentreLeads + lead, c.Samples + buffer.Count);
            var e = r.Exchange.GetValueOrDefault(curId); r.Exchange[curId] = (e.Flips + flips, e.Samples + buffer.Count);
            var a = r.Activity.GetValueOrDefault(curId); r.Activity[curId] = (a.Sum + act / buffer.Count, a.N + 1);
            buffer.Clear();
        }

        void Probe(RigIntent intent, ConductorDiagnostics? c, double t, ShowDirector d)
        {
            var fb = intent.Fixtures[bar.Id];
            var z = new float[8]; var rgb = new float[26];
            var pal = d.GetCurrentPalette()?.Palette;
            for (int k = 0; k < 8; k++)
            {
                var col = fb.SegmentColors is { } s && k < s.Count ? s[k] : fb.Color;
                z[k] = fb.IsActive ? RoomBrightnessModel.Luma(col) * fb.Dimmer : 0f;
                // The un-gestured bar is the RGB ramp between the live palette's Primary and Secondary, so what the gesture adds is the distance from it.
                var ramp = pal is { } p ? RgbColor.Lerp(p.Primary, p.Secondary, k / 7f) : col;
                rgb[k * 3] = col.R - ramp.R; rgb[k * 3 + 1] = col.G - ramp.G; rgb[k * 3 + 2] = col.B - ramp.B;
            }
            float bm = z.Average();
            barSum += bm; r.BarMax = Math.Max(r.BarMax, bm);
            if (fb.IsActive) r.MaxBarDimmer = Math.Max(r.MaxBarDimmer, fb.Dimmer);
            var fw = intent.Fixtures[wl.Id]; var fr = intent.Fixtures[wr.Id];
            rgb[24] = fw.IsActive ? fw.Dimmer : 0f; rgb[25] = fr.IsActive ? fr.Dimmer : 0f;
            wallSum += (rgb[24] + rgb[25]) / 2.0; n++;

            if (prev is not null)
                for (int k = 0; k < 8; k++)
                {
                    double step = Math.Abs(z[k] - prev[k]);
                    if (step > r.MaxZoneStep) { r.MaxZoneStep = step; r.MaxZoneStepAt = $"{t:0.0}s zone {k} {c?.ActiveComposition} {c?.State} presence {c?.Presence:0.00} {c?.Establishment}"; }
                }
            prev = z;

            bool established = c is not null && c.State == ConductorState.Develop && c.Establishment == CompositionEstablishment.Established;
            string? id = established ? c!.ActiveComposition : null;
            if (id != curId) { Analyse(); curId = id; }
            if (id is null) return;
            buffer.Add(rgb);

            // The Color composition really is in force while its composition is established.
            ColorProfile? expected = id == "answer" ? ColorProfiles.SlowSplitComplementary : id == "gather" ? ColorProfiles.CuratedSerene : vibeColor;
            r.EstablishedSamples++;
            if (!ReferenceEquals(d.ColorLooks.Current, expected)) r.ColorMismatchTicks++;

            // Bridge: while Home is established, the bar's two ends are the colours the walls wear.
            if (id == "home" && fb.SegmentColors is { Count: 8 } seg && fw.IsActive && fr.IsActive)
            {
                double e = Math.Max(Dist(seg[0], fw.Color), Dist(seg[7], fr.Color));
                r.MaxBridgeError = Math.Max(r.MaxBridgeError, e); bridgeSum += e; r.BridgeSamples++;
            }
        }

        var run = WallStudy.Run(audio, seed, vibe, character ?? CurtainAtmosphere.Character, withEvents, Allowed, Periods, ("breath", CurtainAtmosphere.OpposingStage), Probe);
        Analyse();
        r.BarMean = n > 0 ? barSum / n : 0; r.WallMean = n > 0 ? wallSum / n : 0;
        r.MeanBridgeError = r.BridgeSamples > 0 ? bridgeSum / r.BridgeSamples : 0;
        return (run, r);
    }

    private static double Dist(RgbColor a, RgbColor b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
}
