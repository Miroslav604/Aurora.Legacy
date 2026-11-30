namespace Aurora.UI.Tests;

/// <summary>
/// Regression tests for <see cref="EmitterPreview"/>'s Wash preview — specifically that a raw
/// Channels override (<see cref="WashPayload.RawChannels"/>) previews correctly on the Stage,
/// instead of the black/zero-brightness result a payload with unset R/G/B/Lime/Amber and a
/// frame-level Dimmer of 0 (both true for a raw override — see WashRenderer) used to produce.
/// </summary>
public sealed class EmitterPreviewWashTests
{
    private static readonly Guid FixtureId = Guid.NewGuid();

    // -------------------------------------------------------------------------
    // ToDisplayRgb — semantic path unchanged
    // -------------------------------------------------------------------------

    [Fact]
    public void ToDisplayRgb_Semantic_PureRed_Unchanged()
    {
        var wash = new WashPayload { R = 1f, G = 0f, B = 0f, Lime = 0f, Amber = 0f };
        var (r, g, b) = EmitterPreview.ToDisplayRgb(wash);
        r.Should().Be(1f);
        g.Should().Be(0f);
        b.Should().Be(0f);
    }

    [Fact]
    public void ToDisplayRgb_Semantic_WarmRed_LimeAmberWeighted_Unchanged()
    {
        // Mirrors Aurora.Rig.Tests.WashRendererTests.Active_WarmRed_RoutesToAmberAndLime's inputs —
        // the display weighting formula itself is unaffected by this batch.
        var wash = new WashPayload { R = 1f, G = 0.3f, B = 0.1f, Lime = 0.1f, Amber = 0.2f };
        var (r, g, b) = EmitterPreview.ToDisplayRgb(wash);
        r.Should().Be(1f, "R + Amber contribution clamps to 1");
        g.Should().BeApproximately(0.3f + 0.1f * 0.85f + 0.2f * 0.40f, 0.001f);
        b.Should().Be(0.1f);
    }

    // -------------------------------------------------------------------------
    // ToDisplayRgb — raw Channels override
    // -------------------------------------------------------------------------

    [Fact]
    public void ToDisplayRgb_Raw_DecodesFromCh2To6_NotFromUnsetSemanticFields()
    {
        // CH1 Dimmer=170, CH2 R=255, CH3 G=0, CH4 B=10, CH5 Lime=0, CH6 Amber=0, rest 0 —
        // mirrors the screenshot in the batch report (full red, no lime/amber).
        byte[] raw = [170, 255, 0, 10, 0, 0, 0, 0, 0, 0];
        var wash = new WashPayload { RawChannels = raw };

        var (r, g, b) = EmitterPreview.ToDisplayRgb(wash);

        r.Should().BeApproximately(1f, 0.01f, "CH2=255 is full red");
        g.Should().Be(0f);
        b.Should().BeApproximately(10f / 255f, 0.001f);
    }

    [Fact]
    public void ToDisplayRgb_Raw_LimeAmberWeightedTheSameAsSemantic()
    {
        // Same five emitter fractions as the semantic warm-red test above, but delivered as raw
        // bytes instead of float fields — must land on the exact same displayed color, proving
        // one shared weighting formula rather than a second implementation for raw payloads.
        byte[] raw = [0, 255, 76, 25, 25, 51, 0, 0, 0, 0]; // R=255,G=76,B=25,Lime=25,Amber=51 (~0.3/0.1/0.1/0.2 *255)
        var semantic   = new WashPayload { R = 1f, G = 0.3f, B = 0.1f, Lime = 0.1f, Amber = 0.2f };
        var rawPayload = new WashPayload { RawChannels = raw };

        var (sr, sg, sb) = EmitterPreview.ToDisplayRgb(semantic);
        var (rr, rg, rb) = EmitterPreview.ToDisplayRgb(rawPayload);

        rr.Should().BeApproximately(sr, 0.01f);
        rg.Should().BeApproximately(sg, 0.01f);
        rb.Should().BeApproximately(sb, 0.01f);
    }

    // -------------------------------------------------------------------------
    // WashDimmer
    // -------------------------------------------------------------------------

    [Fact]
    public void WashDimmer_Semantic_ReadsFrameDimmer()
    {
        var wash  = new WashPayload { R = 1f };
        var frame = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0.26f, Payload = wash };

        EmitterPreview.WashDimmer(frame, wash).Should().BeApproximately(0.26f, 0.001f);
    }

    [Fact]
    public void WashDimmer_Raw_ReadsCh1_NotFrameDimmer()
    {
        // FixtureFrame.Dimmer is always 0 for a raw payload (WashRenderer) — this is the bug:
        // reading it directly previewed every raw-overridden Wash as 0% bright regardless of CH1.
        byte[] raw = [171, 255, 0, 4, 0, 0, 0, 0, 0, 0]; // CH1=171 ≈ 67%, matches the batch screenshot
        var wash  = new WashPayload { RawChannels = raw };
        var frame = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0f, Payload = wash };

        EmitterPreview.WashDimmer(frame, wash).Should().BeApproximately(171f / 255f, 0.001f);
    }

    [Fact]
    public void WashDimmer_Raw_NeverCombinesWithFrameDimmer()
    {
        // Even if FixtureFrame.Dimmer somehow carried a nonzero value alongside a raw payload,
        // WashDimmer must still pick exactly one source — never multiply or add them together.
        byte[] raw = [128, 255, 0, 0, 0, 0, 0, 0, 0, 0];
        var wash  = new WashPayload { RawChannels = raw };
        var frame = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0.9f, Payload = wash };

        EmitterPreview.WashDimmer(frame, wash).Should().BeApproximately(128f / 255f, 0.001f);
    }

    [Fact]
    public void WashDimmer_Raw_ZeroMasterDimmer_IsDark()
    {
        byte[] raw = [0, 255, 255, 255, 0, 0, 0, 0, 0, 0];
        var wash  = new WashPayload { RawChannels = raw };
        var frame = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0f, Payload = wash };

        EmitterPreview.WashDimmer(frame, wash).Should().Be(0f);
    }

    // -------------------------------------------------------------------------
    // WashUv
    // -------------------------------------------------------------------------

    [Fact]
    public void WashUv_Semantic_ReadsPayloadUv()
    {
        var wash = new WashPayload { UV = 0.8f };
        EmitterPreview.WashUv(wash).Should().BeApproximately(0.8f, 0.001f);
    }

    [Fact]
    public void WashUv_Raw_ReadsCh7()
    {
        byte[] raw = [255, 0, 0, 0, 0, 0, 204, 0, 0, 0]; // CH7=204 ≈ 80%
        var wash = new WashPayload { RawChannels = raw };
        EmitterPreview.WashUv(wash).Should().BeApproximately(204f / 255f, 0.001f);
    }
}

/// <summary>
/// Regression tests for <see cref="EmitterPreview"/>'s Spot preview — the same class of bug as
/// <see cref="EmitterPreviewWashTests"/>, but with the master dimmer at the opposite end of the
/// channel block: CH5 (last) on the Spot, not CH1 (first) like the Wash.
/// </summary>
public sealed class EmitterPreviewSpotTests
{
    private static readonly Guid FixtureId = Guid.NewGuid();

    // -------------------------------------------------------------------------
    // ToDisplayRgb — semantic path unchanged
    // -------------------------------------------------------------------------

    [Fact]
    public void ToDisplayRgb_Semantic_PureRed_Unchanged()
    {
        var spot = new SpotPayload { R = 1f, G = 0f, B = 0f, Lime = 0f };
        var (r, g, b) = EmitterPreview.ToDisplayRgb(spot);
        r.Should().Be(1f);
        g.Should().Be(0f);
        b.Should().Be(0f);
    }

    [Fact]
    public void ToDisplayRgb_Semantic_LimeWeighted_Unchanged()
    {
        var spot = new SpotPayload { R = 1f, G = 0.5f, B = 0f, Lime = 0.2f };
        var (_, g, _) = EmitterPreview.ToDisplayRgb(spot);
        g.Should().BeApproximately(0.5f + 0.2f * 0.85f, 0.001f);
    }

    // -------------------------------------------------------------------------
    // ToDisplayRgb — raw Channels override
    // -------------------------------------------------------------------------

    [Fact]
    public void ToDisplayRgb_Raw_DecodesFromCh1To4_NotFromUnsetSemanticFields()
    {
        // Matches the Spot's own channel order: CH1-3=RGB, CH4=Lime, CH5=Dimmer (trailing, unlike
        // the Wash). No leading master-dimmer byte to skip over here.
        byte[] raw = [255, 0, 10, 0, 171]; // R=255,G=0,B=10,Lime=0,Dimmer=171
        var spot = new SpotPayload { RawChannels = raw };

        var (r, g, b) = EmitterPreview.ToDisplayRgb(spot);

        r.Should().Be(1f);
        g.Should().Be(0f);
        b.Should().BeApproximately(10f / 255f, 0.001f);
    }

    [Fact]
    public void ToDisplayRgb_Raw_LimeWeightedTheSameAsSemantic()
    {
        byte[] raw = [255, 128, 0, 51, 255]; // G≈0.5, Lime≈0.2
        var semantic   = new SpotPayload { R = 1f, G = 0.5f, Lime = 0.2f };
        var rawPayload = new SpotPayload { RawChannels = raw };

        var (_, sg, _) = EmitterPreview.ToDisplayRgb(semantic);
        var (_, rg, _) = EmitterPreview.ToDisplayRgb(rawPayload);

        rg.Should().BeApproximately(sg, 0.01f);
    }

    // -------------------------------------------------------------------------
    // SpotDimmer
    // -------------------------------------------------------------------------

    [Fact]
    public void SpotDimmer_Semantic_ReadsFrameDimmer()
    {
        var spot  = new SpotPayload { R = 1f };
        var frame = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0.26f, Payload = spot };

        EmitterPreview.SpotDimmer(frame, spot).Should().BeApproximately(0.26f, 0.001f);
    }

    [Fact]
    public void SpotDimmer_Raw_ReadsCh5_NotFrameDimmer()
    {
        // FixtureFrame.Dimmer is always 0 for a raw payload (SpotRenderer) — reading it directly
        // previewed every raw-overridden Spot as 0% bright regardless of CH5.
        byte[] raw = [255, 0, 0, 0, 171]; // CH5=171 ≈ 67%
        var spot  = new SpotPayload { RawChannels = raw };
        var frame = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0f, Payload = spot };

        EmitterPreview.SpotDimmer(frame, spot).Should().BeApproximately(171f / 255f, 0.001f);
    }

    [Fact]
    public void SpotDimmer_Raw_NeverCombinesWithFrameDimmer()
    {
        byte[] raw = [255, 0, 0, 0, 128];
        var spot  = new SpotPayload { RawChannels = raw };
        var frame = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0.9f, Payload = spot };

        EmitterPreview.SpotDimmer(frame, spot).Should().BeApproximately(128f / 255f, 0.001f);
    }

    [Fact]
    public void SpotDimmer_Raw_ZeroMasterDimmer_IsDark()
    {
        byte[] raw = [255, 255, 255, 0, 0];
        var spot  = new SpotPayload { RawChannels = raw };
        var frame = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0f, Payload = spot };

        EmitterPreview.SpotDimmer(frame, spot).Should().Be(0f);
    }
}

/// <summary>
/// Regression tests for <see cref="EmitterPreview"/>'s Spider preview — tilt and master dimmer
/// lead the channel block (CH1-3), unlike Wash/Spot, and each of the 8 lenses must decode
/// independently from its own 4-byte block in <see cref="SpiderPayload.RawChannels"/>.
/// </summary>
public sealed class EmitterPreviewSpiderTests
{
    private static readonly Guid FixtureId = Guid.NewGuid();

    // -------------------------------------------------------------------------
    // ToDisplayRgb(SpiderLensValue) — semantic path unchanged
    // -------------------------------------------------------------------------

    [Fact]
    public void ToDisplayRgb_Semantic_WhiteAddsBackExactly()
    {
        var lens = new SpiderLensValue(0.2f, 0.3f, 0.1f, 0.4f);
        var (r, g, b) = EmitterPreview.ToDisplayRgb(lens);
        r.Should().BeApproximately(0.6f, 0.001f);
        g.Should().BeApproximately(0.7f, 0.001f);
        b.Should().BeApproximately(0.5f, 0.001f);
    }

    // -------------------------------------------------------------------------
    // SpiderLens — raw decode, independence
    // -------------------------------------------------------------------------

    [Fact]
    public void SpiderLens_Semantic_ReturnsSemanticValueUnchanged()
    {
        var semantic = new SpiderLensValue(0.1f, 0.2f, 0.3f, 0.4f);
        var spider   = new SpiderPayload();

        EmitterPreview.SpiderLens(spider, semantic, 0).Should().Be(semantic);
    }

    [Fact]
    public void SpiderLens_Raw_DecodesOwnFourByteBlock_A1()
    {
        byte[] raw = new byte[36];
        raw[4] = 255; raw[5] = 128; raw[6] = 64; raw[7] = 32; // A1 R,G,B,W
        var spider = new SpiderPayload { RawChannels = raw };

        var lens = EmitterPreview.SpiderLens(spider, default, 0); // A1 offset = 0

        lens.R.Should().BeApproximately(1f,        0.01f);
        lens.G.Should().BeApproximately(128f/255f, 0.01f);
        lens.B.Should().BeApproximately(64f/255f,  0.01f);
        lens.White.Should().BeApproximately(32f/255f, 0.01f);
    }

    [Fact]
    public void SpiderLens_Raw_LensesAreIndependent()
    {
        // Setting B1 (offset 16, CH21-24) must not affect A1's decoded value (offset 0, CH5-8).
        byte[] raw = new byte[36];
        raw[20] = 255; // B1.R

        var spider = new SpiderPayload { RawChannels = raw };
        var a1 = EmitterPreview.SpiderLens(spider, default, 0);
        var b1 = EmitterPreview.SpiderLens(spider, default, 16);

        a1.R.Should().Be(0f, "A1 must be unaffected by B1's raw byte");
        b1.R.Should().BeApproximately(1f, 0.01f);
    }

    [Fact]
    public void SpiderLens_Raw_SharesDisplayCalculationWithSemantic()
    {
        // Same R/G/B/White fractions via raw bytes vs semantic struct must produce the same
        // displayed color through the one shared ToDisplayRgb(SpiderLensValue) formula.
        var semantic = new SpiderLensValue(0.2f, 0.3f, 0.1f, 0.4f);

        byte[] raw = new byte[36];
        raw[4] = 51; raw[5] = 76; raw[6] = 25; raw[7] = 102; // ~0.2/0.3/0.1/0.4 * 255
        var spider = new SpiderPayload { RawChannels = raw };

        var (sr, sg, sb) = EmitterPreview.ToDisplayRgb(semantic);
        var (rr, rg, rb) = EmitterPreview.ToDisplayRgb(EmitterPreview.SpiderLens(spider, default, 0));

        rr.Should().BeApproximately(sr, 0.01f);
        rg.Should().BeApproximately(sg, 0.01f);
        rb.Should().BeApproximately(sb, 0.01f);
    }

    // -------------------------------------------------------------------------
    // SpiderDimmer
    // -------------------------------------------------------------------------

    [Fact]
    public void SpiderDimmer_Semantic_ReadsFrameDimmer()
    {
        var spider = new SpiderPayload();
        var frame  = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0.26f, Payload = spider };

        EmitterPreview.SpiderDimmer(frame, spider).Should().BeApproximately(0.26f, 0.001f);
    }

    [Fact]
    public void SpiderDimmer_Raw_ReadsCh3_NotFrameDimmer()
    {
        byte[] raw = new byte[36];
        raw[2] = 171; // CH3 ≈ 67%
        var spider = new SpiderPayload { RawChannels = raw };
        var frame  = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0f, Payload = spider };

        EmitterPreview.SpiderDimmer(frame, spider).Should().BeApproximately(171f / 255f, 0.001f);
    }

    [Fact]
    public void SpiderDimmer_Raw_ZeroMasterDimmer_IsDark()
    {
        byte[] raw = new byte[36];
        raw[4] = 255; // some lens content, but master dimmer (CH3) stays 0
        var spider = new SpiderPayload { RawChannels = raw };
        var frame  = new FixtureFrame { FixtureId = FixtureId, Dimmer = 0f, Payload = spider };

        EmitterPreview.SpiderDimmer(frame, spider).Should().Be(0f);
    }

    // -------------------------------------------------------------------------
    // SpiderTiltA / SpiderTiltB
    // -------------------------------------------------------------------------

    [Fact]
    public void SpiderTilt_Semantic_ReadsSemanticFloats()
    {
        var spider = new SpiderPayload { TiltA = 0.5f, TiltB = -0.75f };
        EmitterPreview.SpiderTiltA(spider).Should().BeApproximately(0.5f,  0.001f);
        EmitterPreview.SpiderTiltB(spider).Should().BeApproximately(-0.75f, 0.001f);
    }

    [Fact]
    public void SpiderTilt_Raw_DecodesCh1Ch2_Center()
    {
        byte[] raw = new byte[36];
        raw[0] = 128; raw[1] = 128; // center
        var spider = new SpiderPayload { RawChannels = raw };

        EmitterPreview.SpiderTiltA(spider).Should().BeApproximately(0f, 0.01f);
        EmitterPreview.SpiderTiltB(spider).Should().BeApproximately(0f, 0.01f);
    }

    [Fact]
    public void SpiderTilt_Raw_DecodesCh1Ch2_Extremes()
    {
        byte[] raw = new byte[36];
        raw[0] = 255; raw[1] = 0;
        var spider = new SpiderPayload { RawChannels = raw };

        EmitterPreview.SpiderTiltA(spider).Should().BeApproximately(1f,  0.01f);
        EmitterPreview.SpiderTiltB(spider).Should().BeApproximately(-1f, 0.01f);
    }
}
