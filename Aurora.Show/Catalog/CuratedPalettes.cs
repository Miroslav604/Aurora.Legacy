namespace Aurora.Show;

/// <summary>A colour as the Color Engine reasons about it: hue in degrees, saturation and value in [0..1].</summary>
public readonly record struct HsvColor(float Hue, float Saturation, float Value);

/// <summary>
/// A hand-picked Primary / Secondary / Accent triple. Roles are stored as HSV, the Color Engine's own
/// working space, so a curated palette is exact and can be rotated around the wheel (hybrid generation)
/// with its internal relationships intact.
/// </summary>
/// <remarks>
/// A palette names a colour relationship, never a party phase: nothing here is "for" Sunset or
/// Afterglow, and a Vibe of any phase may use any palette.
/// </remarks>
public sealed record CuratedPalette
{
    /// <summary>Stable key (kebab-case). What a <see cref="ColorProfile.Palettes"/> list refers to.</summary>
    public string Id           { get; init; } = "";
    public string Name         { get; init; } = "";

    /// <summary>The colour relationship in plain words ("Triadic", "Analogous", "Complementary + white accent" …).</summary>
    public string Relationship { get; init; } = "";
    public string Description  { get; init; } = "";

    /// <summary>
    /// True when the three roles land on three <i>different</i> Spider emitters. The Spider renderer drives
    /// exactly one RGBW emitter per lens — a saturated colour snaps to its largest channel (ties: red, then
    /// green, then blue) and a pale one to white — so roles in the same zone look identical on a Spider lens.
    /// A test renders every palette through the real Spider renderer and checks this flag against the result.
    /// </summary>
    public bool SpiderDistinct { get; init; }

    public HsvColor Primary   { get; init; }
    public HsvColor Secondary { get; init; }
    public HsvColor Accent    { get; init; }

    /// <summary>The palette exactly as authored.</summary>
    public ColorPalette ToColorPalette() => ColorEngine.BuildCurated(this);
}

/// <summary>
/// The curated palette catalog — deliberately modest until the combinations have been seen on the rig. The
/// first ten are Spider-distinct (their roles land on red, green, blue or white emitters in different
/// roles); the rest are analogous or monochrome relationships that suit washes but collapse on a Spider.
/// </summary>
public static class CuratedPalettes
{
    private static CuratedPalette P(
        string id, string name, string relationship, string description, bool spiderDistinct,
        (float H, float S) primary, (float H, float S) secondary, (float H, float S) accent) => new()
    {
        Id = id, Name = name, Relationship = relationship, Description = description, SpiderDistinct = spiderDistinct,
        Primary   = new HsvColor(primary.H,   primary.S,   1f),
        Secondary = new HsvColor(secondary.H, secondary.S, 1f),
        Accent    = new HsvColor(accent.H,    accent.S,    1f),
    };

    public static IReadOnlyList<CuratedPalette> All { get; } =
    [
        // ── Spider-distinct: the three roles on three different emitters ─────────────────────────────
        P("primary-triad", "Primary Triad", "Triadic",
          "Pure red, green and blue — the clearest possible three-way split on RGBW lenses.", true,
          (0f, 1f), (120f, 1f), (240f, 1f)),
        P("warm-cool-pop", "Warm Cool Pop", "Triadic (warm, green, violet)",
          "Orange, green and violet: a warm lead against two cool partners.", true,
          (20f, 0.95f), (150f, 0.9f), (270f, 0.9f)),
        P("marigold", "Marigold", "Split (amber, lime, blue)",
          "Amber lead, lime support, blue accent.", true,
          (45f, 0.95f), (105f, 0.9f), (225f, 0.9f)),
        P("candy", "Candy", "Triadic (pink, green, blue)",
          "Hot pink with spring green and sky blue.", true,
          (330f, 0.9f), (140f, 0.85f), (210f, 0.9f)),
        P("fire-and-ice", "Fire and Ice", "Complementary + accent",
          "Red against deep blue, with a cyan accent between the two.", true,
          (5f, 1f), (225f, 0.95f), (175f, 0.9f)),
        P("tropical", "Tropical", "Triadic (green, magenta, blue)",
          "Leaf green with magenta and ocean blue.", true,
          (130f, 0.9f), (320f, 0.9f), (200f, 0.9f)),
        P("red-alert", "Red Alert", "Complementary-ish + white accent",
          "Red and blue with a white accent that lands on the white emitter.", true,
          (0f, 1f), (240f, 1f), (60f, 0.15f)),
        P("green-machine", "Green Machine", "Analogous-to-contrast + white accent",
          "Green and blue with a white accent.", true,
          (120f, 1f), (240f, 1f), (0f, 0.2f)),
        P("blush", "Blush", "Complementary + white accent",
          "Rose pink and ocean blue with a white accent.", true,
          (340f, 0.9f), (190f, 0.9f), (0f, 0.2f)),
        P("citrus", "Citrus", "Split + white accent",
          "Orange and spring green with a white accent.", true,
          (35f, 1f), (150f, 0.95f), (60f, 0.2f)),

        // ── Wash-leaning: close relationships whose roles share an emitter on a Spider ───────────────
        P("ember-gradient", "Ember Gradient", "Analogous (red to gold)",
          "Red-orange through orange to gold. Reads richly on washes; every role is the red emitter on a Spider.", false,
          (8f, 1f), (28f, 1f), (48f, 0.95f)),
        P("deep-ocean", "Deep Ocean", "Analogous (blue to teal)",
          "Cobalt, azure and a teal accent.", false,
          (225f, 1f), (200f, 0.95f), (170f, 0.9f)),
        P("orchid", "Orchid", "Analogous (violet to magenta)",
          "Violet and indigo with a magenta accent.", false,
          (275f, 0.9f), (305f, 0.85f), (250f, 0.9f)),
        P("meadow", "Meadow", "Analogous (green to yellow)",
          "Grass green, lime and a yellow accent.", false,
          (115f, 0.95f), (85f, 0.9f), (55f, 0.95f)),
        P("cobalt-mono", "Cobalt Mono", "Monochrome (blue, tint, white)",
          "One blue at three strengths, the last pale enough to read as white.", false,
          (220f, 1f), (220f, 0.65f), (220f, 0.3f)),
        P("rose-gold", "Rose Gold", "Analogous (rose to gold)",
          "Rose, coral and a soft gold.", false,
          (350f, 0.8f), (15f, 0.85f), (40f, 0.5f)),
        P("linen", "Linen", "Analogous (pale tints)",
          "Three pale, closely related tints: soft enough to land on the white and amber emitters, comfortable on faces.", false,
          (38f, 0.28f), (28f, 0.38f), (48f, 0.18f)),

        // The one palette that is nothing. Value 0 on every role, so all three render as black, and no fixture
        // output follows from it. Used by the All Black Vibe; deliberately outside the P helper, which fixes Value at 1.
        new CuratedPalette
        {
            Id = "all-black", Name = "All Black", Relationship = "Black (all three roles)",
            Description = "Primary, Secondary and Accent all black: RGBWA output reaches zero while the fixtures stay lit for UV.",
            SpiderDistinct = false,
            Primary = new HsvColor(0f, 0f, 0f), Secondary = new HsvColor(0f, 0f, 0f), Accent = new HsvColor(0f, 0f, 0f),
        },
    ];

    public static CuratedPalette? Find(string id) => All.FirstOrDefault(p => p.Id == id);

    /// <summary>
    /// The palettes a profile enables: the listed ids that exist, in catalog order, or the whole catalog when
    /// the list is empty or names nothing that exists — a stale id must not leave a Vibe with no colours.
    /// </summary>
    public static IReadOnlyList<CuratedPalette> Resolve(IReadOnlyList<string> enabled)
    {
        if (enabled.Count == 0) return All;

        var chosen = All.Where(p => enabled.Contains(p.Id)).ToList();
        return chosen.Count > 0 ? chosen : All;
    }
}
