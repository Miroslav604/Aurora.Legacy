# Aurora — Product Model

## Product Purpose

Aurora is a semi-autonomous DJ lighting system designed for a fixed home-party rig.

Its purpose is to reduce the cognitive load of running lighting during a live DJ set while still allowing meaningful creative control and live performance interaction.

Aurora is designed around the idea that the DJ and lighting operator are the same person.

The operator should be able to:
- shape the emotional direction of the room,
- influence the visual energy of the party,
- trigger impactful moments,
- and guide the atmosphere,

without needing to manually program or operate fixtures continuously.

Aurora continuously generates lighting behavior within the creative envelope selected by the operator.

---

## Core Experience

Aurora is designed to feel like:
- an intelligent lighting companion,
- a continuously evolving reactive show,
- and a live performance instrument.

The operator does not:
- program timelines,
- trigger cues manually every few seconds,
- or operate fixtures individually.

Instead:
- the operator selects a Party Phase,
- selects a Vibe,
- occasionally triggers live effects,
- and Aurora continuously evolves the lighting behavior automatically.

Aurora continuously generates behavior even when the operator is inactive. The operator defines the current creative envelope and emotional direction; Aurora fills the space between interventions.

The resulting experience should feel:
- reactive,
- musical,
- alive,
- coherent,
- and continuously moving,

without requiring constant manual operation. The system should never feel static, repetitive, mechanically looped, or completely random. The goal is controlled evolution.

---

## Operator Model

The operator remains part of the performance loop at all times.

Aurora is semi-autonomous, not hands-off.

The operator controls:
- Party Phase
- Vibe
- live effect triggers
- haze level (*Live's Fog/Haze card; the values behind the profiles are not commissioned yet*)
- preview and experimentation workflows

Aurora controls:
- look generation
- transition timing
- fixture activation
- color evolution
- motion evolution
- reactive modulation
- effect decay
- continuous show behavior

The operator should be able to influence the emotional direction of the show instantly without needing to think about fixture-level implementation details.

**Haze is on the operator's side of that list on purpose, and it is the only room-shaping parameter
there.** Aurora decides everything else about how the room looks; it cannot decide this one, because the
right amount of haze depends on how the guests in the room are reacting to it — not on the music, and not
on anything Aurora can sense. The fazer's DMX link is output-only, so the operator is the feedback path.
See `Specs/05-Rig.md`, "Atmosphere is a fifth fixture family".

Only one Vibe may be active at a time.

---

## Party Phase Model

Party Phase represents a social state and energy band — the progression of the evening. It answers "where is the party right now?" not "what color should the lights be?"

**Phase names are metaphorical. They are not color themes.** Sunset is not orange. Moonlight is not blue. Starbound is not purple. Afterglow is not warm white. Those interpretations are wrong.

A Party Phase is primarily:
- a grouping of compatible Vibes,
- a social context that determines which lighting languages are appropriate,
- and an operator-facing organizational layer.

Party Phase itself does not directly control fixture behavior.

Instead:
- each Party Phase exposes a curated set of Vibes,
- and each Vibe selects a set of engine profiles that constrain runtime show behavior.

Changing Party Phase changes the space of available lighting languages rather than directly changing fixture output.

Party Phase changes are expected to be infrequent and intentional.

### Sunset

Guests arriving. Friends reconnecting. Food and drinks. Conversation is dominant. Music is background — important but not yet foreground. The dance floor does not exist yet.

Aurora should feel alive and sophisticated without demanding visual attention. This is often where the room itself is the canvas — continuous, evolving atmosphere rather than fixture behavior.

### Moonlight

Transition phase. Some guests remain social; others drift toward dancing. Attention gradually shifts toward music. Aurora starts introducing movement and visual focus without committing to full-energy vocabulary.

### Starbound

Peak energy phase. The dance floor exists and is active. Music is foreground. Aurora can use its full vocabulary: spiders, lasers, motion, transitions, effects. This is where Aurora delivers maximum impact and where lighting changes with the music style block by block.

### Afterglow

Begins with collective celebration — sing-alongs, nostalgia, kolo, emotional connection, shared participation. Energy may be high. Gradual departure and wind-down come later. Afterglow is not simply wind-down.

---

## Vibe Model

Vibe defines the lighting language for the current musical block. A Vibe answers "how are we expressing this musical block?" — not "how energetic is the room?"

**Vibes are expressions within an energy band, not energy levels.** Multiple Vibes within the same phase can share the same energy level while expressing completely different musical character.

For example, within Starbound: Latin, Dance, Disco, Rock, Ex-YU Dance, Sing-Along, and Narodnjaci can all coexist at the same energy level. The difference is expression. Lighting changes with the music style, not just the energy.

Vibes evolve more frequently than phases — typically with each music block (every 15–20 minutes in a real set). The goal is to maintain energy without maintaining repetition.

**A Vibe is defined by all five engines together.** Color is one dimension. Stage composition, motion language, transition behavior, and effects each contribute equally. A Vibe that only differs in color is not a real Vibe — it is a palette swap.

A Vibe influences:
- which fixtures are active and at what intensity (Stage)
- spatial composition and where visual attention is directed (Stage)
- color palette and how it evolves (Color)
- motion language and kinetic character (Motion)
- transition timing and musical reactivity (Transition)
- effects vocabulary — UV, laser, strobe behavior (Effects)

Each Vibe resolves into a set of engine profiles — one per engine — that constrain runtime Show behavior. Profile resolution is owned by Aurora.Show, not Aurora.UI.

### Progression Is Redistributive, Not Additive

Each Vibe redistributes visual attention across the rig. Moving from one Vibe to another does not mean adding features — it means shifting where the room focuses.

Examples:
- reduce backdrop wash prominence, emphasize T-bars
- bring spiders into focus while reducing backdrop intensity
- shift from broad atmospheric color to a narrow vivid accent
- draw attention to the mirror ball by increasing spot intensity

A Vibe changes what the room pays attention to, not merely how many fixtures are active.

### Vibe Identity

Each Vibe has three identity fields:

- `Id` — internal Guid, used as the stable handle between layers
- `Name` — stable PascalCase string (e.g. `"VioletDrift"`), used as the UI asset key for icons and styles. Immutable once defined.
- `DisplayName` — human-readable label (e.g. `"Violet Drift"`), may change freely without breaking anything

Visual assets in Aurora.UI are resolved by `Name` convention. Renaming a Vibe for display purposes changes only `DisplayName` — never `Name`.

---

## Look Model

Aurora continuously generates “looks” — the target semantic state of the rig at each transition point.

Looks are not static scenes. TransitionEngine owns when looks change; MotionEngine continuously evolves motion around and between those target states during both steady-state and active transitions.

Aurora avoids abrupt randomness, repetitive cycling, and static visual stagnation. The goal is controlled evolution.

For look generation mechanics see `03-Show`.

---

## Motion Model

Motion is continuously evolving behavior layered on top of generated looks. It continues during both steady-state looks and active transitions.

Motion covers both physical movement — such as Spider arm positions — and logical movement such as chases and spatial energy flow across the rig.

The active Motion Profile determines the character of motion: speed, style, and which fixture groups participate.

For motion mechanics see `03-Show`.

---

## Music Reactivity Model

Aurora reacts to music but does not directly map audio values to fixture channels.

Audio acts as:
- a timing source,
- a transition trigger source,
- an energy influence,
- and a modulation signal.

Music may influence:
- transition timing
- motion emphasis
- strobe timing
- effect triggering
- intensity shifts
- and energy pacing

Quiet and silence are first-class signals. A silent or quiet passage suppresses transitions and guides the rig toward dark or held state — before any beat or energy signal is evaluated.

Music does not directly dictate the show.

Aurora remains stylistically coherent even when beat tracking is weak, silence occurs, or audio becomes unavailable. See `00-Stable-Truths` for the graceful degradation rule.

---

## Transition Model

Transitions are part of the creative identity of Aurora. They define pacing, energy evolution, and visual rhythm.

The active Transition Profile selects a trigger mode:
- **Timer-based** — transitions fire after a set interval, independent of music
- **Music-based** — transitions fire on audio-derived events; quiet or silence suppresses them; timer is the last fallback when no usable music signal is present
- **Manual** — only when the operator forces it

The operator can force a transition at any time regardless of the active profile.

Transitions are coordinated migrations between looks — not simple fades. Color, intensity, fixture activation, motion, and effects may all evolve simultaneously during a transition.

Transition behavior may vary from slow drifting to aggressive musical cuts, depending on the active Vibe and Transition Profile.

For transition mechanics see `03-Show`.

---

## Live Effects Model

The operator may trigger live effects at any time.

Effects are temporary overlays on top of the currently running show state.

Examples:
- UV emphasis
- strobe hits
- laser bursts
- laser pattern changes
- laser animation changes
- white flashes
- calm-down suppression

Effects are designed for:
- musical emphasis,
- drops,
- transitions,
- crowd interaction,
- and live performance moments.

Effects should feel:
- immediate,
- impactful,
- musical,
- and temporary.

Aurora continuously manages:
- effect timing,
- effect decay,
- and interaction between simultaneous effects.

It does not rate-limit how often the operator may trigger one. A press always does something.

The selected Vibe provides the baseline Effect Profile for runtime behavior.

Operator-triggered effects may temporarily override or augment the active Effect Profile.

Effect Profiles may define:
- looping laser behavior
- ping-pong laser animations
- strobe behavior
- UV behavior
- and other runtime effect rules

Effects do not permanently replace the current look.

---

## Design-Time vs Show-Time Model

Aurora separates creative authoring from live operation.

### Design Time

During design time, the operator:
- defines engine profiles,
- tunes transition behavior,
- tunes motion language,
- tunes stage activation behavior,
- experiments with palettes and effects,
- composes Vibes from engine profiles,
- and validates behavior in preview/design-lab mode.

Design-time workflows are exploratory and iterative.

Aurora is intentionally designed to support experimentation without requiring:
- physical DMX hardware,
- a live audience,
- or a running DJ set.

Preview and simulation are first-class capabilities.

### Show Time

During live operation:
- the operator selects Party Phase and Vibe,
- Aurora continuously evolves the show,
- music influences transitions and modulation,
- and the operator occasionally intervenes through live effects and overrides.

The runtime system should feel:
- stable,
- reactive,
- musical,
- and performance-oriented.

The operator should spend most of the session DJing rather than managing fixtures.

---

## Aurora as Part of the Experience

Aurora is not merely a lighting controller. During a party it becomes part of the experience itself.

Many guests will never consciously interact with Aurora and will experience it only through the atmosphere it creates. Others — particularly technically curious guests — may actively observe the rig, the DJ booth, the software, and the behavior of the system.

Aurora should therefore be designed not only as a lighting system but also as a visible demonstration of creativity, craftsmanship, and technical sophistication.

This influences both the runtime show and the operator-facing application:

- Lighting behavior should remain interesting over the course of an entire evening, not merely during peak-energy moments.
- Visual evolution, discovery, and occasional moments of delight are desirable even during low-energy social periods.
- The application itself is part of the presentation. A polished, refined, and distinctive user experience is a product goal.
- Aurora should feel intelligent, alive, and intentionally designed rather than purely functional.
- Elegance, coherence, and visible sophistication are often more valuable than raw intensity or constant visual stimulation.

Aurora is not designed to disappear completely into the background. It should support the event while also rewarding curiosity from guests who choose to engage with it.

---

## Non-Goals

Aurora intentionally optimizes for one operator, one fixed rig, one performance style, and one coherent creative workflow.

For the full non-goals list see `00-Stable-Truths`.