# Aurora — Stable Truths

## Purpose

Aurora is a personal semi-autonomous DJ lighting system for a fixed home-party rig.

Aurora is designed to reduce operator distraction during live DJ performance. The operator defines the energy envelope of the party through high-level controls such as Party Phase, Vibe, and live effect triggers. Aurora handles the continuous lighting behavior inside that envelope.

Aurora is not a professional lighting console. It is not a timeline sequencer. It is not a general-purpose DMX platform. It is a focused system optimized for one operator, one rig, one venue style, and one creative workflow.

---

## Product Model

Aurora is built around a two-level control model: Party Phase defines the broad progression stage of the session; Vibe defines the active lighting language for the current musical block.

Aurora is reactive, not pre-authored. The operator remains the creative director.

For the full product model see `01-Product-Model`.

---

## Architectural Boundaries

Aurora is intentionally divided into distinct domains.

### Audio

Observes audio and produces analysis snapshots.

Audio does not:
- control lights
- understand fixtures
- schedule looks
- know about DMX

### Show

Owns creative orchestration.

Show decides:
- what the rig should express
- when looks change
- how looks, motion, transitions, and effects evolve over time

Show produces semantic intent only.

Show does not:
- know DMX channels
- write hardware bytes
- understand transport protocols

### Rig

Owns the physical rig model, fixture definitions, fixture placement, fixture grouping, and fixture rendering semantics.

Rig:
- defines the physical rig structure
- defines fixture types and capabilities
- defines fixture placement and grouping
- understands fixture-specific rendering semantics
- converts semantic intent into normalized fixture output

Rig does not:
- analyze audio
- schedule transitions
- know transport details
- own timing progression

### DMX

Owns byte translation and hardware transmission.

DMX:
- converts normalized fixture output into DMX bytes
- applies hardware safety constraints
- sends frames to hardware

DMX does not:
- make artistic decisions
- choose colors
- understand phases or vibes
- perform show logic

### UI / App Host

Owns runtime orchestration and operator interaction.

UI / App Host:
- coordinates runtime flow
- owns preview rendering
- manages operator interaction
- assembles `ShowContext` and calls `IShowService.Tick` each tick
- publishes `RigFrame` for Aurora.Dmx

UI / App Host is not the source of show logic.

---

## Runtime Model

Aurora is a continuously running reactive system.

The canonical runtime flow is:

```text
AudioSnapshot
    → ShowContext
    → RigIntent
    → RigFrame
    → DmxUniverse
```

All major cross-layer outputs are immutable snapshots or immutable records.

The system is intentionally pull-oriented:
- Audio publishes snapshots
- Show consumes runtime input via ShowContext on the UI thread
- DMX consumes the latest published frame

No independent runtime domain blocks another domain synchronously.

---

## Rig Truths

Aurora targets a known fixed rig.

The rig is not dynamically discovered.

Fixture families are known ahead of time.
Fixture profiles are authored intentionally.

The current rig model is based around:
- Wash fixtures
- Spot fixtures
- Spider fixtures
- Laser fixtures
- Atmosphere fixtures — a fazer; emits no light

Atmosphere is the one family that produces no light. It is in the rig on the same terms as the others —
patched, rendered, previewed, in the roster — because what shapes the room is a rig-level concern
regardless of whether it emits photons. See `Specs/05-Rig.md`.

Fixture identity is stable and Guid-based.

Rig output is semantic and normalized:
- semantic color
- semantic intensity
- semantic motion
- semantic effects
- semantic density and dispersal (Atmosphere)
- normalized fixture payloads

Rig never produces DMX bytes.

---

## DMX Truths

Aurora targets one DMX universe.

Aurora currently targets:
- ENTTEC USB Pro
- FTDI D2XX transport
- ~44 Hz continuous transmission

DMX output is continuous even when show state does not change.

As part of Aurora shutdown, the DMX layer sends an all-zero universe frame before transport shutdown so physical fixtures return to an off state instead of remaining in DMX last-frame hold.

Hardware safety belongs in the DMX layer:
- forced-zero macro channels
- unsafe hardware range restrictions
- fixture-specific electrical/workaround behavior

The DMX layer is allowed to contain hardware compensation logic when required for physical correctness.

---

## Show Truths

Aurora.Show is the heart of the product. Its job is orchestrating evolving lighting behavior over time.

Show behavior is profile-driven. Profiles constrain color language, stage activation, motion language, transition timing, and effect behavior. Constraints are authored into profiles at design time — there is no separate runtime constraint layer.

TransitionEngine owns when looks change. MotionEngine continuously evolves motion around and between those target states — during both steady-state looks and active transitions.

Music influences transition timing and modulation, not direct fixture control. Quiet and silence suppress transitions before any other signal is evaluated.

Only one Vibe may be active at a time.

For the full Show model see `03-Show`.

---

## Audio Truths

Audio analysis is an input signal, not a source of truth.

Audio produces snapshots describing musical state and trigger opportunities.

Aurora.Show uses those snapshots to decide when the show should evolve.

Depending on the active Transition Profile, look changes are triggered by elapsed time or audio-derived events. The signal evaluation order is:

```text
Quiet / Silent      → suppress transitions, fade toward dark
Stable rhythm       → beat and BPM signals drive timing
Weak rhythm         → energy signals (transients, bass hits) drive timing
Weak energy         → timer drives timing
```

Timer is the last resort, not the first fallback.

Audio does not directly control fixtures. Beat synchronization improves the experience but is not required for operation.

---

## Preview Truths

Preview is a first-class architectural requirement.

Aurora must support:
- show development
- profile authoring
- behavior validation
- preview rendering

without DMX hardware connected.

The canonical preview source is `RigFrame`, not raw DMX bytes.

Preview reflects semantic fixture behavior, not transport output.

---

## Non-Goals

Aurora is not:
- a commercial lighting console
- a general-purpose DMX framework
- a plugin ecosystem
- a timeline sequencer
- a network DMX platform
- a multi-user system
- a multi-universe architecture
- an AI-generated show system
- a fixture discovery platform
- a GDTF/RDM ecosystem

Complexity that does not materially improve the single-rig DJ experience should be rejected.

---

## Experimental Areas

The following areas are intentionally allowed to evolve:

- laser semantic modeling
- advanced motion language
- playlist-aware behavior
- room-aware constraints
- AI-assisted suggestions
- advanced music-reactive transition logic

These areas are not architectural foundations yet.

They should not force premature abstraction into the core system.

---

## Aurora Is a Room-Shaping System

Aurora does not exist to generate colors. It exists to shape the room.

Room experience emerges from Color, Stage, Motion, Transition, and Effects working together. No single engine owns the Vibe. A Vibe is the combined expression of all five.

**ColorEngine primacy is a warning sign.** If design discussion drifts toward BaseHue, Harmony, Saturation, and Brightness as if ColorEngine were the primary creative system, that drift should be challenged. ColorEngine contributes one dimension. StageEngine — which decides which fixtures are active, at what intensity, and where visual attention is directed — is frequently more important than ColorEngine, especially in lower-energy phases.

The correct reasoning order is always:

```
Room Experience
    ↓ What should the room feel like?
Aurora Behavior
    ↓ What does Aurora need to do to create that?
Engine Responsibility
    ↓ Which engine owns each part of that behavior?
Profile Design
    ↓ What profile fields and values produce it?
UI Design
    ↓ What controls let the operator shape it?
Implementation
```

Never reverse this order. Do not jump from profile fields to UI controls without first establishing the room experience and engine responsibility.

---

## Design Principles

### Keep boundaries clean

If a layer begins making decisions owned by another layer, the architecture is degrading.

### Prefer explicitness over extensibility

Aurora is a focused system for a known rig.

General-purpose abstractions should be introduced only when proven necessary.

### Prefer semantic models over transport models

Show and Rig should think in:
- color
- intensity
- motion
- effects

not:
- channels
- bytes
- protocols

### Prefer immutable runtime outputs

Immutable snapshots simplify:
- threading
- preview
- diagnostics
- synchronization
- and reasoning

### Prefer graceful degradation over hard failure

Missing audio, disconnected hardware, or partial fixture issues should degrade behavior safely rather than crash the system.

A fixture that cannot be rendered goes dark — and for an Atmosphere fixture, "dark" means the pump
closes. Every failure route resolves there: missing intent, inactive intent, missing profile, renderer
exception, Blackout. What that does not mean is a silent machine: the Antari Z-350's fan has no off and
keeps running at its hardware floor. Aurora's fail-safe is correct; the symptom is just quieter than it
looks.

### Preserve implementation honesty

Specs describe intended architecture.

They do not describe every surviving artifact from previous implementations.

Existing code is reference material, not architectural authority.

---

## Development Principles

### Specs describe intent, not history

Existing code is reference material, not architectural authority.

Codebases accumulate experiments, abandoned directions, and dead abstractions. Specifications must capture intentional design, not historical residue.

### Keep boundaries explicit

If ownership boundaries are unclear, AI-assisted development will formalize accidental patterns and reinforce inconsistent models.

Architecture must be more explicit, not less.

### Resist over-specification

Unnecessary DTOs, profile layers, extension systems, and future hooks create documentation complexity without increasing product clarity.

Aurora should remain understandable by a single developer reading the core specs in one sitting.

### Leave space for implementation discovery

Some truths cannot be discovered through specification alone.

Fixture behavior, motion language, laser semantics, and timing feel must be validated through implementation and real hardware. Architecture should leave space for intentional experimentation.

### Prefer self-explanatory code over comment-heavy code

Comments should explain:
- intent,
- invariants,
- hardware quirks,
- non-obvious algorithms,
- and architectural reasoning.

Comments should not restate implementation details already visible in the code. If a section requires excessive explanatory comments, the structure or naming is likely the problem.

### Preserve testability through isolation

Core runtime systems must remain testable without DMX hardware, audio hardware, UI rendering, or timing-sensitive integration environments.

Aurora favors immutable runtime data, deterministic transforms, stateless rendering, and explicit ownership boundaries because they improve reasoning, diagnostics, and automated testing.

The following transforms should remain pure wherever practical:

```text
RigIntent → RigFrame
RigFrame → DmxUniverse
profile resolution
color decomposition
motion progression
transition evaluation
```

Pure transforms are directly unit-testable and have no hidden dependencies.