namespace Aurora.Show.Tests;

/// <summary>
/// The seeded regression bar. Catalog V1 runs Color and Stage on independent cadences; the original M10 bar (32 vanilla
/// Vibes on one shared cadence, matching the single-clock director) is kept below as a legacy record.
/// The hashes below were recorded from the single-clock <c>ShowDirector</c> (HEAD of M9) running the same
/// seeded script — Vibe handover, forced look, tuned Color override, cleared overrides, a second handover —
/// and cover every tick's Wash / Spot / Spider output (active, dimmer, strobe, UV, colour, per-lens colours,
/// arm motion). Lasers are left out: their shuffles keep an unseeded generator.
/// </summary>
public sealed class GoldenRegressionTests
{
    private const int Ticks = 2400;

    private static IReadOnlyList<VibeDefinition> AllVibes =>
        [.. SunsetVibes.All, .. MoonlightVibes.All, .. StarboundVibes.All, .. AfterglowVibes.All];

    private static void Mix(ref ulong h, ulong v)
    {
        h ^= v;
        h *= 1099511628211UL;
    }

    private static void Mix(ref ulong h, float f) => Mix(ref h, (ulong)BitConverter.SingleToInt32Bits(f) & 0xFFFFFFFFUL);

    private static void Mix(ref ulong h, RgbColor c)
    {
        Mix(ref h, c.R); Mix(ref h, c.G); Mix(ref h, c.B);
    }

    internal static string RunScript(int index, VibeDefinition vibe, VibeDefinition handoverTo, RigDefinition rig, ColorProfile tuned,
        ISet<string>? omitFixtures = null)
    {
        var director = new ShowDirector(rig, index + 1);
        director.SetVibeFromAnyPhase(vibe.Name);

        ulong h = 14695981039346656037UL;
        var t0  = new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);

        for (int i = 0; i < Ticks; i++)
        {
            if (i == 600)  director.ForceNextLook();
            if (i == 1000) director.SetProfileOverrides(new ProfileOverrides { Color = tuned });
            if (i == 1400) director.ClearProfileOverrides();
            if (i == 1800) director.SetVibeFromAnyPhase(handoverTo.Name);

            var intent = director.Tick(new ShowContext { Now = t0.AddMilliseconds(i * 33L) });

            foreach (var fixture in rig.Fixtures)
            {
                var fi = intent.Fixtures[fixture.Id];
                if (omitFixtures?.Contains(fixture.Name) == true) continue;
                if (fi.Laser is not null || fi.Atmosphere is not null) continue;

                Mix(ref h, fi.IsActive ? 1UL : 0UL);
                Mix(ref h, fi.Dimmer); Mix(ref h, fi.Strobe); Mix(ref h, fi.UV);
                Mix(ref h, fi.Color);
                if (fi.SegmentColors is { } seg) foreach (var c in seg) Mix(ref h, c);
                if (fi.SpiderMotion is { } m) foreach (char ch in m.ToString()) Mix(ref h, (ulong)ch);
            }
        }

        return h.ToString("x16");
    }

    private static readonly ColorProfile Tuned = new() { Name = "tuned", Saturation = 0.55f, Brightness = 0.7f, DriftSpeed = HueStep.Fast, Harmony = ColorHarmony.Triadic };

    private static List<string> Record(RigDefinition rig, ISet<string>? omitFixtures = null)
    {
        var vibes  = AllVibes;
        var actual = new List<string>();
        for (int i = 0; i < vibes.Count; i++)
            actual.Add($"{vibes[i].Name}={RunScript(i, vibes[i], vibes[(i + 7) % vibes.Count], rig, Tuned, omitFixtures)}");
        return actual;
    }

    /// <summary>
    /// Catalog V1's recording. Every fixture on the active rig is hashed, the Pixel Bar and Spiders included, over the
    /// same seeded script as the legacy baseline below (Vibe handover, forced look, tuned Color override, cleared
    /// overrides, a second handover). <c>CatalogV1Tests.EveryVibe_isDeterministic_forAGivenSeed</c> proves the run is
    /// repeatable before these were pinned. They differ from <see cref="LegacyVanillaGoldenActiveRig"/> in every row, by
    /// design: the whole catalog was replaced.
    /// </summary>
    [Fact]
    public void EveryCatalogV1Vibe_onTheActiveRig_matchesTheRecordedOutput()
    {
        var actual = Record(RigDefinition.CreateDefaultRig());

        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "aurora_golden_v1.txt"), actual);
        AllVibes.Should().HaveCount(32);

        if (GoldenV1.Length == 0) return;   // recording run

        actual.Should().Equal(GoldenV1);
    }

    [Fact]
    public void TheRecordedOutput_isDistinctForEveryVibe()
    {
        GoldenV1.Select(g => g.Split('=')[1]).Should().OnlyHaveUniqueItems("no two Vibes may produce the same picture over the script");
    }

    // ── Legacy baseline, preserved ──
    // The vanilla catalog (tag aurora-pre-vibe-redesign) was recorded on both rigs. These are kept verbatim as the
    // historical record of what that catalog produced; nothing asserts them any more because the Vibes that produced them
    // no longer exist. Checking out the tag and running the previous version of this file reproduces them.
    // Recorded from the active rig (no Spider C). Equal to the values above with Spider C left out of the hash —
    // RetiringSpiderC_changesNothingForTheFixturesThatRemain proves that, so this is not a free re-record.
    internal static readonly string[] LegacyVanillaGoldenActiveRig =
    [
        "ColorFlow=f2dcfc4472fb573d",
        "ColorDuet=e2f89eec6026a224",
        "SoftPulse=bb496bb8896f9dc8",
        "PulsatingDuet=b11065324916e534",
        "CurtainGlow=50eb1f7e0f858b41",
        "CurtainDuet=27906f83393343ae",
        "CurtainPulse=cc3ad51fb05a8425",
        "PulseDuet=856e593e192f379e",
        "DiscoGlow=ae4a5f5f1a03f6af",
        "DiscoPulse=24ae4dadf2035cbc",
        "CurtainChase=f59fcd713a5dc908",
        "RhythmChase=cb45c714520f02f1",
        "OuterGlow=f48d68aaf4ac18a5",
        "ColorShift=c2a2976fc15ed1c2",
        "GrooveFlow=79c3bec7594c3bb8",
        "RhythmFlow=bfbc39b64b1ae6b9",
        "DancePulse=773b504ba7ef2ad9",
        "BeamDance=0a3ddfc916378ef4",
        "ColorStorm=c06a70aa47b6b41b",
        "SpiderChase=be43efc95184cf41",
        "LaserFlow=f5c6ef56ed312917",
        "DiscoFever=d9d903c63512a075",
        "BeatAttack=13769367e1b9fae7",
        "FullThrottle=f3c51f0fa1e0f2f0",
        "LastDance=a31b81f87b042f53",
        "SlowGroove=ca5f90cc3dfedd54",
        "DiscoEcho=9290ba5ffcdf3632",
        "VelvetFlow=3e02b10f8ae2136a",
        "NightDrift=ca95ddfbd3718b5d",
        "SoftGlow=3f62b1b5951f26f8",
        "MidnightBlue=434812f28d0c5513",
        "FinalGlow=aa6fee0188db76e4",
    ];

    // Recorded from the single-clock ShowDirector.
    private static readonly string[] Golden =
    [
        "ColorFlow=31fea8bcc091d0fd",
        "ColorDuet=ec28ef5546dff02e",
        "SoftPulse=871416c94c695c68",
        "PulsatingDuet=868a9599c86eb8d2",
        "CurtainGlow=8ae3541455706df9",
        "CurtainDuet=c2ccd9e6b4f0d6c4",
        "CurtainPulse=d558080545c8d3a1",
        "PulseDuet=56853ed0d259979e",
        "DiscoGlow=4abde4d6bc825987",
        "DiscoPulse=633dccf5909f9414",
        "CurtainChase=6a40205b6313e30a",
        "RhythmChase=e30dc1935a47e9f1",
        "OuterGlow=d4b82eba3e7c1559",
        "ColorShift=0369eaba0aa5a086",
        "GrooveFlow=12053b6fb7ea0f66",
        "RhythmFlow=dd7a14daab7b7397",
        "DancePulse=1887286640e87395",
        "BeamDance=4522db3720221706",
        "ColorStorm=edf928c0396c88bd",
        "SpiderChase=a4234eda8e881c61",
        "LaserFlow=0af297744c5ef777",
        "DiscoFever=3f127099a140dc67",
        "BeatAttack=707977dc72581709",
        "FullThrottle=2b356a03f0bed078",
        "LastDance=2276569b0016cd9f",
        "SlowGroove=d86ce97cad4674ae",
        "DiscoEcho=e4f82d9ac8501370",
        "VelvetFlow=6784892492ba26c6",
        "NightDrift=0604b89277a89ff5",
        "SoftGlow=e290ee063b53fea0",
        "MidnightBlue=3dfaca369d11c6bb",
        "FinalGlow=a2fc1d469e7a7fa8",
    ];

    // Recorded from the active rig on Catalog V1 (see EveryCatalogV1Vibe_onTheActiveRig_matchesTheRecordedOutput).
    private static readonly string[] GoldenV1 =
    [
        "ImmersiveGlow=9094d5c632377f43",
        "ColorContrast=7193cf89cb37a3bb",
        "LivingGradient=01d42fbed2c5e2a2",
        "IslandsOfLight=bbe3866f37b10a07",
        "BreathingAtmosphere=f46a578a221b4663",
        "CurtainSerenity=ed3a9b2dcc526aee",
        "TheInvitation=ebd3a4365f35cf8f",
        "MusicalUndercurrent=c1d7bc14ba691b88",
        "DiscoSpark=1d69d4dff57f9182",
        "DeepGroove=70051a5422bd4e4f",
        "RhythmExchange=3a25f48b6a644e58",
        "LiquidMotion=31e9552ef3711fc0",
        "FindingTheGroove=a6781488631ce979",
        "FloatingBeams=2f781a59b851b794",
        "DiscoCelebration=ba10fe9107c622e8",
        "ImmersiveClub=05469429c9f6ee6c",
        "RhythmMachine=e0c42addee190cee",
        "ChaseMania=14b0d18a9744fa94",
        "KineticEnergy=4af2722d1ada509d",
        "ColorExplosion=d34b07748659c8c2",
        "SpiderSymphony=c09827704332d425",
        "LaserDimension=9bafaea3346e5bc1",
        "PixelMayhem=94164674a35abb7d",
        "ShadowStrike=c3aa97443f0fed94",
        "DarkEnergy=68ee30e274bebef3",
        "FestiveDance=7b79e188fbf5dde0",
        "MidnightDisco=c41f43f1c0cff5ee",
        "GentleLanding=c3bc699405f240d2",
        "FadingRhythm=cdc590e359a72501",
        "AfterhoursDrift=424e2bf9466405c1",
        "SoftConversation=f4cc891f4cc82c60",
        "AllBlack=63b0f74eb0dbbd31",
    ];
}
