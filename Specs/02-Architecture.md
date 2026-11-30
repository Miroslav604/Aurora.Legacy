# Aurora — Architecture

## Architectural Philosophy

Aurora is a focused, layered, real-time lighting system for a fixed personal DJ rig.

The architecture prioritizes:
- clear ownership,
- simple runtime orchestration,
- semantic separation,
- deterministic data flow,
- graceful degradation,
- and implementation honesty.

Aurora favors explicit systems for known hardware over generalized extensibility.

The architecture is optimized for:
- one operator,
- one fixed rig,
- one coherent creative workflow,
- and one runtime pipeline.

---

## Layer Model

Aurora is organized into five primary domains:

```text
Aurora.UI / App Host
    coordinates runtime and operator interaction

Aurora.Audio
    produces AudioSnapshot

Aurora.Show
    produces RigIntent

Aurora.Rig
    produces RigFrame

Aurora.Dmx
    produces DmxUniverse and hardware output
```

Each domain owns a distinct responsibility.

---

## Aurora.UI / App Host

Aurora.UI owns:
- application lifecycle,
- runtime orchestration,
- operator interaction,
- preview rendering,
- and diagnostics presentation.

The App Host is responsible for:
- starting the audio thread,
- starting the DMX sender thread,
- reading the latest `AudioSnapshot`,
- assembling `ShowContext` each tick,
- calling `IShowService.Tick(context)` on the UI thread,
- calling `IRigService.Render(intent)` on the UI thread,
- publishing the latest `RigFrame`,
- and updating preview and diagnostics.

The App Host coordinates the runtime pipeline.

It does not:
- generate looks,
- analyze audio,
- render fixture payloads,
- or perform DMX transport.

---

## Aurora.Audio

Aurora.Audio owns audio capture and analysis.

Aurora.Audio produces immutable `AudioSnapshot` records containing:
- level analysis,
- energy analysis,
- beat information,
- rhythm information,
- percussion analysis,
- and confidence signals.

Audio runs independently from the UI thread.

Aurora.Audio does not:
- control fixtures,
- generate looks,
- know Party Phases or Vibes,
- or write DMX.

---

## Aurora.Show

Aurora.Show owns runtime lighting behavior.

Aurora.Show:
- owns the Phase and Vibe catalog,
- owns engine profile libraries,
- resolves profiles internally from the active Phase and Vibe,
- generates looks,
- manages transitions,
- evolves motion,
- applies live effects,
- and produces `RigIntent`.

Aurora.Show owns:
- Phase and Vibe definitions,
- engine profiles,
- current look,
- next look,
- transition progression,
- active effects,
- runtime motion progression,
- and the operator's atmosphere profile selection.

The atmosphere selection is the one item on that list Aurora.Show *holds* without *deciding*. No Vibe and
no Party Phase authors a haze level and there is no atmosphere engine — `EffectsEngine` carries the
operator's selection and re-emits it every tick, the same way it re-emits `UvProfile` to hold a look. See
`Specs/03-Show.md`, "Atmosphere".

Aurora.Show does not:
- render fixture payloads,
- know DMX channels,
- write hardware bytes,
- or consume `RigFrame`.

Aurora.Show is synchronous logic executed on the UI thread.

---

## Aurora.Rig

Aurora.Rig owns:
- the physical rig model,
- fixture definitions,
- fixture capabilities,
- fixture placement,
- fixture grouping,
- and fixture-family rendering semantics.

Aurora.Rig consumes `RigIntent` and produces `RigFrame`.

Rig understands:
- fixture families,
- normalized fixture payloads,
- and fixture rendering rules.

Rig does not:
- analyze audio,
- generate looks,
- schedule transitions,
- or write DMX bytes.

---

## Aurora.Dmx

Aurora.Dmx owns DMX byte translation and hardware transmission.

Aurora.Dmx consumes the latest published `RigFrame` and converts it into a `DmxUniverse`.

Aurora.Dmx owns:
- fixture DMX mapping,
- DMX universe rendering,
- ENTTEC USB Pro transport,
- reconnect behavior,
- continuous DMX transmission,
- and hardware-level safety behavior.

Aurora.Dmx runs independently from the UI thread.

Aurora.Dmx does not:
- generate looks,
- interpret audio,
- know Party Phases or Vibes,
- or perform creative logic.

---

## Runtime Flow

Aurora’s runtime flow is:

```text
Audio threads    ~86-94 hops/s (512-sample hop; depends on the device sample rate)
    captures and analyses audio
    publishes latest AudioSnapshot

UI thread    ~30 Hz
    reads latest AudioSnapshot
    assembles ShowContext { Now, Audio }
    calls IShowService.Tick(context)
    receives RigIntent
    calls IRigService.Render(intent)
    receives RigFrame
    publishes latest RigFrame
    updates preview and diagnostics

DMX sender thread    ~44 Hz
    reads latest published RigFrame
    maps RigFrame to DmxUniverse
    sends DmxUniverse to ENTTEC when available
```

The canonical runtime data flow is:

```text
AudioSnapshot
    → ShowContext
    → RigIntent
    → RigFrame
    → DmxUniverse
```

---

## ShowContext

`ShowContext` is the per-tick input bundle assembled by the App Host and passed to Aurora.Show each tick.

```
ShowContext
    Now      DateTimeOffset    current tick time
    Audio    AudioSnapshot?    null if unavailable or stale
```

`Audio` is null when no snapshot has been received yet or the latest snapshot is older than the staleness threshold. Aurora.Show degrades gracefully to timer-driven behavior when `Audio` is null.

Operator actions — phase changes, vibe changes, effect triggers — are delivered to Aurora.Show via separate `IShowService` calls, not through `ShowContext`.

---

## IShowService

`IShowService` is the public surface of Aurora.Show. Aurora.UI interacts with Show exclusively through this interface.

```
IShowService
    Tick(ShowContext context) → RigIntent
    SetPhase(PartyPhase phase)
    SetVibe(string vibeId)
    TriggerEffect(LiveEffectRequest request)
    ForceNextLook()
    GetVibesForPhase(PartyPhase phase) → IReadOnlyList<VibeDefinition>
    Status → ShowStatus
```

Aurora.UI never references ShowDirector directly. It is an internal implementation detail of Aurora.Show.

---

## IRigService

`IRigService` is the public surface of Aurora.Rig. Aurora.UI interacts with Rig exclusively through this interface.

```
IRigService
    Render(RigIntent intent) → RigFrame
    RigDefinition → the physical rig model
    LastRenderWarnings → warnings from the most recent Render call
```

Aurora.Rig is stateless — the same `RigIntent` always produces the same `RigFrame`. Aurora.UI calls `IRigService.Render` synchronously on the UI thread immediately after receiving `RigIntent` from `IShowService.Tick`. Aurora.Show never calls `IRigService` directly.

`RigValidator` and `IFixtureProfileStore` are public Aurora.Rig types available for startup validation and tooling. They are not part of `IRigService` — validation and profile lookup are startup/authoring concerns, not runtime rendering concerns.

---

## RigIntent and RigFrame

`RigIntent` is the semantic output of Aurora.Show.

It describes what the rig should express:
- fixture activity,
- semantic color,
- semantic intensity,
- semantic strobe,
- semantic motion,
- UV behavior,
- and semantic laser intent (dual-bank content + transform + color + drawing).

`RigFrame` is the rendered fixture-domain output of Aurora.Rig.

It describes what each physical fixture should output in normalized fixture-specific terms.

Aurora.Show produces `RigIntent`.

Aurora.Rig consumes `RigIntent` and produces `RigFrame`.

Aurora.Dmx consumes `RigFrame`.

Aurora.Show never consumes `RigFrame`.

---

## Preview Architecture

Preview is based on `RigFrame`.

The App Host uses `RigFrame` to update:
- stage preview,
- fixture visualization,
- diagnostics,
- and manual inspection views.

Preview does not require physical DMX hardware.

The preview path is semantic:

```text
RigIntent
    → RigFrame
    → Stage Preview
```

Raw DMX bytes are not the authoritative preview source.

---

## Published Frame Model

The App Host publishes the latest `RigFrame` after each successful show update.

Aurora.Dmx reads the latest published frame at its own sender rate.

This allows:
- Aurora.Show and Aurora.Rig to run at the UI thread rate (~30 Hz),
- Aurora.Dmx to run at the DMX sender rate (~44 Hz),
- and DMX to resend the same frame when no new `RigFrame` has been produced.

This is intentional.

DMX output must remain continuous even when show state does not change.

---

## Failure Philosophy

Aurora is designed to degrade gracefully.

Expected degraded conditions include:
- missing audio,
- weak beat confidence,
- disconnected DMX hardware,
- unavailable fixtures,
- and preview-only operation without hardware.

The architecture prioritizes:
- continuity,
- observability,
- and graceful fallback behavior

over:
- strict synchronization,
- transport perfection,
- or hard failure.

Failures should remain:
- isolated,
- observable,
- and recoverable where possible.

---

## Shutdown Behavior

Aurora.Dmx sends an all-zero DMX universe before transport shutdown when hardware is connected.

This prevents fixtures from remaining in DMX last-frame hold.

Shutdown safety belongs to Aurora.Dmx, not Aurora.Show or Aurora.Rig.

---

## Non-Goals

For the full non-goals list see `00-Stable-Truths`. The architecture optimizes for one operator, one fixed rig, and one runtime pipeline.