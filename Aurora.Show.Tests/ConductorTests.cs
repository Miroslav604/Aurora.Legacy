using System.Text;
using Aurora.Show.Tests.Measurement;

namespace Aurora.Show.Tests;

/// <summary>
/// S4a — the Conductor core: Character validation, deterministic selection, the Develop/Exit/Rest/Enter lifecycle, MotionCue scheduling,
/// profile precedence and suspension, time-scale behaviour, operator events, and fault isolation. Uses a catalogue Vibe with a Character
/// attached in the test (no catalogue Vibe has one) and short timings so lifecycles complete in seconds of simulated time.
/// </summary>
public sealed class ConductorTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static VibeDefinition Plain => VibeCatalog.FindAnyPhase("ImmersiveGlow")!.Value.Vibe;

    private static Composition Comp(string id, MotionProfile? motion = null, float weight = 1f, float dwellMin = 2f, float dwellMax = 3f, float entry = 1f, float exit = 1f, IReadOnlyList<string>? successors = null) => new()
    {
        Id = id, Motion = motion, Weight = weight, Dwell = new DwellRange { MinSeconds = dwellMin, MaxSeconds = dwellMax },
        EntrySeconds = entry, ExitSeconds = exit, Successors = successors,
    };

    private static ConductorPreferences Prefs(Func<ConductorPreferences, ConductorPreferences>? tune = null)
    {
        var p = new ConductorPreferences { RestMinSeconds = 1f, RestMaxSeconds = 2f, HomeWeightBoost = 0.5f, MaxAwayCompositions = 3, HistoryDepth = 3, RecencyPenalty = 0.6f };
        return tune is null ? p : tune(p);
    }

    private static Character Chars(Func<Character, Character>? tune = null)
    {
        var c = new Character
        {
            Name = "test", Description = "test character",
            Home = Comp("home"),
            Compositions = [Comp("wave", MotionProfiles.CurtainWaveForward), Comp("pulse", MotionProfiles.Pulsation), Comp("spark", MotionProfiles.DiscoSparkle)],
            Preferences = Prefs(),
        };
        return tune is null ? c : tune(c);
    }

    private static VibeDefinition With(Character? c) => Plain with { Character = c };

    private static Conductor NewConductor(Character c, int seed = 1, Random? rng = null) => new(c, With(c), rng ?? new Random(seed));

    private static IReadOnlyList<string> Errors(Character c) => CharacterValidator.Validate(c, With(c));

    private sealed class CountingRandom(int seed) : Random(seed)
    {
        public int Draws;
        public override double NextDouble() { Draws++; return base.NextDouble(); }
        public override float NextSingle() { Draws++; return base.NextSingle(); }
        public override int Next() { Draws++; return base.Next(); }
    }

    private sealed class Sim
    {
        private DateTimeOffset _t = new(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        internal ShowDirector D { get; }
        internal Sim(ShowDirector d) => D = d;
        internal RigIntent Tick(AudioSnapshot? audio = null) { _t = _t.AddMilliseconds(25); return D.Tick(new ShowContext { Now = _t, Audio = audio }); }
        internal void Run(double seconds) { for (int i = 0; i < (int)(seconds / 0.025); i++) Tick(); }
        internal ConductorDiagnostics? Diag => D.BuildStatus().Conductor;
    }

    private static Sim Start(VibeDefinition vibe, int seed = 1)
    {
        var d = new ShowDirector(Rig, seed);
        d.SetVibeDefinition(vibe);
        return new Sim(d);
    }

    private static string Fingerprint(RigIntent intent)
    {
        var sb = new StringBuilder();
        foreach (var f in Rig.Fixtures)
        {
            var i = intent.Fixtures[f.Id];
            sb.Append(i.IsActive ? 1 : 0).Append(',').Append(i.Dimmer.ToString("R")).Append(',').Append(i.UV.ToString("R")).Append(',').Append(i.Strobe.ToString("R"))
              .Append(',').Append(i.Color.R.ToString("R")).Append('/').Append(i.Color.G.ToString("R")).Append('/').Append(i.Color.B.ToString("R"));
            if (i.SegmentColors is { } s) foreach (var c in s) sb.Append(';').Append(c.R.ToString("R")).Append('/').Append(c.G.ToString("R")).Append('/').Append(c.B.ToString("R"));
            if (i.SpiderMotion is { } m) sb.Append("|t").Append(m.TiltA.ToString("R")).Append('/').Append(m.TiltB.ToString("R"));
            sb.Append(i.Laser is null ? "" : "L").Append(i.Atmosphere is null ? "" : "A").Append('\n');
        }
        return sb.ToString();
    }

    // ── The model ────────────────────────────────────────────────────────

    [Fact]
    public void NoCatalogueVibe_hasACharacter()
    {
        foreach (var phase in Enum.GetValues<PartyPhase>())
            VibeCatalog.GetVibesForPhase(phase).Should().OnlyContain(v => v.Character == null);
    }

    [Fact]
    public void TheModelHasNoWayToSpeakOfEffects()
    {
        foreach (var t in new[] { typeof(Character), typeof(Composition), typeof(ConductorPreferences) })
            t.GetProperties().Select(p => p.PropertyType).Should().NotContain(typeof(EffectsProfile), t.Name + " must not carry Effects");
        typeof(Composition).GetProperties().Select(p => p.Name).Should().NotContain(n => n.Contains("Effect") || n.Contains("Laser") || n.Contains("Uv") || n.Contains("Haze"));
    }

    // ── Validation ───────────────────────────────────────────────────────

    [Fact] public void ValidCharacter_passes() => Errors(Chars()).Should().BeEmpty();

    [Fact]
    public void Duplicate_orEmptyIds_areRejected()
    {
        Errors(Chars(c => c with { Compositions = [Comp("wave"), Comp("wave")] })).Should().Contain(e => e.Contains("Duplicate"));
        Errors(Chars(c => c with { Compositions = [Comp("home"), Comp("x")] })).Should().Contain(e => e.Contains("Duplicate"));
        Errors(Chars(c => c with { Compositions = [Comp(""), Comp("x")] })).Should().Contain(e => e.Contains("empty Id"));
    }

    [Theory]
    [InlineData(0.1f, 3f)] [InlineData(5f, 2f)] [InlineData(2f, 5000f)] [InlineData(float.NaN, 3f)]
    public void InvalidDwell_isRejected(float min, float max)
        => Errors(Chars(c => c with { Compositions = [Comp("a", dwellMin: min, dwellMax: max), Comp("b")] })).Should().Contain(e => e.Contains("dwell"));

    [Theory] [InlineData(-1f)] [InlineData(float.NaN)] [InlineData(float.PositiveInfinity)]
    public void InvalidWeight_isRejected(float w)
        => Errors(Chars(c => c with { Compositions = [Comp("a", weight: w), Comp("b")] })).Should().Contain(e => e.Contains("weight"));

    [Theory] [InlineData(-1f, 1f)] [InlineData(1f, -1f)] [InlineData(1000f, 1f)] [InlineData(1f, float.NaN)]
    public void InvalidEntryExit_isRejected(float entry, float exit)
        => Errors(Chars(c => c with { Compositions = [Comp("a", entry: entry, exit: exit), Comp("b")] })).Should().Contain(e => e.Contains("entry") || e.Contains("exit"));

    [Fact]
    public void SuccessorReferences_mustExist_andMustNotBeEmpty()
    {
        Errors(Chars(c => c with { Compositions = [Comp("a", successors: ["nope"]), Comp("b")] })).Should().Contain(e => e.Contains("nope"));
        Errors(Chars(c => c with { Compositions = [Comp("a", successors: []), Comp("b")] })).Should().Contain(e => e.Contains("strand"));
    }

    [Fact]
    public void SelectionMustBeAbleToLeaveEveryReachableComposition()
    {
        // From Home only "a" is reachable, and "a" can be followed only by a zero-weight composition: selection would stall there.
        var c = Chars(c => c with
        {
            Home = Comp("home", successors: ["a"]),
            Compositions = [Comp("a", successors: ["z"]), Comp("z", weight: 0f)],
        });
        Errors(c).Should().Contain(e => e.Contains("'a'") && e.Contains("positive weight"));
    }

    [Fact]
    public void ACharacterWithNothingToDevelopInto_isRejected()
    {
        Errors(Chars(c => c with { Compositions = [] })).Should().Contain(e => e.Contains("No composition other than Home"));
        Errors(Chars(c => c with { Compositions = [Comp("z", weight: 0f)] })).Should().NotBeEmpty();
    }

    [Fact]
    public void StageVariants_mayNotLightFixturesOutsideHome_orExceedHomeCeilings()
    {
        var home = Plain.Stage;
        var anyEnabled = home.Fixtures.First(kv => kv.Value.Enabled);
        string outside = Rig.Fixtures.Select(f => f.Name).First(n => !home.Fixtures.TryGetValue(n, out var r) || !r.Enabled);

        StageProfile Variant(Func<IDictionary<string, StageFixtureRules>, IDictionary<string, StageFixtureRules>> tune)
            => home with { Name = "variant", Fixtures = (IReadOnlyDictionary<string, StageFixtureRules>)tune(new Dictionary<string, StageFixtureRules>(home.Fixtures)) };

        Errors(Chars(c => c with { Compositions = [Comp("s") with { Stage = home with { Name = "same" } }] })).Should().BeEmpty("a variant equal to Home is fine");

        var lights = Variant(d => { d[outside] = new StageFixtureRules { Enabled = true, MinIntensity = 0f, MaxIntensity = 0.1f, Ceiling = 0.1f }; return d; });
        Errors(Chars(c => c with { Compositions = [Comp("s") with { Stage = lights }] })).Should().Contain(e => e.Contains(outside) && e.Contains("does not"));

        var louder = Variant(d => { d[anyEnabled.Key] = anyEnabled.Value with { Ceiling = anyEnabled.Value.Ceiling + 0.5f, MaxIntensity = anyEnabled.Value.MaxIntensity }; return d; });
        if (anyEnabled.Value.Ceiling + 0.5f > anyEnabled.Value.Ceiling)
            Errors(Chars(c => c with { Compositions = [Comp("s") with { Stage = louder }] })).Should().Contain(e => e.Contains("ceiling"));

        var quieter = Variant(d => { d[anyEnabled.Key] = anyEnabled.Value with { Ceiling = anyEnabled.Value.Ceiling * 0.5f, MaxIntensity = anyEnabled.Value.MaxIntensity * 0.5f }; return d; });
        Errors(Chars(c => c with { Compositions = [Comp("s") with { Stage = quieter }] })).Should().BeEmpty("a variant may be quieter than Home");
    }

    [Fact]
    public void TransitionVariants_mustKeepHomesClockLinkage()
    {
        bool homeLinked = Plain.Transition.StageCadence is null;
        var flipped = homeLinked
            ? Plain.Transition with { Name = "sep", StageCadence = new LayerCadence { Mode = TransitionTriggerMode.Timer, BlendDuration = 5f, Timer = new TimerSettings { MinSeconds = 10f, MaxSeconds = 20f } } }
            : Plain.Transition with { Name = "linked", StageCadence = null };
        Errors(Chars(c => c with { Compositions = [Comp("t") with { Transition = flipped }] })).Should().Contain(e => e.Contains("linkage"));
        Errors(Chars(c => c with { Compositions = [Comp("t") with { Transition = Plain.Transition with { Name = "same-link" } }] })).Should().BeEmpty();
    }

    [Fact]
    public void PreferenceRanges_areChecked()
    {
        Errors(Chars(c => c with { Preferences = Prefs(p => p with { RecencyPenalty = 1.5f }) })).Should().Contain(e => e.Contains("RecencyPenalty"));
        Errors(Chars(c => c with { Preferences = Prefs(p => p with { RestMinSeconds = 5f, RestMaxSeconds = 1f }) })).Should().Contain(e => e.Contains("Rest"));
        Errors(Chars(c => c with { Preferences = Prefs(p => p with { HistoryDepth = 20 }) })).Should().Contain(e => e.Contains("HistoryDepth"));
    }

    [Fact]
    public void InvalidCharacter_failsSafely_theVibeRunsAsIfItHadNone()
    {
        var bad = Chars(c => c with { Compositions = [Comp("a"), Comp("a")] });
        var withBad = Start(With(bad), seed: 4); var plain = Start(With(null), seed: 4);
        for (int i = 0; i < 400; i++) Fingerprint(withBad.Tick()).Should().Be(Fingerprint(plain.Tick()));
        withBad.Diag!.State.Should().Be(ConductorState.Invalid);
        withBad.Diag.Message.Should().Contain("Duplicate");
        plain.Diag.Should().BeNull();
    }

    // ── Determinism ──────────────────────────────────────────────────────

    private static List<string> Sequence(int seed, double seconds = 600)
    {
        var c = NewConductor(Chars(), seed);
        var seq = new List<string> { "home" };
        for (double t = 0; t < seconds; t += 0.05)
        {
            c.Advance(0.05f, null);
            var id = c.Diagnose().ActiveComposition!;
            if (id != seq[^1]) seq.Add(id);
        }
        return seq;
    }

    [Fact]
    public void SameSeed_givesTheSameCompositionSequence_differentSeedsCanDiffer()
    {
        var a = Sequence(7); var b = Sequence(7);
        a.Should().Equal(b);
        a.Count.Should().BeGreaterThan(10);
        Enumerable.Range(1, 8).Select(s => string.Join(",", Sequence(s))).Distinct().Count().Should().BeGreaterThan(1);
    }

    [Fact]
    public void RandomNumbersAreDrawnOnlyAtSelection_threeEachAndOneAtStart()
    {
        var rng = new CountingRandom(3);
        var c = NewConductor(Chars(), rng: rng);
        rng.Draws.Should().Be(1, "Home's dwell");

        int selections = 0; string last = "home"; var states = ConductorState.Develop;
        for (int i = 0; i < 20000; i++)
        {
            int before = rng.Draws;
            c.Advance(0.05f, null);
            var d = c.Diagnose();
            bool selectedNow = d.State == ConductorState.Exit && states != ConductorState.Exit;
            if (selectedNow) selections++;
            (rng.Draws - before).Should().Be(selectedNow ? 3 : 0, "draws happen at selection and nowhere else");
            states = d.State; last = d.ActiveComposition!;
        }
        selections.Should().BeGreaterThan(10);
        rng.Draws.Should().Be(1 + 3 * selections);
    }

    [Fact]
    public void AVibeWithNoCharacter_hasNoConductor_andDrawsNothing()
    {
        var s = Start(With(null));
        s.Run(5);
        s.Diag.Should().BeNull();
        s.D.HoldComposition(true).Should().BeFalse();
        s.D.NextComposition().Should().BeFalse();
    }

    [Fact]
    public void ACharacterRun_isDeterministicEndToEnd_andLeavesOtherStreamsAlone()
    {
        var a = Start(With(Chars()), seed: 9); var b = Start(With(Chars()), seed: 9);
        for (int i = 0; i < 2000; i++) Fingerprint(a.Tick()).Should().Be(Fingerprint(b.Tick()));

        // Color and Stage streams are the same with or without a Character: a Character whose Motion never differs from the Vibe's
        // (Motion null everywhere) must produce exactly the plain Vibe's output.
        var quiet = Chars(c => c with { Compositions = [Comp("x"), Comp("y")] });
        var withChar = Start(With(quiet), seed: 5); var plain = Start(With(null), seed: 5);
        for (int i = 0; i < 2000; i++) Fingerprint(withChar.Tick()).Should().Be(Fingerprint(plain.Tick()));
    }

    // ── Selection behaviour ──────────────────────────────────────────────

    [Fact]
    public void NeverRepeatsImmediately_whenAlternativesExist_andOnlyPicksPermittedSuccessors()
    {
        var c = Chars(c => c with
        {
            Home = Comp("home", successors: ["wave"]),
            Compositions = [Comp("wave", MotionProfiles.CurtainWaveForward, successors: ["home", "pulse"]), Comp("pulse", MotionProfiles.Pulsation, successors: ["home"])],
        });
        var seq = Sequence2(c, 3000);
        for (int i = 1; i < seq.Count; i++)
        {
            seq[i].Should().NotBe(seq[i - 1]);
            var prev = c.Home.Id == seq[i - 1] ? c.Home : c.Compositions.Single(x => x.Id == seq[i - 1]);
            if (prev.Successors is { } allowed) allowed.Should().Contain(seq[i]);
        }
        seq.Should().Contain("pulse");
    }

    private static List<string> Sequence2(Character character, double seconds, int seed = 2)
    {
        var c = NewConductor(character, seed);
        var seq = new List<string> { character.Home.Id };
        for (double t = 0; t < seconds; t += 0.05) { c.Advance(0.05f, null); var id = c.Diagnose().ActiveComposition!; if (id != seq[^1]) seq.Add(id); }
        return seq;
    }

    [Fact]
    public void ReturnsHomeAfterTooManyCompositionsAway()
    {
        var c = Chars(c => c with { Preferences = Prefs(p => p with { MaxAwayCompositions = 2, HomeWeightBoost = 0f }) });
        var seq = Sequence2(c, 4000);
        int away = 0;
        foreach (var id in seq.Skip(1)) { away = id == "home" ? 0 : away + 1; away.Should().BeLessThanOrEqualTo(2); }
    }

    [Fact]
    public void RecencyPenalty_spreadsChoices()
    {
        var weighted = Chars(c => c with { Preferences = Prefs(p => p with { RecencyPenalty = 0.9f, HomeWeightBoost = 0f, MaxAwayCompositions = 0 }) });
        var seq = Sequence2(weighted, 6000);
        seq.Distinct().Count().Should().Be(4);
    }

    [Fact]
    public void DwellTimesDiffer_withinTheirRange()
    {
        var c = NewConductor(Chars(c => c with { Home = Comp("home", dwellMin: 5f, dwellMax: 15f), Compositions = [Comp("a", dwellMin: 5f, dwellMax: 15f), Comp("b", dwellMin: 5f, dwellMax: 15f)] }), 6);
        var dwells = new List<float>(); float seen = 0f;
        for (int i = 0; i < 40000; i++)
        {
            c.Advance(0.05f, null);
            var d = c.Diagnose();
            if (d.State == ConductorState.Develop) seen = d.ElapsedDwellSeconds + d.RemainingDwellSeconds;
            else if (seen > 0) { dwells.Add(seen); seen = 0; }
        }
        dwells.Count.Should().BeGreaterThan(5);
        dwells.Should().OnlyContain(d => d >= 5f - 0.06f && d <= 15f + 0.06f);
        dwells.Distinct().Count().Should().BeGreaterThan(3);
    }

    // ── Lifecycle and presence ───────────────────────────────────────────

    [Fact]
    public void BeginsAtHome_fullyPresent_inDevelop()
    {
        var c = NewConductor(Chars());
        var d = c.Diagnose();
        d.State.Should().Be(ConductorState.Develop); d.ActiveComposition.Should().Be("home"); d.AtHome.Should().BeTrue();
        d.Presence.Should().Be(1f); c.Cue.Presence.Should().Be(1f); d.LastReason.Should().Be(SelectionReason.Initial);
        d.Executed.Should().Be(ConductorEngines.Motion);
    }

    [Fact]
    public void FollowsDevelopExitRestEnterDevelop_withTheRightPresence()
    {
        var c = NewConductor(Chars());
        var order = new List<ConductorState> { ConductorState.Develop };
        float prev = 1f;
        for (int i = 0; i < 2000; i++)
        {
            c.Advance(0.025f, null);
            var d = c.Diagnose();
            if (d.State != order[^1]) order.Add(d.State);
            switch (d.State)
            {
                case ConductorState.Exit: d.Presence.Should().BeLessThanOrEqualTo(prev + 1e-6f); d.PendingComposition.Should().NotBeNull(); break;
                case ConductorState.Rest: d.Presence.Should().Be(0f); break;
                case ConductorState.Enter: d.Presence.Should().BeGreaterThanOrEqualTo(prev - 1e-6f); break;
                case ConductorState.Develop: d.Presence.Should().Be(1f); d.PendingComposition.Should().BeNull(); break;
            }
            prev = d.Presence;
            if (order.Count > 9) break;
        }
        order.Take(9).Should().Equal(
            ConductorState.Develop, ConductorState.Exit, ConductorState.Rest, ConductorState.Enter,
            ConductorState.Develop, ConductorState.Exit, ConductorState.Rest, ConductorState.Enter, ConductorState.Develop);
    }

    [Fact]
    public void ProfilesSwapOnlyAtZeroPresence_afterTheOutgoingGestureRenderedOnceAtZero()
    {
        var c = NewConductor(Chars(), 3);
        MotionProfile? last = c.Active!.Motion; float lastPresence = c.Cue.Presence;
        int swaps = 0;
        for (int i = 0; i < 20000; i++)
        {
            c.Advance(0.025f, null);
            var motion = c.Active!.Motion; float p = c.Cue.Presence;
            if (!ReferenceEquals(motion, last))
            {
                swaps++;
                p.Should().Be(0f, "the incoming profile is first seen at presence 0");
                lastPresence.Should().Be(0f, "the outgoing profile's last frame was at presence 0");
            }
            last = motion; lastPresence = p;
        }
        swaps.Should().BeGreaterThan(5);
    }

    [Fact]
    public void ZeroLengthPhases_doNotStall()
    {
        var c = Chars(c => c with
        {
            Home = Comp("home", entry: 0f, exit: 0f),
            Compositions = [Comp("a", MotionProfiles.Pulsation, entry: 0f, exit: 0f)],
            Preferences = Prefs(p => p with { RestMinSeconds = 0f, RestMaxSeconds = 0f }),
        });
        var seq = Sequence2(c, 200);
        seq.Count.Should().BeGreaterThan(10);
    }

    // ── Hold and Next ────────────────────────────────────────────────────

    [Fact]
    public void Hold_freezesTheDwell_andReleaseResumes()
    {
        var c = NewConductor(Chars());
        c.SetHeld(true);
        for (int i = 0; i < 4000; i++) c.Advance(0.05f, null);
        var held = c.Diagnose();
        held.State.Should().Be(ConductorState.Develop); held.ActiveComposition.Should().Be("home"); held.Held.Should().BeTrue();
        held.ElapsedDwellSeconds.Should().Be(0f);

        c.SetHeld(false);
        for (int i = 0; i < 400; i++) c.Advance(0.05f, null);
        c.Diagnose().History.Count.Should().BeGreaterThan(1);
    }

    [Fact]
    public void HoldDuringATransition_letsItCompleteThenFreezes()
    {
        var c = NewConductor(Chars(), 2);
        for (int i = 0; i < 4000 && c.Diagnose().State != ConductorState.Exit; i++) c.Advance(0.05f, null);
        c.Diagnose().State.Should().Be(ConductorState.Exit);
        c.SetHeld(true);
        for (int i = 0; i < 400; i++) c.Advance(0.05f, null);
        var d = c.Diagnose();
        d.State.Should().Be(ConductorState.Develop, "the in-flight transition completed rather than freezing half-faded");
        d.Presence.Should().Be(1f);
        var id = d.ActiveComposition;
        for (int i = 0; i < 4000; i++) c.Advance(0.05f, null);
        c.Diagnose().ActiveComposition.Should().Be(id);
    }

    [Fact]
    public void Next_movesOnNow_bypassesHold_isIgnoredMidTransition_andHoldPersists()
    {
        var c = NewConductor(Chars(), 5);
        c.SetHeld(true);
        c.RequestNext().Should().BeTrue("Next bypasses Hold");
        c.Diagnose().State.Should().Be(ConductorState.Exit);
        c.Diagnose().LastByOperator.Should().BeTrue();
        c.RequestNext().Should().BeFalse("a transition is never interrupted");

        for (int i = 0; i < 1000; i++) c.Advance(0.05f, null);
        var arrived = c.Diagnose();
        arrived.State.Should().Be(ConductorState.Develop); arrived.ActiveComposition.Should().NotBe("home"); arrived.Held.Should().BeTrue();
        for (int i = 0; i < 4000; i++) c.Advance(0.05f, null);
        c.Diagnose().ActiveComposition.Should().Be(arrived.ActiveComposition, "still held after Next");
    }

    // ── Time and music ───────────────────────────────────────────────────

    [Fact]
    public void ZeroTimeScale_pausesTheConductor_whileMotionKeepsItsOwnTime()
    {
        var s = Start(With(Chars()), seed: 3);
        s.Run(3);
        var before = s.Diag!;
        s.D.SetTimeScale(0f);
        s.Run(30);
        var after = s.Diag!;
        after.State.Should().Be(before.State);
        after.Presence.Should().Be(before.Presence);
        after.PhaseElapsedSeconds.Should().Be(before.PhaseElapsedSeconds);
        after.ElapsedDwellSeconds.Should().Be(before.ElapsedDwellSeconds);

        s.D.SetTimeScale(1f);
        s.Run(2);
        s.Diag!.PhaseElapsedSeconds.Should().NotBe(before.PhaseElapsedSeconds, "it resumes where it paused");
    }

    [Fact]
    public void TimeScale_scalesTheLifecycle()
    {
        float Elapsed(float scale)
        {
            var s = Start(With(Chars(c => c with { Home = Comp("home", dwellMin: 100f, dwellMax: 100.5f) })), seed: 2);
            s.D.SetTimeScale(scale);
            s.Run(4);
            return s.Diag!.ElapsedDwellSeconds;
        }
        Elapsed(5f).Should().BeApproximately(Elapsed(1f) * 5f, 0.5f);
    }

    [Fact]
    public void WithoutAudio_theConductorStillMoves_andAlignmentFallsBackAfterItsGrace()
    {
        var aligned = Chars(c => c with { Preferences = Prefs(p => p with { Alignment = MusicAlignment.Bar, AlignmentGraceSeconds = 4f }), Home = Comp("home", dwellMin: 2f, dwellMax: 2.5f) });
        var c = NewConductor(aligned, 1);
        double dwellOver = -1, exitAt = -1;
        for (double t = 0; t < 30 && exitAt < 0; t += 0.05)
        {
            c.Advance(0.05f, null);
            var d = c.Diagnose();
            if (dwellOver < 0 && d.AwaitingBoundary) dwellOver = t;
            if (d.State == ConductorState.Exit) exitAt = t;
        }
        dwellOver.Should().BeGreaterThan(0);
        (exitAt - dwellOver).Should().BeApproximately(4.0, 0.2, "no beat lock: the grace period decides, deterministically");
    }

    [Fact]
    public void WithABeatLock_alignmentLeavesOnABarBoundary_wellInsideTheGrace()
    {
        var aligned = Chars(c => c with { Preferences = Prefs(p => p with { Alignment = MusicAlignment.Bar, AlignmentGraceSeconds = 30f }), Home = Comp("home", dwellMin: 2f, dwellMax: 2.5f) });
        var c = NewConductor(aligned, 1);
        double dwellOver = -1, exitAt = -1;
        for (double t = 0; t < 40 && exitAt < 0; t += 0.025)
        {
            c.Advance(0.025f, SyntheticAudio.At(AudioCondition.Steady120, t, 0.025));
            var d = c.Diagnose();
            if (dwellOver < 0 && d.AwaitingBoundary) dwellOver = t;
            if (d.State == ConductorState.Exit) exitAt = t;
        }
        exitAt.Should().BeGreaterThan(0);
        (exitAt - dwellOver).Should().BeLessThan(2.2, "a 120 BPM bar is two seconds; far less than the 30 s grace");
    }

    // ── Vibe and Phase resets ────────────────────────────────────────────

    [Fact]
    public void ChangingVibeOrPhase_restartsFromHome_orDropsTheConductor()
    {
        var s = Start(With(Chars()), seed: 4);
        s.Run(20);
        s.Diag!.History.Count.Should().BeGreaterThan(1);

        s.D.SetVibeDefinition(With(Chars()));
        var d = s.Diag!;
        d.State.Should().Be(ConductorState.Develop); d.ActiveComposition.Should().Be("home"); d.History.Should().Equal("home");

        s.D.SetVibe("ColorContrast");   // a catalogue Vibe of the current phase: no Character
        s.Diag.Should().BeNull();
        s.D.SetVibeDefinition(With(Chars())); s.Diag.Should().NotBeNull();
        s.D.SetPhase(PartyPhase.Moonlight);
        s.Diag.Should().BeNull("a Phase change selects a catalogue Vibe");
    }

    [Fact]
    public void TheConductorNeverChangesPhaseOrVibeByItself()
    {
        var s = Start(With(Chars()), seed: 6);
        var first = s.D.BuildStatus();
        s.Run(300);
        var last = s.D.BuildStatus();
        last.ActivePhase.Should().Be(first.ActivePhase); last.ActiveVibeName.Should().Be(first.ActiveVibeName);
    }
}
