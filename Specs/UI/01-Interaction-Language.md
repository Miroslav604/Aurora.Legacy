# Aurora — Interaction Language

## Purpose

This document defines Aurora's interaction vocabulary: how the application behaves as an instrument, how selection works across pages, and how the Crown and Workbench relate to each other visually and functionally.

Aurora already has a strong visual system. This document defines the missing layer above individual pages and components: the shared interaction language that makes the UI feel like one instrument rather than a collection of unrelated screens.

This document sits above the page specs and below the product model.

---

## Core Principle

Aurora is a digital instrument.

The operator is not navigating unrelated pages. They are moving between different views and modes of the same system.

That means:

- the **Crown** is mode selection and identity
- the **Workbench** is instrument manipulation
- the **Field** is system visualization

The visible names may still be Live, Vibes, Studio, Rig, and Audio. Conceptually, they behave as modes rather than ordinary application pages.

---

## Three-Layer UI Model

Every Aurora screen is built from three conceptual layers.

### 1. Crown

The Crown is the persistent top strip.

It owns:

- Aurora identity
- mode selection
- minimal telemetry
- global status

The Crown is the instrument bezel. It should stay visually light and consistent across the app.

### 2. Field

The Field is the primary visual surface for the current mode.

Examples:

- Live: stage preview
- Studio: stage preview plus live profile response
- Rig: fixture topology and hardware preview
- Audio: temporal terrain
- Vibes: assembled vibe response preview

The Field is always the hero.

### 3. Workbench

The Workbench is the right-side interaction area.

It owns:

- selection
- controls
- parameter editing
- toggles
- previews attached to controls

The Workbench should feel like an instrument module, not a settings panel.

---

## Selection Language

Aurora uses one selection language with several families.

The shared rules are:

- selected state must be obvious but restrained
- hover should brighten, not re-theme
- focus should be distinct and consistent
- active states must not rely on borders alone
- glow must communicate meaning, not decoration

### Shared states

#### Inactive

Passive text and passive surface.

#### Hover

A modest surface lift and slight brightening.

No glow unless the control is already active or selected.

#### Selected

The control is chosen, armed, or active in its group.

Selected state should use Aurora's active accent language without becoming neon.

#### Focused

Keyboard or editing focus.

Use Aurora Violet as the focus signal.

#### Disabled

Non-interactive and clearly inert.

Disabled elements should be visibly subordinate, but still readable.

---

## Selection Families

### 1. Mode Selection

Used for persistent top-level mode choice.

Examples:

- Live
- Vibes
- Studio
- Rig
- Audio

Rules:

- lightweight
- always visible in the Crown
- not boxed like tabs
- not heavy like buttons
- active item should read as "current mode" rather than "current page"

Mode selection should be the quietest selection family.

### 2. Context Selection

Used for mutually exclusive options inside a Workbench module.

Examples:

- Color / Stage / Motion / Transition / Effects
- Pulse / Flow / Electric / Drift
- Overall / Delta

Rules:

- compact
- spatially grouped
- suitable for segmented controls or chip rows
- one option active at a time

### 3. Scene Selection

Used for authoring larger creative states or environments.

Examples:

- Sunset
- Moonlight
- Starbound
- Afterglow

Rules:

- more visual than a normal selector
- can use larger tiles or cards
- should feel like choosing a direction, not a parameter

### 4. Action Controls

Used for momentary actions.

Examples:

- Next
- Reset
- Auto Flow
- Apply

Rules:

- fire once per press
- should not look like selection
- should not imply persistence

### 5. Toggle Controls

Used for persistent on/off state.

Examples:

- Laser
- UV
- Strobe
- Blackout
- Manual

Rules:

- clear on/off semantics
- active state must remain visible even when not hovered
- destructive or high-impact toggles should use warning or danger colors only when appropriate

### 6. Continuous Controls

Used for values that move across a range.

Examples:

- sliders
- numeric values
- ranges
- intensity controls

Rules:

- value should be visible while editing
- pairing with a preview is strongly preferred
- use one slider language across the app

---

## Illumination Language

Aurora's glow must feel like light and signal, not like a line or a decorative gradient.

### What can glow

- active selection
- focus
- live data
- preview output
- signal confidence
- atmospheric panel headers

### What should not glow

- borders just because they exist
- empty containers
- generic framing
- random accents with no meaning

### Glow ownership

- **Cyan**: active state, live signal, selected operation
- **Ice Blue**: atmospheric panel lighting, subtle structural emphasis
- **Violet**: selection, focus, instrumentation context
- **Gold**: warnings, live emphasis, manual control, tempo-like certainty
- **Red**: fault only

### Key rule

Information emits light. Containers do not.

A control can glow because it is active. A panel should not glow just because it is a panel.

---

## Surface Language

Aurora should feel like one material system.

### Crown surface

- minimal
- thin
- atmospheric
- identity-first

### Workbench surface

- structured
- engineered
- more visually dense
- concept-driven

### Field surface

- open
- immersive
- dominant
- least chrome

### Panel behavior

Panels are instrument modules.

They should have:

- a clear header band
- a restrained body surface
- a subtle top-edge atmosphere
- minimal border dominance
- no settings-dialog feel

---

## Interaction Rules

### Rule 1 — Selection consistency

Every selection surface should feel related to every other selection surface.

A mode selector, an engine selector, and a vibe selector may differ in size and density, but they should share the same active-state philosophy.

### Rule 2 — One primary visual language per page

A page can be stage-centric, control-centric, or diagnostic-centric, but it should never feel like it borrowed unrelated interaction patterns from another page.

### Rule 3 — Controls should explain outcomes

A control without visible consequence is weak. Whenever possible, pair the control with a preview or state surface that shows what it does.

### Rule 4 — Avoid settings language

Aurora is not an admin console.

Avoid labels and patterns that imply:

- settings
- options
- general
- configuration
- advanced
- miscellaneous

Use behavior-oriented language instead.

### Rule 5 — No decorative chrome

Boxes, borders, and dividers should be used sparingly and only when they improve structure.

### Rule 6 — Meaningful motion only

Any pulse, glow, drift, or animation must communicate state or signal.

---

## Preferred Naming Patterns

### Good

- Energy Response
- Color Behavior
- Transition Timing
- Fixture Output
- Beat Step
- Rhythm Lock

### Avoid

- Settings
- Options
- General
- Misc
- Configuration
- Advanced
- Engine 1
- Tab 2

---

## Relationship to Existing UI Spec

This document does not replace the existing UI design system. It adds the missing interaction layer.

Use the existing UI design system for:

- colors
- typography
- panel styling
- surface hierarchy
- glow treatments
- page layout

Use this document for:

- how selection behaves
- how modes differ from controls
- how the Crown relates to the Workbench
- how shared interaction patterns should feel across the app

---

## Implementation Guidance

When implementing new controls in WinUI 3:

- prefer reusable controls over page-specific one-offs
- use styles and templates for shared selection behavior
- keep mode selection, context selection, and toggles visually related
- avoid introducing a new selector style unless the interaction semantics truly differ
- keep the top strip quiet and the Workbench expressive

The goal is not to make everything identical. The goal is to make every part feel authored by the same system.

---

## Non-Goals

This document does not define:

- page-specific layout
- service ownership
- runtime orchestration
- Stage rendering details
- audio visualization details
- exact XAML templates

Those belong in the existing architecture and page specs.

---

## Status

Draft.

This document captures the current design direction and the shared language discovered through iteration. It should be refined as Crown and Workbench implementations converge.
