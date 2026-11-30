namespace Aurora.Rig;

/// <summary>
/// Color space utilities for fixture renderers. The key operation is emitter decomposition —
/// converting a semantic <see cref="RgbColor"/> into the extra emitter channels a fixture
/// carries beyond RGB: five for the Betopper LPC1218 Wash (RGB + Lime + Amber), four for the
/// ADJ Saber Spot (RGB + Lime). RGB is the baseline; the extra emitters are derived from
/// chromatic residuals without hue lookup, so neither decomposition has a seam.
/// </summary>
public static class ColorMath
{
    public static float Clamp01(float value) => Math.Clamp(value, 0f, 1f);

    // ── Decomposition policy ─────────────────────────────────────────────────
    //
    // Both are estimates chosen to be audible-but-safe, not measurements. Tuning them
    // against the actual fixture is a deliberate later step; they live here as named constants
    // so that step is a matter of changing numbers rather than reworking the algorithm.
    //
    // There is deliberately no per-emitter gain: every emitter is passed at the drive the palette asked
    // for. A weight per emitter belongs here only once it has been measured on the fixture.

    /// <summary>
    /// How much of a colour's yellow content is handed to Lime and Amber instead of being mixed
    /// from Red and Green. 0 reproduces the old RGB-only behaviour; 1 hands over everything it can.
    /// </summary>
    private const float SubstitutionDepth = 0.5f;

    /// <summary>
    /// How much Blue survives substitution. Lime and Amber emit essentially no blue, so this is
    /// the white-point control: 1 leaves Blue untouched, which keeps the hue where the palette put
    /// it, and lowering it trades blue away for a warmer white.
    /// </summary>
    private const float BlueRetention = 1.0f;

    /// <summary>
    /// Decomposes an RGB color into the five emitter channels of the Wash fixture (R, G, B, Lime, Amber).
    /// RGB is computed first as the baseline. Lime and Amber are derived from chromatic residuals
    /// and blended in only where they measurably improve the colour — never forcing a decomposition
    /// that distorts the intended hue.
    /// <para>
    /// UV is always 0 in the returned value — assign it from
    /// <see cref="FixtureIntent.UV"/> after calling this method.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// The whole decomposition hangs on one quantity: <c>min(R, G)</c>, the colour's yellow content.
    /// Lime and Amber are yellow-green and orange emitters, so that is precisely the part of a
    /// colour they can produce — and unlike a hue lookup it needs no branches and has no seams.
    /// It also lands correctly on its own at every extreme: pure red, pure green, pure blue, cyan
    /// and magenta all have zero yellow content, so none of them recruit Lime or Amber, while
    /// yellow and white have the most and get the most help.
    /// </para>
    /// <para>
    /// That single term covers both jobs these emitters exist to do. On a saturated yellow or orange
    /// it replaces a mix of two wrong-coloured LEDs with one right-coloured one. On a desaturated
    /// colour — where <c>min(R, G)</c> is large because the colour is mostly white — it fills in the
    /// spectrum that makes RGB-mixed white look thin. The second case is the reason this matters:
    /// low saturation is where an RGB-only wash is at its worst.
    /// </para>
    /// <para>
    /// The extracted amount is subtracted from the channels that contributed it, the same
    /// extract-then-subtract shape <c>SpiderRenderer</c> uses for its White channel, so the three
    /// renderers now reason about their extra emitters the same way. Because the extraction can
    /// never exceed <c>min(R, G)</c>, neither Red nor Green can go negative.
    /// </para>
    /// <para>
    /// Public (not Rig-internal), alongside <see cref="EmitterColor"/> itself, so Aurora.UI's
    /// read-only DMX Color Output display can show the same decomposition
    /// <see cref="Renderers.WashRenderer"/> uses on the semantic (non-Channels) path — see that
    /// method's remarks on <c>EmitterColor</c>. Show never calls this; it stays in <c>RgbColor</c>.
    /// </para>
    /// </remarks>
    public static EmitterColor DecomposeToRgbla(RgbColor rgb)
    {
        float r = Clamp01(rgb.R);
        float g = Clamp01(rgb.G);
        float b = Clamp01(rgb.B);

        // Yellow content — what Lime and Amber are able to produce.
        float extract = Math.Min(r, g) * SubstitutionDepth;
        if (extract <= 0f)
            return new EmitterColor(r, g, b, 0f, 0f, 0f);

        // Split by which side of yellow the colour sits on: Red-dominant leans Amber, Green-dominant
        // leans Lime, and an even yellow splits evenly. Continuous, so there is no hue at which the
        // mix jumps.
        float warmth = r / (r + g);

        return new EmitterColor(
            R:     r - extract,
            G:     g - extract,
            B:     Clamp01(b - extract * (1f - BlueRetention)),
            Lime:  extract * (1f - warmth),
            Amber: extract * warmth,
            UV:    0f);
    }

    /// <summary>
    /// Decomposes an RGB color into the four emitter channels of the Spot fixture (R, G, B, Lime).
    /// Amber and UV are always 0 in the returned value — the Spot has neither emitter.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Built on the same two quantities as <see cref="DecomposeToRgbla"/>: <c>min(R, G)</c> for how
    /// much yellow content a colour has, and the warm/cool split for which side of yellow it sits
    /// on. The difference is that the Spot has no Amber, so only the cool share is realisable —
    /// the warm share has no emitter to go to and simply stays in Red and Green.
    /// </para>
    /// <para>
    /// The Lime drive is taken entirely out of Green, so <c>G + Lime</c> equals the requested green
    /// and substitution can never brighten the fixture. Red and Blue pass through untouched: the
    /// Spot lights the mirror ball rather than the room, so a hue that stays predictable is worth more
    /// than a fuller spectrum.
    /// </para>
    /// <para>
    /// What this replaced was a six-branch hue table fronted by a hard rule at <c>S &lt; 0.15</c>,
    /// where Lime jumped by roughly a third of the channel's range across two thousandths of
    /// saturation — a visible step in any slow desaturating blend. Keying off channel relationships
    /// instead of hue regions removes the branch and so removes the seam. Two behaviours changed
    /// with it: a pure green now gets no Lime, since it has no yellow content and the Wash has
    /// always treated it that way, and white gets the full share rather than a token 0.15, since
    /// it has more yellow content than anything else.
    /// </para>
    /// <para>
    /// Public (not Rig-internal), same reason as <see cref="DecomposeToRgbla"/>: Aurora.UI's
    /// read-only DMX Color Output display for the Spot shows this same decomposition. Show never
    /// calls this either.
    /// </para>
    /// </remarks>
    public static EmitterColor DecomposeToRgbl(RgbColor rgb)
    {
        float r = Clamp01(rgb.R);
        float g = Clamp01(rgb.G);
        float b = Clamp01(rgb.B);

        // Yellow content — the same primitive the Wash keys off.
        float extract = Math.Min(r, g) * SubstitutionDepth;
        if (extract <= 0f)
            return new EmitterColor(r, g, b, 0f, 0f, 0f);

        // Only the cool side of the warm/cool split has an emitter on this fixture. extract > 0
        // guarantees both r and g are positive, so the divisor is safe.
        float lime = extract * (1f - r / (r + g));

        return new EmitterColor(R: r, G: g - lime, B: b, Lime: lime, Amber: 0f, UV: 0f);
    }

    // ── PixelBar calibration (Betopper LW2418) ───────────────────────────────
    //
    // The whole of the LW2418's colour policy is these two numbers; DecomposeToRgbwa below reads
    // nothing else, so calibrating against the hardware means editing them here and nowhere else.
    // Both are in [0, 1] and both are estimates, not measurements. The tests assert what must hold
    // for any value in range (nothing negative, nothing brighter than the input, no Amber for white
    // or a cool colour), not these values, so retuning breaks no test.

    /// <summary>
    /// Share of a colour's neutral (grey) content handed to the White emitter. 0 never uses White
    /// (plain RGB); 1 moves all of it. Raising it fills out pale colours and whites; lowering it keeps
    /// them to the RGB mix the picker asked for.
    /// </summary>
    private const float WhiteDepth = 0.5f;

    /// <summary>
    /// Share of a colour's warm content (red/green overlap that blue does not share) handed to the
    /// Amber emitter. 0 never uses Amber; 1 moves all of it. Raising it favours Amber for oranges
    /// and yellows; lowering it favours red + green.
    /// </summary>
    private const float AmberDepth = 0.5f;

    /// <summary>
    /// Decomposes an RGB color into the Red, Green, Blue, White and Amber emitters of one LW2418
    /// pixel. UV is always 0 in the returned value — assign it from <see cref="FixtureIntent.UV"/>
    /// or <see cref="FixtureIntent.SegmentUv"/> afterwards.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A continuous mix, unlike <c>SpiderRenderer</c>'s one-emitter-per-lens classification: the
    /// LW2418's emitters sit together in one 6-in-1 source, so they blend rather than showing as
    /// separate dots. White takes <see cref="WhiteDepth"/> of the colour's neutral content, the
    /// part common to all three channels, so greys and pale colours gain a fuller spectrum while a
    /// saturated colour (no neutral content) passes straight through. Amber then takes
    /// <see cref="AmberDepth"/> of the warm content — red-and-green overlap that blue does not share
    /// — split by how red-dominant it is, so orange recruits it, pure yellow-green barely does, and
    /// neither white nor any cool colour does. Both extractions are subtractions, so no channel can
    /// go negative and the decomposition can never brighten the pixel. Like the other
    /// decompositions it is an estimate waiting on measurement, and Show never calls it.
    /// </para>
    /// <para>Public for the same reason as <see cref="DecomposeToRgbla"/>: Aurora.UI's Rig-page
    /// emitter readout shows this same decomposition.</para>
    /// </remarks>
    public static PixelBarPixel DecomposeToRgbwa(RgbColor rgb)
    {
        float r = Clamp01(rgb.R);
        float g = Clamp01(rgb.G);
        float b = Clamp01(rgb.B);

        float white = Math.Min(r, Math.Min(g, b)) * WhiteDepth;
        r -= white; g -= white; b -= white;

        // Warm content: the red/green overlap that blue does not share. Zero for white and any cool colour.
        float warm = Math.Max(0f, Math.Min(r, g) - b) * AmberDepth;
        if (warm <= 0f)
            return new PixelBarPixel(r, g, b, white, 0f, 0f);

        float amber = warm * (r / (r + g));   // warm > 0 guarantees r + g > 0
        return new PixelBarPixel(r - amber, g - amber, b, white, amber, 0f);
    }
}
