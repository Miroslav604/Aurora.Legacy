# Aurora — UI Design System

## Purpose

This document defines Aurora's visual identity, interaction language, and UI component philosophy.

Architecture documents (`UI/03-Architecture.md`, `UI/05-Pages.md`) define system behavior, service ownership, and page responsibilities. This document defines *how Aurora looks and feels* — the design language those pages speak.

It sits above all UI implementation specs and guides future UI evolution.

When a new page, control, or feature is added, the question to ask is:

> Does this look and feel like Aurora, or does it look like software?

This document defines the answer.

---

## Aurora UI Philosophy

### Aurora is a stage-centric application

The room is Aurora's output. The stage is not a status panel or a diagnostic view — it is the product itself, rendered in light and atmosphere. Every element of the UI exists in relation to that room.

The operator should spend more time looking at the room than looking at controls.

The UI should help shape the room — not draw attention away from it.

### Four kinds of surfaces

**Visualization surfaces** communicate atmosphere. They render what the room is doing, what the music is doing, and how the two are responding to each other. They are immersive, alive, and continuous.

**Preview surfaces** communicate consequence. They show the result of a control decision — the chase pattern the operator selected, the energy response the orb is producing, the color the room will shift to next. A preview surface bridges intent and outcome.

**Control surfaces** communicate intent. They let the operator shape what the room will do next. They should feel like instrument panels — purposeful and immediate — not like property editors or configuration forms.

**Telemetry surfaces** communicate awareness. They surface health and confidence at a glance — BPM, rhythm lock, DMX status — without demanding attention or explaining themselves.

### Aurora should feel like a creative instrument

Not enterprise software.
Not a dashboard.
Not a lighting console.
Not an admin tool.

A lighting instrument. A creative tool. A living system.

The software itself is part of the party experience. Guests see it. Guests ask about it. The UI should feel crafted, elegant, and interesting — without distracting from the party.

Sophisticated, atmospheric, alive, intentional, premium. Never flashy or gimmicky.

---

## Design Principles

### Stage Is The Hero

Visualization always takes precedence over chrome.

Stage previews, terrain canvases, energy orbs, and virtual fixtures are not decorations. They are the primary interface. Control surfaces exist to shape what those visualizations express.

When layout decisions must be made, give space to visualization first.

### Control Surface Is The Instrument

Controls should feel like an instrument panel.

Not a property grid. Not a configuration form. Not a spreadsheet.

Each control should directly connect to a sensory outcome — the room changes, the fixture responds, the terrain shifts. Controls without visible feedback are weak; controls paired with immediate preview are strong.

### Telemetry Is Awareness

Telemetry communicates health, confidence, and rhythmic state.

It is not detailed diagnostics. It is not a developer debug panel. A casual observer should be able to glance at the title bar status indicators and feel that Aurora is alive and tracking.

### Previews Are First-Class

Visual feedback is preferred over textual feedback.

Whenever a control changes something, the operator should be able to *see* the result — in a stage preview, fixture preview, energy canvas, virtual fixture, or color wheel. Text labels and numeric readouts support previews; they do not replace them.

### Atmosphere Over Chrome

Aurora's depth comes from light, glow, gradient, and visual atmosphere — not from boxes, borders, containers, and dividers.

Hierarchy should come primarily from:

- spacing
- typography scale
- section headers
- subtle separators

Avoid nested boxes. Avoid decorative framing. Avoid chrome for its own sake.

A control panel that looks like a structured hardware surface is correct. One that looks like a settings dialog is not.

### No Scrolling In Primary Control Surfaces

The right-side control panel should function like a hardware instrument. A sound engineer's channel strip does not scroll. A lighting desk does not scroll.

Use tabs, segmented controls, and progressive disclosure before introducing scrolling. If controls do not fit, the answer is usually restructuring — not a scrollbar.

The only exception is a panel whose content is inherently list-like and variable in length (e.g. a fixture roster, a vibe list), where scrolling is the natural and expected interaction.

### Control Density

A control surface that is one long vertical stack of controls reads like a settings dialog. Aurora control panels should read like hardware — purposeful, spatial, organized by function.

**Prefer grouped density over vertical sprawl:**

| Pattern | Use when |
|---|---|
| Chip row (single line) | Mode selection: 3–6 mutually exclusive options |
| Two-column grid | Two paired controls of equal importance (Centre + Amplitude) |
| Tab split | Two or more distinct concern areas that cannot coexist on screen |
| Section break with header | Conceptual boundary between two unrelated control groups |

**Anti-patterns:**
- More than 5 vertical elements before the first section break
- Three or more sliders in a horizontal row
- Label + slider + label + slider + label + slider in a flat vertical list
- A second section that is simply "more sliders"

When a panel grows too tall to fit without restructuring, the first question is whether some controls belong on a different tab or page — not whether the panel should scroll. Density is resolved through structure, not space.

### Instrument Modules Over Settings Panels

Aurora organizes controls around concepts, not around configuration categories.

An operator using Aurora thinks:

```
Energy Response
Color Engine
Fixture Output
```

Not:

```
Settings
General
Advanced
Options
```

`AuroraPanel` is the structural expression of this principle. Each panel corresponds to one instrument module — one concept the operator shapes. The panel's header names the concept, its navigation strip surfaces its sub-modes, and its content region owns its controls and preview.

This is what distinguishes Aurora's control surfaces from a settings dialog.

### Clarity Over Decoration

Every visual effect in Aurora — glow, gradient, animation, pulse — must support understanding.

Beat pulses on the terrain tell you the rhythm is locked. The energy orb's opacity tells you the room is breathing. The aurora gradient on the active navigation tab tells you where you are.

These effects earn their presence. Effects that exist only to look good should be removed.

---

## Layout System

Aurora's application layout is established and fixed. All pages conform to this structure.

```
┌──────────────────────────────────────────────────────┐
│  AuroraCrown                                 64px     │
│  [Nav: LIVE | VIBES | STUDIO | RIG | AUDIO]          │
├──────────────────────────────────────────────────────┤
│                                                       │
│  ContentPresenter — active page                  *   │
│                                                       │
└──────────────────────────────────────────────────────┘
```

### Crown (64px)

Navigation, Aurora identity, and inline telemetry. The aurora atmosphere image lives here as a background layer — the only place in the application where the full atmospheric motif runs. `ExtendsContentIntoTitleBar = true`. Aurora owns this surface entirely.

**Right-side telemetry**, left to right — the transient element goes on the outside so that showing and hiding it does not shift the persistent ones:

- Override badge — one zone, **labelled by cause**, in Amber, collapsed when neither applies:

  | Label | Means | Set from |
  |---|---|---|
  | `MANUAL` | fixture intents are replacing the show's, for the selected fixtures | Rig |
  | `TUNED` | profile overrides are replacing the vibe's | Studio, Vibes |

  Both mean *what the rig is doing is not what the catalog says*, which is the fact worth carrying across pages. Neither is cleared by navigation, and Live has no footer to clear them from, so this badge is the only signal there — see `Specs/UI/05-Pages.md`. `MANUAL` takes precedence when both apply.

- DMX status dot — 8px ellipse with 22px radial glow bloom, reads as an illuminated LED. Color encodes state: Cyan = connected, Amber = connecting, Red = fault, muted = stopped

- **Blackout toggle** — a third, special-cased override: the only one of the three telemetry zones that is also a control. Where `MANUAL` and `TUNED` are read-only reports of an override happening elsewhere (Rig, Studio, Vibes), Blackout is armed *from* the Crown itself, so it is reachable regardless of which page the operator is on. Solar Gold when engaged, muted at rest, same glow-bloom construction as the DMX dot. It is the most complete override in the badge's own sense — *what the rig is doing is not what the catalog says* — since it wins over both the show and any Manual override. See `Specs/UI/02-Shell.md`, "Blackout toggle," and `Specs/UI/03-Architecture.md` for how `AuroraSessionService` enforces it.

**Navigation items:** `LIVE · VIBES · STUDIO · RIG · AUDIO` — uppercase, 14.5px, no icons. Active item: Polar Cyan `#00D4EE`, SemiBold, with a unified cyan light pool (radial glow + soft horizon line). Hover: cool-white light pool + cool-white horizon line. Inactive: muted.

### Content Area (fills remaining height)

Each page owns this space. The canonical page layout within it is:

```
┌────────────────────────────────┬──────────────────────┐
│                                │                      │
│  Field (Visualization Surface) │  Workbench           │
│  (left, ~70% width)            │  (right, ~30% width) │
│                                │                      │
└────────────────────────────────┴──────────────────────┘
```

Pages that use horizontal split (Live, Rig, Studio, Vibes, Audio) follow this 70/30 pattern. The Field is always on the left. The Workbench is always on the right.

Pages that diverge from this split must have a deliberate reason.

---

## Surface Types

Aurora's UI is composed of four surface types. Every element belongs to one of them.

### Field (Visualization Surface)

The primary visual surface on a page. Communicates atmosphere, system behavior, room behavior, and musical behavior. The Field is always the hero.

| Page | Field |
|---|---|
| Live | Stage — physical rig rendered live |
| Studio | Stage — rig responds to profile changes in real time |
| Rig | Stage — manual override testing |
| Vibes | Stage — assembled vibe responds to music |
| Audio | Energy terrain + Rhythm terrain |

Every page has a Field. Pages without a stage use temporal visualization instead. The principle is the same regardless of subtype: the Field takes precedence and occupies the majority of the horizontal space.

#### Stage Visualization

Physical representation of the room. Renders the rig live from `RigFrame`.

The Stage control is an **instrument-panel element**: a read-only arrangement of the rig that must stay readable as a diagram at all times. It is not a cinematic composition, and it is not interactive on any page — selection belongs to the control surface.

**Design intent:**

- Chassis Black (`#020507`) field, minimal chrome, no visible border on the stage surface itself
- One element per fixture, carrying that fixture's live output and nothing else
- Live from `RigFrame` on every page — the canonical preview source, so anything the rig does has to be legible here
- Functional, spatial, alive

**What is actually drawn is `Specs/08-UI.md`'s to specify.** That file owns the layout, the card shapes, the mirror ball, the per-family assets and the `LensVisual` construction. This section holds intent only, and the two are not allowed to disagree — when they did, this was the stale half.

##### The top-down schematic was tried and declined

This section used to specify a different Stage: a **top-down plan view** of schematic symbols — dark circles with thin coloured borders, labelled `W1` / `W2` / `SP` / `LZR` — each casting a **floor light pool**, a soft radial gradient in its output colour, with adjacent pools overlapping and blending; the spider as eight radial arms terminating in small circles; a faint blue-black radial haze gradient for depth; and explicitly no backdrop image, no ceiling, no walls, no perspective vanishing point. It was to read "closer to a radar display than a venue render."

That was not a sketch. It was built as a Win2D `CanvasAnimatedControl` in **`b72d6ce`** (2026-06-06), which also removed the mirror ball, sparkles and glimmer as belonging to "the old perspective model", and it was reverted three minutes later in **`eeadd76`** — whose message called it "the intended final direction" pending design validation. That validation never happened. The photo-realistic card Stage was refined instead over the following months: a SpiderArm asset with realigned lens overlays, one shared emitter-to-screen colour conversion, one perceptual curve, dim lenses made to read as dim, UV shown as text beside a card's name. **Ruled superseded 2026-09-26 — cards are the direction.**

Recorded rather than deleted for one reason: the floor-pool idea recurs on its own, and `b72d6ce` is a working implementation of it, so anyone who wants it again should start by reading that commit instead of rebuilding it.

Two properties of the Stage as built only make sense against this history:

- **There are no floor pools.** A card's `LensVisual` is what carries output colour, which is why the lens layer count and its dimension table matter as much as they do in `Specs/08-UI.md`.
- **There is no haze gradient.** The depth cue is `Assets/Stage/Rig1.png` at 32% opacity — a photograph of the actual room, which is also why "no ceiling, no walls" stopped being true. The haze level is read from a card instead; see `Specs/08-UI.md`, "Haze Card".

#### Temporal Visualization

Time-axis visualization. Terrain canvases render energy, rhythm, and musical behavior as organic shapes that flow right-to-left. This subtype also covers future transition timelines and motion timelines as the product evolves.

**Rules:**
- Win2D `CanvasAnimatedControl` — not XAML layout
- Dark background matching chassis (`AuroraBrush.Chassis`)
- No axes, labels, or legends drawn inside the canvas
- The canvas is read-only; it never receives pointer input
- Silence state: terrain fades gracefully, never snaps to black

The terrain should read as music. An observer with no context should feel the rhythm and energy of the track just by watching it.

### Preview Surface

Aurora contains a category of UI elements that are neither visualization surfaces nor control surfaces. They exist specifically to show the *result* of a decision — bridging the gap between a control change and the room's response.

Examples:
- Energy orb (shows pulsation output)
- Virtual fixture row (shows chase pattern and beat step)
- Color wheel preview
- Vibe preview thumbnail
- Fixture preview on Rig and Studio pages
- Future engine previews

Preview surfaces are one of Aurora's defining characteristics. Most applications present controls. Aurora presents controls alongside live previews of what those controls will produce. This is intentional and should be preserved as Aurora grows.

**Shared visual language:**

**Dark presentation.** Preview elements live against dark backgrounds. A colorful element against darkness feels like a light source. Against a light background it is just a colored shape.

**Restrained glow.** Active preview elements emit a subtle radial glow. Inactive ones are near-dark with a very faint tint. The glow communicates state without demanding attention.

**Bezel construction.** Round preview fixtures use a consistent layered construction that produces a lens-like appearance: outer glow → dark metallic bezel ring → bezel highlight stroke → inner dark well → color fill → inner lens rim. This construction should be reused, not varied, across all circular preview elements regardless of size.

**Restrained animation.** Previews animate only in response to real data — beat pulses, energy breathing, color transitions driven by the audio pipeline or show state. No idle animations, no decorative loops.

**Scale variation.** Preview elements scale to context. The energy orb is large; chase fixtures are medium; roster chips are small. The visual language holds at all sizes.

### Control Surface

The right-side interaction panel. Organized into `AuroraPanel` instances — one per instrument module.

**Rules:**
- Each major concept (Energy Response, Color Engine, Fixture Output…) lives in its own `AuroraPanel`
- `AuroraPanel` provides the structure: header, navigation strip, content region
- `AuroraSectionHeader` subdivides content within a panel when further grouping is needed
- Sliders, chips, and pickers follow Aurora's defined component language
- A scrollable `ScrollViewer` is acceptable when content is genuinely list-like; prefer AuroraPanel navigation otherwise
- Background: `AuroraBrush.Chassis` — the panel body is the same dark as the page behind it; cards inside it use `AuroraBrush.Surface`

### Telemetry Surface

The persistent bottom bar. Fixed structure, fixed content, fixed layout.

**Rules:**
- Icon-first presentation in every zone
- Fixed-width zones — changing values never shift neighboring content
- No interaction — read-only at all times
- Not a diagnostics panel; health at a glance only

---

## AuroraPanel

`AuroraPanel` is the primary organizational primitive inside a Control Surface. It groups controls, previews, navigation, and status around a single concept — an instrument module.

This is how Aurora thinks about its control surfaces:

```
Concept
 ↓
Controls
 ↓
Preview
```

Not sections of properties. Not categories of settings. Each panel corresponds to one thing the operator shapes. The panel's structure communicates that unity.

| What AuroraPanel is | What AuroraPanel is not |
|---|---|
| Instrument module | Dashboard card |
| Concept container | Property grid |
| Navigation host | Settings category |
| Preview owner | Tab panel |

### Structure

Every `AuroraPanel` has two regions — a top-edge navigation strip and a content area below it:

```
Crown horizon line (shared 1px) ─────────────────────
                                     Color  Stage  Motion  ←  PanelNavButton strip (right-aligned)
┌────────────────────────────────────────────────────┐
│                                                    │
│  Controls                                          │  ← Content
│  Previews                                          │
│  Status                                            │
│                                                    │
└────────────────────────────────────────────────────┘
```

The panel overlaps the Crown by exactly 1px so the Crown's bottom horizon line and the panel's top edge are the same shared line.

---

### Navigation Strip (`PanelNavButton`)

Always present. Right-aligned. Sits flush at the panel's top edge, sharing the Crown horizon line.

`PanelNavButton` is the inverted mirror of `CrownNavButton`:
- Horizon line at **top** of the button, not bottom
- Glow pool anchored at top, falls **downward** into the panel content
- Active accent: **Aurora Violet** `#8266FF` (`AuroraBrush.Focus`) — not Polar Cyan
- Inactive: muted label, Regular weight
- Active: violet label, SemiBold, violet light pool + horizon line with white hot-spot at centre
- Hover: cool-white light pool + cool-white horizon line (same geometry as Crown hover)
- Font: 15.5px mixed-case — visually matches Crown's 14.5px uppercase weight
- Button height: 44px
- Right margin: 44px so the rightmost item's glow has room to bleed

**Single item — Audio Energy:**
```
                                Energy  ←
────────────────────────────────────────
```

**Multiple items — Studio:**
```
        Color  Stage  Motion  Transition  Effects  ←
────────────────────────────────────────────────────
```

The strip is the same structural element whether it contains one item or five. A panel with one item (Energy, Phase) and a panel with five items (Studio engines) read as the same kind of primitive.

**Per-page navigation items:**

| Page | Panel items |
|---|---|
| Live | Phase |
| Vibes | Phase |
| Studio | Color · Stage · Motion · Transition · Effects |
| Rig | Wash · Spot · Spider · Laser |
| Audio (Energy) | Energy |
| Audio (Rhythm) | Rhythm |

Studio uses `NavigationSelectionChanged` to swap the engine control hosted in the panel's content area. The old `StudioEngineTabButton` strip inside the panel is removed — the panel nav strip is the only selector.

---

### Content Region

Owns the panel's controls, previews, and any inline telemetry relevant to the concept.

**Rules:**
- Content changes when the navigation strip selection changes
- Preview elements live inside the content region — adjacent to the controls that drive them
- `AuroraSectionHeader` may be used to subdivide the content region when multiple distinct sub-groups exist within a single navigation item
- The content region does not scroll in normal use; see Control Density for how to avoid overflow

---

### AuroraPanel in Practice

| Page | Panels |
|---|---|
| Audio | Energy Response · Rhythm & Clock |
| Studio | Color Engine · Stage Engine · Motion Engine · Transition Engine · Effects Engine |
| Rig | Fixture Selection · Fixture Output · Motion |
| Vibes | Vibe Selection · (future) |
| Live | (minimal controls — visualization primary) |

Studio presents all five engine panels through a single AuroraPanel with a 5-item navigation strip. Audio presents two separate panels stacked vertically. Both are valid applications of the same primitive.

---

### Relationship to AuroraSectionHeader

`AuroraSectionHeader` is the lower-level primitive. Use it inside panels to subdivide the content region when one navigation item contains multiple distinct control groups.

```
COLOR ENGINE PANEL
 ├─ Navigation Strip:  Color | (future)
 └─ Content
     ├─ COLOR BEHAVIOR    ← AuroraSectionHeader
     │    Drift speed, harmony, saturation
     ├─ PALETTE           ← AuroraSectionHeader
     │    Color preview
     └─ TIMING            ← AuroraSectionHeader
          Transition mode, speed
```

`AuroraSectionHeader` is never used at the panel level. `AuroraPanel` is never used as a section divider.

**Implementation.** A `Control` subclass with one dependency property, `Text: string`; its default style lives in `AuroraTheme.xaml` alongside `AuroraPanel`'s. The look: `FontSize="10"`, `FontWeight="SemiBold"`, `AuroraBrush.TextMuted` at `Opacity="0.5"`, `CharacterSpacing="200"`. The label is not transformed, so write it upper-case at the call site.

```xml
<common:AuroraSectionHeader Text="PROFILES"/>
```

Use the control, never a hand-rolled `TextBlock`. Eight identical copies of those six properties stood in for it before it existed — five engine controls, Live twice, Vibes once. A control rather than a `Style` on `TextBlock` so the intent is named where it is used and the six properties cannot be half-copied.

---

### Styling

**Panel shell:**
- No rounded corners — panel is a full-bleed rectangle flush against Crown and page edges
- Outer margin: `8,0,8,8` — 8px on left/right/bottom, 0 at top (Crown overlap is handled via `-1px` margin)
- Top border: hidden by default (`ShowTopBorder="False"`). Opt-in for panels that need visual separation from a sibling above (e.g. Audio Rhythm panel, which sits below the Energy panel)
- Left/right borders: 1px, rendered as linear gradients — fully transparent at top, fading to `AuroraBrush.Border` 20% down. This makes the panel appear to materialise out of the Crown horizon line
- Background: `AuroraBrush.Chassis` (flat, no gradient)

---

### WinUI 3 Implementation

`AuroraPanel` is a `ContentControl` subclass with `DefaultStyleKey` pointing to `AuroraTheme.xaml`.

**Dependency properties:**
- `NavigationItems: IList<string>` — drives the `PanelNavButton` strip via `ItemsRepeater`
- `SelectedNavigationIndex: int` — set by internal click handler; also settable from code-behind
- `ShowTopBorder: bool` — default `false`; opt-in for panels that need a visible top edge
- `NavigationLabel: string` — convenience setter; wraps a single string into `NavigationItems`

**Events:**
- `NavigationSelectionChanged: EventHandler<int>` — fired when a nav button is clicked. Pages wire this to swap content (e.g. StudioPage's `SelectTab`).

**`NavigationItems` must be set from code-behind** — `x:Array` is WPF-only and not available in WinUI 3. Set the list in the page constructor after `InitializeComponent()`.

---

## Visual Identity

### Chassis

Aurora runs on a near-black chassis. This is not a dark theme — it is a deliberate choice that makes light feel like light. Vivid colors, glows, and gradients are only visible against deep darkness.

There are **two surface levels and one divider**. That is the whole set.

| Token | Hex | Use |
|---|---|---|
| `AuroraBrush.Chassis` | `#020507` | Window background, title bar, page backgrounds, `AuroraPanel` body |
| `AuroraBrush.Surface` | `#0A0E14` | One step up from the chassis: cards inside a panel, the session footer, the Audio page's inner panels |
| `AuroraBrush.Border` | `#1A1E24` | Outlines anything on `Surface`; dividers |
| `AuroraBrush.Text` | `#E8EEF5` | Primary text |
| `AuroraBrush.TextMuted` | `#9AAFC4` | Secondary text, inactive labels |

These values are authoritative. Do not substitute lighter backgrounds to "improve readability" — Aurora's visual depth depends on this darkness.

**Do not add a third surface level without a reason**, and do not write these hex values into a page instead of referencing the token. Seven surface tokens once existed here — `Panel`, `PanelRaised`, `Card`, `CardBackground`, `CardBorder`, `FixtureCardBackground`, `ContentSurface`. Six were referenced by nothing, two of those were a byte-identical duplicate pair, and meanwhile 25 call sites carried the raw hex. The result was three different answers to "what colour is a card inside a panel", and cards on one page receded while the same card on another raised. A third level means every existing surface has to be re-decided against it.

### The Aurora Gradient

The aurora gradient is a recurring visual motif throughout the application. It runs from Polar Cyan through Ice Blue into Aurora Violet.

```
#00D4EE  →  #6AB4F5  →  #8266FF  →  #B44FFF
Polar Cyan  ·  Ice Blue  ·  Aurora Violet  ·  Deep UV
```

This gradient is intentionally scarce. It should feel special — not wallpapered across every surface.

**Allowed:**
- Title bar atmosphere image (photographic — this is the primary instance)
- AuroraPanel header atmospheric wash (Cyan → Violet horizontal gradient, 8–10% alpha, fills header band only)
- Active navigation tab color
- Section dividers (as a thin 1–2px line, not a filled band)
- Selected states and active tab indicators
- Preview highlight rings on selected fixtures or active vibes

**Not allowed:**
- Large panel backgrounds
- Entire page backgrounds
- Decorative framing around content areas
- Any surface where it will be seen continuously without meaning

The gradient earns its presence by marking things that are *alive* or *selected*. Used sparingly, it creates a sense of identity. Used broadly, it becomes noise.

---

## Color Palette

### Brand Core

Three colors form Aurora's visual identity:

| Color | Hex | Name | Role |
|---|---|---|---|
| `AuroraBrush.Accent` | `#00D4EE` | Polar Cyan | Primary action, active state, live data |
| `AuroraBrush.AccentSecondary` | `#6AB4F5` | Ice Blue | Panel headers, secondary highlights |
| `AuroraBrush.Focus` | `#8266FF` | Aurora Violet | Instrument focus, selection, energy fill |

These three are the brand core. They appear together in gradients, and each has a defined ownership scope.

### Extended Palette

| Color | Hex | Name | Role |
|---|---|---|---|
| `AuroraBrush.UV` | `#B44FFF` | Deep UV | Laser fixtures, UV effect state, deep accent |
| `AuroraBrush.Warning` | `#FFD15A` | Solar Gold | Phrase markers, tempo locking, Manual indicator |
| `AuroraBrush.Danger` | `#E35D5D` | Danger Red | Fault states only — DMX error, hardware failure |
| `AuroraBrush.Pink` | `#C04CFF` | Deep Magenta | Kick markers, percussion events in terrain only |

### Accent Ownership

Each accent has a defined scope. Do not repurpose.

**Polar Cyan** — primary action color:
- Active navigation item in title bar
- Selected fixture in roster
- Terrain canvas now-edge glow and beat pulse
- Beat phase bar current position
- Cursor in range preview bar
- Signal strip in rhythm terrain
- `LOCKED` state display label
- Live data readouts (BPM, energy level)

**Ice Blue** — AuroraPanel headers:
- Panel header icon color
- Panel top-edge glow (8–12% alpha)
- Secondary data labels

**Aurora Violet** — instrument focus:
- Primary selected fixture chip
- Energy fill gradient (violet → deep violet)
- Stage fixture preview pools (wash, spot)
- AuroraPanel header atmospheric wash (Cyan → Violet)

**Solar Gold** — rhythmic structure and warnings:
- Phrase boundary markers in terrain
- Tempo locking / approximate reliability warning
- Override badge — both its `MANUAL` and `TUNED` labels
- The Crown's Blackout toggle when engaged — the same "not the catalog's own decision" family as the badge above, and the most complete member of it
- Energy rise markers in terrain

**Danger Red** — system fault only:
- DMX disconnected, hardware error, critical failure
- Never used for musical or aesthetic purposes

**Deep UV / Deep Magenta** — impulse and laser only:
- Kick detection dots in terrain
- Laser fixture state
- Never used in navigation, selection, or control surfaces

---

## Glow Language

Glow in Aurora is semantic — each use has a defined meaning and a defined intensity range. Glow must not be added decoratively.

| Context | Color | Alpha range | Element |
|---|---|---|---|
| Panel top edge (resting) | Ice Blue `#6AB4F5` | 8–12% | AuroraPanel border glow |
| Active control / focus | Polar Cyan `#00D4EE` | 20–28% | Selected chips, active sliders |
| Selection halo | Aurora Violet `#8266FF` | 15–22% | Primary fixture chip, selected card |
| Beat pulse (terrain now-edge) | Polar Cyan `#00D4EE` | 12–18% | Terrain canvas, energy orb ring |
| Fixture preview pool | Output color | 30–60% | Stage floor glow, fixture bezel |

**Implementation:** Composition `DropShadow` at zero offset produces an omnidirectional glow. Use `BlurRadius` to control spread; use alpha on `Color` to control intensity. Win2D radial gradients for canvas glow.

**Restraint rule:** Glow must have a resting state. The increase when focused or active is what communicates activity — not the presence of glow alone.

---

## Accent System (summary)

> See **Color Palette** above for full ownership rules. This section lists token names for implementation reference.

| Token | Hex | Semantic name |
|---|---|---|
| `AuroraBrush.Accent` | `#00D4EE` | Polar Cyan |
| `AuroraBrush.AccentSecondary` | `#6AB4F5` | Ice Blue |
| `AuroraBrush.Focus` | `#8266FF` | Aurora Violet |
| `AuroraBrush.UV` | `#B44FFF` | Deep UV |
| `AuroraBrush.Warning` | `#FFD15A` | Solar Gold |
| `AuroraBrush.Danger` | `#E35D5D` | Danger Red |
| `AuroraBrush.Pink` | `#C04CFF` | Deep Magenta |

---

## Typography

Aurora uses the system default typeface (Segoe UI Variable on Windows). No custom fonts are embedded.

Exact numeric values (FontSize, CharacterSpacing, Opacity) are authoritative in `AuroraTheme.xaml`. This section describes the *intent* of each level.

### Section Header

Uppercase. Wide letter-spacing. Small, subordinate presence. Used to label groups of controls.

```
ENERGY RESPONSE
TRANSITION TIMING
FIXTURE OUTPUT
```

- SemiBold, very small size, tracked out wide
- Color: `AuroraBrush.TextMuted` at reduced opacity — present but not competing

### Body

Standard label text for control names, descriptions, and inline labels.

- Regular weight, slightly smaller than system defaults
- Color: `AuroraBrush.TextMuted` at reduced opacity for passive labels
- Color: `AuroraBrush.Text` at full opacity for active or selected labels

### Numeric / Telemetry

Fixed-width readouts. BPM, level values, parameter readouts.

- Prominent readouts (BPM, energy level): larger, regular weight — the number is the message
- Secondary readouts (values below sliders): smaller, reduced opacity

### Caption

Sub-labels. Units below selectors, sub-descriptions below chip groups.

- Smallest level — visually subordinate to everything else
- `AuroraBrush.TextMuted` at low opacity

### Display

Large accent text for prominent state labels.

- SemiBold uppercase, moderately tracked
- Used for: `LOCKED`, `LOCKING`, `STABLE`, `NO SIGNAL`, `MANUAL`
- Color is status-driven: Polar Cyan for healthy/locked, Solar Gold for degraded, muted for inactive

Display text communicates a discrete state at a glance — readable from across the room without being approached.

---

## Hierarchy System

Aurora's visual hierarchy comes from spacing and typography — not from boxes.

### Preferred hierarchy approach

```
SECTION HEADER
──────────────────────────────

  Control label
  [Control]

  Control label
  [Control]


NEXT SECTION
──────────────────────────────

  Control label
  [Control]
```

### Avoid

```
┌─────────────────────────────┐
│  ┌─────────────────────────┐│
│  │  ┌───────────────────┐  ││
│  │  │  Control          │  ││
│  │  └───────────────────┘  ││
│  └─────────────────────────┘│
└─────────────────────────────┘
```

Nested boxes are the mark of configuration software. Aurora uses light, spacing, and typography to create depth — not borders and container nesting.

### Spacing recommendations

| Gap | Value | Use |
|---|---|---|
| Section gap | 14px | Between top-level sections inside a panel |
| Subsection gap | 10–14px | Between control groups within a section |
| Control gap | 4–6px | Between label and its control; between related controls |
| Panel padding | 14px | Inset from control panel edges |

**One idiom for panel content.** A panel's `ScrollViewer` is a pure scroller and never carries `Padding`; the content root immediately inside it is a single `StackPanel` that owns both the inset and the section gap:

```xml
<ScrollViewer VerticalScrollBarVisibility="Auto">
    <StackPanel Spacing="14" Padding="14">
        <!-- one child per section; sections do not set their own Padding -->
```

Sections are plain children of that root — they set their own internal `Spacing` for the controls they contain, never an outer `Padding`, because the root already positions them.

Three idioms once coexisted and produced almost identical results by different means: `Spacing="0"` with `Padding="12,12,12,0"` repeated on every section, `Spacing="12" Padding="12"` on the root, and `Padding="12,8"` on the `ScrollViewer` topped up by `Padding="0,4,0,0"` inside the content. Each was readable alone; together they made a change to one page's rhythm impossible to apply to another by inspection. Where Studio's content is swapped at runtime, the inset belongs to the swapped-in control's root — not to the `ScrollViewer` — so the rule stays exactly one rule.

This applies to panels whose content is a stack of sections. A panel laid out as a fixed structure instead — RigPage's header / roster / inspector grid — is not covered and should not be forced into it.

---

## Section Header Component

The canonical Aurora section header appears at the top of every control group.

```
COLOR BEHAVIOR
━━━━━━━━━━━━━━━━━━━━━━
```

**Construction:**

```xml
<Border Padding="14,12,14,10"
        BorderBrush="{StaticResource AuroraBrush.Border}"
        BorderThickness="0,0,0,1">
    <TextBlock Text="COLOR BEHAVIOR"
        FontSize="10" FontWeight="SemiBold" CharacterSpacing="120"
        Foreground="{StaticResource AuroraBrush.TextMuted}" Opacity="0.6"/>
</Border>
```

The 1px bottom border on `AuroraBrush.Border` serves as the section divider. The border replaces a separate separator element.

**Naming rules:**

Headers name the *behavior* the section shapes — not the component, spec, or implementation name behind it.

| Prefer | Avoid | Why |
|---|---|---|
| `COLOR BEHAVIOR` | `COLOR ENGINE` | Engine is implementation — behavior is what the operator shapes |
| `TRANSITION TIMING` | `MOTION PROFILE` | Timing is what the operator controls — profile is a data structure |
| `ENERGY RESPONSE` | `SETTINGS` | Response is concrete — settings is a placeholder |
| `FIXTURE OUTPUT` | `OPTIONS` | Output is the outcome — options describes nothing |
| `CHASE PATTERN` | `GENERAL` | Pattern says what this governs |
| `BEAT STEP` | `CONFIGURATION` | Step is musical — configuration is infrastructure vocabulary |

Additional rules:
- Two words preferred, three words maximum
- Describes outcome or behavior, not architecture layer or spec section name
- Never use: `SETTINGS`, `OPTIONS`, `GENERAL`, `CONFIGURATION`, `MISC`, `OTHER`
- Spec-document names (`COLOR ENGINE`, `MOTION PROFILE`) are correct in documentation; they are wrong in the UI

---

## Navigation Language

Aurora has two navigation levels. Both use the same light-pool language — they differ in position, color, and glow direction.

### Crown navigation (`CrownNavButton`)

Page-level selection. Left-aligned, bottom of Crown.

- Horizon line at **bottom**, glow rises **upward** into Crown
- Active accent: **Polar Cyan** `#00D4EE` (`AuroraBrush.Accent`)
- Font: 14.5px uppercase, CharacterSpacing 70
- Height: 64px (full Crown height)

### Panel navigation (`PanelNavButton`)

Section-level selection within a page's workbench panel. Right-aligned, top of AuroraPanel.

- Horizon line at **top**, glow falls **downward** into panel content
- Active accent: **Aurora Violet** `#8266FF` (`AuroraBrush.Focus`)
- Font: 15.5px mixed-case, CharacterSpacing 60
- Height: 44px

### Shared rules (both levels)

- No boxed tabs, no filled tab backgrounds
- Active: accent-colored label, SemiBold, light pool + horizon line with white hot-spot at centre
- Inactive: `AuroraBrush.TextMuted`, Regular
- Hover: cool-white light pool + cool-white horizon line (same geometry as active, lower intensity)
- No underlines, no borders, no background fill at rest

---

## Chips

Aurora chips are single-select button groups used for mode selection. They replace radio buttons in the instrument-panel context.

### Visual states

| State | Background | Border | Text |
|---|---|---|---|
| Inactive | `#14FFFFFF` (8% white) | `#22FFFFFF` (13% white) | `AuroraBrush.TextMuted` |
| Active | `#287B5EFF` (16% violet) | `#FF3A2E6E` (dim violet) | `AuroraBrush.Focus` |
| Hover | `#1CFFFFFF` (11% white) | `#22FFFFFF` | `AuroraBrush.TextMuted` |
| Disabled | 40% opacity, non-interactive | — | — |

### Usage rules

- Chips are used for mutually exclusive mode selection (source selector, step selector, pattern selector)
- One chip in a group is always active — chips do not have a "none selected" state
- Chip labels are short: 1–3 words, or a number
- Sub-labels below a chip group (e.g. "phrases", "beats") clarify the unit in a `Caption`-level `TextBlock`

### Implementation

`AuroraChipButtonStyle` should be defined in `AuroraTheme.xaml` as the canonical implementation. The current `ApplyChip()` code-behind pattern (which sets Background, BorderBrush, and Foreground imperatively on every tick) is a transitional approach. Future chip groups should use a tag-driven or data-bound state model against `AuroraChipButtonStyle`.

`FixtureRoster` selection chips are a specialized variant with three states (unselected, selected, primary) and a family-group layout. They share the underlying visual language but have their own style key.

---

## Sliders

One Aurora slider language. No mixed slider styles across the application.

**Standard slider:**
- Track: `AuroraBrush.Surface` background, 4–6px height, `CornerRadius="3"`
- Fill: accent color appropriate to context (cyan for phase, violet for stability, muted for neutral)
- Thumb: system default or minimal custom
- Value label: `FontSize="11"`, placed below or beside the slider

**Paired sliders:**
When two related sliders appear together (e.g. Centre + Amplitude, Floor + Factor), lay them out in a two-column grid with equal width. Each column contains label → slider → value readout as a vertical stack.

Avoid three or more sliders in a horizontal row. Vertical stacking within a two-column grid is the limit.

---

## Preview Components

All preview elements in Aurora share a visual language. They should feel related even when serving different purposes.

Examples:
- Stage fixture cards
- Energy orb
- Rhythm circle (single fixture beat preview)
- Chase fixture row (4-fixture beat/pattern preview)
- Color wheel preview
- Vibe preview thumbnail

### Shared characteristics

**Dark presentation.** Preview elements live against dark backgrounds. A colorful element against darkness feels like a light source. Against a light background it is just a colored shape.

**Subtle glow.** Active preview elements emit a radial glow. Inactive ones are near-dark with a very faint tint. The glow communicates energy and state without being explicit.

**Bezel construction.** Round preview fixtures use a layered construction:
1. Outer glow ellipse (radial gradient, transparent center, soft colored edge)
2. Metallic bezel ring (dark radial gradient: `#1C2230 → #0A0C10`)
3. Bezel highlight stroke (`#2A3040`, 1.5–2px)
4. Inner dark well (`#06080C`)
5. Color fill (radial gradient, driven by live data)
6. Inner lens rim stroke (`#1A2030`, 1px)

This construction produces a lens-like appearance consistent across all circular preview elements.

**Restrained animation.** Previews animate only in response to real data. Beat pulses, energy breathing, color transitions — all driven by the audio pipeline or show state. No idle animations, no decorative loops.

**Scale variation.** Preview elements scale to context. The energy orb on the Audio page is 160px; chase fixtures are 84px; roster chips are small. The visual language should hold at all sizes.

### Readings and diagrams

This is a DMX application, not a colour-design tool. Every colour surface therefore answers one
of two questions, and which one it answers decides how it renders brightness.

**A reading answers "what will the room look like."** Fixture cards, lens visuals, palette
swatches, the palette evolution grid. These must agree with each other, because an operator
comparing a swatch against the fixture card beside it is entitled to see the same thing.

**A diagram answers "where is this in the space of choices."** The hue wheel's ring, its
markers, its future-drift arrows. A diagram is the instrument's dial face; it stays legible
regardless of the reading, the same way a meter's scale does not dim when the needle drops.
Palette colours drawn on a diagram are reduced to hue and saturation
(`HueWheelControl.ToDiagramColor`), which divides out the baked-in Brightness and nothing else.

**Readings are perceptually encoded, and all of them share one curve.**
`EmitterPreview.ToDisplayLevel` raises the linear drive to `1/2.2`. A fixture at 10% radiance
does not look like 10% — perceived lightness is nearer 35% — and both XAML opacity and sRGB
bytes are gamma-encoded, so handing either the linear value asks the screen for a third of the
brightness the fixture actually has. Uncorrected, dim reads as off while the real rig is plainly
lit.

The curve lives in one place on purpose. It is an estimate awaiting a lit fixture held against
the screen, so there must be exactly one number to calibrate. When the swatches had their own
linear path they sat roughly a third as bright as the fixture cards for as long as nobody
compared them directly.

**Brightness is not rendered three times.** It reaches the operator through the readings and
through the Brightness slider's own percentage. Encoding it into the hue wheel as well cost that
control the one thing it exists to show — at the `Brightness = 0.10` that `SoftFlow` used to
bind, which was what a fresh launch rendered, the ring and all fifteen evolution chips went
very nearly black. No catalog profile sits that low now (level moved to the stage intensity
band on the master dimmer), so reproducing this needs Brightness tuned down by hand in Studio.

**A value and its picture may legitimately differ.** A palette swatch shows the room; the hex
label beneath it shows the exact value `ColorEngine` produced, Brightness included, which is
what an operator reads when they want the number. At low Brightness the two do not match, and
that is the console distinction between data and appearance rather than a bug.

### A sample is not a schedule

Aurora's show is autonomous and its drift is random within authored bands. Any preview of what
comes next is therefore a sample of one possible future, not a plan, and the layout has to say
so — otherwise the operator forms the belief that the app is a sequencer they are stepping
through, which is a stated non-goal.

**Do not use schedule iconography for samples.** A row of equal cells numbered `+1 +2 +3 +4`
promises that pressing Next shifts the row left and turns the second cell into the first. It does
not: each advance takes a fresh random draw and every cell changes. The palette evolution grid
made exactly that promise and broke it on the most-pressed button on the page.

**Group them instead of ordering them.** Anchor the present with its own label, separate it with a
real gap, and span one hedged label across the samples rather than numbering each. Aurora says
"Possible future colors". What a sample legitimately conveys is *character* — whether `DriftSpeed`
and `Harmony` give near-neighbours or wild jumps — and character survives the cells being
unordered, so nothing of value is lost by dropping the indices.

**Fixing the impression beats honouring it.** The only truthful way to make such a row shift is to
have the engine commit to the sampled walk, which buys a small UX nicety by making the show
predictable and confirming the sequencer model. Not worth it. Where a preview and an operator's
instinct disagree, first ask whether the instinct is one this product wants to encourage.

**Do not encode uncertainty as opacity on a reading.** Fading distant samples looks tempting and
would attenuate a chip that is already carrying Brightness perceptually — the double-attenuation
mistake described above, reintroduced.

---

## Telemetry Components

The telemetry bar and inline telemetry indicators share a philosophy: communicate awareness at a glance without demanding attention.

### Rules

- **Icon-first.** Every zone leads with a recognizable icon. The icon communicates state even when text is not read.
- **Fixed-width zones.** Values change; zone widths do not. `128.3` and `97.4` occupy the same space. Layout never shifts.
- **Abbreviated text.** `STABLE` not `Stable Rhythm Lock`. `APPROX` not `Approximate`. The status is glanceable, not readable.
- **Status colors are semantic.** Cyan = healthy/active. Amber = degraded/warning. Red = fault. Muted = inactive/no signal.
- **No interaction.** Telemetry surfaces are read-only everywhere.

---

## Motion Language

Aurora's lighting system is alive with motion — chases, sweeps, pulsation, color drift. The UI should reflect this character through intentional motion of its own.

Aurora UI motion falls into three categories:

### Drift

Very slow, continuous, ambient.

Used for: title bar aurora atmosphere, energy terrain scroll, background gradient evolution.

These are subconscious. The observer should feel that the UI is alive without being able to identify what is moving.

**Tempo:** several seconds per visible cycle. Never draws the eye.

### Pulse

Responsive, tied to musical events.

Used for: terrain now-edge beat pulse, energy orb opacity on beat, bar boundary flash.

Pulses are fast attack, slow decay — they respond immediately to the music and then recede. At 120 BPM there are 2 pulses per second; the decay must complete before the next pulse, or the element feels stuck.

**Attack:** ≤ 16ms (single frame). **Decay:** 80–200ms depending on element.

### Breathing

Subtle and continuous, reflecting active state.

Used for: energy orb opacity tracking current level, active fixture glow tracking dimmer output, chase fixture brightness tracking runner position.

Breathing is the visual equivalent of a fixture that is live and responding. It is not fast enough to be called a pulse — it flows.

**Tempo:** follows the musical signal continuously. No fixed rate.

### Not Used

Entrance animations, slide transitions, fade-in on page load. Aurora pages are cached and switched instantly. Motion that implies navigation (slide, push, fade) is inconsistent with the instrument metaphor.

---

## Non-Goals

The following visual directions should be explicitly avoided.

### Not enterprise software

Enterprise dashboards use data tables, status grids, modal dialogs, and information hierarchies organized around discoverability. Aurora is operated by one person who knows the system. Dense information presentation is wrong for this context.

### Not a spreadsheet

Property grids, inline editors, cell-based layouts, and columnar data belong in configuration utilities. Aurora controls are instrument-panel controls — tactile, immediate, spatially organized.

### Not a lighting console

Professional lighting consoles use fixture-grid layouts, cue lists, patch editors, and channel faders. Aurora is a semi-autonomous system — the operator shapes the envelope, not the individual channels. Raw DMX channel access does not belong in Aurora's primary UI.

### Not a traditional admin console

Settings panels, preference dialogs, option trees, and nested configuration menus represent the opposite of Aurora's design intent. Every element of the UI should connect directly to a sensory outcome.

---

## Page Authoring Checklist

When authoring a new page, or reviewing an existing page before shipping, apply these six questions. Each is a gate — not a suggestion.

1. **What is the visualization surface on this page?**  
   Every page must have one primary visualization surface (stage or temporal). If you cannot name it, the page is not finished. The visualization surface should occupy the left 65–70% of the content area and it should be the first thing the eye lands on.

2. **Does every control have a preview counterpart?**  
   A control that changes something should be paired with a preview element that shows the result. Chip selectors that change a chase pattern should show the pattern updating. Sliders that change energy response should be adjacent to an element that responds to energy. If there is no preview, ask whether one is possible before accepting the control in isolation.

3. **Does the hierarchy come from spacing and type, or from boxes?**  
   Remove any `Border` or `Grid` added purely for visual grouping. Use a section header and spacing instead. If you count more than two nesting levels in the control surface XAML, restructure.

4. **Do all section headers follow the naming rules?**  
   Read each section header aloud. Does it describe the behavior the section shapes, or does it describe an implementation concept? Replace any header that uses: `SETTINGS`, `OPTIONS`, `GENERAL`, `CONFIGURATION`, `PROFILE`, or an engine/layer name.

5. **Is the control density structured, or is it a vertical list?**  
   Walk through the control surface top to bottom. If the first five elements are all single-row controls of similar visual weight, the panel needs structure — not more controls. Use section breaks, tabs, chip rows, or two-column grids to create visual rhythm before the panel reaches three sections.

6. **Does any motion or animation serve meaning?**  
   Remove any animation, transition, opacity change, or glow that does not respond to live data or communicate state. Decorative motion competes with the music-driven motion that is Aurora's identity.

7. **Is this a new AuroraPanel, or should it belong to an existing AuroraPanel?**  
   Every group of controls belongs to exactly one instrument module. If the answer is unclear — if the content could plausibly fit inside an existing panel or could justify a new one — the panel structure likely needs more thought before any controls are added.

---

A page that passes all seven checks will feel like Aurora. A page that fails any check will feel like software.

---

## Relationship to Other Specs

| Document | Relationship |
|---|---|
| `00-Stable-Truths.md` | Architectural boundaries; layer model; this document does not redefine those |
| `01-Product-Model.md` | Product philosophy and party model; this document is the UI extension of that philosophy |
| `08-UI.md` | Page inventory, stage control, component behavior; this document defines the design language those components speak |
| `UI/03-Architecture.md` | Service ownership and threading; this document does not affect those |
| `UI/05-Pages.md` | Per-page layout and data sources; this document defines the visual language shared across all pages |
| `UI/02-Shell.md` | Window structure, theme tokens, navigation model; `AuroraTheme.xaml` values are authoritative inputs to this document |
| `AuroraTheme.xaml` | Authoritative source for all token values; `AuroraPanel` and `AuroraSectionHeader` default styles live here |
