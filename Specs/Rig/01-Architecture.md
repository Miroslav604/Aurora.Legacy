# Aurora.Rig — Architecture

Internal architecture spec. The public contract is in `Specs/05-Rig.md`. Type definitions are in `Specs/Rig/02-Models.md`. This spec tells implementors how the project is structured, what each component owns, and how data flows through a render call.

---

## Project Structure

```
Aurora.Rig/
    IRigService.cs                  ← public interface (see 05-Rig.md)
    RigService.cs                   ← service implementation and render orchestration
    AssemblyInfo.cs                 ← InternalsVisibleTo("Aurora.Rig.Tests")

    Models/                         ← public DTOs (authoritative definitions in 02-Models.md)
        RgbColor.cs
        EmitterColor.cs             ← internal; not in public API
        FixtureFamily.cs
        FixtureChannelRole.cs
        FixtureMountZone.cs
        FixtureSide.cs
        FixtureMountType.cs
        FixturePlacement.cs
        FixtureCapabilities.cs
        FixtureChannelDefinition.cs
        FixtureProfile.cs
        FixtureInstance.cs
        FixtureGroup.cs
        RigDefinition.cs
        FixtureIntent.cs
        SpiderMotionIntent.cs
        AtmosphereIntent.cs         ← Atmosphere
        RigIntent.cs
        FixturePayload.cs
        FixtureFrame.cs
        RigFrame.cs

    ColorMath.cs                    ← internal; RGBLA decomposition (see 03-Coloring.md)

    Renderers/
        IRigRenderer.cs             ← internal interface
        RigRenderContext.cs         ← internal; Now + Rig reference
        WashRenderer.cs             ← internal sealed class
        SpotRenderer.cs             ← internal sealed class
        SpiderRenderer.cs           ← internal sealed class
        LaserRenderer.cs            ← internal sealed class
        AtmosphereRenderer.cs       ← internal sealed class

    Validation/
        IRigValidator.cs            ← public interface
        RigValidator.cs             ← public sealed class
        RigValidationResult.cs      ← public record
        RigValidationError.cs       ← public record

    Profiles/
        FixtureProfileStore.cs      ← public sealed class; implements IFixtureProfileStore

Aurora.Rig.Tests/
    GlobalUsings.cs
    RigServiceTests.cs
    RigValidatorTests.cs
    ColorMathTests.cs
    RendererTests.cs
```

---

## Component Responsibilities

Each component owns exactly one concern.

| Component | Owns | Inputs | Outputs |
|---|---|---|---|
| `RigService` | Render orchestration, warning collection, profile dispatch | `RigIntent`, `RigDefinition`, `IFixtureProfileStore`, `IRigRenderer[]` | `RigFrame`, `LastRenderWarnings` |
| `WashRenderer` | RGBLA decomposition + UV passthrough for Wash fixtures | `FixtureInstance`, `FixtureProfile`, `FixtureIntent`, `RigRenderContext` | `FixtureFrame (WashPayload)` |
| `SpotRenderer` | Selective Lime reinforcement for Spot fixtures — preserves R/B passthrough, redistributes G energy into Lime in the yellow-green zone | same | `FixtureFrame (SpotPayload)` |
| `SpiderRenderer` | Per-lens continuous RGBW conversion (white extraction) + neutral calibration + ergonomic center-lens attenuation for Spider fixtures | same | `FixtureFrame (SpiderPayload)` |
| `LaserRenderer` | Semantic dual-bank translation (LaserIntent → 34 bytes) with raw override path for Laser fixtures | same | `FixtureFrame (LaserPayload)` |
| `AtmosphereRenderer` | Pump/fan passthrough for Atmosphere fixtures — clamp only, no decomposition | same | `FixtureFrame (AtmospherePayload)` |
| `ColorMath` | RGBLA decomposition algorithm | `RgbColor` | `EmitterColor` (internal) |
| `RigValidator` | Authoring-time rig validation | `RigDefinition`, `IFixtureProfileStore` | `RigValidationResult` |
| `FixtureProfileStore` | Static profile catalog | profile ID string | `FixtureProfile` |

---

## Data Flow — Single Render Call

```
IRigService.Render(intent)
    │
    ├─ 1. Build RigRenderContext { Now = intent.ProducedAt, Rig = CurrentRig }
    │
    ├─ 2. For each FixtureInstance in CurrentRig.Fixtures (in order):
    │
    │   ├─ 2a. Look up FixtureIntent by fixture.Id in intent.Fixtures
    │   │       → not found or IsActive = false: emit Dark(fixture.Id), continue
    │   │
    │   ├─ 2b. Look up FixtureProfile via IFixtureProfileStore.TryGetProfile(fixture.ProfileId)
    │   │       → not found: emit Dark, add RigRenderWarning, continue
    │   │
    │   ├─ 2c. Look up IRigRenderer by profile.Family in renderer dictionary
    │   │       → not found: emit Dark, add RigRenderWarning, continue
    │   │
    │   └─ 2d. renderer.Render(fixture, profile, fixtureIntent, context)
    │           → exception: emit Dark, add RigRenderWarning, continue
    │           → success: append FixtureFrame to list
    │
    └─ 3. Return RigFrame
            Sequence     = intent.Sequence
            ProducedAt   = intent.ProducedAt
            FixtureFrames = assembled list (exactly CurrentRig.Fixtures.Count entries)
```

**Key rules:**
- `RigFrame.Sequence` always echoes `RigIntent.Sequence` — Rig does not maintain its own counter.
- `RigFrame.FixtureFrames` always has exactly `CurrentRig.Fixtures.Count` entries, in rig order.
- Rendering never throws. Any per-fixture failure produces a dark frame and a warning; the loop continues.
- `RigRenderContext.Now` is set from `intent.ProducedAt` — renderers never call `DateTimeOffset.UtcNow` internally.
- Atmosphere needs no special case anywhere in this loop. "Emit Dark" at step 2a means a null payload,
  which Aurora.Dmx maps to a closed pump. Reaching it by any of the four routes above — missing intent,
  `IsActive = false`, missing profile, renderer throw — correctly stops haze production. The one thing
  it does not do is stop the fan, because the hardware has no fan-off.

---

## Renderer Internal Interface

```csharp
internal interface IRigRenderer
{
    FixtureFamily Family { get; }

    FixtureFrame Render(
        FixtureInstance  fixture,
        FixtureProfile   profile,
        FixtureIntent    intent,
        RigRenderContext context);
}
```

Renderers are `internal`. They are not exposed to Aurora.Show, Aurora.UI, or any test project directly. Tests exercise them through `RigService.CreateDefault()` and assert on `FixtureFrame`/payload output.

---

## RigRenderContext

```csharp
internal sealed class RigRenderContext
{
    public DateTimeOffset Now { get; init; }
    // Set from RigIntent.ProducedAt. Used by renderers that need temporal reference.
    // Never derived from DateTimeOffset.UtcNow inside a renderer.

    public RigDefinition Rig { get; init; }
    // The full rig, available for cross-fixture context if needed.
}
```

---

## Threading

Aurora.Rig has no threading model of its own. `IRigService.Render` is called synchronously on the show timer thread. It is not thread-safe for concurrent calls.

The session layer in Aurora.UI stores the resulting `RigFrame` via `Volatile.Write` and makes it available to the preview renderer via `Volatile.Read`. This is outside Aurora.Rig's concern.

---

## Invariants

- `RigFrame.FixtureFrames.Count` always equals `CurrentRig.Fixtures.Count`
- `RigFrame.FixtureFrames[i].FixtureId` always equals `CurrentRig.Fixtures[i].Id`
- `FixtureFrame.Dimmer == 0` whenever `FixtureFrame.Payload == null`
- `RigFrame.Sequence` always equals `RigIntent.Sequence`
- `RigFrame.ProducedAt` always equals `RigIntent.ProducedAt`
- `LaserPayload.Channels.Count` is always 34 (validated before construction)
- `LaserPayload` is never constructed directly by Aurora.Show — `LaserRenderer` owns the `LaserIntent` → bytes translation
- `SpiderPayload` always has exactly 8 lens values (A1–A4, B1–B4)
- `WashPayload` UV comes from `FixtureIntent.UV`, never from RGBLA decomposition
- `AtmospherePayload` holds semantic fractions, never DMX bytes — the deadband mapping is Aurora.Dmx's
- `FixtureFrame.Dimmer` and `.Strobe` are always `0f` for Atmosphere fixtures, active or not
- All float payload channels are clamped to [0, 1] before being placed in a payload
- Renderers never mutate `FixtureIntent`, `FixtureInstance`, or `RigDefinition`
