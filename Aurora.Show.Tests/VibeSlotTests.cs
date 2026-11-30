namespace Aurora.Show.Tests;

/// <summary>
/// The 48-slot catalog: twelve slots a Phase, the first eight the designed Vibes (frozen below, name and Id and order) and the last four
/// reserved drafts. A draft carries no profiles and cannot be listed, found or activated as a Vibe. The golden hashes in
/// <see cref="GoldenRegressionTests"/> are the behavioural proof that the designed 32 did not change; this file pins their identity and
/// the draft structure.
/// </summary>
public sealed class VibeSlotTests
{
    private static RigDefinition Rig => RigDefinition.CreateDefaultRig();

    // The designed catalog as it stood when the slots were added: Id and Name, in order. Changing any of these is a decision, not a side effect.
    private static readonly (PartyPhase Phase, (string Id, string Name)[] Vibes)[] Frozen =
    [
        (PartyPhase.Sunset,
        [
            ("d0010001-0000-0000-0000-000000000000", "ImmersiveGlow"), ("d0010002-0000-0000-0000-000000000000", "ColorContrast"),
            ("d0010003-0000-0000-0000-000000000000", "LivingGradient"), ("d0010004-0000-0000-0000-000000000000", "IslandsOfLight"),
            ("d0010005-0000-0000-0000-000000000000", "BreathingAtmosphere"), ("d0010006-0000-0000-0000-000000000000", "CurtainSerenity"),
            ("d0010007-0000-0000-0000-000000000000", "TheInvitation"), ("d0010008-0000-0000-0000-000000000000", "MusicalUndercurrent"),
        ]),
        (PartyPhase.Moonlight,
        [
            ("d0020001-0000-0000-0000-000000000000", "DiscoSpark"), ("d0020002-0000-0000-0000-000000000000", "DeepGroove"),
            ("d0020003-0000-0000-0000-000000000000", "RhythmExchange"), ("d0020004-0000-0000-0000-000000000000", "LiquidMotion"),
            ("d0020005-0000-0000-0000-000000000000", "FindingTheGroove"), ("d0020006-0000-0000-0000-000000000000", "FloatingBeams"),
            ("d0020007-0000-0000-0000-000000000000", "DiscoCelebration"), ("d0020008-0000-0000-0000-000000000000", "ImmersiveClub"),
        ]),
        (PartyPhase.Starbound,
        [
            ("d0030001-0000-0000-0000-000000000000", "RhythmMachine"), ("d0030002-0000-0000-0000-000000000000", "ChaseMania"),
            ("d0030003-0000-0000-0000-000000000000", "KineticEnergy"), ("d0030004-0000-0000-0000-000000000000", "ColorExplosion"),
            ("d0030005-0000-0000-0000-000000000000", "SpiderSymphony"), ("d0030006-0000-0000-0000-000000000000", "LaserDimension"),
            ("d0030007-0000-0000-0000-000000000000", "PixelMayhem"), ("d0030008-0000-0000-0000-000000000000", "ShadowStrike"),
        ]),
        (PartyPhase.Afterglow,
        [
            ("d0040001-0000-0000-0000-000000000000", "DarkEnergy"), ("d0040002-0000-0000-0000-000000000000", "FestiveDance"),
            ("d0040003-0000-0000-0000-000000000000", "MidnightDisco"), ("d0040004-0000-0000-0000-000000000000", "GentleLanding"),
            ("d0040005-0000-0000-0000-000000000000", "FadingRhythm"), ("d0040006-0000-0000-0000-000000000000", "AfterhoursDrift"),
            ("d0040007-0000-0000-0000-000000000000", "SoftConversation"), ("d0040008-0000-0000-0000-000000000000", "AllBlack"),
        ]),
    ];

    private static IEnumerable<VibeDraft> AllDrafts => Phases.All.SelectMany(p => p.Drafts);
    private static IEnumerable<VibeDefinition> AllVibes => Phases.All.SelectMany(p => p.Vibes);

    // ── The designed 32 are as they were ─────────────────────────────────

    [Fact]
    public void TheDesigned32_keepTheirNames_Ids_andOrder_inEveryPhase()
    {
        foreach (var (phase, expected) in Frozen)
        {
            var actual = VibeCatalog.GetVibesForPhase(phase).Select(v => (v.Id.ToString(), v.Name)).ToArray();
            actual.Should().Equal(expected, $"{phase}");
        }
        AllVibes.Should().HaveCount(32);
    }

    [Fact]
    public void PhaseDefaults_areUnchanged()
    {
        Phases.All.Select(p => (p.Phase, p.DefaultVibeName)).Should().Equal(
            (PartyPhase.Sunset, "ImmersiveGlow"), (PartyPhase.Moonlight, "DiscoSpark"),
            (PartyPhase.Starbound, "RhythmMachine"), (PartyPhase.Afterglow, "FestiveDance"));
    }

    // ── Four reserved slots a phase ──────────────────────────────────────

    [Fact]
    public void EveryPhase_hasTwelveSlots_eightDesigned_andFourDrafts()
    {
        foreach (var phase in Phases.All)
        {
            phase.Vibes.Should().HaveCount(8, $"{phase.Phase}");
            phase.Drafts.Should().HaveCount(4, $"{phase.Phase}");
            phase.SlotCount.Should().Be(12);
            phase.Drafts.Select(d => d.Slot).Should().Equal(9, 10, 11, 12);
        }
        Phases.All.Sum(p => p.SlotCount).Should().Be(48);
        AllDrafts.Should().HaveCount(16);
    }

    [Fact]
    public void DraftIds_areReserved_unique_andCollideWithNoVibe()
    {
        AllDrafts.Select(d => d.Id).Should().OnlyHaveUniqueItems();
        AllDrafts.Select(d => d.Name).Should().OnlyHaveUniqueItems();
        AllDrafts.Select(d => d.DisplayName).Should().OnlyHaveUniqueItems().And.OnlyContain(n => n.EndsWith("(draft)"));

        AllDrafts.Select(d => d.Id).Intersect(AllVibes.Select(v => v.Id)).Should().BeEmpty();
        AllDrafts.Select(d => d.Name).Intersect(AllVibes.Select(v => v.Name)).Should().BeEmpty();
        AllDrafts.Select(d => d.Name).Intersect(AllVibes.Select(v => v.DisplayName)).Should().BeEmpty();
    }

    [Fact]
    public void DraftIds_followTheDesignedVibesPattern_phaseThenSlot()
    {
        Phases.All[0].Drafts.Select(d => d.Id.ToString()).Should().Equal(
            "d0010009-0000-0000-0000-000000000000", "d0010010-0000-0000-0000-000000000000",
            "d0010011-0000-0000-0000-000000000000", "d0010012-0000-0000-0000-000000000000");

        foreach (var (phase, number) in Phases.All.Zip(new[] { 1, 2, 3, 4 }))
            phase.Drafts.Should().OnlyContain(d => d.Id.ToString().StartsWith($"d00{number}00"));
    }

    [Fact]
    public void ADraft_hasNoProfiles_andIsNotAVibe()
    {
        // The type itself is the guarantee: there is nothing here to bind, tune or send.
        typeof(VibeDraft).GetProperties().Select(p => p.Name).Should().BeEquivalentTo("Id", "Name", "DisplayName", "Slot", "Position");
        typeof(VibeDraft).IsAssignableTo(typeof(VibeDefinition)).Should().BeFalse();
    }

    // ── A draft cannot appear or activate ────────────────────────────────

    [Fact]
    public void Drafts_areNotListedAsVibes_byTheCatalogOrTheService()
    {
        var svc = ShowService.Create(Rig);
        foreach (var phase in Phases.All)
        {
            svc.GetVibesForPhase(phase.Phase).Should().HaveCount(8);
            svc.GetVibesForPhase(phase.Phase).Select(v => v.Name).Should().NotIntersectWith(phase.Drafts.Select(d => d.Name));
            VibeCatalog.GetVibesForPhase(phase.Phase).Should().BeSameAs(phase.Vibes);
        }
        svc.GetPhases().Select(p => p.Drafts.Count).Should().Equal(4, 4, 4, 4);
    }

    [Fact]
    public void Drafts_areNotFoundByTheVibeLookups_butAreByTheirOwn()
    {
        foreach (var phase in Phases.All)
        foreach (var draft in phase.Drafts)
        {
            VibeCatalog.Find(phase.Phase, draft.Name).Should().BeNull();
            VibeCatalog.Find(phase.Phase, draft.Id.ToString()).Should().BeNull();
            VibeCatalog.FindAnyPhase(draft.Name).Should().BeNull();
            VibeCatalog.FindAnyPhase(draft.Id.ToString()).Should().BeNull();

            VibeCatalog.FindDraft(draft.Name)!.Value.Should().Be((draft, phase.Phase));
            VibeCatalog.FindDraft(draft.Id.ToString())!.Value.Should().Be((draft, phase.Phase));
        }
        VibeCatalog.FindDraft("ImmersiveGlow").Should().BeNull("a designed Vibe is not a draft");
        VibeCatalog.GetDraftsForPhase(PartyPhase.Starbound).Should().HaveCount(4);
    }

    [Fact]
    public void ActivatingADraft_doesNothing_throughEveryEntryPoint()
    {
        foreach (var phase in Phases.All)
        foreach (var draft in phase.Drafts)
        foreach (var key in new[] { draft.Name, draft.Id.ToString() })
        {
            var svc = ShowService.Create(Rig);
            var t0  = new DateTimeOffset(2026, 11, 3, 20, 0, 0, TimeSpan.Zero);
            for (int i = 0; i < 40; i++) svc.Tick(new ShowContext { Now = t0.AddMilliseconds(33 * i) });
            var before = svc.Status;

            svc.SetVibe(key);
            svc.SetVibeFromAnyPhase(key);
            svc.Tick(new ShowContext { Now = t0.AddMilliseconds(33 * 41) });

            svc.Status.ActiveVibeName.Should().Be(before.ActiveVibeName, $"{key} is not a Vibe");
            svc.Status.ActivePhase.Should().Be(before.ActivePhase);
            svc.Status.HandoverActive.Should().BeFalse("an unknown key must not start a blend");
        }
    }

    [Fact]
    public void ActivatingADraft_isIgnoredByTheDirector_withoutDisturbingTheRunningLook()
    {
        // Same seed, same ticks; one director is also asked (twice) to play a draft. The output must be identical.
        RigIntent[] Run(bool askForDrafts)
        {
            var d = new ShowDirector(Rig, seed: 11);
            var t0 = new DateTimeOffset(2026, 11, 3, 20, 0, 0, TimeSpan.Zero);
            var frames = new List<RigIntent>();
            for (int i = 0; i < 300; i++)
            {
                if (askForDrafts && i is 100 or 200)
                    foreach (var draft in AllDrafts) { d.SetVibe(draft.Name); d.SetVibeFromAnyPhase(draft.Id.ToString()); }
                frames.Add(d.Tick(new ShowContext { Now = t0.AddMilliseconds(33 * i) }));
            }
            return [.. frames];
        }

        var plain = Run(false);
        var asked = Run(true);
        for (int i = 0; i < plain.Length; i++)
            asked[i].Fixtures.Should().BeEquivalentTo(plain[i].Fixtures, $"tick {i}");
    }

    [Fact]
    public void TheLiveAndVibesPages_listOnlyDesignedVibes()
    {
        // PhaseVibeSelector builds its tiles from IShowService.GetVibesForPhase (UI/Controls/Common/PhaseVibeSelector.cs). That list is the 8, never the 12.
        var svc = ShowService.Create(Rig);
        PartyPhase[] phases = [PartyPhase.Sunset, PartyPhase.Moonlight, PartyPhase.Starbound, PartyPhase.Afterglow];
        phases.Select(p => svc.GetVibesForPhase(p).Count).Should().Equal(8, 8, 8, 8);
        phases.Select(p => svc.GetSlotsForPhase(p).Count).Should().Equal(new[] { 12, 8, 8, 8 }, "only Sunset shows its reserved slots, as inert tiles");
        phases.SelectMany(p => svc.GetVibesForPhase(p)).Should().OnlyContain(v => v.Color != null && v.Stage != null && v.Motion != null);
    }

    // ── Display position is not identity (Sunset leads with its four reserved slots) ─────────────

    [Fact]
    public void DraftPositions_areSeparateFromTheirReservedSlots()
    {
        Phases.All[0].Drafts.Select(d => (d.Slot, d.Position)).Should().Equal((9, 1), (10, 2), (11, 3), (12, 4));
        foreach (var phase in Phases.All.Skip(1))
            phase.Drafts.Select(d => (d.Slot, d.Position)).Should().Equal((9, 9), (10, 10), (11, 11), (12, 12));
        Phases.All.Select(p => p.ShowDrafts).Should().Equal(true, false, false, false);
    }

    [Fact]
    public void SunsetGrid_putsTheFourReservedSlotsFirst_andTheEightVibesAfterThemInTheirOwnOrder()
    {
        var grid = VibeCatalog.GetSlotsForPhase(PartyPhase.Sunset);

        grid.Select(s => s.Position).Should().Equal(Enumerable.Range(1, 12));
        grid.Take(4).Should().OnlyContain(s => s.IsDraft && s.Vibe == null);
        grid.Skip(4).Should().OnlyContain(s => !s.IsDraft && s.Draft == null);

        grid.Take(4).Select(s => s.Draft!.Id.ToString()).Should().Equal(
            "d0010009-0000-0000-0000-000000000000", "d0010010-0000-0000-0000-000000000000",
            "d0010011-0000-0000-0000-000000000000", "d0010012-0000-0000-0000-000000000000");
        grid.Skip(4).Select(s => s.Vibe!.Name).Should().Equal(Frozen[0].Vibes.Select(v => v.Name), "positions 5-12 keep the designed order");
        grid.Skip(4).Select(s => s.Vibe!.Id.ToString()).Should().Equal(Frozen[0].Vibes.Select(v => v.Id), "and their Ids: position is not identity");
        grid.Skip(4).Select(s => s.Vibe!.DisplayName).Should().Equal(
            "Immersive Glow", "Color Contrast", "Living Gradient", "Islands of Light", "Breathing Atmosphere", "Curtain Serenity", "The Invitation", "Musical Undercurrent");
    }

    [Fact]
    public void OtherPhases_showTheirEightVibesAlone()
    {
        foreach (var phase in new[] { PartyPhase.Moonlight, PartyPhase.Starbound, PartyPhase.Afterglow })
        {
            var grid = VibeCatalog.GetSlotsForPhase(phase);
            grid.Should().HaveCount(8);
            grid.Should().OnlyContain(s => !s.IsDraft);
            grid.Select(s => s.Vibe!.Name).Should().Equal(VibeCatalog.GetVibesForPhase(phase).Select(v => v.Name));
            grid.Select(s => s.Position).Should().Equal(Enumerable.Range(1, 8));
        }
    }

    [Fact]
    public void ADraftThatBecomesAVibe_takesItsPlaceInTheGrid_andTheOthersStay()
    {
        // Design Sunset's first opening Vibe: it takes the reserved Id and leaves the draft list; the rest of the grid does not move.
        var reserved = Phases.All[0].Drafts[0];
        var first = new VibeDefinition
        {
            Id = reserved.Id, Name = "FirstOpening", DisplayName = "First Opening",
            Color = ColorProfiles.SlowAnalogous, Stage = StageProfiles.ImmersiveWash, Motion = MotionProfiles.AllOff,
            Transition = TransitionProfiles.Meander, Effects = EffectsProfiles.Standard,
        };
        var phase = Phases.All[0] with { Vibes = [first, .. Phases.All[0].Vibes], Drafts = [.. Phases.All[0].Drafts.Skip(1)] };

        var grid = phase.Slots;
        grid.Should().HaveCount(12);
        grid[0].Vibe!.Id.Should().Be(reserved.Id, "it keeps the reserved Id at the position it was reserved for");
        grid.Skip(1).Take(3).Should().OnlyContain(s => s.IsDraft);
        grid.Skip(4).Select(s => s.Vibe!.Name).Should().Equal(Frozen[0].Vibes.Select(v => v.Name));
    }

    [Fact]
    public void ADraftOutsideTheGrid_orSharingAPosition_isRejected()
    {
        var sunset = Phases.All[0];
        var clash  = sunset with { Drafts = [sunset.Drafts[0], sunset.Drafts[1] with { Position = 1 }] };
        var off    = sunset with { Drafts = [sunset.Drafts[0] with { Position = 13 }] };

        FluentActions.Invoking(() => clash.Slots).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => off.Slots).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ADraftTileCarriesNothingTheShowCouldActivate()
    {
        foreach (var slot in VibeCatalog.GetSlotsForPhase(PartyPhase.Sunset).Where(s => s.IsDraft))
        {
            slot.Vibe.Should().BeNull();
            VibeCatalog.Find(PartyPhase.Sunset, slot.Draft!.Name).Should().BeNull();
            VibeCatalog.Find(PartyPhase.Sunset, slot.Draft.Id.ToString()).Should().BeNull();
        }
    }
}
