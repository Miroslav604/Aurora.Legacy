namespace Aurora.Dmx.Tests;

/// <summary>
/// Cross-layer integration tests validating the full pipeline:
/// RigIntent → RigService.Render → RigFrame → DmxMapper → DmxUniverse bytes.
/// These tests exercise the handoff between Aurora.Rig and Aurora.Dmx using real
/// implementations of both layers.
/// </summary>
public sealed class RigToDmxPipelineTests
{
    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static DmxMapperLibrary AllMappers() =>
        new([new WashDmxMapper(), new SpotDmxMapper(), new SpiderDmxMapper(), new LaserDmxMapper(), new PixelBarDmxMapper()]);

    /// <summary>Float-to-byte using the mapper convention.</summary>
    private static byte F(float v) => (byte)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);

    private static (RigService rigService, RigDefinition rig, DmxRenderer renderer) CreatePipeline()
    {
        var rigService   = RigService.CreateDefault();
        var rig          = rigService.CurrentRig;
        var mapperLibrary = AllMappers();
        var renderer     = new DmxRenderer(rig, mapperLibrary);
        return (rigService, rig, renderer);
    }

    private static RigIntent IntentFor(Guid fixtureId, FixtureIntent intent, long seq = 1) =>
        new RigIntent
        {
            Sequence   = seq,
            ProducedAt = DateTimeOffset.UtcNow,
            Fixtures   = new Dictionary<Guid, FixtureIntent> { [fixtureId] = intent },
        };

    // -------------------------------------------------------------------------
    // WashRenderer_FullRed_DmxBytesCorrect
    // -------------------------------------------------------------------------

    [Fact]
    public void WashRenderer_FullRed_DmxBytesCorrect()
    {
        // Pure red intent → WashRenderer produces a WashPayload with non-zero R channel
        // → WashDmxMapper writes correct bytes at the wash start address.
        var (rigService, rig, renderer) = CreatePipeline();
        var wlFixture = rig.Fixtures.First(f => f.Name == "WL");

        var intent    = IntentFor(wlFixture.Id, new FixtureIntent { IsActive = true, Dimmer = 1f, Color = new RgbColor(1f, 0f, 0f) });
        var rigFrame  = rigService.Render(intent);
        var universe  = new DmxUniverse();

        renderer.Render(universe, rigFrame);

        // CH at wlFixture.StartAddress = dimmer = 255
        universe.GetChannel(wlFixture.StartAddress).Should().Be(255, "wash master dimmer must be 255 at full intensity");

        // At least one emitter channel (R or Amber, given red → RGBLA routing) must be non-zero.
        bool anyEmitterNonZero = false;
        for (int offset = 1; offset <= 6; offset++)
            if (universe.GetChannel(wlFixture.StartAddress + offset) > 0)
                anyEmitterNonZero = true;

        anyEmitterNonZero.Should().BeTrue("full red must produce at least one non-zero emitter byte in the DMX universe");
    }

    // -------------------------------------------------------------------------
    // WashRenderer_Inactive_AllChannelsZero
    // -------------------------------------------------------------------------

    [Fact]
    public void WashRenderer_Inactive_AllChannelsZero()
    {
        // Inactive wash → FixtureFrame has null payload → mapper writes dimmer 0 and all zeros.
        var (rigService, rig, renderer) = CreatePipeline();
        var wlFixture = rig.Fixtures.First(f => f.Name == "WL");

        // IsActive=false → dark frame; fixture absent from intent dict → also dark.
        var intent   = new RigIntent { Sequence = 1, ProducedAt = DateTimeOffset.UtcNow, Fixtures = new Dictionary<Guid, FixtureIntent>() };
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();

        renderer.Render(universe, rigFrame);

        for (int ch = wlFixture.StartAddress; ch < wlFixture.StartAddress + 10; ch++)
            universe.GetChannel(ch).Should().Be(0, $"inactive wash CH{ch} must be 0");
    }

    // -------------------------------------------------------------------------
    // SpotRenderer_YellowGreen_HasLime_DmxBytesReflectIt
    // -------------------------------------------------------------------------

    [Fact]
    public void SpotRenderer_YellowGreen_HasLime_DmxBytesReflectIt()
    {
        // Yellow-green color → SpotPayload should have non-zero Lime → SpotDmxMapper writes non-zero at Lime offset (CH4 = startAddr+3).
        var (rigService, rig, renderer) = CreatePipeline();
        var spotFixture = rig.Fixtures.First(f => f.Name == "Spot");

        // Chartreuse / yellow-green: hue ~90° → lime routing active.
        var color  = new RgbColor(0.5f, 1f, 0f);
        var intent = IntentFor(spotFixture.Id, new FixtureIntent { IsActive = true, Dimmer = 1f, Color = color });

        var rigFrame = rigService.Render(intent);

        // Confirm the RigFrame produced a SpotPayload with non-zero Lime.
        var spotFrame = rigFrame.FixtureFrames.First(f => f.FixtureId == spotFixture.Id);
        spotFrame.Payload.Should().BeOfType<SpotPayload>("SpotRenderer must produce SpotPayload");
        var spotPayload = (SpotPayload)spotFrame.Payload!;
        spotPayload.Lime.Should().BeGreaterThan(0f, "yellow-green color must produce non-zero Lime in SpotPayload");

        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        // Lime is at offset 3 = spotFixture.StartAddress + 3.
        universe.GetChannel(spotFixture.StartAddress + 3).Should().BeGreaterThan(0,
            "Lime channel in DmxUniverse must be non-zero for yellow-green color");
    }

    // -------------------------------------------------------------------------
    // SpiderRenderer_WhiteAllLenses_DmxHasActivationBytes
    // -------------------------------------------------------------------------

    [Fact]
    public void SpiderRenderer_WhiteAllLenses_DmxHasActivationBytes()
    {
        // White color all lenses → SpiderPayload lenses should have non-zero values
        // → SpiderDmxMapper writes non-zero bytes at lens offsets (CH5–CH36).
        var (rigService, rig, renderer) = CreatePipeline();
        var spiderFixture = rig.Fixtures.First(f => f.Name == "Spider L");

        var intent   = IntentFor(spiderFixture.Id, new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White });
        var rigFrame = rigService.Render(intent);

        var spiderFrame = rigFrame.FixtureFrames.First(f => f.FixtureId == spiderFixture.Id);
        spiderFrame.Payload.Should().BeOfType<SpiderPayload>("SpiderRenderer must produce SpiderPayload");

        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        // Master dimmer at offset 2 = CH3 = spiderFixture.StartAddress + 2
        universe.GetChannel(spiderFixture.StartAddress + 2).Should().Be(255, "master dimmer must be 255 at full intent");

        // At least some lens channels (offsets 4–35) must be non-zero.
        bool anyLensNonZero = false;
        for (int offset = 4; offset < 36; offset++)
            if (universe.GetChannel(spiderFixture.StartAddress + offset) > 0)
            { anyLensNonZero = true; break; }

        anyLensNonZero.Should().BeTrue("white color must produce non-zero lens bytes in the DmxUniverse");
    }

    // -------------------------------------------------------------------------
    // LaserRenderer_Active_DmxBytesVerbatim
    // -------------------------------------------------------------------------

    [Fact]
    public void LaserRenderer_Active_DmxBytesVerbatim()
    {
        // Active laser with RawChannels override → LaserPayload.Channels = those bytes
        // → LaserDmxMapper writes them verbatim.
        var (rigService, rig, renderer) = CreatePipeline();
        var laserFixture = rig.Fixtures.First(f => f.Name == "Laser F");

        var rawBytes = Enumerable.Range(1, 34).Select(i => (byte)i).ToArray();
        var laserIntent = new LaserIntent { RawChannels = rawBytes };

        var intent   = IntentFor(laserFixture.Id, new FixtureIntent { IsActive = true, Dimmer = 0f, Laser = laserIntent });
        var rigFrame = rigService.Render(intent);

        var laserFrame = rigFrame.FixtureFrames.First(f => f.FixtureId == laserFixture.Id);
        laserFrame.Payload.Should().BeOfType<LaserPayload>("active laser with RawChannels must produce LaserPayload");
        var laserPayload = (LaserPayload)laserFrame.Payload!;
        laserPayload.Channels.Count.Should().Be(34, "LaserPayload must have exactly 34 bytes");

        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        // Verify verbatim copy: rawBytes[i] → universe at laserFixture.StartAddress + i (1-based).
        for (int i = 0; i < 34; i++)
            universe.GetChannel(laserFixture.StartAddress + i).Should().Be(rawBytes[i],
                $"laser CH{laserFixture.StartAddress + i} must match RawChannels[{i}]");
    }

    // -------------------------------------------------------------------------
    // FullRig_AllFixtures_NoChannelOverlap
    // -------------------------------------------------------------------------

    [Fact]
    public void FullRig_AllFixtures_NoChannelOverlap()
    {
        // Render the full default rig with all fixtures active.
        // No two fixtures should write to the same channel.
        var (rigService, rig, renderer) = CreatePipeline();

        // Build an intent with all fixtures active.
        var fixtures     = new Dictionary<Guid, FixtureIntent>();
        var laserIntent  = new LaserIntent { RawChannels = Enumerable.Range(0, 34).Select(i => (byte)(i + 1)).ToArray() };
        foreach (var fixture in rig.Fixtures)
        {
            if (fixture.ProfileId == FixtureProfileStore.LaserProfileId)
                fixtures[fixture.Id] = new FixtureIntent { IsActive = true, Dimmer = 0f, Laser = laserIntent };
            else
                fixtures[fixture.Id] = new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White };
        }

        var intent   = new RigIntent { Sequence = 1, ProducedAt = DateTimeOffset.UtcNow, Fixtures = fixtures };
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        // For each fixture, gather which channels it owns; verify those channels in the universe were
        // written by running the mapper in isolation and comparing.
        // The integration check: no fixture's channel range should have bytes > 0 from a different fixture.
        // We verify non-overlap by rendering each fixture individually and comparing.
        var perFixtureChannels = new Dictionary<Guid, byte[]>();
        foreach (var fixture in rig.Fixtures)
        {
            var soloRig = new RigDefinition
            {
                Id       = "solo",
                Name     = "Solo",
                Fixtures = [fixture],
                Groups   = [],
            };
            var soloRenderer = new DmxRenderer(soloRig, AllMappers());
            var soloUniverse = new DmxUniverse();

            // Build a solo frame with just this fixture.
            var soloFixtures = new Dictionary<Guid, FixtureIntent>();
            if (fixture.ProfileId == FixtureProfileStore.LaserProfileId)
                soloFixtures[fixture.Id] = new FixtureIntent { IsActive = true, Dimmer = 0f, Laser = laserIntent };
            else
                soloFixtures[fixture.Id] = new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White };

            var soloIntent  = new RigIntent { Sequence = 1, ProducedAt = DateTimeOffset.UtcNow, Fixtures = soloFixtures };
            var soloService = RigService.CreateDefault();
            var soloFrame   = soloService.Render(soloIntent);

            // Only use the frame for this fixture.
            var singleFrame = new RigFrame
            {
                Sequence      = soloFrame.Sequence,
                ProducedAt    = soloFrame.ProducedAt,
                FixtureFrames = [soloFrame.FixtureFrames.First(f => f.FixtureId == fixture.Id)],
            };

            soloRenderer.Render(soloUniverse, singleFrame);

            var buf = new byte[512];
            soloUniverse.CopyTo(buf.AsSpan());
            perFixtureChannels[fixture.Id] = buf;
        }

        // Find channels that are non-zero in more than one fixture's solo render.
        var channelOwners = new Dictionary<int, List<string>>();
        foreach (var (id, bytes) in perFixtureChannels)
        {
            var name = rig.Fixtures.First(f => f.Id == id).Name;
            for (int i = 0; i < 512; i++)
            {
                if (bytes[i] != 0)
                {
                    if (!channelOwners.ContainsKey(i)) channelOwners[i] = new List<string>();
                    channelOwners[i].Add(name);
                }
            }
        }

        var overlaps = channelOwners.Where(kv => kv.Value.Count > 1).ToList();
        overlaps.Should().BeEmpty(
            $"no channel should be written by more than one fixture; overlaps: " +
            string.Join(", ", overlaps.Select(kv => $"CH{kv.Key + 1} written by [{string.Join(", ", kv.Value)}]")));
    }

    // -------------------------------------------------------------------------
    // WashDimmer_FullToHalf_DmxDimmerHalved
    // -------------------------------------------------------------------------

    [Fact]
    public void WashDimmer_FullToHalf_DmxDimmerHalved()
    {
        // Two consecutive renders: Dimmer=1.0 then Dimmer=0.5 → CH at start goes from 255 to ~128.
        var (rigService, rig, renderer) = CreatePipeline();
        var wlFixture = rig.Fixtures.First(f => f.Name == "WL");

        var intentFull = IntentFor(wlFixture.Id, new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White });
        var intentHalf = IntentFor(wlFixture.Id, new FixtureIntent { IsActive = true, Dimmer = 0.5f, Color = RgbColor.White });

        var frameFull = rigService.Render(intentFull);
        var frameHalf = rigService.Render(intentHalf);

        var universe = new DmxUniverse();

        renderer.Render(universe, frameFull);
        var dimmerFull = universe.GetChannel(wlFixture.StartAddress);

        renderer.Render(universe, frameHalf);
        var dimmerHalf = universe.GetChannel(wlFixture.StartAddress);

        dimmerFull.Should().Be(255, "Dimmer=1.0 should produce 255 at master dimmer channel");
        dimmerHalf.Should().BeInRange(120, 136, "Dimmer=0.5 should produce approximately 128 at master dimmer channel");
    }

    // -------------------------------------------------------------------------
    // Wash_SafetyChannels_AlwaysZeroAfterRig
    // -------------------------------------------------------------------------

    [Fact]
    public void Wash_SafetyChannels_AlwaysZeroAfterRig()
    {
        // Regardless of wash intent, CH9 and CH10 relative to the wash start address must be 0.
        var (rigService, rig, renderer) = CreatePipeline();
        var wlFixture = rig.Fixtures.First(f => f.Name == "WL");

        var intent   = IntentFor(wlFixture.Id, new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White, UV = 1f, Strobe = 1f });
        var rigFrame = rigService.Render(intent);

        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        // CH9 = wlFixture.StartAddress + 8, CH10 = wlFixture.StartAddress + 9.
        universe.GetChannel(wlFixture.StartAddress + 8).Should().Be(0, "Wash safety CH9 (offset 8) must always be 0");
        universe.GetChannel(wlFixture.StartAddress + 9).Should().Be(0, "Wash safety CH10 (offset 9) must always be 0");
    }

    // -------------------------------------------------------------------------
    // WashPrimaries_AtCommissionedDimmerLevels_DmxBytesMatchExpectedTable
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(1f, 0f, 0f, 0.04f, 10)]  // Red   @ 4%
    [InlineData(0f, 1f, 0f, 0.04f, 10)]  // Green @ 4%
    [InlineData(0f, 0f, 1f, 0.04f, 10)]  // Blue  @ 4%
    [InlineData(1f, 0f, 0f, 0.06f, 15)]  // Red   @ 6%
    public void WashPrimaries_AtCommissionedDimmerLevels_DmxBytesMatchExpectedTable(
        float r, float g, float b, float dimmer, byte expectedDimmerByte)
    {
        // Pins the expected table from the LPC1218 commissioning session: a pure primary at the
        // physical test's master dimmer must drive its own channel to 255 and leave the other
        // two at 0, with CH1 carrying only the dimmer fraction — never multiplied into R/G/B.
        var (rigService, rig, renderer) = CreatePipeline();
        var wlFixture = rig.Fixtures.First(f => f.Name == "WL");

        var intent   = IntentFor(wlFixture.Id, new FixtureIntent { IsActive = true, Dimmer = dimmer, Color = new RgbColor(r, g, b) });
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        universe.GetChannel(wlFixture.StartAddress).Should().Be(expectedDimmerByte, "CH1 master dimmer");
        universe.GetChannel(wlFixture.StartAddress + 1).Should().Be(F(r), "CH2 Red");
        universe.GetChannel(wlFixture.StartAddress + 2).Should().Be(F(g), "CH3 Green");
        universe.GetChannel(wlFixture.StartAddress + 3).Should().Be(F(b), "CH4 Blue");
    }

    // -------------------------------------------------------------------------
    // WashRedChannel_IndependentOfDimmer
    // -------------------------------------------------------------------------

    [Fact]
    public void WashRedChannel_IndependentOfDimmer()
    {
        // Changing the master dimmer must never change the encoded Red byte — only CH1 may move.
        var (rigService, rig, renderer) = CreatePipeline();
        var wlFixture = rig.Fixtures.First(f => f.Name == "WL");

        byte RedByteAt(float dimmer)
        {
            var intent   = IntentFor(wlFixture.Id, new FixtureIntent { IsActive = true, Dimmer = dimmer, Color = new RgbColor(1f, 0f, 0f) });
            var rigFrame = rigService.Render(intent);
            var universe = new DmxUniverse();
            renderer.Render(universe, rigFrame);
            return universe.GetChannel(wlFixture.StartAddress + 1);
        }

        RedByteAt(0.04f).Should().Be(255);
        RedByteAt(0.06f).Should().Be(255);
        RedByteAt(0.10f).Should().Be(255);
        RedByteAt(1.00f).Should().Be(255);
    }

    // -------------------------------------------------------------------------
    // WashMixedColor_RgblaDecompositionIndependentOfDimmer
    // -------------------------------------------------------------------------

    [Fact]
    public void WashMixedColor_RgblaDecompositionIndependentOfDimmer()
    {
        // A yellow mix still recruits Lime/Amber per ColorMath.DecomposeToRgbla, and that
        // decomposition must not vary with Dimmer — only CH1 should move between the two renders.
        var (rigService, rig, renderer) = CreatePipeline();
        var wlFixture = rig.Fixtures.First(f => f.Name == "WL");
        var color     = new RgbColor(1f, 1f, 0f);

        var intentFull = IntentFor(wlFixture.Id, new FixtureIntent { IsActive = true, Dimmer = 1f,   Color = color });
        var intentLow  = IntentFor(wlFixture.Id, new FixtureIntent { IsActive = true, Dimmer = 0.1f,  Color = color });

        var frameFull = rigService.Render(intentFull);
        var frameLow  = rigService.Render(intentLow);

        var universeFull = new DmxUniverse();
        var universeLow  = new DmxUniverse();
        renderer.Render(universeFull, frameFull);
        renderer.Render(universeLow, frameLow);

        for (int offset = 1; offset <= 6; offset++) // R, G, B, Lime, Amber, UV
            universeLow.GetChannel(wlFixture.StartAddress + offset).Should().Be(
                universeFull.GetChannel(wlFixture.StartAddress + offset),
                $"offset {offset} must be identical regardless of Dimmer");

        universeFull.GetChannel(wlFixture.StartAddress).Should().Be(255);
        universeLow.GetChannel(wlFixture.StartAddress).Should().BeInRange(24, 27);
    }

    // -------------------------------------------------------------------------
    // WashRawChannels_VerbatimPassthrough_IncludingFunctionAndSpeed
    // -------------------------------------------------------------------------

    [Fact]
    public void WashRawChannels_VerbatimPassthrough_IncludingFunctionAndSpeed()
    {
        // Rig page Channels editor: every one of the 10 bytes the operator sets must reach the
        // wire unchanged, including CH9/CH10 — which the semantic path always forces to 0 (see
        // WashRenderer_Inactive_AllChannelsZero and the mapper's own safety-guard remarks). The raw
        // path exists specifically to give commissioning direct, uninterpreted channel access.
        var (rigService, rig, renderer) = CreatePipeline();
        var wlFixture = rig.Fixtures.First(f => f.Name == "WL");

        byte[] raw = [200, 10, 20, 30, 40, 50, 60, 70, 15, 5];
        var intent   = IntentFor(wlFixture.Id, new FixtureIntent { IsActive = true, RawChannels = raw });
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        for (int i = 0; i < 10; i++)
            universe.GetChannel(wlFixture.StartAddress + i).Should().Be(raw[i], $"CH{i + 1} must pass through verbatim");
    }

    // -------------------------------------------------------------------------
    // WashRawChannels_IndependentOfRgblaDecomposition
    // -------------------------------------------------------------------------

    [Fact]
    public void WashRawChannels_IndependentOfRgblaDecomposition()
    {
        // A raw override must bypass ColorMath entirely — Color/Dimmer/UV on the same intent must
        // have no influence on the bytes written, proving the bypass is real rather than a path
        // that happens to agree with the decomposition for this input.
        var (rigService, rig, renderer) = CreatePipeline();
        var wlFixture = rig.Fixtures.First(f => f.Name == "WL");

        byte[] raw = [128, 64, 32, 16, 8, 4, 2, 1, 0, 0];
        var intent = IntentFor(wlFixture.Id, new FixtureIntent
        {
            IsActive    = true,
            RawChannels = raw,
            Dimmer      = 1f,
            UV          = 1f,
            Color       = new RgbColor(1f, 1f, 0f), // would otherwise recruit Lime/Amber
        });
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        for (int i = 0; i < 10; i++)
            universe.GetChannel(wlFixture.StartAddress + i).Should().Be(raw[i],
                $"CH{i + 1} must come from RawChannels, not from Color/Dimmer/UV decomposition");
    }

    // -------------------------------------------------------------------------
    // WashRawChannels_WrongCount_FixtureGoesDark
    // -------------------------------------------------------------------------

    [Fact]
    public void WashRawChannels_WrongCount_FixtureGoesDark()
    {
        // Malformed raw override must not corrupt output — same policy as LaserRenderer.
        var (rigService, rig, renderer) = CreatePipeline();
        var wlFixture = rig.Fixtures.First(f => f.Name == "WL");

        var intent   = IntentFor(wlFixture.Id, new FixtureIntent { IsActive = true, RawChannels = [1, 2, 3] });
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        for (int i = 0; i < 10; i++)
            universe.GetChannel(wlFixture.StartAddress + i).Should().Be(0, $"CH{i + 1} must be 0 when raw override is malformed");
    }

    // -------------------------------------------------------------------------
    // SpotRawChannels_VerbatimPassthrough_DimmerIsCh5NotCh1
    // -------------------------------------------------------------------------

    [Fact]
    public void SpotRawChannels_VerbatimPassthrough_DimmerIsCh5NotCh1()
    {
        // The ADJ Saber Spot places its master dimmer last (CH5), unlike the Wash (CH1) — this
        // pins that every one of the 5 bytes lands at its own offset, not transposed.
        var (rigService, rig, renderer) = CreatePipeline();
        var spotFixture = rig.Fixtures.First(f => f.Name == "Spot");

        byte[] raw = [10, 20, 30, 40, 200]; // R,G,B,Lime,Dimmer
        var intent   = IntentFor(spotFixture.Id, new FixtureIntent { IsActive = true, RawChannels = raw });
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        for (int i = 0; i < 5; i++)
            universe.GetChannel(spotFixture.StartAddress + i).Should().Be(raw[i], $"CH{i + 1} must pass through verbatim");
    }

    // -------------------------------------------------------------------------
    // SpotRawChannels_IndependentOfRgblDecomposition
    // -------------------------------------------------------------------------

    [Fact]
    public void SpotRawChannels_IndependentOfRgblDecomposition()
    {
        var (rigService, rig, renderer) = CreatePipeline();
        var spotFixture = rig.Fixtures.First(f => f.Name == "Spot");

        byte[] raw = [128, 64, 32, 16, 1];
        var intent = IntentFor(spotFixture.Id, new FixtureIntent
        {
            IsActive    = true,
            RawChannels = raw,
            Dimmer      = 1f,
            Color       = new RgbColor(1f, 1f, 0f), // would otherwise recruit Lime
        });
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        for (int i = 0; i < 5; i++)
            universe.GetChannel(spotFixture.StartAddress + i).Should().Be(raw[i],
                $"CH{i + 1} must come from RawChannels, not from Color/Dimmer decomposition");
    }

    // -------------------------------------------------------------------------
    // SpotRawChannels_WrongCount_FixtureGoesDark
    // -------------------------------------------------------------------------

    [Fact]
    public void SpotRawChannels_WrongCount_FixtureGoesDark()
    {
        var (rigService, rig, renderer) = CreatePipeline();
        var spotFixture = rig.Fixtures.First(f => f.Name == "Spot");

        var intent   = IntentFor(spotFixture.Id, new FixtureIntent { IsActive = true, RawChannels = [1, 2, 3] });
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        for (int i = 0; i < 5; i++)
            universe.GetChannel(spotFixture.StartAddress + i).Should().Be(0, $"CH{i + 1} must be 0 when raw override is malformed");
    }

    // -------------------------------------------------------------------------
    // SpiderRawChannels_VerbatimPassthrough_BypassesActivationCompensation
    // -------------------------------------------------------------------------

    [Fact]
    public void SpiderRawChannels_VerbatimPassthrough_BypassesActivationCompensation()
    {
        // All 36 bytes must reach the wire unchanged, including a low lens byte paired with a low
        // master dimmer that the semantic path's ToActivationByte would otherwise boost — raw mode
        // has no activation-threshold compensation at all.
        var (rigService, rig, renderer) = CreatePipeline();
        var spiderFixture = rig.Fixtures.First(f => f.Name == "Spider L");

        byte[] raw = new byte[36];
        for (int i = 0; i < 36; i++) raw[i] = (byte)(i * 7 % 256);
        raw[2] = 5;  // low master dimmer
        raw[4] = 10; // low A1.R — would be boosted by ToActivationByte on the semantic path

        var intent   = IntentFor(spiderFixture.Id, new FixtureIntent { IsActive = true, RawChannels = raw });
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        for (int i = 0; i < 36; i++)
            universe.GetChannel(spiderFixture.StartAddress + i).Should().Be(raw[i], $"CH{i + 1} must pass through verbatim");
    }

    // -------------------------------------------------------------------------
    // SpiderRawChannels_IndependentOfRgbwExtraction
    // -------------------------------------------------------------------------

    [Fact]
    public void SpiderRawChannels_IndependentOfRgbwExtraction()
    {
        var (rigService, rig, renderer) = CreatePipeline();
        var spiderFixture = rig.Fixtures.First(f => f.Name == "Spider L");

        byte[] raw = new byte[36];
        for (int i = 4; i < 36; i++) raw[i] = (byte)(i * 3 % 256);
        raw[0] = 50; raw[1] = 200; raw[2] = 255; raw[3] = 0;

        var intent = IntentFor(spiderFixture.Id, new FixtureIntent
        {
            IsActive     = true,
            RawChannels  = raw,
            Dimmer       = 1f,
            Color        = RgbColor.White, // would otherwise recruit White via extraction
            SpiderMotion = new SpiderMotionIntent { TiltA = 1f, TiltB = -1f },
        });
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        for (int i = 0; i < 36; i++)
            universe.GetChannel(spiderFixture.StartAddress + i).Should().Be(raw[i],
                $"CH{i + 1} must come from RawChannels, not from Color/SpiderMotion decomposition");
    }

    // -------------------------------------------------------------------------
    // SpiderRawChannels_LensesIndependent
    // -------------------------------------------------------------------------

    [Fact]
    public void SpiderRawChannels_LensesIndependent()
    {
        // Each lens's 4 bytes must be independently settable — changing one lens must not affect
        // another's bytes.
        var (rigService, rig, renderer) = CreatePipeline();
        var spiderFixture = rig.Fixtures.First(f => f.Name == "Spider L");

        byte[] raw1 = new byte[36];
        raw1[4] = 255; // A1.R only

        byte[] raw2 = (byte[])raw1.Clone();
        raw2[20] = 255; // also set B1.R

        var universe1 = new DmxUniverse();
        renderer.Render(universe1, rigService.Render(IntentFor(spiderFixture.Id, new FixtureIntent { IsActive = true, RawChannels = raw1 })));

        var universe2 = new DmxUniverse();
        renderer.Render(universe2, rigService.Render(IntentFor(spiderFixture.Id, new FixtureIntent { IsActive = true, RawChannels = raw2 })));

        universe1.GetChannel(spiderFixture.StartAddress + 4).Should().Be(255, "A1.R");
        universe1.GetChannel(spiderFixture.StartAddress + 20).Should().Be(0, "B1.R untouched in raw1");
        universe2.GetChannel(spiderFixture.StartAddress + 4).Should().Be(255, "A1.R unaffected by B1.R change");
        universe2.GetChannel(spiderFixture.StartAddress + 20).Should().Be(255, "B1.R");
    }

    // -------------------------------------------------------------------------
    // SpiderRawChannels_WrongCount_FixtureGoesDark
    // -------------------------------------------------------------------------

    [Fact]
    public void SpiderRawChannels_WrongCount_FixtureGoesDark()
    {
        // A malformed raw override renders dark (null payload), which — unlike Wash/Spot — parks
        // tilt at center (128), not 0; see SpiderDmxMapper's own dark-frame remarks.
        var (rigService, rig, renderer) = CreatePipeline();
        var spiderFixture = rig.Fixtures.First(f => f.Name == "Spider L");

        var intent   = IntentFor(spiderFixture.Id, new FixtureIntent { IsActive = true, RawChannels = [1, 2, 3] });
        var rigFrame = rigService.Render(intent);
        var universe = new DmxUniverse();
        renderer.Render(universe, rigFrame);

        universe.GetChannel(spiderFixture.StartAddress + 0).Should().Be(128, "CH1 tilt parks at center when dark");
        universe.GetChannel(spiderFixture.StartAddress + 1).Should().Be(128, "CH2 tilt parks at center when dark");
        for (int i = 2; i < 36; i++)
            universe.GetChannel(spiderFixture.StartAddress + i).Should().Be(0, $"CH{i + 1} must be 0 when raw override is malformed");
    }

    // -------------------------------------------------------------------------
    // Spider_TiltMotion_DmxTiltBytesChange
    // -------------------------------------------------------------------------

    [Fact]
    public void Spider_TiltMotion_DmxTiltBytesChange()
    {
        // Render spider with TiltA=-1 then TiltA=+1 → CH1 byte goes from ~0 to ~255.
        var (rigService, rig, renderer) = CreatePipeline();
        var spiderFixture = rig.Fixtures.First(f => f.Name == "Spider L");

        var intentMin = IntentFor(spiderFixture.Id, new FixtureIntent
        {
            IsActive     = true,
            Dimmer       = 1f,
            Color        = RgbColor.White,
            SpiderMotion = new SpiderMotionIntent { TiltA = -1f, TiltB = 0f },
        });
        var intentMax = IntentFor(spiderFixture.Id, new FixtureIntent
        {
            IsActive     = true,
            Dimmer       = 1f,
            Color        = RgbColor.White,
            SpiderMotion = new SpiderMotionIntent { TiltA = 1f, TiltB = 0f },
        });

        var frameMin = rigService.Render(intentMin);
        var frameMax = rigService.Render(intentMax);

        var universeMin = new DmxUniverse();
        var universeMax = new DmxUniverse();

        renderer.Render(universeMin, frameMin);
        renderer.Render(universeMax, frameMax);

        // TiltA maps to CH1 = spiderFixture.StartAddress (offset 0).
        var tiltAtMin = universeMin.GetChannel(spiderFixture.StartAddress);
        var tiltAtMax = universeMax.GetChannel(spiderFixture.StartAddress);

        tiltAtMin.Should().BeLessThan(10,    "TiltA=-1 should produce a near-zero DMX byte (~0)");
        tiltAtMax.Should().BeGreaterThan(245, "TiltA=+1 should produce a near-255 DMX byte (~255)");
    }
}
