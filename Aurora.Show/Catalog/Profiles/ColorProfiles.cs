namespace Aurora.Show;

// One profile — the catalog baseline. The tiers that used to live here (0.35–0.45 pastel,
// 0.85–1.0 vivid, and a full-saturation entry) were authored before the rig was up, from
// guesses about how these emitters and this room behave. Several of those guesses have since
// been contradicted by rig data, so they are not a useful starting point and were removed
// rather than re-tuned. Rebuild the tiers from measurement; see Specs.Reference/07-Profiles.md.

internal static class ColorProfiles
{
    // Brightness is HSV value, not the room's light level: the level a look runs at is the
    // StageProfile's intensity band, which rides the hardware master dimmer. So this sits high —
    // low Brightness would shrink the RGB values themselves, which costs 8-bit hue resolution
    // and starves the Wash's already-weak red emitter (rig data measured red as nearly invisible
    // below 0.50). "Dim" is BackdropOnly's 35–50% band, not a dark palette.
    internal static readonly ColorProfile SlowAnalogous = new()
    {
        Name        = "SlowAnalogous",
        DisplayName = "Slow · Analogous",
        Description = "Pick for an ambient wash that holds one cohesive colour and moves off it slowly. Saturation 0.70, Brightness 0.85. Slow drift. Analogous.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.Analogous,
        Saturation  = 0.70f,
        Brightness  = 0.85f,
    };

    // 2026-10-10: experimental, for tonight's rig evaluation — same shape as SlowAnalogous but a
    // touch more saturated, paired with Island Groove's Pulsation so the breathing motion reads
    // against a slightly richer hue rather than the baseline's pastel.
    internal static readonly ColorProfile SlowAnalogousRich = new()
    {
        Name        = "SlowAnalogousRich",
        DisplayName = "Slow · Analogous · Rich",
        Description = "Pick for an ambient wash a touch more saturated than the baseline. Saturation 0.75, Brightness 0.85. Slow drift. Analogous.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.Analogous,
        Saturation  = 0.75f,
        Brightness  = 0.85f,
    };

    // 2026-10-10: experimental, for tonight's rig evaluation — Color Flow's triadic alternative
    // to the analogous baseline.
    internal static readonly ColorProfile SlowTriadic = new()
    {
        Name        = "SlowTriadic",
        DisplayName = "Slow · Triadic",
        Description = "Pick for an ambient wash that cycles three well-spaced hues slowly. Saturation 0.65, Brightness 0.85. Slow drift. Triadic.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.Triadic,
        Saturation  = 0.65f,
        Brightness  = 0.85f,
    };

    // 2026-10-11: experimental, for Velvet — one hue carried across light/dark steps rather than
    // several hues. A touch richer than the baseline's saturation for a more intimate feel.
    //
    // Important limitation: ColorEngine's seed hue is global runtime state that drifts around
    // the full 360° wheel regardless of Harmony (see ColorEngine.cs — AdvanceSeed has no notion
    // of a preferred range, and Generate/AdvanceSeed are shared by every Vibe in every Phase).
    // Nothing in the current engine lets a profile bias or clamp which hue family that seed
    // lands on. So Velvet's Monochrome harmony guarantees "one hue at a time, light-to-dark" —
    // it does NOT guarantee that hue stays in the magenta/violet/red range the brief asked for;
    // over enough time it will drift through every hue on the wheel, including yellows and
    // greens, exactly like SlowTriadic or any other profile. Delivering an actual magenta/
    // violet/red constraint would need new ColorEngine capability (e.g. a seed-hue range clamp
    // or reflection at the band edges), which this batch does not add.
    internal static readonly ColorProfile SlowMonochrome = new()
    {
        Name        = "SlowMonochrome",
        DisplayName = "Slow · Monochrome",
        Description = "Pick for an intimate wash that holds one hue across light-to-dark steps. Saturation 0.75, Brightness 0.85. Slow drift. Monochrome. Note: the hue itself still drifts through the full wheel over time — see remarks on this field.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.Monochrome,
        Saturation  = 0.75f,
        Brightness  = 0.85f,
    };

    // 2026-10-11: experimental, for Disco Lounge — opposite-hue pairing for a more playful,
    // higher-contrast look than the analogous/triadic profiles, at the baseline's saturation.
    internal static readonly ColorProfile SlowComplementary = new()
    {
        Name        = "SlowComplementary",
        DisplayName = "Slow · Complementary",
        Description = "Pick for a playful wash that pairs two opposite hues slowly. Saturation 0.70, Brightness 0.85. Slow drift. Complementary.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.Complementary,
        Saturation  = 0.70f,
        Brightness  = 0.85f,
    };

    // 2026-10-11: experimental, for Accent — a different three-hue spacing from Analogous/
    // Triadic, kept distinct from Lounge's SlowAnalogous so Accent reads as its own identity
    // rather than "Lounge plus a spot."
    internal static readonly ColorProfile SlowSplitComplementary = new()
    {
        Name        = "SlowSplitComplementary",
        DisplayName = "Slow · Split Complementary",
        Description = "Pick for a wash that pairs one hue against two neighbours of its opposite. Saturation 0.70, Brightness 0.85. Slow drift. Split Complementary.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.SplitComplementary,
        Saturation  = 0.70f,
        Brightness  = 0.85f,
    };

    // 2026-10-12: for Color Duet, refined from real-rig observation — same shape as
    // SlowSplitComplementary but a touch more saturated. Accent already binds
    // SlowSplitComplementary at 0.70, so this is its own instance rather than a mutation:
    // Accent is a different phase-progression vibe and must not move when Color Duet is retuned.
    internal static readonly ColorProfile SlowSplitComplementaryRich = new()
    {
        Name        = "SlowSplitComplementaryRich",
        DisplayName = "Slow · Split Complementary · Rich",
        Description = "Pick for a wash that pairs one hue against two neighbours of its opposite, a touch more saturated than the baseline. Saturation 0.75, Brightness 0.85. Slow drift. Split Complementary.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.SplitComplementary,
        Saturation  = 0.75f,
        Brightness  = 0.85f,
    };

    // 2026-10-12: for Soft Pulse, refined from real-rig observation — the first Medium-drift
    // catalog entry. Part of the first-hour Sunset progression's second half: noticeably more
    // active color movement than Color Flow/Color Duet's Slow drift, paired with higher
    // saturation so the faster movement reads as a deliberate step up, not just noise.
    internal static readonly ColorProfile MediumAnalogous = new()
    {
        Name        = "MediumAnalogous",
        DisplayName = "Medium · Analogous",
        Description = "Pick for an ambient wash that holds one cohesive colour and moves off it at a noticeable pace. Saturation 0.80, Brightness 0.85. Medium drift. Analogous.",
        DriftSpeed  = HueStep.Medium,
        Harmony     = ColorHarmony.Analogous,
        Saturation  = 0.80f,
        Brightness  = 0.85f,
    };

    // 2026-10-12: for Pulsating Duet — the richest and fastest-drifting of the first-hour
    // Sunset progression, pairing Medium drift with the highest saturation in the batch so the
    // Split pattern's contrasting hues read as vivid rather than pastel.
    internal static readonly ColorProfile MediumSplitComplementary = new()
    {
        Name        = "MediumSplitComplementary",
        DisplayName = "Medium · Split Complementary",
        Description = "Pick for a wash that pairs one hue against two neighbours of its opposite, moving at a noticeable pace. Saturation 0.85, Brightness 0.85. Medium drift. Split Complementary.",
        DriftSpeed  = HueStep.Medium,
        Harmony     = ColorHarmony.SplitComplementary,
        Saturation  = 0.85f,
        Brightness  = 0.85f,
    };

    // 2026-10-17: Starbound Phase — high-energy dance profiles. Medium drift with elevated
    // saturation for energetic color without excessive color chaos.
    internal static readonly ColorProfile MediumComplementary = new()
    {
        Name        = "MediumComplementary",
        DisplayName = "Medium · Complementary",
        Description = "Pick for energetic wash with opposite-hue pairing, moving at a noticeable pace. Saturation 0.85, Brightness 0.85. Medium drift. Complementary.",
        DriftSpeed  = HueStep.Medium,
        Harmony     = ColorHarmony.Complementary,
        Saturation  = 0.85f,
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile MediumTriadic = new()
    {
        Name        = "MediumTriadic",
        DisplayName = "Medium · Triadic",
        Description = "Pick for energetic wash with three well-spaced hues, moving at a noticeable pace. Saturation 0.90, Brightness 0.85. Medium drift. Triadic.",
        DriftSpeed  = HueStep.Medium,
        Harmony     = ColorHarmony.Triadic,
        Saturation  = 0.90f,
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile MediumMonochrome = new()
    {
        Name        = "MediumMonochrome",
        DisplayName = "Medium · Monochrome",
        Description = "Pick for dark-room laser atmosphere with one hue across light-to-dark steps. Saturation 0.80, Brightness 0.85. Medium drift. Monochrome.",
        DriftSpeed  = HueStep.Medium,
        Harmony     = ColorHarmony.Monochrome,
        Saturation  = 0.80f,
        Brightness  = 0.85f,
    };

    // Starbound Fast-drift profiles — for peak-energy vibes with rapid color evolution.
    internal static readonly ColorProfile FastSplitComplementary = new()
    {
        Name        = "FastSplitComplementary",
        DisplayName = "Fast · Split Complementary",
        Description = "Pick for rapid color contrasts with energetic movement. Saturation 0.90, Brightness 0.85. Fast drift. Split Complementary.",
        DriftSpeed  = HueStep.Fast,
        Harmony     = ColorHarmony.SplitComplementary,
        Saturation  = 0.90f,
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile FastTriadic = new()
    {
        Name        = "FastTriadic",
        DisplayName = "Fast · Triadic",
        Description = "Pick for maximum color energy with three well-spaced hues cycling rapidly. Saturation 0.95, Brightness 0.85. Fast drift. Triadic.",
        DriftSpeed  = HueStep.Fast,
        Harmony     = ColorHarmony.Triadic,
        Saturation  = 0.95f,
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile FastComplementary = new()
    {
        Name        = "FastComplementary",
        DisplayName = "Fast · Complementary",
        Description = "Pick for maximum coordinated energy with opposite-hue pairing cycling rapidly. Saturation 0.95, Brightness 0.85. Fast drift. Complementary.",
        DriftSpeed  = HueStep.Fast,
        Harmony     = ColorHarmony.Complementary,
        Saturation  = 0.95f,
        Brightness  = 0.85f,
    };

    // 2026-10-17: Afterglow Phase — reduced-energy profiles for the final phase. Lower saturation
    // (60-80%) and Slow/Medium drift for comfortable, gradually reducing visual energy.

    internal static readonly ColorProfile MediumComplementarySoft = new()
    {
        Name        = "MediumComplementarySoft",
        DisplayName = "Medium · Complementary · Soft",
        Description = "Pick for transitioning from high-energy with opposite-hue pairing. Saturation 0.80, Brightness 0.85. Medium drift. Complementary.",
        DriftSpeed  = HueStep.Medium,
        Harmony     = ColorHarmony.Complementary,
        Saturation  = 0.80f,
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile MediumAnalogousSoft = new()
    {
        Name        = "MediumAnalogousSoft",
        DisplayName = "Medium · Analogous · Soft",
        Description = "Pick for relaxed color evolution with cohesive hues. Saturation 0.75, Brightness 0.85. Medium drift. Analogous.",
        DriftSpeed  = HueStep.Medium,
        Harmony     = ColorHarmony.Analogous,
        Saturation  = 0.75f,
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile SlowSplitComplementarySoft = new()
    {
        Name        = "SlowSplitComplementarySoft",
        DisplayName = "Slow · Split Complementary · Soft",
        Description = "Pick for soft contrasting colors with gentle evolution. Saturation 0.75, Brightness 0.85. Slow drift. Split Complementary.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.SplitComplementary,
        Saturation  = 0.75f,
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile SlowAnalogousSoft = new()
    {
        Name        = "SlowAnalogousSoft",
        DisplayName = "Slow · Analogous · Soft",
        Description = "Pick for calm atmospheric lighting with gentle color drift. Saturation 0.65, Brightness 0.85. Slow drift. Analogous.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.Analogous,
        Saturation  = 0.65f,
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile SlowSplitComplementaryMuted = new()
    {
        Name        = "SlowSplitComplementaryMuted",
        DisplayName = "Slow · Split Complementary · Muted",
        Description = "Pick for gentle spatial color contrast. Saturation 0.70, Brightness 0.85. Slow drift. Split Complementary.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.SplitComplementary,
        Saturation  = 0.70f,
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile SlowMonochromeSoft = new()
    {
        Name        = "SlowMonochromeSoft",
        DisplayName = "Slow · Monochrome · Soft",
        Description = "Pick for restrained monochromatic atmosphere. Saturation 0.70, Brightness 0.85. Slow drift. Monochrome. Note: the hue itself still drifts through the full wheel over time.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.Monochrome,
        Saturation  = 0.70f,
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile SlowAnalogousMinimal = new()
    {
        Name        = "SlowAnalogousMinimal",
        DisplayName = "Slow · Analogous · Minimal",
        Description = "Pick for minimal closing atmosphere with gentle color evolution. Saturation 0.60, Brightness 0.85. Slow drift. Analogous.",
        DriftSpeed  = HueStep.Slow,
        Harmony     = ColorHarmony.Analogous,
        Saturation  = 0.60f,
        Brightness  = 0.85f,
    };

    // ── Catalog V1 (experimental) ────────────────────────────────────────────────────────────────
    // Curated profiles pin Brightness at 0.85 like every other entry (it is unused by Curated generation,
    // but the catalog's one fixed fact stays true). A curated set names a colour relationship, never a
    // party phase — which hues a Vibe plays is not inferred from where it sits in the evening.

    // Contrast between regions needs three clearly different hues in every look.
    internal static readonly ColorProfile CuratedContrast = new()
    {
        Name        = "CuratedContrast",
        DisplayName = "Curated · Contrast",
        Description = "Pick for looks whose three roles must read as three different colours across the room. Curated palettes (5 chosen), a fresh one each look.",
        Generation  = PaletteGeneration.Curated,
        Palettes    = ["warm-cool-pop", "marigold", "fire-and-ice", "tropical", "candy"],
        Brightness  = 0.85f,
    };

    // Close relationships, one hue family at a time, so a single-colour surface stays calm.
    internal static readonly ColorProfile CuratedSerene = new()
    {
        Name        = "CuratedSerene",
        DisplayName = "Curated · Serene",
        Description = "Pick for a calm single-family look that can land anywhere on the wheel. Curated palettes (6 chosen), a fresh one each look.",
        Generation  = PaletteGeneration.Curated,
        Palettes    = ["deep-ocean", "orchid", "meadow", "cobalt-mono", "rose-gold", "ember-gradient"],
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile CuratedDisco = new()
    {
        Name        = "CuratedDisco",
        DisplayName = "Curated · Disco",
        Description = "Pick for playful, saturated accents around a mirror ball. Curated palettes (5 chosen), a fresh one each look.",
        Generation  = PaletteGeneration.Curated,
        Palettes    = ["candy", "blush", "warm-cool-pop", "tropical", "citrus"],
        Brightness  = 0.85f,
    };

    // Includes Red Alert so a red / blue / white tricolour is among the draws for communal dancing.
    internal static readonly ColorProfile CuratedFestive = new()
    {
        Name        = "CuratedFestive",
        DisplayName = "Curated · Festive",
        Description = "Pick for warm, lively, readable colour for a crowd, including a red, blue and white tricolour. Curated palettes (6 chosen), a fresh one each look.",
        Generation  = PaletteGeneration.Curated,
        Palettes    = ["red-alert", "citrus", "candy", "warm-cool-pop", "marigold", "tropical"],
        Brightness  = 0.85f,
    };

    // Every Spider-distinct palette: three roles land on three different emitters, so lens roles stay legible.
    internal static readonly ColorProfile CuratedSpiderDistinct = new()
    {
        Name        = "CuratedSpiderDistinct",
        DisplayName = "Curated · Spider-distinct",
        Description = "Pick when Spider lens roles must stay legible as three colours. Curated palettes (all ten Spider-distinct), a fresh one each look.",
        Generation  = PaletteGeneration.Curated,
        Palettes    = ["primary-triad", "warm-cool-pop", "marigold", "candy", "fire-and-ice", "tropical", "red-alert", "green-machine", "blush", "citrus"],
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile CuratedStrike = new()
    {
        Name        = "CuratedStrike",
        DisplayName = "Curated · Strike",
        Description = "Pick for hard, saturated opposition in a dark room. Curated palettes (4 chosen), a fresh one each look.",
        Generation  = PaletteGeneration.Curated,
        Palettes    = ["fire-and-ice", "red-alert", "green-machine", "primary-triad"],
        Brightness  = 0.85f,
    };

    internal static readonly ColorProfile CuratedSoft = new()
    {
        Name        = "CuratedSoft",
        DisplayName = "Curated · Soft",
        Description = "Pick for comfortable, low-saturation light that is easy on faces. Curated palettes (5 chosen), a fresh one each look.",
        Generation  = PaletteGeneration.Curated,
        Palettes    = ["linen", "rose-gold", "cobalt-mono", "meadow", "orchid"],
        Brightness  = 0.85f,
    };

    // The one palette that is nothing: Primary, Secondary and Accent all black. See the All Black Vibe.
    internal static readonly ColorProfile CuratedBlack = new()
    {
        Name        = "CuratedBlack",
        DisplayName = "Curated · Black",
        Description = "Pick when colour output must reach zero while the fixtures stay lit for UV. Curated palettes (all-black only).",
        Generation  = PaletteGeneration.Curated,
        Palettes    = ["all-black"],
        Brightness  = 0.85f,
    };

    // Random hue jumps at the Fast step: each new look lands a long way from the last, which is what a
    // rapid colour change needs; Drift would walk, not leap.
    internal static readonly ColorProfile FastRandomTriadic = new()
    {
        Name        = "FastRandomTriadic",
        DisplayName = "Fast · Random · Triadic",
        Description = "Pick for colour that jumps rather than drifts. Saturation 0.95, Brightness 0.85. Random hue jumps (Fast minimum). Triadic.",
        Progression = HueProgression.Random,
        DriftSpeed  = HueStep.Fast,
        Harmony     = ColorHarmony.Triadic,
        Saturation  = 0.95f,
        Brightness  = 0.85f,
    };

    internal static readonly IReadOnlyList<ColorProfile> All =
    [
        SlowAnalogous,
        SlowAnalogousRich,
        SlowTriadic,
        SlowMonochrome,
        SlowComplementary,
        SlowSplitComplementary,
        SlowSplitComplementaryRich,
        MediumAnalogous,
        MediumSplitComplementary,
        MediumComplementary,
        MediumTriadic,
        MediumMonochrome,
        FastSplitComplementary,
        FastTriadic,
        FastComplementary,
        MediumComplementarySoft,
        MediumAnalogousSoft,
        SlowSplitComplementarySoft,
        SlowAnalogousSoft,
        SlowSplitComplementaryMuted,
        SlowMonochromeSoft,
        SlowAnalogousMinimal,
        CuratedContrast,
        CuratedSerene,
        CuratedDisco,
        CuratedFestive,
        CuratedSpiderDistinct,
        CuratedStrike,
        CuratedSoft,
        CuratedBlack,
        FastRandomTriadic,
    ];
}
