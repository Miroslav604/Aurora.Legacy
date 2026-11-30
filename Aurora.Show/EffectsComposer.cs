namespace Aurora.Show;

/// <summary>
/// Lays Effects' output over the frame Stage, Color and Motion produced: lasers, the hazer, UV, Strobe and Blackout. A pure
/// composition step — it reads the rig and the <see cref="EffectsOutput"/> and returns a new intent. <see cref="EffectsEngine"/>
/// keeps all effect state (requests, fades, playheads); this class holds none.
/// </summary>
/// <remarks>
/// Moved verbatim out of <c>ShowDirector.ApplyEffects</c> (S1). The one side effect is on the caller's
/// <c>budgetExempt</c> set: fixtures whose light is the operator's rather than the show's are added to it for
/// <see cref="RoomBudgetEnforcer"/>. The caller clears the set before each call; a Blackout returns before anything is added.
/// </remarks>
internal static class EffectsComposer
{
    /// <summary>
    /// Puts Effects' UV on a fixture's intent. UV is additive to whatever Stage, Color and Motion produced, with two
    /// guarantees: <c>SegmentUv</c> is cleared, because a per-zone value left on the intent would win over the scalar
    /// in the renderer (<c>SegmentUv[i] ?? UV</c>) and silently override the profile's intensity; and, for a fixture the
    /// profile marks UV-only (<paramref name="uvOnlyAmount"/> 0..1, eased with the profile's fade), colour — <c>Color</c>
    /// and every <c>SegmentColors</c> zone, so a Motion animation cannot show through — fades to black while the master
    /// dimmer rises to full, making the UV level the profile's own rather than Stage's.
    /// </summary>
    internal static FixtureIntent WithUv(FixtureIntent intent, float uvIntensity, float uvOnlyAmount)
    {
        var fi = intent with { UV = uvIntensity, SegmentUv = null };
        if (uvOnlyAmount <= 0f) return fi;

        return fi with
        {
            Color         = RgbColor.Lerp(fi.Color, RgbColor.Black, uvOnlyAmount),
            SegmentColors = fi.SegmentColors?.Select(c => RgbColor.Lerp(c, RgbColor.Black, uvOnlyAmount)).ToArray(),
            Dimmer        = fi.Dimmer + (1f - fi.Dimmer) * uvOnlyAmount,
        };
    }

    internal static RigIntent Apply(RigIntent intent, EffectsOutput effects, RigDefinition rig, HashSet<Guid> budgetExempt, DateTimeOffset now)
    {
        if (effects.IsBlackout)
        {
            var dark = rig.Fixtures.ToDictionary(f => f.Id, _ => new FixtureIntent { IsActive = false });
            return intent with { Fixtures = dark, ProducedAt = now };
        }

        var updated = new Dictionary<Guid, FixtureIntent>(intent.Fixtures);

        foreach (var fixture in rig.Fixtures)
        {
            // Lasers belong to EffectsEngine alone — no StageProfile group covers them, so they are
            // never in a look's active set and their intent must NOT be gated on stage activity.
            // A null intent for this laser's slot means the profile authored nothing for it → dark,
            // independently of what the other laser is doing. Dimmer stays 0: the fixture has no
            // dimmer channel, brightness lives inside the bank bytes.
            if (fixture.ProfileId == FixtureProfileStore.LaserProfileId)
            {
                var authored = SlotOf(fixture) == LaserSlot.Back
                    ? effects.BackLaserIntent
                    : effects.FrontLaserIntent;

                updated[fixture.Id] = authored is { } laser
                    ? new FixtureIntent { IsActive = true, Laser = laser }
                    : new FixtureIntent { IsActive = false };
                continue;
            }

            // Atmosphere belongs to the operator alone — restated here from EffectsEngine's held
            // selection, replaced outright rather than merged with anything upstream: nothing has
            // anything to say to a fixture that emits no light, and Stage leaves it inactive (it
            // belongs to no group). Left out of the UV/Strobe merge below for the same reason —
            // AtmosphereRenderer ignores both fields, so writing them would do nothing except make a
            // haze intent carrying a strobe level look like a bug worth fixing. Blackout is not an
            // exception to this — it is handled by the early return above, which replaces every
            // fixture including this one before this loop ever runs, regardless of write order here.
            // IsActive stays true even for the Off profile: Off is a closed pump on a machine that is
            // still hot, not a power-down, and the zero belongs in AtmosphereIntent.Pump where the
            // operator's choice actually lives.
            if (fixture.ProfileId == FixtureProfileStore.AtmosphereProfileId)
            {
                var atmosphere = effects.Atmosphere;
                updated[fixture.Id] = new FixtureIntent
                {
                    IsActive   = true,
                    Atmosphere = new AtmosphereIntent { Pump = atmosphere.Pump, Fan = atmosphere.Fan },
                };
                continue;
            }

            // UV fades rather than snaps (EffectsEngine.UvBlend), and a profile's FixtureNames differ
            // between profiles — Backdrop Glow lights WL/WR only, Full Room lights all six — so a
            // fixture can be fading in (joining the To set), fading out (leaving the From set), or
            // genuinely untouched by either end. Each fixture's intensity is its own two-point lerp,
            // not a single faded number shared by the whole profile.
            var uv            = effects.UvBlend;
            float uvFromLevel = uv.From is { } f && f.FixtureNames.Contains(fixture.Name) ? f.Intensity : 0f;
            float uvToLevel   = uv.To   is { } t && t.FixtureNames.Contains(fixture.Name) ? t.Intensity : 0f;
            float uvIntensity = uvFromLevel + (uvToLevel - uvFromLevel) * uv.Progress;
            bool  uvWantsFixture = uvFromLevel > 0f || uvToLevel > 0f;

            // "Full Room" is a blacklight-only look, not just a washes accent: Spot and Spider go
            // dark for as long as its UV is lit. Fades the same way the washes above do, rather than
            // snapping to black while they ease in — DarkenSpotAndSpiders becomes a continuous amount,
            // not a hard switch. Laser is untouched — DarkenSpotAndSpiders was asked for exactly these
            // two families.
            bool isSpotOrSpider = fixture.ProfileId == FixtureProfileStore.SpotProfileId ||
                                   fixture.ProfileId == FixtureProfileStore.SpiderProfileId;
            if (isSpotOrSpider)
            {
                float fromDarken = uv.From is { DarkenSpotAndSpiders: true } ? 1f : 0f;
                float toDarken    = uv.To   is { DarkenSpotAndSpiders: true } ? 1f : 0f;
                float darkenAmount = fromDarken + (toDarken - fromDarken) * uv.Progress;

                if (darkenAmount > 0f)
                {
                    // Blend between whatever Stage/Color already gave this fixture and fully dark,
                    // rather than replacing it outright — the same "scale what's already there"
                    // shape darkenAmount = 0 always reduces to (unchanged).
                    var stageFi = updated.TryGetValue(fixture.Id, out var existing)
                        ? existing
                        : new FixtureIntent { IsActive = false };
                    updated[fixture.Id] = stageFi with { Dimmer = stageFi.Dimmer * (1f - darkenAmount) };
                    continue;
                }
            }

            // Strobe is Wash-only by design, deliberately narrower than the hardware allows —
            // Spider has a real strobe channel too, but this effect does not reach it
            // (Aurora.Show.Models.Profiles, "StrobeProfile"). Speed only ever lands on a Wash
            // fixture's own Strobe channel below; every other family's Strobe stays whatever it
            // already was (Stage never sets one today).
            bool isWash            = fixture.ProfileId == FixtureProfileStore.WashProfileId;
            var  strobe            = isWash ? effects.Strobe : null;
            bool strobeForcesWhite = strobe is { Color: StrobeColorTreatment.White };

            FixtureIntent? fi;
            if (strobeForcesWhite)
            {
                // A brief, dominant overlay — wins over whatever Stage or UV chose for the burst's
                // duration, the same "this look wins outright" shape the temporary Laser burst
                // already uses to replace its own baseline. Resumes normally once the burst expires.
                fi = new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White };
                budgetExempt.Add(fixture.Id);   // the burst is the operator's, and wins outright — see RoomBudgetEnforcer
            }
            else if (uvWantsFixture)
            {
                // UV is additive to the existing RGBLA output. Get the existing intent from Stage/
                // Color/Motion engines (which is already in `updated`), then add UV on top. This
                // preserves the wash's color and intensity so the fixture shows both RGB and UV
                // together. When UV fades off (uvIntensity → 0), the original RGBLA remains intact.
                //
                // CH1 (master dimmer) scales both RGB and UV channels on the LPC1218 (see
                // Specs.Reference/Fixtures/Betopper-LPC1218-Extraction.md), so the Stage dimmer correctly
                // controls overall brightness of the combined RGB+UV output.
                var showLit = updated.TryGetValue(fixture.Id, out var existing) && existing.IsActive;
                var stageFi = showLit ? existing! : new FixtureIntent { IsActive = true, Dimmer = 1f };
                float uvOnlyFrom   = uv.From is { } uf && uf.UvOnlyNames.Contains(fixture.Name) ? 1f : 0f;
                float uvOnlyTo     = uv.To   is { } ut && ut.UvOnlyNames.Contains(fixture.Name) ? 1f : 0f;
                fi = WithUv(stageFi, uvIntensity, uvOnlyFrom + (uvOnlyTo - uvOnlyFrom) * uv.Progress);
                // UV lighting a wash the show left dark is the operator's light, not the show's; UV riding a wash
                // the show lit shares its master dimmer, so it is budgeted with it.
                if (!showLit) budgetExempt.Add(fixture.Id);
            }
            else
            {
                if (!updated.TryGetValue(fixture.Id, out fi) || !fi.IsActive) continue;
            }

            updated[fixture.Id] = fi with
            {
                // CurrentColor mode reaches here without strobeForcesWhite, so it merges onto
                // whatever fi already is — invisible if the wash was never made active above,
                // exactly the one behaviour this effect had before StrobeProfile existed.
                Strobe = strobe is not null ? strobe.Speed : fi.Strobe,
            };
        }

        return intent with { Fixtures = updated, ProducedAt = now };
    }

    /// <summary>
    /// Which authored slot a laser fixture takes its behaviour from.
    /// </summary>
    /// <remarks>
    /// Keyed on where the fixture is mounted, not on its name, address or position in the rig list. Those
    /// are all editable without the fixture moving, and a laser that got re-addressed would then start
    /// projecting the other one's content. Zone is the fact that actually changes when the physical
    /// situation does.
    /// <para>
    /// Anything that is not the backdrop laser is treated as the front one, so a laser with no recorded
    /// placement still projects rather than going silently dark — the same graceful-degradation choice the
    /// rest of this method makes. With a fixed two-laser rig (<c>RigDefinition</c>) only one fixture ever
    /// reaches each branch.
    /// </para>
    /// </remarks>
    private static LaserSlot SlotOf(FixtureInstance fixture)
        => fixture.Placement.Zone == FixtureMountZone.Backdrop ? LaserSlot.Back : LaserSlot.Front;
}
