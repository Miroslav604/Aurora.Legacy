using System.Globalization;
using System.Text;

namespace Aurora.Show.Tests.Measurement;

/// <summary>One thing that happened to the Conductor, for the composition timeline.</summary>
internal sealed record WallEvent(double T, string What);

/// <summary>One composition's visit: when it was chosen, when its looks were effective, when its gesture was fully in, when it left.</summary>
internal sealed record WallVisit(string Id, double SelectedAt, double PlannedAt, double LooksActiveAt, double EstablishedAt, double EndedAt, string Reason, bool ByOperator);

/// <summary>Everything the S5a simulation measures about one 16-minute run of Wall Atmosphere (60 s warm-up, then 15 minutes analysed).</summary>
internal sealed class WallRun
{
    public string Audio = ""; public int Seed;
    public ulong Hash;

    // Participation and safety (analysed window only)
    public long ForeignActiveTicks, EffectTicks, FaultTicks, CoordinationViolations, OpposingBeforeStageTicks;
    public float MaxDimmerWL, MaxDimmerWR;
    public int LookInterventions;

    // Colour and modulation
    public double HueTravelPerMin;
    public Dictionary<string, (double StdWL, double StdWR, double Corr, double Seconds)> ByComposition = new();

    /// <summary>Per composition, averaged over its visits: each wall's amplitude at the composition's own breathing period, and the cosine of the phase between the two walls (+1 together, −1 in antiphase). Unlike a standard deviation it is blind to Stage's slow level changes.</summary>
    public Dictionary<string, (double AmpWL, double AmpWR, double CosPhase, int Visits)> Breathing = new();

    // Sequence and continuity
    public List<WallVisit> Visits = new();
    public List<WallEvent> Events = new();
    public double MaxTickStep, MaxOneSecondStep, MaxBoundaryStep;
    public double Repetition;        // distinct 3-grams / total 3-grams of the composition sequence
    public int ConsecutiveRepeats;
    public double LongestPauseSeconds;   // longest stretch with no gesture visible (presence 0), the rests and look waits included
    public double HomeShare;             // fraction of time spent on Home
    public double MeanLookWaitSeconds;   // swap -> looks active, over visits that changed Stage

    // S5b additions
    public double BlendStarts;           // Color/Stage blends begun in the analysed window (natural + controlled)
    public double InvisibleSeconds;      // total analysed time with no gesture visible
    public double MaxLookWaitSeconds;    // longest planned -> looks active wait
    public double RoomEstimateMean, RoomEstimateMax;   // RoomBrightnessModel with default weights, as a fraction of the whole rig at full white
    public float  MinBudgetScale = 1f;   // the room budget never engages if this stays 1
    public Dictionary<string, double> Extra = new();
}

internal static class WallStudy
{
    internal const double Duration = 960.0, Warmup = 60.0, Dt = 0.025;

    private static readonly string[] Walls = ["WL", "WR"];

    /// <param name="allowed">The only fixtures that may be active after the handover (default WL and WR).</param>
    /// <param name="periods">Each composition's breathing periods, for the amplitude/phase measurement (default Wall Atmosphere's).</param>
    /// <param name="opposing">A composition and the Stage look it depends on, checked independently of the Conductor's own bookkeeping.</param>
    /// <param name="probe">Called every 0.1 s after the warm-up with the composed intent, for extra measurements.</param>
    /// <param name="plain">Run the Vibe with no Character at all (the baseline for counting blends).</param>
    internal static WallRun Run(AudioCondition audio, int seed, string vibe = "ImmersiveGlow", Character? character = null, bool withEvents = true,
        IReadOnlyCollection<string>? allowed = null, IReadOnlyDictionary<string, (float WL, float WR)>? periods = null,
        (string Id, StageProfile Stage)? opposing = null, Action<RigIntent, ConductorDiagnostics?, double, ShowDirector>? probe = null, bool plain = false)
    {
        character ??= WallAtmosphere.Character;
        allowed ??= Walls;
        periods ??= Periods;
        opposing ??= ("opposing", WallAtmosphere.OpposingStage);
        var rig = RigDefinition.CreateDefaultRig();
        var d = new ShowDirector(rig, seed);
        d.SetVibeFromAnyPhase(vibe);
        if (!plain) d.SetProfileOverrides(new ProfileOverrides { Character = character });

        var wl = rig.Fixtures.Single(f => f.Name == "WL"); var wr = rig.Fixtures.Single(f => f.Name == "WR");
        var governed = rig.Fixtures.Where(RoomBrightnessModel.Governs).ToList();
        var foreign = governed.Where(f => !allowed.Contains(f.Name)).ToList();

        var run = new WallRun { Audio = audio.ToString(), Seed = seed };
        var t0 = new DateTimeOffset(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        ulong hash = 14695981039346656037UL;

        int ticks = (int)Math.Round(Duration / Dt);
        string? lastId = null; CompositionEstablishment lastEst = CompositionEstablishment.Established; ConductorState lastState = ConductorState.Develop;
        string? lastPending = null;
        WallVisit? open = null; double selAt = 0, planAt = 0, actAt = 0, estAt = 0; string selReason = ""; bool selOp = false; string? visitId = null;
        var seq = new List<string>();
        float prevWl = float.NaN, prevWr = float.NaN; var oneSec = new Queue<(float, float)>();
        double lastHue = double.NaN, hueTravel = 0, hueSeconds = 0;
        double invisibleRun = 0; double lastSwapT = -100;
        bool lastBlending = false; double estSum = 0; long estN = 0; var defaultBudget = new RoomBrightnessBudget();

        // per-composition modulation statistics (Welford over the analysed window while the composition is established)
        var stats = new Dictionary<string, (long N, double MeanA, double M2A, double MeanB, double M2B, double Cov)>();
        var breathing = new Dictionary<string, (double A, double B, double C, int N)>();
        var visitSamples = new List<(float T, float WL, float WR)>(); string? sampleId = null;

        for (int i = 0; i < ticks; i++)
        {
            double t = i * Dt;
            var intent = d.Tick(new ShowContext { Now = t0.AddTicks((long)(t * TimeSpan.TicksPerSecond)), Audio = SyntheticAudio.At(audio, t, Dt) });
            bool measured = t >= Warmup;
            var iw = intent.Fixtures[wl.Id]; var ir = intent.Fixtures[wr.Id];
            float dl = iw.IsActive ? iw.Dimmer : 0f, dr = ir.IsActive ? ir.Dimmer : 0f;

            if (measured)
            {
                foreach (var f in foreign) if (intent.Fixtures[f.Id].IsActive) { run.ForeignActiveTicks++; break; }
                foreach (var f in rig.Fixtures)
                {
                    var fi = intent.Fixtures[f.Id];
                    if (fi.Laser is not null || (fi.Atmosphere?.Pump ?? 0f) > 0f || fi.UV > 0f || fi.Strobe > 0f) { run.EffectTicks++; break; }
                }
                run.MaxDimmerWL = MathF.Max(run.MaxDimmerWL, dl); run.MaxDimmerWR = MathF.Max(run.MaxDimmerWR, dr);

                if (!float.IsNaN(prevWl))
                {
                    double step = Math.Max(Math.Abs(dl - prevWl), Math.Abs(dr - prevWr));
                    run.MaxTickStep = Math.Max(run.MaxTickStep, step);
                    if (t - lastSwapT < 2.0 || (t - lastSwapT > -2 && t - lastSwapT < 2)) run.MaxBoundaryStep = Math.Max(run.MaxBoundaryStep, step);
                }
                oneSec.Enqueue((dl, dr));
                if (oneSec.Count > 40) { var old = oneSec.Dequeue(); run.MaxOneSecondStep = Math.Max(run.MaxOneSecondStep, Math.Max(Math.Abs(dl - old.Item1), Math.Abs(dr - old.Item2))); }
            }
            prevWl = dl; prevWr = dr;

            // The Conductor every 0.1 s (the status rebuild allocates; nothing here needs finer than that).
            if (i % 4 == 0)
            {
                var status = d.BuildStatus(null);

                // True of any run, with or without a Character: blends begun, the room budget, the room estimate, and the caller's own probe.
                if (measured)
                {
                    if (status.IsTransitioning && !lastBlending) run.BlendStarts++;
                    run.MinBudgetScale = MathF.Min(run.MinBudgetScale, status.BudgetScale);
                    float est = RoomBrightnessModel.Estimate(intent.Fixtures, rig, defaultBudget);
                    estSum += est; estN++; run.RoomEstimateMax = Math.Max(run.RoomEstimateMax, est);
                    probe?.Invoke(intent, status.Conductor, t, d);
                }
                lastBlending = status.IsTransitioning;
                var c = status.Conductor;
                if (c is null) continue;

                if (measured && c.State is ConductorState.Faulted or ConductorState.Invalid) run.FaultTicks++;
                run.LookInterventions = c.LookInterventions;

                // Events and visits
                string id = c.ActiveComposition ?? "";
                if (lastId is null) { lastId = id; visitId = id; seq.Add(id); if (withEvents) run.Events.Add(new WallEvent(t, $"start {id}")); }

                if (c.State == ConductorState.Exit && lastState != ConductorState.Exit)
                {
                    selAt = t; selReason = c.LastReason.ToString(); selOp = c.LastByOperator; lastPending = c.PendingComposition;
                    if (withEvents) run.Events.Add(new WallEvent(t, $"selected {c.PendingComposition} ({c.LastReason}{(c.LastByOperator ? ", Next" : "")}) after {id}"));
                }
                if (id != lastId)
                {
                    // the swap: profiles planned and in force
                    planAt = t; lastSwapT = t; seq.Add(id);
                    if (open is not null) run.Visits.Add(open with { EndedAt = t });
                    if (sampleId is not null) Flush(run, sampleId, visitSamples, breathing, periods);
                    visitSamples = new(); sampleId = null;
                    visitId = id; actAt = double.NaN; estAt = double.NaN; open = null;
                    if (withEvents) run.Events.Add(new WallEvent(t, $"planned {id}: profiles in force at presence 0"));
                    lastId = id;
                }
                if (c.Establishment != lastEst || c.State != lastState)
                {
                    if (withEvents && c.State is ConductorState.Rest or ConductorState.Enter or ConductorState.Develop)
                        if (c.Establishment is CompositionEstablishment.LooksGenerated or CompositionEstablishment.LooksBecomingActive or CompositionEstablishment.LooksActive or CompositionEstablishment.MotionEntering or CompositionEstablishment.Established && c.Establishment != lastEst)
                            run.Events.Add(new WallEvent(t, $"{id}: {c.Establishment}"));
                    // The looks are on stage at the first of these: when the rest has already ended, the Conductor goes straight to Enter.
                    if (c.Establishment is CompositionEstablishment.LooksActive or CompositionEstablishment.MotionEntering && double.IsNaN(actAt)) actAt = t;
                    if (c.Establishment == CompositionEstablishment.Established && double.IsNaN(estAt) && c.State == ConductorState.Develop)
                    {
                        estAt = t;
                        open = new WallVisit(id, selAt, planAt, double.IsNaN(actAt) ? planAt : actAt, t, double.NaN, selReason, selOp);
                    }
                }
                lastEst = c.Establishment; lastState = c.State;

                if (measured)
                {
                    // Coordination: a gesture visible while a look it depends on is not yet on stage.
                    if (c.Presence > 0.001f && c.State is ConductorState.Enter or ConductorState.Develop && c.AwaitingLooks != ConductorEngines.None) run.CoordinationViolations++;
                    // Independent of the Conductor's own bookkeeping: the Opposing composition's gesture only while the Opposing Stage look is on stage.
                    if (c.Presence > 0.001f && id == opposing.Value.Id && c.State is ConductorState.Enter or ConductorState.Develop
                        && !ReferenceEquals(d.StageLooks.Current, opposing.Value.Stage)) run.OpposingBeforeStageTicks++;

                    invisibleRun = c.Presence <= 0.001f ? invisibleRun + 0.1 : 0;
                    if (c.Presence <= 0.001f) run.InvisibleSeconds += 0.1;
                    run.LongestPauseSeconds = Math.Max(run.LongestPauseSeconds, invisibleRun);

                    if (c.State == ConductorState.Develop && c.Establishment == CompositionEstablishment.Established)
                    {
                        sampleId = id; visitSamples.Add(((float)(t - estAt), dl, dr));
                        stats.TryGetValue(id, out var s);
                        s.N++;
                        double da = dl - s.MeanA; s.MeanA += da / s.N; s.M2A += da * (dl - s.MeanA);
                        double db = dr - s.MeanB; s.MeanB += db / s.N; s.M2B += db * (dr - s.MeanB);
                        s.Cov += da * (dr - s.MeanB);
                        stats[id] = s;
                    }
                }

                var pal = d.GetCurrentPalette();
                if (pal is { } p)
                {
                    double h = p.Palette.PrimaryHue;
                    if (measured && !double.IsNaN(lastHue)) { hueTravel += Math.Abs(Perceptual.HueDelta((float)lastHue, (float)h)); hueSeconds += 0.1; }
                    lastHue = h;
                }
                hash = Mix(Mix(hash, dl), dr);
                hash = Mix(hash, iw.Color.R);
            }
        }
        if (open is not null) run.Visits.Add(open with { EndedAt = Duration });
        if (sampleId is not null) Flush(run, sampleId, visitSamples, breathing, periods);
        foreach (var (bid, b) in breathing) run.Breathing[bid] = (b.A / b.N, b.B / b.N, b.C / b.N, b.N);

        run.HueTravelPerMin = hueSeconds > 0 ? hueTravel / hueSeconds * 60.0 : 0;
        foreach (var (id, s) in stats)
            run.ByComposition[id] = (Math.Sqrt(s.M2A / Math.Max(1, s.N)), Math.Sqrt(s.M2B / Math.Max(1, s.N)),
                s.M2A > 1e-12 && s.M2B > 1e-12 ? s.Cov / Math.Sqrt(s.M2A * s.M2B) : 0, s.N * 0.1);

        var trigrams = new List<string>();
        for (int k = 0; k + 2 < seq.Count; k++) trigrams.Add($"{seq[k]}>{seq[k + 1]}>{seq[k + 2]}");
        run.Repetition = trigrams.Count == 0 ? 1 : trigrams.Distinct().Count() / (double)trigrams.Count;
        run.ConsecutiveRepeats = Enumerable.Range(1, Math.Max(0, seq.Count - 1)).Count(k => seq[k] == seq[k - 1]);
        double home = run.Visits.Where(v => v.Id == "home").Sum(v => v.EndedAt - v.EstablishedAt);
        double all = run.Visits.Sum(v => v.EndedAt - v.EstablishedAt);
        run.HomeShare = all > 0 ? home / all : 0;
        var waits = run.Visits.Where(v => v.Id == "opposing" || v.Id == "home").Select(v => v.LooksActiveAt - v.PlannedAt).Where(x => !double.IsNaN(x) && x > 0).ToList();
        run.MeanLookWaitSeconds = waits.Count == 0 ? 0 : waits.Average();
        run.MaxLookWaitSeconds = run.Visits.Select(v => v.LooksActiveAt - v.PlannedAt).Where(x => !double.IsNaN(x)).DefaultIfEmpty(0).Max();
        run.RoomEstimateMean = estN > 0 ? estSum / estN : 0;
        run.Hash = hash;
        return run;
    }


    /// <summary>The breathing period (seconds) each composition gives WL and WR; the same number twice where one rule drives both.</summary>
    internal static readonly Dictionary<string, (float WL, float WR)> Periods = new()
    {
        ["home"] = (17f, 23f), ["unison"] = (20f, 20f), ["dialogue-left"] = (13f, 13f), ["dialogue-right"] = (15f, 15f), ["opposing"] = (16f, 16f),
    };

    /// <summary>Amplitude (in dimmer units) and complex component of a 0.1 s-sampled series at one period (a single-bin Fourier sum).</summary>
    private static (double Amp, double Re, double Im) Bin(IReadOnlyList<(float T, float WL, float WR)> s, float period, bool wall)
    {
        double re = 0, im = 0, mean = 0;
        foreach (var x in s) mean += wall ? x.WR : x.WL;
        mean /= Math.Max(1, s.Count);
        foreach (var x in s)
        {
            double v = (wall ? x.WR : x.WL) - mean, w = 2 * Math.PI * x.T / period;
            re += v * Math.Cos(w); im -= v * Math.Sin(w);
        }
        double n = Math.Max(1, s.Count);
        return (2 * Math.Sqrt(re * re + im * im) / n, re, im);
    }

    private static void Flush(WallRun run, string id, List<(float T, float WL, float WR)> s, Dictionary<string, (double A, double B, double C, int N)> acc, IReadOnlyDictionary<string, (float WL, float WR)> periods)
    {
        if (s.Count < 300 || !periods.TryGetValue(id, out var p)) return;     // at least 30 s
        var l = Bin(s, p.WL, false); var r = Bin(s, p.WR, true);
        double cos = l.Amp > 1e-9 && r.Amp > 1e-9 ? (l.Re * r.Re + l.Im * r.Im) / (Math.Sqrt(l.Re * l.Re + l.Im * l.Im) * Math.Sqrt(r.Re * r.Re + r.Im * r.Im)) : 0;
        acc.TryGetValue(id, out var a);
        acc[id] = (a.A + l.Amp, a.B + r.Amp, a.C + cos, a.N + 1);
    }
    private static ulong Mix(ulong h, float f) { h ^= (uint)BitConverter.SingleToInt32Bits(f); return h * 1099511628211UL; }

    internal static string Timeline(WallRun r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Wall Atmosphere on Immersive Glow — audio {r.Audio}, seed {r.Seed} (16 simulated minutes; first 60 s is the handover and warm-up)");
        sb.AppendLine();
        foreach (var e in r.Events)
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  {e.T,7:0.0} s  {e.What}"));
        sb.AppendLine();
        sb.AppendLine("  visits (id: selected → planned → looks active → established → ended; dwell = established → ended)");
        foreach (var v in r.Visits)
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"    {v.Id,-15} sel {v.SelectedAt,6:0}  plan {v.PlannedAt,6:0}  looks {v.LooksActiveAt,6:0}  in {v.EstablishedAt,6:0}  out {v.EndedAt,6:0}   dwell {v.EndedAt - v.EstablishedAt,5:0} s  [{v.Reason}{(v.ByOperator ? ", Next" : "")}]"));
        return sb.ToString();
    }
}
