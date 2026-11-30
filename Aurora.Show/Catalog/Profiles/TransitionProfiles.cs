namespace Aurora.Show;

// One profile — the catalog baseline. The six that used to live here were a 1→2→4→8→16 s
// timer ladder plus a music-triggered entry and a manual one, and the intervals were chosen
// by reasoning about pace rather than by watching the room: how long a look should hold
// before it reads as static is exactly the kind of judgement that needs the fixtures lit.
//
// Note this leaves the catalog entirely timer-driven — MusicBeatBass was the only Music-mode
// entry, so nothing authored consumes a beat or bass trigger right now. The audio layer still
// runs and TransitionEngine's music path is still covered by tests, which build their own
// profiles. Rebuild the ladder, and the music entry, against the rig.

internal static class TransitionProfiles
{
    /// <summary>
    /// The only timer entry, so it is named for its mode alone. Its interval and blend live in the
    /// description and the fields, not the name: both are placeholders awaiting the room, and a
    /// name asserting "8–16 s" or "Smooth" would either go stale the first time one is retuned or
    /// imply a faster sibling that does not exist. See Specs.Reference/07-Profiles.md, "Naming".
    /// </summary>
    internal static readonly TransitionProfile Timer = new()
    {
        Name          = "Timer",
        DisplayName   = "Timer",
        Description   = "Pick for looks that change on their own, on the clock rather than the music. Timer 8–16s. 6s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 6f,
        Timer         = new TimerSettings { MinSeconds = 8f, MaxSeconds = 16f },
        QuietSuppressionMinDuration = 3f,
    };

    // For Color Flow / Color Duet — the slower half of the first-hour Sunset progression.
    // Retuned 2026-10-12 from real-rig observation (originally 16–20s/8s, for Lounge's 2026-10-10
    // calmer pace); nothing else in the catalog bound this profile at the time, so the numbers
    // changed in place rather than leaving the old values to a profile nothing used.
    internal static readonly TransitionProfile TimerGentle = new()
    {
        Name          = "TimerGentle",
        DisplayName   = "Timer · Gentle",
        Description   = "Pick for looks that change on their own, slowly and smoothly. Timer 12–16s. 6s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 6f,
        Timer         = new TimerSettings { MinSeconds = 12f, MaxSeconds = 16f },
        QuietSuppressionMinDuration = 3f,
    };

    // 2026-10-10: experimental, for tonight's rig evaluation — Island Groove's interval/blend,
    // tuned to sit comfortably alongside its Pulsation motion.
    internal static readonly TransitionProfile TimerBreathing = new()
    {
        Name          = "TimerBreathing",
        DisplayName   = "Timer · Breathing",
        Description   = "Pick for looks that change on their own, paced for a vibe that also pulses with the music. Timer 15–20s. 6s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 6f,
        Timer         = new TimerSettings { MinSeconds = 15f, MaxSeconds = 20f },
        QuietSuppressionMinDuration = 3f,
    };

    // 2026-10-10: experimental, for tonight's rig evaluation — Color Flow's interval/blend, a
    // shorter hold than Gentle so the triadic hue cycles through more often.
    internal static readonly TransitionProfile TimerFlowing = new()
    {
        Name          = "TimerFlowing",
        DisplayName   = "Timer · Flowing",
        Description   = "Pick for looks that change on their own, a little more often than the baseline, with a long smooth blend. Timer 12–16s. 8s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 8f,
        Timer         = new TimerSettings { MinSeconds = 12f, MaxSeconds = 16f },
        QuietSuppressionMinDuration = 3f,
    };

    // 2026-10-11: experimental, for Velvet — the midpoint of the requested 7–8s blend; the Min/
    // Max interval matches the brief's 15–20s exactly.
    internal static readonly TransitionProfile TimerIntimate = new()
    {
        Name          = "TimerIntimate",
        DisplayName   = "Timer · Intimate",
        Description   = "Pick for looks that change on their own, slowly and smoothly, for an intimate vibe. Timer 15–20s. 7.5s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 7.5f,
        Timer         = new TimerSettings { MinSeconds = 15f, MaxSeconds = 20f },
        QuietSuppressionMinDuration = 3f,
    };

    // 2026-10-11: experimental, for Disco Lounge — the midpoint of the requested 5–7s blend.
    internal static readonly TransitionProfile TimerRhythmic = new()
    {
        Name          = "TimerRhythmic",
        DisplayName   = "Timer · Rhythmic",
        Description   = "Pick for looks that change on their own, a little more often than the baseline, for a vibe that also pulses with the music. Timer 12–18s. 6s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 6f,
        Timer         = new TimerSettings { MinSeconds = 12f, MaxSeconds = 18f },
        QuietSuppressionMinDuration = 3f,
    };

    // 2026-10-11: experimental, for Accent — the midpoint of the requested 6–8s blend.
    internal static readonly TransitionProfile TimerFocused = new()
    {
        Name          = "TimerFocused",
        DisplayName   = "Timer · Focused",
        Description   = "Pick for looks that change on their own, slowly and smoothly, for a vibe built around a single accent. Timer 15–20s. 7s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 7f,
        Timer         = new TimerSettings { MinSeconds = 15f, MaxSeconds = 20f },
        QuietSuppressionMinDuration = 3f,
    };

    // For Soft Pulse / Pulsating Duet — the faster, music-responsive half of the first-hour
    // Sunset progression. Originally "TimerWelcome", shared by all four first-hour vibes at the
    // same 8–12s/4s numbers; renamed 2026-10-12 once the batch split into a Gentle/Rhythmic pair
    // rather than one shared timing. Not named "TimerRhythmic" — that name is already taken by
    // Disco Lounge's own profile, at different numbers (12–18s/6s); reusing it here would have
    // put two differently-tuned entries behind one label in the Studio picker.
    internal static readonly TransitionProfile TimerPulsing = new()
    {
        Name          = "TimerPulsing",
        DisplayName   = "Timer · Pulsing",
        Description   = "Pick for looks that change on their own, often, for a vibe that also pulses with the music. Timer 8–12s. 4s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 4f,
        Timer         = new TimerSettings { MinSeconds = 8f, MaxSeconds = 12f },
        QuietSuppressionMinDuration = 3f,
    };

    // 2026-10-17: Starbound Phase — high-energy dance transition profiles.

    // Dance Pulse: Moderate pace with smooth blends
    internal static readonly TransitionProfile TimerEnergetic = new()
    {
        Name          = "TimerEnergetic",
        DisplayName   = "Timer · Energetic",
        Description   = "Pick for energetic looks that change at a noticeable pace. Timer 6–10s. 3s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 3f,
        Timer         = new TimerSettings { MinSeconds = 6f, MaxSeconds = 10f },
        QuietSuppressionMinDuration = 3f,
    };

    // Beam Dance / Disco Fever: Moderate beam movement pace
    internal static readonly TransitionProfile TimerBeamDance = new()
    {
        Name          = "TimerBeamDance",
        DisplayName   = "Timer · Beam Dance",
        Description   = "Pick for moving beam effects that change at a moderate pace. Timer 8–12s. 4s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 4f,
        Timer         = new TimerSettings { MinSeconds = 8f, MaxSeconds = 12f },
        QuietSuppressionMinDuration = 3f,
    };

    // Color Storm: Fast color evolution
    internal static readonly TransitionProfile TimerStorm = new()
    {
        Name          = "TimerStorm",
        DisplayName   = "Timer · Storm",
        Description   = "Pick for rapid color contrasts with fast evolution. Timer 5–8s. 2s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 2f,
        Timer         = new TimerSettings { MinSeconds = 5f, MaxSeconds = 8f },
        QuietSuppressionMinDuration = 2f,
    };

    // Spider Chase: Coordinated Spider timing
    internal static readonly TransitionProfile TimerChaseSync = new()
    {
        Name          = "TimerChaseSync",
        DisplayName   = "Timer · Chase Sync",
        Description   = "Pick for coordinated multi-Spider chase patterns. Timer 6–10s. 3s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 3f,
        Timer         = new TimerSettings { MinSeconds = 6f, MaxSeconds = 10f },
        QuietSuppressionMinDuration = 3f,
    };

    // Laser Flow: Slow, atmospheric laser evolution
    internal static readonly TransitionProfile TimerLaserFlow = new()
    {
        Name          = "TimerLaserFlow",
        DisplayName   = "Timer · Laser Flow",
        Description   = "Pick for dark-room laser atmosphere with slow evolution. Timer 10–16s. 5s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 5f,
        Timer         = new TimerSettings { MinSeconds = 10f, MaxSeconds = 16f },
        QuietSuppressionMinDuration = 4f,
    };

    // Beat Attack / Full Throttle: Fast, beat-responsive timing
    internal static readonly TransitionProfile TimerBeatAttack = new()
    {
        Name          = "TimerBeatAttack",
        DisplayName   = "Timer · Beat Attack",
        Description   = "Pick for maximum energy with fast transitions. Timer 4–8s. 2s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 2f,
        Timer         = new TimerSettings { MinSeconds = 4f, MaxSeconds = 8f },
        QuietSuppressionMinDuration = 2f,
    };

    // 2026-10-17: Afterglow Phase — progressively longer intervals and blends for the final
    // party phase, reducing visual change frequency as energy decreases.

    // Last Dance / Slow Groove: Gentle evolution
    internal static readonly TransitionProfile TimerLastDance = new()
    {
        Name          = "TimerLastDance",
        DisplayName   = "Timer · Last Dance",
        Description   = "Pick for gentle evolution as dancing winds down. Timer 12–16s. 6s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 6f,
        Timer         = new TimerSettings { MinSeconds = 12f, MaxSeconds = 16f },
        QuietSuppressionMinDuration = 4f,
    };

    // Disco Echo: Soft sparkle with longer holds
    internal static readonly TransitionProfile TimerDiscoEcho = new()
    {
        Name          = "TimerDiscoEcho",
        DisplayName   = "Timer · Disco Echo",
        Description   = "Pick for soft disco-ball atmosphere with relaxed timing. Timer 14–20s. 7s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 7f,
        Timer         = new TimerSettings { MinSeconds = 14f, MaxSeconds = 20f },
        QuietSuppressionMinDuration = 5f,
    };

    // Velvet Flow: Smooth, understated evolution
    internal static readonly TransitionProfile TimerVelvet = new()
    {
        Name          = "TimerVelvet",
        DisplayName   = "Timer · Velvet",
        Description   = "Pick for smooth, understated color evolution. Timer 15–20s. 8s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 8f,
        Timer         = new TimerSettings { MinSeconds = 15f, MaxSeconds = 20f },
        QuietSuppressionMinDuration = 5f,
    };

    // Night Drift: Gentle spatial color contrast
    internal static readonly TransitionProfile TimerNightDrift = new()
    {
        Name          = "TimerNightDrift",
        DisplayName   = "Timer · Night Drift",
        Description   = "Pick for gentle spatial color evolution. Timer 16–22s. 8s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 8f,
        Timer         = new TimerSettings { MinSeconds = 16f, MaxSeconds = 22f },
        QuietSuppressionMinDuration = 6f,
    };

    // Soft Glow: Comfortable atmospheric timing
    internal static readonly TransitionProfile TimerSoftGlow = new()
    {
        Name          = "TimerSoftGlow",
        DisplayName   = "Timer · Soft Glow",
        Description   = "Pick for comfortable atmospheric lighting. Timer 18–24s. 9s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 9f,
        Timer         = new TimerSettings { MinSeconds = 18f, MaxSeconds = 24f },
        QuietSuppressionMinDuration = 6f,
    };

    // Midnight Blue: Restrained monochromatic evolution
    internal static readonly TransitionProfile TimerMidnight = new()
    {
        Name          = "TimerMidnight",
        DisplayName   = "Timer · Midnight",
        Description   = "Pick for restrained monochromatic atmosphere. Timer 20–28s. 10s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 10f,
        Timer         = new TimerSettings { MinSeconds = 20f, MaxSeconds = 28f },
        QuietSuppressionMinDuration = 7f,
    };

    // Final Glow: Minimal closing atmosphere
    internal static readonly TransitionProfile TimerFinalGlow = new()
    {
        Name          = "TimerFinalGlow",
        DisplayName   = "Timer · Final Glow",
        Description   = "Pick for minimal closing atmosphere with very slow evolution. Timer 24–32s. 10–12s blend.",
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = 11f,
        Timer         = new TimerSettings { MinSeconds = 24f, MaxSeconds = 32f },
        QuietSuppressionMinDuration = 8f,
    };

    // ── Catalog V1 (experimental) ────────────────────────────────────────────────────────────────
    // Colour and Stage run on their own cadences (LayerCadence): the top-level fields schedule Color, StageCadence
    // schedules Stage. Music profiles trigger on a beat and wait for a bar / phrase boundary when tempo is locked;
    // with no audio or no lock the FallbackWindowSeconds timer carries them, so a Vibe still moves with the music off.
    // All values are provisional and are timings of intent, not of measurement.

    private static TimerSettings Every(float min, float max) => new() { MinSeconds = min, MaxSeconds = max };

    private static MusicSettings OnBeat(TransitionQuantization quantization, float cooldown, float fallback) => new()
    {
        Triggers = MusicTriggerType.Beat, Quantization = quantization, Cooldown = cooldown, FallbackWindowSeconds = fallback,
    };

    private static TransitionProfile Layered(string name, string displayName, string description,
        float colourBlend, TimerSettings colourTimer, float stageBlend, TimerSettings stageTimer) => new()
    {
        Name          = name,
        DisplayName   = displayName,
        Description   = description,
        Mode          = TransitionTriggerMode.Timer,
        BlendDuration = colourBlend,
        Timer         = colourTimer,
        StageCadence  = new LayerCadence { Mode = TransitionTriggerMode.Timer, BlendDuration = stageBlend, Timer = stageTimer },
    };

    private static TransitionProfile Rhythmic(string name, string displayName, string description,
        float colourBlend, MusicSettings colour, float stageBlend, MusicSettings stage) => new()
    {
        Name          = name,
        DisplayName   = displayName,
        Description   = description,
        Mode          = TransitionTriggerMode.Music,
        BlendDuration = colourBlend,
        Timer         = Every(colour.FallbackWindowSeconds, colour.FallbackWindowSeconds),
        Music         = colour,
        StageCadence  = new LayerCadence
        {
            Mode = TransitionTriggerMode.Music, BlendDuration = stageBlend,
            Timer = Every(stage.FallbackWindowSeconds, stage.FallbackWindowSeconds), Music = stage,
        },
        QuietSuppressionMinDuration = 4f,
    };

    internal static readonly TransitionProfile Tide = Layered("Tide", "Tide",
        "Pick for ambient looks that barely seem to change. Color: Timer 40–55s, 18s blend. Stage: Timer 90–120s, 20s blend.",
        18f, Every(40f, 55f), 20f, Every(90f, 120f));

    // Tide's pace was the experiment's guess; Sunset's first physical review found it too slow to read as evolution
    // (hue steps are only 10-30 degrees, so cadence is the lever used here). Meander keeps Tide's shape and Stage
    // timings and brings the colour round faster: a new look roughly every 45 s instead of every 65 s. Tide stays
    // for the Vibes that want the room to barely move.
    internal static readonly TransitionProfile Meander = Layered("Meander", "Meander",
        "Pick for an ambient room whose colour should visibly wander without hurrying. Color: Timer 26–38s, 14s blend. Stage: Timer 90–120s, 20s blend.",
        14f, Every(26f, 38f), 20f, Every(90f, 120f));

    internal static readonly TransitionProfile SlowField = Layered("SlowField", "Slow Field",
        "Pick when colour should visibly evolve while the room's composition holds. Color: Timer 22–32s, 16s blend. Stage: Timer 120–180s, 20s blend.",
        16f, Every(22f, 32f), 20f, Every(120f, 180f));

    internal static readonly TransitionProfile Inhale = Layered("Inhale", "Inhale",
        "Pick for slow modulation that needs the look to stay put between breaths. Color: Timer 30–45s, 12s blend. Stage: Timer 60–90s, 15s blend.",
        12f, Every(30f, 45f), 15f, Every(60f, 90f));

    internal static readonly TransitionProfile Gather = Layered("Gather", "Gather",
        "Pick for looks that should change at a conversational pace. Color: Timer 28–40s, 10s blend. Stage: Timer 45–60s, 10s blend.",
        10f, Every(28f, 40f), 10f, Every(45f, 60f));

    internal static readonly TransitionProfile Undertow = Rhythmic("Undertow", "Undertow",
        "Pick for the first music-aware change: Color on a beat, landing on the next 8-bar phrase (fallback 50s). Stage: Timer-paced by the same fallback at 40s.",
        8f, new MusicSettings { Triggers = MusicTriggerType.EnergyRise, MinStrength = 0.1f, Quantization = TransitionQuantization.Phrase8, Cooldown = 25f, FallbackWindowSeconds = 50f },
        8f, OnBeat(TransitionQuantization.Phrase8, 30f, 40f));

    internal static readonly TransitionProfile GroovePhrase = Rhythmic("GroovePhrase", "Groove Phrase",
        "Pick for dance-floor looks that change on the phrase. Color: Music beat to the next 8 bars (fallback 45s), 5s blend. Stage: Music beat to the next 4 bars (fallback 30s), 3s blend.",
        5f, OnBeat(TransitionQuantization.Phrase8, 20f, 45f),
        3f, OnBeat(TransitionQuantization.Phrase4, 12f, 30f));

    internal static readonly TransitionProfile SparkTimer = Layered("SparkTimer", "Spark Timer",
        "Pick for a mirror-ball room that shifts colour and balance on the clock. Color: Timer 20–30s, 6s blend. Stage: Timer 30–45s, 5s blend.",
        6f, Every(20f, 30f), 5f, Every(30f, 45f));

    internal static readonly TransitionProfile Current = Layered("Current", "Current",
        "Pick for colour that keeps flowing under a steady composition. Color: Timer 12–18s, 10s blend. Stage: Timer 60–90s, 15s blend.",
        10f, Every(12f, 18f), 15f, Every(60f, 90f));

    internal static readonly TransitionProfile FloatTimer = Layered("FloatTimer", "Float Timer",
        "Pick for slow beam work that should keep its colours for a while. Color: Timer 30–40s, 10s blend. Stage: Timer 40–60s, 8s blend.",
        10f, Every(30f, 40f), 8f, Every(40f, 60f));

    internal static readonly TransitionProfile PhraseDrive = Rhythmic("PhraseDrive", "Phrase Drive",
        "Pick for peak-night looks that turn over with the music. Color: Music beat to the next 4 bars (fallback 24s), 2s blend. Stage: Music beat to the next bar (fallback 12s), 1.5s blend.",
        2f, OnBeat(TransitionQuantization.Phrase4, 14f, 24f),
        1.5f, OnBeat(TransitionQuantization.Bar, 7f, 12f));

    internal static readonly TransitionProfile BarFlip = Rhythmic("BarFlip", "Bar Flip",
        "Pick for rapid transformations: both layers change on a bar line. Color: Music beat to the next bar (fallback 5s), 0.5s blend. Stage: Music beat to the next bar (fallback 8s), 0.5s blend.",
        0.5f, OnBeat(TransitionQuantization.Bar, 3f, 5f),
        0.5f, OnBeat(TransitionQuantization.Bar, 5f, 8f));

    internal static readonly TransitionProfile Composed = Layered("Composed", "Composed",
        "Pick when a generative Spider choreography leads and the colours should stay put long enough to follow it. Color: Timer 30–45s, 6s blend. Stage: Timer 60–90s, 8s blend.",
        6f, Every(30f, 45f), 8f, Every(60f, 90f));

    internal static readonly TransitionProfile EncoreDrive = Rhythmic("EncoreDrive", "Encore Drive",
        "Pick for early-Afterglow energy that turns over a little more slowly than the peak. Color: Music beat to the next 8 bars (fallback 36s), 3s blend. Stage: Music beat to the next 4 bars (fallback 20s), 2s blend.",
        3f, OnBeat(TransitionQuantization.Phrase8, 20f, 36f),
        2f, OnBeat(TransitionQuantization.Phrase4, 10f, 20f));

    internal static readonly TransitionProfile Settle = Layered("Settle", "Settle",
        "Pick for a winding-down look that changes rarely. Color: Timer 50–70s, 20s blend. Stage: Timer 90–120s, 20s blend.",
        20f, Every(50f, 70f), 20f, Every(90f, 120f));

    internal static readonly TransitionProfile Ebb = Rhythmic("Ebb", "Ebb",
        "Pick for a gently music-aware wind-down. Color: Music beat to the next 8 bars (fallback 60s), 10s blend. Stage: Music beat to the next 8 bars (fallback 75s), 10s blend.",
        10f, OnBeat(TransitionQuantization.Phrase8, 30f, 60f),
        10f, OnBeat(TransitionQuantization.Phrase8, 40f, 75f));

    internal static readonly TransitionProfile Stillness = Layered("Stillness", "Stillness",
        "Pick for light that stays as it is. Color: Timer 120–180s, 60s blend. Stage: Timer 240–300s, 60s blend.",
        60f, Every(120f, 180f), 60f, Every(240f, 300f));

    internal static readonly TransitionProfile BlackFade = Layered("BlackFade", "Black Fade",
        "Pick for a look that is entering or holding black. Color: Timer 120–180s, 6s blend. Stage: Timer 120–180s, 6s blend. The 6s blend is the smooth transition into black.",
        6f, Every(120f, 180f), 6f, Every(120f, 180f));

    internal static readonly IReadOnlyList<TransitionProfile> All =
    [
        Timer,
        TimerGentle,
        TimerBreathing,
        TimerFlowing,
        TimerIntimate,
        TimerRhythmic,
        TimerFocused,
        TimerPulsing,
        TimerEnergetic,
        TimerBeamDance,
        TimerStorm,
        TimerChaseSync,
        TimerLaserFlow,
        TimerBeatAttack,
        TimerLastDance,
        TimerDiscoEcho,
        TimerVelvet,
        TimerNightDrift,
        TimerSoftGlow,
        TimerMidnight,
        TimerFinalGlow,
        Tide,
        Meander,
        SlowField,
        Inhale,
        Gather,
        Undertow,
        GroovePhrase,
        SparkTimer,
        Current,
        FloatTimer,
        PhraseDrive,
        BarFlip,
        Composed,
        EncoreDrive,
        Settle,
        Ebb,
        Stillness,
        BlackFade,
    ];
}
