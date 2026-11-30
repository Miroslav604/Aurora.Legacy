# Aurora.Rig — Test Project

Role, structure, and philosophy of `Aurora.Rig.Tests`. This file owns the project structure, testing philosophy, and named test cases. Named test cases are acceptance criteria for the implementation — a green test suite means the spec is satisfied.

---

## Purpose

`Aurora.Rig.Tests` verifies the correctness, invariants, and regression protection of the Aurora.Rig rendering pipeline. It is the primary quality gate before Aurora.Dmx or Aurora.UI can rely on `RigFrame` output.

---

## Test Project Role

`Aurora.Rig.Tests` is a **deterministic automated test suite**, not a live tuning or visualization environment.

The test suite verifies:

- **Model invariants** — `RigFrame` count/order/dark-frame invariant; payload channel clamping
- **RigService orchestration** — correct dispatch, dark-frame production, sequence passthrough, warning collection
- **Per-family rendering** — each renderer produces correct payloads for known inputs
- **Color decomposition** — RGBLA routing produces expected channel values for saturated and desaturated hues
- **Validation** — `RigValidator` correctly accepts a valid rig and rejects each class of invalid rig
- **Profile store** — `FixtureProfileStore` resolves all known profiles; throws on unknown ID

---

## Project Structure

```
Aurora.Rig.Tests/
    GlobalUsings.cs              ← global using Xunit; FluentAssertions; Aurora.Rig;

    RigServiceTests.cs           ← RigService orchestration tests
    RigValidatorTests.cs         ← IRigValidator acceptance and rejection tests
    ColorMathTests.cs            ← RgbColor tests; RGBLA decomposition via WashPayload
    RendererTests.cs             ← Per-family renderer output tests via RigService
```

`InternalsVisibleTo("Aurora.Rig.Tests")` is declared in `Aurora.Rig/AssemblyInfo.cs` to allow tests to verify `internal` behaviour where necessary. Renderers are `internal` and are tested through `RigService.CreateDefault()` — not directly instantiated in tests.

---

## Test Principles

**Renderers are internal — test through RigService.**
Renderer classes are `internal`. Tests exercise them by calling `RigService.CreateDefault()` and asserting on the `FixtureFrame`/payload output. This tests the full dispatch path including profile lookup and family routing.

**ColorMath is internal — test through WashPayload.**
`ColorMath.DecomposeToRgbla` returns an `internal EmitterColor`. Tests verify RGBLA decomposition behavior by asserting on `WashPayload` fields returned from `RigService.Render`.

**Inputs are deterministic.**
Tests use `RigService.CreateDefault()` and hardcoded `FixtureIntent` values. No random inputs. No `Thread.Sleep`. All temporal references use `DateTimeOffset.UtcNow` in test setup (not inside the system under test).

**Float assertions use tolerances.**
RGBLA decomposition involves floating-point arithmetic. Use `BeApproximately(expected, 0.001f)` for non-zero channel assertions. Use exact equality only for channels expected to be exactly 0 or 1.

**Dark frame = null payload.**
Tests assert `Payload == null` for inactive fixtures, missing intents, null laser channels, and wrong-count laser channels. Inline `Dimmer == 0` whenever `Payload == null`.

**Prefer narrow, single-claim tests.**
Each `[Fact]` tests one claim. Multi-assertion integration tests are acceptable when setup cost is high.

---

## RigService Tests

### RigServiceTests.cs

```csharp
[Fact] Render_ProducesOneFramePerFixture()
// RigFrame.FixtureFrames.Count equals CurrentRig.Fixtures.Count

[Fact] Render_FixtureFrameOrder_MatchesRigOrder()
// FixtureFrames[i].FixtureId == CurrentRig.Fixtures[i].Id for all i

[Fact] Render_EmptyIntent_AllFixturesDark()
// All frames: Payload == null, Dimmer == 0

[Fact] Render_InactiveIntent_FixtureDark()
// IsActive = false → Payload == null

[Fact] Render_DarkFrameInvariant_DimmerZeroWhenPayloadNull()
// For all frames where Payload == null: Dimmer == 0

[Fact] Render_Sequence_EchosIntentSequence()
// RigFrame.Sequence == RigIntent.Sequence (not an internal counter)

[Fact] Render_NoWarnings_WhenAllProfilesKnown()
// Clean render of full default rig: LastRenderWarnings is empty

[Fact] Render_WashFixture_HasWashPayload()
// Active WL → FixtureFrame.Payload is WashPayload

[Fact] Render_SpiderFixture_HasSpiderPayload()
// Active Spider L → FixtureFrame.Payload is SpiderPayload

[Fact] Render_LaserWithSemanticIntent_HasLaserPayload()
// Laser F with LaserIntent (BankA enabled) → FixtureFrame.Payload is LaserPayload

[Fact] Render_LaserWithNullIntent_Dark()
// Laser F with intent.Laser == null → Payload == null, Dimmer == 0

[Fact] Render_LaserActive_DimmerIsZero()
// Laser F with active LaserIntent → Dimmer == 0f (laser has no dimmer channel)

[Fact] Render_ProducedAt_EchosIntentProducedAt()
// RigFrame.ProducedAt == RigIntent.ProducedAt
```

---

## RgbColor and ColorMath Tests

### ColorMathTests.cs

**RgbColor:**

```csharp
[Fact] FromBytes_FullWhite_ReturnsOne()
// FromBytes(255,255,255) → R=1, G=1, B=1

[Fact] FromBytes_MidGray_ReturnsApprox()
// FromBytes(128,128,128) → each channel ≈ 0.502

[Fact] FromBytes_Zero_ReturnsBlack()
// FromBytes(0,0,0) → R=0, G=0, B=0

[Fact] Lerp_HalfWay_ReturnsMiddle()
// Lerp(Black, White, 0.5) → R=G=B=0.5

[Fact] Scale_Half_HalvesChannels()
// RgbColor(1,0.8,0.6).Scale(0.5) → R=0.5, G=0.4, B=0.3

[Fact] Clamp_OverRange_ClampsToOne()
// RgbColor(2,-0.5,1.5).Clamp() → R=1, G=0, B=1
```

**RGBLA decomposition (via WashPayload):**

```csharp
[Fact] PureRed_NoLimeNoAmber()
// RgbColor(1,0,0) → Lime=0, Amber=0 (W=0; no warm component to route)

[Fact] WarmRed_HasAmber()
// RgbColor(1,0.3,0.1) → Amber > 0 (yellow content min(R,G)=0.3 → half is extracted, warm share to Amber)

[Fact] PureGreen_NoLimeNoAmber()
// RgbColor(0,1,0) → no yellow content (R = 0) → Lime = 0, Amber = 0, G = 1

[Theory] PureRed_PassesThroughAtTheRequestedDrive()
// RgbColor(l,0,0), l ∈ {0.1, 0.5, 0.85, 1} → R = l exactly (no per-emitter gain)

[Fact] RedAt85Percent_IsNotLiftedToTheCeiling()
// RgbColor(0.85,0,0) → R < the R of RgbColor(1,0,0)

[Fact] PureBlue_NoLimeNoAmber()
// RgbColor(0,0,1) → Lime=0, Amber=0

[Fact] Yellow_HasBothLimeAndAmber()
// RgbColor(1,1,0) → Lime > 0, Amber > 0

[Fact] Chartreuse_LimeOnly()
// RgbColor(0.5,1,0) → Lime > 0, Amber = 0

[Fact] UvAlwaysZeroFromDecompose()
// WashPayload.UV = 0 when FixtureIntent.UV = 0 (decompose never sets UV)

[Fact] UvPassthrough_FromIntent()
// FixtureIntent.UV = 0.7 → WashPayload.UV = 0.7 (exact passthrough)

[Fact] Black_ReturnsAllZero()
// RgbColor.Black → all WashPayload channels = 0

[Fact] AllChannelsClamped()
// Over-bright RgbColor(2,2,2) → all channels ≤ 1
```

---

## Renderer Tests

### RendererTests.cs

**Wash:**

```csharp
[Fact] WashRenderer_ActiveWithColor_ProducesNonNullPayload()
[Fact] WashRenderer_InactiveIntent_ProducesDark()
[Fact] WashRenderer_DimmerClamped()
// intent.Dimmer = 2f → FixtureFrame.Dimmer = 1f

[Fact] WashRenderer_StrobeClamped()
// intent.Strobe = −0.5f → FixtureFrame.Strobe = 0f

[Fact] WashRenderer_UV_PassedThrough()
// intent.UV = 0.5f → WashPayload.UV = 0.5f

[Fact] WashRenderer_UV_NotFromDecompose()
// intent.UV = 0 → WashPayload.UV = 0 regardless of color
```

**Spot:**

```csharp
[Fact] SpotRenderer_InactiveIntent_ProducesDark()

[Fact] SpotRenderer_ActiveWithColor_ProducesSpotPayload()

[Fact] SpotRenderer_Black_AllChannelsZero()
// RgbColor.Black → R=G=B=Lime=0

[Fact] SpotRenderer_DimmerClamped()
// intent.Dimmer = 2f → FixtureFrame.Dimmer = 1f

// — Lime participation tests —

[Fact] SpotRenderer_Red_NoLime()
// RgbColor(1,0,0) → Lime = 0; R = 1, B = 0

[Fact] SpotRenderer_Blue_NoLime()
// RgbColor(0,0,1) → Lime = 0; B = 1, R = 0

[Fact] SpotRenderer_Magenta_NoLime()
// RgbColor(1,0,1) → Lime = 0; R = 1, B = 1

[Fact] SpotRenderer_Cyan_NoLime()
// RgbColor(0,1,1) → Lime = 0; G > 0, B > 0

[Fact] SpotRenderer_Yellow_HasLime()
// RgbColor(1,1,0) → Lime = 0.25 (min(R,G)=1, half extracted, even warm/cool split)

[Fact] SpotRenderer_YellowGreen_HasLime()
// RgbColor(0.5,1,0) → Lime > 0, green-leaning so a larger cool share

[Fact] SpotRenderer_Green_NoLime()
// RgbColor(0,1,0) → no yellow content → Lime = 0

[Fact] SpotRenderer_White_HasLime()
// RgbColor(1,1,1) → Lime = 0.25 (white has the most yellow content), G = 0.75

// — Saturation / passthrough preservation tests —

[Fact] SpotRenderer_Red_RChannelUnchanged()
// RgbColor(0.8,0,0) → R = 0.8 (exact passthrough)

[Fact] SpotRenderer_Blue_BChannelUnchanged()
// RgbColor(0,0,0.7) → B = 0.7 (exact passthrough)

[Fact] SpotRenderer_Yellow_RChannelUnchanged()
// RgbColor(1,1,0) → R = 1 (Lime reinforcement never reduces R)

[Fact] SpotRenderer_Yellow_GChannelReducedModestly()
// RgbColor(1,1,0) → G = 0.75 (G gives up exactly what Lime takes)

[Fact] SpotRenderer_LimePeakNotDominant()
// At yellow peak: Lime ≤ G_output (Lime reinforces, never dominates)
```

**Spider:**

```csharp
// — Core pipeline —

[Fact] SpiderRenderer_ActiveWithColor_ProducesSpiderPayload()
[Fact] SpiderRenderer_InactiveIntent_ProducesDark()

[Fact] SpiderRenderer_NullMotion_TiltZero()
// SpiderMotion = null → TiltA = 0, TiltB = 0

[Fact] SpiderRenderer_MotionSet_TiltClamped()
// TiltA = 2f → SpiderPayload.TiltA = 1f

[Fact] SpiderRenderer_AllLensesPresent()
// SpiderPayload.Lenses always has 8 entries (A1–A4, B1–B4)

[Fact] SpiderRenderer_LensChannelsClamped()
// Over-driven input → all channels ≤ 1 after full pipeline

// — RGB → RGBW conversion: W = min(R,G,B); R',G',B' = R,G,B − W (emitters mix; no discrete mode) —

[Fact] SpiderRenderer_White_IsTheWhiteEmitterAlone()
// RgbColor(1,1,1) → W = 1, R' = G' = B' = 0

[Theory] SpiderRenderer_PurePrimaries_NaturallyDriveASingleEmitter()
// (1,0,0) → R only; (0,1,0) → G only; (0,0,1) → B only; W = 0

[Theory] SpiderRenderer_MixedColours_DriveSeveralEmittersTogether()
// Yellow (1,1,0) → R+G; Cyan (0,1,1) → G+B; Magenta (1,0,1) → R+B; Orange (1,0.5,0) → R=1, G=0.5; W = 0

[Fact] SpiderRenderer_PaleColour_SplitsIntoWhitePlusRemainder()
// RgbColor(1,0.7,0.7) → W = 0.7, R' = 0.3, G' = B' = 0

[Theory] SpiderRenderer_Conversion_IsExactlyReversible_NothingAddedOrLost()
// R'+W = R, G'+W = G, B'+W = B on an outer lens

[Theory] SpiderRenderer_DimmedColour_KeepsItsEmitterRatios()
// Colour.Scale(0.2) → every emitter × 0.2

[Fact] SpiderRenderer_Calibration_IsNeutral_OuterLensIsTheConversionUnchanged()
[Fact] SpiderRenderer_ChromaticColour_NeverRoutesToWhite()
// HSV(200°, s, 1) → W = 1 − s for the catalogue saturations
[Fact] SpiderRenderer_SaturatedCyan_WIsZero()
[Fact] SpiderRenderer_SaturatedMagenta_WIsZero()
[Fact] SpiderRenderer_Mixed_ColourIsConvertedPerLens()
// per-lens SegmentColors: yellow, cyan, white on A1–A3 convert independently

// — Ergonomic attenuation —

[Fact] SpiderRenderer_CenterLenses_DimmerThanOuter()
// Same color on all lenses → A2.R < A1.R and A3.R < A4.R

[Fact] SpiderRenderer_CenterAttenuation_Factor()
// A2 output ≈ A1 output × 0.7 (within tolerance)

[Fact] SpiderRenderer_OuterLenses_NotAttenuated()
// A1 and A4 attenuation factor = 1.0 — not reduced

// — SegmentColors —

[Fact] SpiderRenderer_SegmentColors_OverrideColor()
// SegmentColors[0] = Red, intent.Color = Blue → A1 lens is Red only (W=0)

[Fact] SpiderRenderer_SegmentColors_PadToEight()
// SegmentColors with 3 entries → lenses 4–8 render as Black

[Fact] SpiderRenderer_SegmentColors_TruncateToEight()
// SegmentColors with 12 entries → only first 8 used

// — Processing order —

[Fact] SpiderRenderer_Attenuation_AppliedAfterCalibration()
// Center lens output reflects calibration × attenuation, not calibration alone
```

**Laser:**

```csharp
[Fact] LaserRenderer_NullIntent_ProducesDark()
// intent.Laser == null → Payload == null, Dimmer == 0

[Fact] LaserRenderer_InactiveIntent_ProducesDark()
// IsActive = false → Payload == null, Dimmer == 0

[Fact] LaserRenderer_SemanticIntent_ProducesLaserPayload()
// Valid LaserIntent with BankA.Enabled = true → Payload is LaserPayload with Count == 34

[Fact] LaserRenderer_SemanticIntent_DimmerIsZero()
// Active semantic laser → FixtureFrame.Dimmer = 0f (laser has no dimmer channel)

[Fact] LaserRenderer_BothBanksDisabled_AllChannelsZero()
// BankA.Enabled = false, BankB.Enabled = false → all 34 bytes are 0

[Fact] LaserRenderer_BankA_ChannelsMappedToOffset0()
// BankA.Transform.Rotation = 128 → payload.Channels[5] == 128

[Fact] LaserRenderer_BankB_ChannelsMappedToOffset17()
// BankB.Transform.Rotation = 200 → payload.Channels[22] == 200

[Fact] LaserRenderer_BankDisabled_WritesZerosForThatBank()
// BankA enabled, BankB disabled → bytes 0–16 contain data, bytes 17–33 are all 0

[Fact] LaserRenderer_RawOverride_ValidCount_VerbatimPassthrough()
// RawChannels with exactly 34 bytes → LaserPayload.Channels matches input verbatim

[Fact] LaserRenderer_RawOverride_WrongCount_ProducesDark()
// RawChannels with Count != 34 → Payload == null

[Fact] LaserRenderer_RawOverride_IgnoresSemanticFields()
// When RawChannels is valid, BankA/BankB fields are not reflected in output

// — Enable byte semantics (CH1 controls master gate AND Bank A; CH1=255 disables Bank A only) —

[Fact] LaserRenderer_EnableBytes_BothOn_Ch1Is128_Ch18Is128()
// BankA.Enabled = true, BankB.Enabled = true → Channels[0] == 128, Channels[17] == 128

[Fact] LaserRenderer_EnableBytes_BankAOnly_Ch1Is128_Ch18IsZero()
// BankA.Enabled = true, BankB.Enabled = false → Channels[0] == 128, Channels[17] == 0

[Fact] LaserRenderer_EnableBytes_BankBOnly_Ch1Is255_Ch18Is128()
// BankA.Enabled = false, BankB.Enabled = true → Channels[0] == 255, Channels[17] == 128
// CH1=255 is the special value that disables Bank A while permitting Bank B

[Fact] LaserRenderer_EnableBytes_BothOff_Ch1IsZero_Ch18IsZero()
// BankA.Enabled = false, BankB.Enabled = false → Channels[0] == 0, Channels[17] == 0
```

### AtmosphereRenderer

The renderer is trivial, so most of these tests are about the contract around it rather than the
arithmetic. All seven are implemented in `RendererTests.cs`.

```csharp
[Fact] AtmosphereRenderer_ActiveIntent_ProducesAtmospherePayload()
// AtmosphereIntent { Pump = 0.08f, Fan = 0.6f } → Payload is AtmospherePayload with those values

[Fact] AtmosphereRenderer_Inactive_ProducesDark()
// IsActive = false → Payload == null (pump closed)

[Fact] AtmosphereRenderer_NullAtmosphereIntent_ProducesDark()
// IsActive = true but intent.Atmosphere == null → Payload == null

[Fact] AtmosphereRenderer_DimmerAndStrobeAreZero()
// Active → FixtureFrame.Dimmer == 0f and Strobe == 0f (no such channels exist)

[Fact] AtmosphereRenderer_IgnoresColorAndDimmer()
// Color = Red, Dimmer = 1f, Atmosphere = { Pump = 0f, Fan = 0.3f } → Pump stays 0f
// Guards the specific mistake of routing FixtureIntent.Dimmer to the pump

[Fact] AtmosphereRenderer_ClampsOutOfRangeValues()
// Pump = 1.4f, Fan = -0.2f → payload Pump == 1f, Fan == 0f

[Fact] AtmosphereRenderer_IsStateless_RepeatedRenderIsIdentical()
// Rendering the same intent twice, and rendering a high value immediately after a low one,
// both produce exactly the commanded payload — no ramp, no slew, no memory of the prior tick.
// This is the test that fails if rate limiting is ever reintroduced in the Rig layer.
```

---

## Validator Tests

### RigValidatorTests.cs

```csharp
[Fact] DefaultRig_IsValid()
// RigDefinition.CreateDefaultRig() passes validation with no errors

[Fact] DuplicateId_ProducesError()
// Two fixtures with same Guid → IsValid = false, error contains "Duplicate"

[Fact] UnknownProfile_ProducesError()
// Fixture with unknown ProfileId → IsValid = false, error contains "unknown ProfileId"

[Fact] WrongUniverse_ProducesError()
// Fixture with Universe = 2 → IsValid = false, error contains "Universe"

[Fact] OverlappingAddresses_ProducesError()
// Two fixtures whose channel ranges overlap → IsValid = false, error contains "overlapping"

[Fact] EmptyRig_ProducesError()
// RigDefinition with no fixtures → IsValid = false, error contains "no fixtures"
```

`DefaultRig_IsValid()` is the test that covers `Haze` at 510–511 once it is added to
`CreateDefaultRig()` — it asserts non-overlap and in-range addressing for the whole rig at once, so the
top-of-universe address needs no test of its own.

---

## Acceptance Criteria

- `dotnet test Aurora.Rig.Tests` passes with 0 failures
- All invariant tests pass (one FixtureFrame per fixture, ordering, dark-frame invariant)
- All named test cases above pass
- `dotnet build Aurora.Rig.Tests` produces 0 errors, 0 warnings
- No test uses `Thread.Sleep`
- No test directly instantiates an `internal` renderer class (all renderer tests go through `RigService`)
- No test uses reflection to access `EmitterColor` or other internal types

---

## Non-Goals

`Aurora.Rig.Tests` is not:

- A live preview tool — use Aurora.UI for visual fixture feedback
- A DMX output validator — Aurora.Dmx.Tests owns byte mapping correctness
- A color quality judge — "the lights look good" is not a test assertion
- A test for FluentAssertions, xUnit, or .NET internals
