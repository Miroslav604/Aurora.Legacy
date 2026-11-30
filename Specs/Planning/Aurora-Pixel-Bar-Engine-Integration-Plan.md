# Aurora — Pixel Bar Engine Integration: Architecture Assessment & Implementation Plan

**Status:** **M1 (Stage support) implemented and pushed.** **M2 (Motion engine) committed and pushed 2026-10-26 (`76d7d19`).** **M3 (Studio authoring in Motion → Lenses) approved and committed 2026-10-26.** **M4 (Effects → UV) implemented 2026-10-26, uncommitted, awaiting review.** Operator decisions of 2026-10-26 supersede this document where they differ: Pixel Bar authoring lives in Motion **Lenses** and **Choreography**, not a sixth tab; **Alternating Ends** is kept as its own traversal; Pixel Bar UV is an **Effects** feature (M4). Written against `master` at `562001c`.

**Convention.** Statements marked **[V]** are verified in the code or specs at the cited location. Statements
marked **[P]** are proposals. Where a claim comes from reading code rather than running it, it says so.

**Scope reminder.** The Pixel Bar (Betopper LW2418) is in Rig end to end: family, profile, payload, renderer,
mapper, Stage card, Rig page, raw editing, at DMX 300–349 in the slot Spider C held. The physical fixture has not
arrived. This plan is about making it a creative fixture for the five engines and Studio. The pattern catalog is
deliberately **not final** — see §9.

---

## 1. Current implementation assessment

### 1.1 What the Pixel Bar already is [V]

| Layer | State | Where |
|---|---|---|
| Fixture / profile | `FixtureFamily.PixelBar`, profile `pixelbar.rgbwauv.50ch`, 50 channels (master, strobe, 8 × R,G,B,W,A,UV) | `Aurora.Rig/FixtureProfileStore.cs`, `Specs/Fixtures/Betopper-LW2418-Extraction.md` |
| Rig instance | `Pixel Bar`, DMX 300–349, zone `CurtainBase`, in no `FixtureGroup` | `Aurora.Rig/Models/RigDefinition.cs` |
| Intent contract | `FixtureIntent`: global `Dimmer`/`Strobe`/`UV`, `Color`, `SegmentColors` (8 × `RgbColor`, index 0 = left), `SegmentUv` (8 × float, Rig-level only) | `Aurora.Rig/Models/FixtureIntent.cs` |
| Renderer | each zone: `ColorMath.DecomposeToRgbwa(segment colour)` → R,G,B,**W**,**A**; UV from `SegmentUv[i] ?? UV`. Continuous mixing, no emitter selection. `WhiteDepth`/`AmberDepth` = 0.5, unmeasured | `Aurora.Rig/Renderers/PixelBarRenderer.cs`, `ColorMath.cs` |
| Mapper | CH1 master, CH2 strobe (0 off, else 5–255), CH3–50 pixels | `Aurora.Dmx/Mapping/PixelBarDmxMapper.cs` |
| Preview | `PixelBarCard`: 8 lenses at measured aperture centres + a UV bar per zone | `Aurora.UI/Controls/Fixtures/PixelBar/` |
| Manual control | Rig page "Bars" section: per-pixel colour + UV, global strobe, raw 50-channel editor | `BeamEditor`, `ChannelsEditor`, `FixtureRoster`, `RigPage` |

The colour contract is **semantic RGB only**. Show never sees W, A or per-zone UV; Rig derives W/A from each zone's
RGB. This is what lets Motion stay in palette terms, and it is also the ceiling on what Motion can express (§4.8).

### 1.2 What the engines already do with it [V]

* **Stage treats it as a normal fixture today.** `StageEngine.Plan` is keyed by `FixtureInstance.Name` and has no
  family switch (`Aurora.Show/Engines/StageEngine.cs:15-80`). A `StageProfile` entry for `"Pixel Bar"` lights it:
  `Enabled`, `Min/MaxIntensity`, `Baseline`, `Ceiling`, `Behavior`, `Coordination` and `ColorWeights` all apply.
  Verified end to end by `PixelBarShowTests.ThePixelBar_lightsOnlyWhenAStageProfileNamesIt` (a Stage override
  naming the bar produces an active intent with a non-zero dimmer), and the inverse (dark under all 32 Vibes) by
  `ThePixelBar_staysDark_underEveryVanillaVibe`.
* **Colour from Stage = one colour for the whole bar.** A fixture without `LensRoles` rolls one palette role
  (`PickRole`, weighted by `ColorWeights`) and `ShowDirector.BuildBlendedIntent` writes `Color` only;
  `PixelBarRenderer` expands `Color` to all eight zones. So today the bar can only ever be **Solid**.
* **Transition blends it for free.** `BlendStage` lerps dimmer and HSV-lerps `Color`; fading in/out on activation
  changes. `BlendSegmentColors` blends `SegmentColors` pairwise (`ShowDirector.cs:~575-615`).
* **Motion runs after the blend, on the live palette.** `BuildBlendedIntent` blends the palette
  (`BlendPalette`), builds each fixture's base intent, **then** calls `MotionEngine.Evolve(profile, audio, delta,
  intents, rig, livePalette, stageProfile)` (`ShowDirector.cs:~545-548`). Anything Motion writes from palette
  roles therefore follows a palette change and a Color blend continuously, with no extra work.
* **Intensity modulation already reaches it by name.** `ApplyModulation` selects fixtures by
  `IntensityModulation.FixtureNames` (empty = every fixture Stage lit) inside Stage's Min/Max/Ceiling
  (`MotionEngine.cs:~770-860`); `Suppress` switches a non-Spider fixture inactive, which is right for the bar.
* **Blackout covers it.** `ApplyEffects` returns every rig fixture inactive on blackout before any per-family
  logic (`ShowDirector.cs:634-638`).
* **Manual overrides cover it.** `AuroraSessionService.OnTick` merges override intents over Show's by fixture id
  before `Rig.Render`; the Rig page's Bars section already uses it.
* **Profile equality is automatic.** `ProfileValues.Compare` walks public properties by reflection, so a new
  record property on `MotionProfile` is compared, matched against the catalog and shown as Tuned with no extra code
  (`Aurora.Show/ProfileValues.cs`).

### 1.3 What it lacks [V]

| Area | Gap | Evidence |
|---|---|---|
| Studio Stage | The bar is **not selectable**. The Stage tab's roster is `RosterMode.Stage` = Wash + Spot + Spider only, and the control builds its own fixture list from the same three profile ids | `FixtureRoster.s_stageFamilies`; `StageEngineControl.Initialize` |
| Studio Motion | The modulation roster excludes the bar for the same reason | `MotionEngineControl.Initialize` (`_allFixtures`) |
| Room budget | The bar is **ungoverned**: `Governs`/`WeightOf` allow-list Wash/Spot/Spider; `Contribution` has no bar case; no weight in `RoomBrightnessBudget`; no Studio row | `Aurora.Show/RoomBrightness.cs:23-39`, `Profiles.cs:175-201`, `StageEngineControl.Budget.cs:38-40` |
| Motion | No bar capability at all. Wash choreography selects `ProfileId == WashProfileId`; Spider lens animation selects Spider by group and is built on a 2 × 4 / 16-cell topology | `MotionEngine.cs` (`ResolveWashes`, `ScopeSpiders`), `SpiderLensLayout.cs`, `SpiderTopology.cs` |
| Effects | UV is name-based (`UvProfile.FixtureNames`) and lists only washes; strobe is Wash-only (`isWash`); "Full Room" UV darkens Spot + Spider by profile id | `ShowDirector.cs:~665-745` |
| Profile source | Nothing for a bar-specific Motion field. **Latent bug unrelated to the bar:** `ProfileSource.AppendValue` has no case for `IReadOnlyList<PaletteRole>` (`StageFixtureRules.LensRoles`), so emitting a Stage profile that sets `LensRoles` was expected to throw. **Corrected during M1:** it does not throw — a `PaletteRole[]` is also an `IReadOnlyList<int>` to the CLR, so it was written as bare numbers (`[0, 0, 0, 0, 2, 2, 2, 2]`) that do not compile as roles: silently wrong source, which is worse. Fixed in M1 | `ProfileSource.cs:~190-240` |

### 1.4 Corrections to the brief

* **Motion has five Level-3 tabs today, not six**: Intensity, Washes, Movement, Lenses, Choreography
  (`MotionEngineControl.xaml.cs:81`). A Pixel Bar tab makes **six**.
* Stage does **not** need a new model. The gap is Studio authoring and the budget (§3).
* There is no wash- or Spider-only logic in `Transition`; `TransitionEngine` is a pure clock
  (`Aurora.Show/Engines/TransitionEngine.cs`). All blending lives in `ShowDirector`.

---

## 2. Confirmed capability gaps (summary)

1. Studio cannot select or author the Pixel Bar in Stage or in Motion's modulation roster.
2. The room budget ignores the bar.
3. Motion cannot produce per-zone colours for it. This is the creative gap.
4. Effects do not know it (UV, strobe, Full Room darkening) — a **decision** gap, not only a code gap (§7).
5. The profile emitter cannot write `PaletteRole` lists (latent; matters if a Stage profile uses `LensRoles`).
6. No synthetic or catalog profile exercises the bar.

---

## 3. Proposed Stage integration — M1

**Principle [P]:** Stage treats the bar as **one fixture**: participation, level envelope, ceiling and a single
palette role. Stage does **not** distribute colour across zones; that is Motion's (§4).

### 3.1 Engine

Nothing in `StageEngine` changes [V — it is family-agnostic]. Do **not** author `LensRoles` for the bar: that path
exists for the Spider's per-lens roles, is Spider-shaped in Studio (Arm A / Arm B, `Count == 8`), and would put
zone colour in Stage, contradicting the ownership above.

### 3.2 Room-brightness budget [P]

* Add `PixelBarProfileId` to `Governs`, a `PixelBarWeight` to `RoomBrightnessBudget`, a `WeightOf` arm.
* `Contribution`: `weight × dimmer × mean luma(SegmentColors or Color)` over the 8 zones — the same shape as the
  Spider's per-lens case — plus a UV share (`UvWeight`) as the Wash has. The enforcer scales `Dimmer` (master, CH1),
  which the renderer maps straight to the hardware master, so scaling works unchanged.
* **Normalisation hazard [V]:** `TotalWeight` sums every governed fixture, and `Estimate` divides by it. Adding the
  bar changes the denominator for **every** budget-enabled Stage profile, whether or not the bar is lit. No catalog
  Stage profile sets a budget (grep of `Catalog/` finds none), so no Vibe changes, but a *tuned* Studio profile
  would. Options in M1 stop point (Q5 of the original list, resolved in M1).
* Default weight: provisional. By LED count the LW2418 (24 × 18 W) is twice a LPC1218 wash (12 × 18 W, weight 1.0);
  the manual lists 120 W for both, which does not reconcile. **Decide with the unit on the rig** (§8).

### 3.3 Studio [P]

* Add the bar's family to `s_stageFamilies` and to the two `_allFixtures` filters; the `PB` chip, icon and short name
  already exist.
* Stage's fixture editor is already generic; the Spider-only Lens Roles section stays hidden for the bar. Confirm that
  `ColorWeights` reads sensibly for it ("which palette colour the bar wears when no pattern runs").
* Budget card: one more weight row.

### 3.4 Catalog

No catalog Stage profile or Vibe is changed in M1. New Stage profiles that include the bar are **creative work**,
authored after §9's review, not engineering.

---

## 4. Motion architecture — M2 (revised 2026-10-26)

**Revision note.** The first version of this section proposed a flat `PixelBarAnimationSettings` with a list of
named patterns (Solid, Gradient, Wave, Chase, Alternating, Build & Release). Design discussion since then asked
for more — Spider-like animation, richer colour than a Spider, smooth gradients and waves, ripples, scatter,
long-party variety, and effects judged *on the curtains* — and for the choices to be made on first principles:
a constrained **Base + Animation** model, spatial **traversal independent of pattern**, no redundant enum values,
and a recommendation on generative behaviour. This section replaces the earlier draft. The M1 record in §6 is
unchanged.

**No demonstration material was available to me in this session.** The brief refers to a review of Pixel Bar
demonstrations; I had no videos or clips, so nothing below claims to be derived from them. The input is the brief's
own list of wanted looks. §9 keeps the clip-by-clip mapping step open: each real clip should be expressed in the
parameters below, and anything that cannot be expressed goes on the gap list.

### 4.1 Recommendation in one paragraph [P]

Add **one optional record, `MotionProfile.PixelBar`**, holding a **Base** (what the eight zones show when nothing
is happening) and at most **one Animation** (a parametric *runner* laid over it). Build it as a **dedicated pure
producer, `PixelBarPatterns`**, that reuses only Aurora's low-level shared primitives (`MusicalClock`, `StepClock`,
`StepCounter`, `ProgressionMode`, `RgbColor` blends) and **does not touch the Spider or wash code**. There is no
refactor of existing Motion code in M2. Spatial order is a small orthogonal **traversal** model; every named look
(Chase, Ripple, Crossing, Alternating, Build & Release, Scatter, Sparkle, Pulse) is a **preset over parameters**,
not an enum value. Generative choreography is **deferred** until the looks have been seen on the fixture.

### 4.2 Reuse assessment [V → recommendation]

Three approaches were compared.

| | A. Extend `WashPatterns` + shared stepping | B. Reuse Spider lens-animation concepts | **C. Dedicated `PixelBarPatterns` over shared primitives (recommended)** |
|---|---|---|---|
| What it gives | `Frame(pattern, n, step, size, levels, direction)` is a pure function of *position count*; with `n = 8` it already yields chase, alternating groups, build/release, ripple, pair exchange, quantised wave, with Forward/Reverse/PingPong via `Index` | A field-then-consumer shape (`SpiderLensField`: heat + colour source → colours), heat shaping (OnOff / Fade / Trail / Breathing), `PathChase` runner with trail over any path | Exactly the output shape and parameters the bar needs, nothing else |
| Fit problems | Binary or quantised factors only; no continuous position, no soft edge, no mirror/opposed/stochastic order, no decay; wash-named. Extending it means every bar feature lands in code the six washes' tests pin | 2 × 4 grid, 16-cell pair topology, serpentine path, relationships between two fixtures, arm hold — all Spider mechanics; `AdvanceLensPhase` is private and typed to `SpiderLensAnimationSettings` | A little new code (a few small pure functions) |
| Regression risk | Touches wash choreography (M7) and its goldens | Touches Spider timing | **None to existing behaviour**: a profile with `PixelBar == null` is byte-identical |
| Verdict | Borrow one thing | Borrow the *shape*, not the code | **Recommended** |

What C takes from A and B, without modifying them:

* from A — `WashPatterns.Index(step, cycle, direction)` (internal static) to map a step count onto a cycle position
  for Forward / Reverse / PingPong. Called, not changed.
* from B — the *consumer idea*: patterns produce **per-zone heat in [0,1]**, and one function turns heat plus
  colour sources into the eight `RgbColor`s (`Lerp(background, colour, heat)`), exactly as `SpiderLensField.ToColors`
  does. A Pixel Bar `PixelBarField` is that idea restated for one fixture.
* the timing primitives as they are (`MusicalClock` is already shared; each consumer keeps its own `StepClock`).

**Refactoring required: none.** This resolves the earlier open question about extracting `AdvanceLensPhase`: it is
not needed, because the bar's continuous motion (Base drift, smooth head) is delta-time arithmetic and its stepped
motion uses `StepClock` directly. The Spider and wash paths are not touched.

### 4.3 Where it lives and the contract [P]

```
MotionProfile.PixelBar : PixelBarSettings?     null = Motion says nothing; Stage's solid colour stands (today's behaviour)
```

`MotionEngine.Evolve` gains one call after the Spider scopes and **before** `ApplyModulation`:

```
… ApplySpiderLensAnimation(Curtain …)        // existing
ApplyPixelBarAnimation(profile.PixelBar …)   // new
ApplyModulation(…)                           // existing, still last
```

Rules inherited from every other Motion producer: it only touches fixtures Stage lit (never activates one); it
writes only `SegmentColors` (exactly eight `RgbColor`) and sets `Color` to zone 0 for anything reading the single
colour; it reads the **live, blended palette** each tick; it runs before intensity modulation, which still owns the
master dimmer inside Stage's band. One record, not a scope dictionary: the rig has one bar.

### 4.4 Base + Animation composition [P]

```
PixelBarSettings
  Base       : PixelBarBase        required once PixelBar is set
  Animation  : PixelBarAnimation?  null = Base only
```

**Base** — continuous illumination under everything else.

| Field | Meaning |
|---|---|
| `Source` | `Off` (black) · `Solid` · `Gradient` |
| `RoleA`, `RoleB`, `RoleC` | Palette roles used as anchors. Solid uses A. Gradient uses A→B (two colours) or A→B→C (three) when `RoleC` is set. `RoleA = null` on a Solid base means *the colour Stage rolled* (`intent.Color`), so Stage's colour weights keep varying the look from look to look |
| `Blend` | `HsvPath` (default) · `Rgb` — §4.7 |
| `SpreadZones` | Zones per gradient period; 0 = uniform (the whole bar the same colour at any instant) |
| `DriftSeconds` | 0 = static. Otherwise the gradient phase advances one full cycle per this many seconds. A drifting two- or three-colour gradient **is the traveling wave**; a drifting uniform base is a slow colour cycle ("slowly evolving") |
| `DriftDirection` | `ProgressionMode` Forward / Reverse (PingPong = sweep and return) |
| `Level` | [0,1] base brightness as a fraction of its colour (colour toward black). Lets the base sit low so an animation pops, without touching Stage's master |

A *static* gradient runs A (zone 0) to B/C (zone 7), open at both ends. A *drifting* gradient is cyclic
(A→B→C→A) so it can drift without a seam. Both are sampled at the eight zone centres.

**Animation** — one parametric runner over the base. The earlier candidate list (Chase, Alternating, Ripple,
Build & Release, Scatter, Pulse, Sparkle) collapses to **one engine with parameters**, because they share a
structure: *a cursor chooses which zones are active each step; an active zone is lit and then decays.*

| Field | Meaning | Looks it produces |
|---|---|---|
| `Heads` | Cursors at once (1–4). Sequential heads are spaced `8 ÷ Heads` apart | 1 = chase; 2 = ripple-pair / crossing; 4 spaced 2 = **odd/even alternating** |
| `Width` | Contiguous zones per head (1–8) | 1–2 = chase; 2 with 2 heads spaced 4 = paired blocks; 8 = whole bar → **pulse** |
| `Decay` | Steps over which an active zone fades to the base. 0 = on only while active | 0 = hard chase; 2–4 = comet trail; <1 with Width 8 = pulse; short + random = **sparkle** |
| `Occupancy` | `Head` (only the head) · `Build` (zones the head has passed stay lit until the cycle ends) · `BuildRelease` (build, then release in the same order) | Build & Release |
| `Order`, `Direction`, `Mirror`, `Opposed` | Spatial traversal — §4.5 | direction, ripple, dual, crossing, random, scatter |
| `Colour` | `Primary` · `Secondary` · `Accent` · `Dark` | accent colour, or a moving shadow on a lit base |
| `Strength` | [0,1] | 1 = replace; <1 = blend |
| `Motion` | `Stepped` · `Smooth` | §4.6 |
| `Timing`, `StepBeats`, `StepBars`, `StepSeconds` | The existing triple | §4.6 |

**Composition.** For zone *z* with base colour `b_z` and animation heat `h_z ∈ [0,1]`:

```
out_z = Lerp(b_z, X, h_z × Strength)        X = the animation colour, or black for Colour = Dark
```

* **Replace** is `Strength = 1`; **Blend** is `Strength < 1`; **Dark** is `X = black` — the animation extinguishes
  zones, i.e. a moving shadow on a lit base, which on a curtain is a distinct and useful look.
* Where `h_z = 0` the base is untouched, so the **background stays visible where the animation is inactive** with no
  extra rule.
* The result is always exactly eight colours. There is no stack, no graph, no third layer: one Base, at most one
  Animation, one formula.

`Lerp` toward black or toward an animation colour of the same hue family is an RGB lerp (value scaling keeps hue);
colour-to-colour blends in the *Base* use `Blend` (§4.7).

**Parameters, not enum values.** The taxonomy deliberately has no `Chase`, `Ripple`, `Alternating`,
`BuildRelease`, `Scatter`, `Pulse` or `Sparkle` members. They are **named presets** (`PixelBarPresets`, data that
fills the record, never a limit — the `WashPresets` convention) that Studio offers by name:

| Preset | Parameters (everything else default) |
|---|---|
| Chase | Heads 1, Width 1, Decay 0–2, Forward |
| Comet | Heads 1, Width 1, Decay 4 |
| Ripple | Mirror, Heads 1, Width 1, Decay 2, Reverse (inside → outside) |
| Crossing | Heads 2, Opposed |
| Alternating (odd/even) | Heads 4, Width 1, Decay 0 (each step moves every head one zone) |
| Build & Release | Occupancy BuildRelease, Width 1 |
| Scatter | Order Random, Heads 2–3, Width 1, Decay 1–2 |
| Sparkle | Order Random, Heads 1–2, Width 1, Decay 2–3, short step |
| Shuffle fill | Order Shuffle, Occupancy BuildRelease |
| Pulse | Width 8, Decay < 1, Stepped |

**Why not Pulse, Wave or Sparkle as their own kinds?** Pulse is a runner as wide as the bar with a decay shorter than
a step. Sparkle is a random runner with a short decay. **Traveling Wave is not an animation at all**: it is a Base
gradient with `DriftSeconds` set — it is continuous colour movement, not an activation. (Pulse is *not* the same as
Motion's existing **Pulsation** intensity rule: Pulsation moves the master dimmer inside Stage's band; Pulse here
mixes an *animation colour* over the base. They compose.)

### 4.5 Spatial traversal [P]

Four ideas the brief lists together are distinct, and are modelled separately:

* **Direction** — which way time moves the cursor.
* **Ordered traversal** — the sequence of zones the cursor visits.
* **Symmetrical activation** — whether both halves of the bar are driven together.
* **Pattern geometry** — the shape lit at the cursor (`Width`, `Heads`, `Occupancy`).

The traversal is four small parameters:

| Parameter | Values | Notes |
|---|---|---|
| `Order` | `Sequential` · `Random` · `RandomWalk` · `Shuffle` | How the cursor picks its next zone. Sequential walks the zones in order; Random picks uniformly without an immediate repeat; RandomWalk moves ±1 (bouncing at the ends); Shuffle visits all eight once in a random permutation, then reshuffles |
| `Direction` | `Forward` · `Reverse` · `PingPong` (`ProgressionMode`) | Applies to Sequential and RandomWalk's drift bias; ignored by Random/Shuffle |
| `Mirror` | bool | Folds the bar about its centre so zones *i* and *7 − i* are one position. A cursor then runs in both halves at once. Position 0 is the **outer** pair, so Forward = **outside → inside** and Reverse = **inside → outside** |
| `Opposed` | bool | A second head travels the opposite way on the same line. With `Heads = 2` this is the **crossing** |

How each requested traversal falls out, so no enum value is redundant:

| Requested | Expressed as |
|---|---|
| Left → Right / Right → Left | Sequential, Forward / Reverse |
| Inside → Outside / Outside → Inside | Mirror + Reverse / Forward |
| Ping Pong | Direction PingPong (bounces at the ends; the end zone is visited once per turn) |
| Dual Inward / Dual Outward | Mirror + Forward / Reverse (a single head, mirrored) |
| Crossing | Heads 2 + Opposed |
| **Alternating Ends** | **Retained as its own `Order` value (operator decision 2026-10-26).** One head hopping 1 → 8 → 2 → 7 → 3 → 6 → 4 → 5, which is neither PingPong (a sweep) nor Opposed (two heads on one line) |
| Odd / Even | **Geometry, not traversal**: Heads 4, Width 1 (§4.4); every step moves each head one zone |
| Circular / Wrap | The default: Forward and Reverse wrap; PingPong is the only bounce |
| Random · Random Walk · Shuffle | `Order` |

Applicability:

| | Sequential | Random | RandomWalk | Shuffle | Mirror | Opposed | PingPong | Occupancy Build |
|---|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|
| Head (chase, comet, ripple, pulse) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ (Heads ≥ 2) | ✓ | — |
| Build / BuildRelease | ✓ | — | — | ✓ (fills in random order) | ✓ | — | — | ✓ |
| Base drift | direction only | — | — | — | — | — | ✓ (sweep and return) | — |

The UI hides or disables combinations marked "—" rather than letting them produce undefined looks.

### 4.6 Timing and state [P]

**Two independent clocks.** Base and Animation do not share timing.

* **Base drift** is continuous and wall-clock: phase advances by `deltaSeconds ÷ DriftSeconds` each tick. It is
  deliberately **not** beat-synchronised — a 30-second colour drift should not hiccup when the beat tracker loses
  lock — and it uses no `StepClock`.
* **Animation** reads the shared `MusicalClock` through its own `StepClock` (Beat / Bar / Timer, with the existing
  fallback to the last-heard tempo, or 120 BPM if none has been heard).
  * **Stepped:** the head jumps to the next position each step.
  * **Smooth:** the head position is continuous, moving one zone per step interval, so a beat-locked head still
    arrives on the beat; heat is a triangular kernel of half-width `Width` around the position. Smooth is likely to
    look better on a curtain (§4.9) but is unverified, so it is implemented and its default left to the hardware pass.

**State.** One small state object in `MotionEngine`, kept across profile retunes in place and across a Vibe switch
exactly as `_lensState` is:

```
basePhase (float)          step counter (long)        head positions (per head)
direction (+1/−1)          shuffle bag + index        random-walk position
last-activated step per zone (for Decay)               its own System.Random from the engine's seeded stream
```

Randomness comes from the `Random` already passed to `MotionEngine`, so seeded tests are deterministic. Nothing
here reads a wall clock.

**Who owns what** (the three things that are easy to conflate):

| Concern | Owner | Notes |
|---|---|---|
| Palette regeneration (new Primary/Secondary/Accent), and blending between looks | **Transition / Color** | Motion only reads the live blended palette; gradient anchors are role *references*, so the colours move and the pattern keeps its shape |
| Spatial colour movement (base drift, cursor, decay) | **Motion** | Continuous or on the musical grid |
| Pattern regeneration (choosing a different animation) | **Motion**, and only in the deferred generative layer (§4.10); until then a pattern changes only when the Motion profile does (Vibe change or operator edit) | Transition does not regenerate Motion patterns; it blends Stage and Color only |

Nothing in this model puts timing in the Color Engine.

### 4.7 Colour interpolation for RGBWA+UV [P]

* **Three roles, no new hues.** Anchors are Primary/Secondary/Accent. A gradient is a blend *between* them. Motion
  assigns roles, interpolates between them and moves the result; it generates no unrelated hue and adds no palette
  role. (This is a deliberate extension of Motion's remit from "picks among the three colours" to "blends between
  them"; Color is unchanged.)
* **Where:** in semantic RGB, before the renderer. `ColorMath.DecomposeToRgbwa` is continuous (no hue lookup, no
  seams), so any smooth RGB path becomes a smooth emitter mix, and **the renderer remains solely responsible for
  W/A**. Motion never asks for "white" or "amber".
* **HSV path (default).** `RgbColor.LerpHsv` keeps saturation and value across the blend, so a Primary→Secondary
  gradient stays vivid — what a saturated DJ palette wants. Properties verified in code: shortest hue path; an
  achromatic end borrows the other end's hue; an exactly-180° pair resolves deterministically to the increasing-hue
  direction.
* **RGB.** Straight lerp passes through desaturated midpoints (red→cyan is mid-grey). On this fixture that midpoint
  is mostly the White emitter, so it reads as a pale band. Offered for a deliberately pastel look, not the default.
* **Complementary and split palettes.** In a Complementary palette the Accent sits at +90° from the Primary, i.e.
  exactly on the HSV path to the Secondary, so a three-colour gradient Primary→Accent→Secondary is the *same* hue
  walk with a labelled midpoint. For Triadic and Analogous palettes the three-anchor form makes the route explicit
  rather than leaving it to the shortest path.
* **Intensity.** Fading toward black and toward an animation colour use RGB lerp (equivalent to value scaling, hue
  preserved). Per-zone intensity is carried in the colour value because `FixtureIntent` has no per-zone dimmer
  (§4.8).

### 4.8 What stays outside Motion [V]

* No independent White, Amber or UV per zone from Motion; no per-zone strobe (the strobe channel is global); no
  hardware macros (not present in 50CH mode).
* `SegmentUv` stays a Rig/operator facility. If Motion ever authored it, the renderer's `SegmentUv[i] ?? UV` would
  silently override Effects' scalar UV for those zones; that precedence must be decided first (Q7 below).

### 4.9 Optical considerations for a bar behind curtains, aimed upward [P — hypotheses, not measurements]

**Nothing in this section has been observed.** The fixture has not arrived. Statements are optical predictions from
published figures and geometry, each tagged with the check that would confirm or refute it (§8). Known inputs: 30°
beam angle (the manual does not say full or field angle), 24 × 18 W RGBWA+UV LEDs in eight groups of three, recess
about 50 cm deep, aimed up a sheer window-wall curtain. **The manual gives no dimensions**, so zone pitch is unknown;
the arithmetic below uses a labelled assumption.

* **H1 — beams overlap heavily and increasingly with height.** A 30° beam is about `0.54 × r` wide at distance `r`:
  ≈ 27 cm at 0.5 m, 54 cm at 1 m, 107 cm at 2 m. If the zone pitch is of the order of 12 cm (an *assumption*, by
  analogy with 1 m-class bars), a zone's footprint spans roughly 2 neighbours at 0.5 m and 4–9 by 1–2 m. Prediction:
  zone boundaries are crisp only near the bottom of the fabric and merge higher up. **Consequence for design:**
  single-zone, hard-edged looks (Width 1, Decay 0) will read as a soft vertical smear; Width ≥ 2 or a Decay trail
  will be more recognisable; **gradients and slow drifts are the strongest looks** because the optics already
  produce them.
* **H2 — hotspots near the bottom, falling off with height.** Near-field illuminance falls roughly with the square of
  distance, so the lowest portion of the fabric is brightest and most saturated. Prediction: the bottom edge looks
  like a row of coloured pools; the upper fabric a blended wash. Base `Level` and Stage's ceiling are the controls,
  and the room-brightness budget (M1) already counts the bar.
* **H3 — a base is essential, not decorative.** With nothing under an animation, dark zones leave dark vertical
  stripes on the fabric. A low, continuous base fills them. This is the main argument for **Base + Animation over a
  single pattern**, and why `Level` exists.
* **H4 — layering is worth exactly one layer.** One accent moving over a base provides contrast the eye can follow
  at party distance; a second moving layer on a medium that blends neighbours would likely turn to mush. This
  supports the single-Animation limit.
* **H5 — fast patterns lose their shape.** At 128 BPM a head moving one zone per beat crosses the bar in about
  3.75 s — clearly a chase. Steps much below ~150 ms may read as shimmer rather than motion, and Decay blurs
  further. Prediction: Sparkle works as texture, not as recognisable movement; chases want beat or half-beat steps.
* **H6 — Smooth beats Stepped on fabric.** Because adjacent beams already blend, a continuously moving soft head
  may look better than hard steps. Unverified; hence the hardware pass sets the default.
* **H7 — low-level behaviour.** At 8-bit PWM a base at 10% of a mid-brightness colour is a handful of counts per
  emitter, and W/A are derived from RGB — dim colours may show stepping or uneven W/A balance, and the Stage
  preview's perceptual gamma (`ToDisplayLevel`) will not match what the fabric shows. The manual documents no
  activation threshold (the LM80 needed one), so this needs looking at.
* **H8 — the recess and fabric change colour.** Fabric colour, weave and distance will tint and wash out saturated
  colours differently from what the Stage card shows; UV on a white or light fabric may fluoresce strongly or not
  at all.

### 4.10 Generative choreography — recommendation: defer [P]

The Spider's generative system (`SpiderChoreographyMachine` and `SpiderChoreographySettings`) is a state machine
that picks a *plan* from pools (families, colours, colour modes, density range, build/release styles) and runs it
through Build → Hold/Move → Release with soft lifetimes — about 480 lines plus a large settings record. The bar
could use the same idea: pools of allowed shapes, traversals, density, decay and roles, a lifetime and hold
duration, and regeneration.

**Not in M2.** Reasons: (1) it needs the looks to exist and be judged before it can choose among them well;
(2) the fixture has not been seen lit, and every parameter range would be a guess; (3) CLAUDE.md asks for
explicitness over speculative abstraction. **But M2 is designed so it is purely additive:** `PixelBarSettings` is
exactly a fully-specified *plan*. A later `PixelBarChoreographySettings` would hold pools and ranges and *emit* a
`PixelBarSettings` on a regeneration clock, the way the Spider machine's `Plan` is consumed — nothing in the M2
record or engine changes.

What carries long-party variety **without** a machine, in M2:

* Base drift (continuous, never repeating on the animation's grid);
* stochastic `Order` (Random, RandomWalk, Shuffle) and `Scatter`/`Sparkle` presets;
* Stage's per-look rolled colour (a Solid base with `RoleA = null`), and Color's own regeneration under it;
* a catalog of several bar profiles across the 32 Vibes' Motion profiles (creative work, after the hardware pass).

Add the generative layer (**M5**) only if, after the hardware pass and a real catalog, long sessions still read as
repetitive.

### 4.11 Palette change, handover and suppression [P, with [V] baselines]

* **Palette change mid-pattern:** automatic — colours are recomputed each tick from the live blended palette from
  role *references*; geometry is unaffected. Decay and heat are stored in step terms, not colours.
* **Vibe handover [V baseline]:** `_motionOverride ?? _vibe.Motion` switches instantly; Motion is not cross-faded
  (Spider arms are *held*, which is a mechanical need). For the bar, if the new Vibe leaves it active, the base and
  animation **change at once** while dimmer and palette ease. If the bar appears or disappears, Stage's dimmer fade
  hides the change. M2 matches this; a **cross-fade of the eight output colours** during a forced blend is an
  optional, later change and needs `ShowDirector` involvement (it owns the blend progress).
* **Phase continuity:** base phase and step counters survive retunes in place and Vibe switches (the engine keeps
  one state), so a Vibe change does not restart a drift from zero unless the new profile removes it.
* **Suppression / modulation:** unchanged. `Suppression` makes the whole bar inactive; level rules scale the master;
  zone-level darkness is a pattern output (`Colour = Dark`, or `Base = Off`).
* **No music:** Timer mode ignores audio; Beat/Bar fall back to the last-heard tempo.

---

## 5. Studio UX — M3 (revised)

> **Superseded 2026-10-26:** no sixth tab — see M3 in §6. Pixel Bar authoring goes into Motion Lenses and Choreography.

* **Stage:** unchanged since M1.
* **Motion:** add Level-3 capability **PIXEL BAR**, making **six** tabs: Intensity · Washes · Movement · Lenses ·
  Choreography · Pixel Bar. The strip scrolls sideways rather than clipping (`NavStrip`), and at the approved
  95% / 70-30 window on a 1440p display six tabs fit with room to spare. **No navigation redesign.** If it ever
  crowds, the specific lever is shortening labels ("Choreography" is the widest).
* **Workspace: three flat sections**, each an `EngineCardStyle` card like the rest of Motion, laid out in the
  Colour tab's two-column rows to avoid scrolling (the three together are an estimate of about 700 px against roughly 900 px free
  under the header on a 1440p window):

  1. **Base** — Source (Off · Solid · Gradient) as a segmented control; the role anchors as three small role
     selectors (A, B, optional C; "Stage's colour" for a Solid A); Blend (HSV · RGB; shown only for Gradient);
     Spread; Drift (off, or seconds per cycle, plus direction); Level.
  2. **Animation** — a **preset** picker first (None · Chase · Comet · Ripple · Crossing · Alternating · Build &
     Release · Scatter · Sparkle · Pulse), then the parameters it set, editable: Heads, Width, Decay, Occupancy;
     Traversal (Direction segmented, Order, Mirror, Opposed); Colour (Primary · Secondary · Accent · Dark) and
     Strength; Motion (Stepped · Smooth). Choosing a preset *fills* the controls; editing any of them leaves the
     preset picker on "Custom". Combinations marked "—" in §4.5 are hidden or disabled.
  3. **Timing** — Beat · Bar · Timer and the step value, the same row the Washes and Lenses cards use. (Base drift
     has its own seconds control in section 1 and is not part of this row.)
* A caption states ownership: "Stage decides whether the bar is lit and how bright; this decides what its eight
  zones show."
* **Reuse:** `MotionRows<T>` and the existing timing-row helpers; the Washes and Choreography cards are the
  templates. The preview is the Stage card, which already draws per-zone colours from `RigFrame`, so no new preview
  control is needed.
* **Tuned / Reset / promote** are automatic: `ProfileValues` compares the new record by reflection, and
  `ProfileSource` emits nested records, scalars and enums with no new case (so the record is built **only** from
  scalars, enums and nested records — no role *lists*). One clause in `Describe(MotionProfile)` makes promoted
  source read, for example, "Pixel Bar gradient Primary→Accent→Secondary drifting 30 s with a comet".

---

## 6. Dependency-ordered milestones

Each milestone ends at an **explicit stop for review**. M2 should not start before the approvals in §10.3 and the demonstration mapping (§9) have had
a chance to change the M2/M3 scope; **M1 is independent of it** and could proceed first.

### M1 — Stage support

> **Implemented (uncommitted, awaiting review).**
> - Studio's Stage and Motion-Intensity rosters now offer the Pixel Bar (`PB`); the existing fixture editor needed no
>   change (it has no Lens Roles section for the bar). Roster chips narrowed from 47 to 42 px (5 px padding) because
>   ten chips no longer fit the 30% panel.
> - `RoomBrightnessBudget.PixelBarWeight` (**provisional 2.0** — LED-count ratio to a wash, uncalibrated); the bar is
>   governed; contribution is per zone from `SegmentColors` (or `Color`) plus a per-zone UV share; Studio has a
>   Pixel Bar weight row and the effective-weights readout lists it.
> - `ProfileSource` emits `IReadOnlyList<PaletteRole>` (see §1.3), with regression tests, plus tests emitting a Stage
>   profile that names the bar and a budget carrying a bar weight and override.
> - **Deviations from this plan:** (1) the `ProfileSource` defect was silent wrong output, not an exception; (2) three
>   existing budget tests changed because the rig's total weight rose by 2.0 — the whole-rig-is-1.0 test now
>   includes the bar, the total-weight expectation gained its 2.0, and the release test's arbitrary "clamp below
>   0.6" bound became "exactly limit over estimate"; (3) the chip narrowing above. `StageEngine` is unchanged and the
>   golden hashes are unchanged.
> - **Still open:** calibrate the weight against a wash on the rig (Q11). Q5 stands as decided: weight added, the
>   normalisation shift documented and tested.

* **Scope.** Studio can select and edit the Pixel Bar in Stage and in Motion's modulation roster; the bar takes
  part in the room-brightness budget; Stage lighting works as a single fixture.
* **Likely files.** `FixtureRoster.xaml.cs` (stage families), `StageEngineControl.xaml.cs` (`_allFixtures`),
  `MotionEngineControl.xaml.cs` (`_allFixtures`), `RoomBrightness.cs`, `Models/Profiles.cs`
  (`RoomBrightnessBudget`), `StageEngineControl.Budget.cs`, `Specs/Show/03-Engines.md`, `Specs/07-Profiles.md`.
* **Depends on.** Nothing (Phase 1 is in).
* **Acceptance.** (1) The bar's chip appears in Studio Stage; enabling it and setting Min/Max/Baseline/Ceiling and
  colour weights lights the bar as a solid palette role, within its envelope. (2) With the budget on, the bar
  contributes and is scaled; with it off nothing changes. (3) The 32 Vibes' golden hashes and every catalog output
  are unchanged. (4) Tuned/Reset/emit work for a Stage profile naming the bar.
* **Automated tests.** Stage participation/envelope for the bar; `RoomBrightness` contribution (solid, per-zone
  mixed, dark, UV share) and enforcement scale; roster-mode membership (UI tests); emit round-trip of a Stage
  profile naming the bar (and, if `LensRoles` stays out of scope, a test documenting that); golden unchanged.
* **Physical validation.** Bar lit solid in each role; compare its brightness with the washes at equal Stage level
  to set `PixelBarWeight`; confirm the budget keeps the room under the chosen ceiling with the bar lit.
* **Stop point.** Review the budget weight and normalisation choice (Q5) before any Motion work.

### M2 — Motion: Base + Animation (revised 2026-10-26)

> **Implemented 2026-10-26 and committed (`76d7d19`, `Aurora: Add Pixel Bar spatial color animation engine`).**
> - `PixelBarSettings` (`PixelBarBase` + optional `PixelBarAnimation`) as `MotionProfile.PixelBar`; pure `PixelBarPatterns`; stateful `PixelBarRunner`; `MotionEngine.ApplyPixelBar` between the Spider scopes and intensity modulation; `PixelBarPresets` (11 looks, data only); a `Describe(MotionProfile)` clause. No catalog profile or Vibe uses it.
> - **Differs from the plan above:** (1) *Alternating Ends* is an `Order` value, per the operator's 2026-10-26 decision. (2) `Spread` defaults to 8 and means the anchors' span (static: open ramp A at zone 0 to the last anchor at zone `Spread − 1`; drifting: the cyclic period). (3) `Smooth` is a linear crossfade between this step's zone set and the next, so it works for every order, not just sequential ones; a stochastic order draws one set ahead. (4) `Decay` below one step fades in continuous time (that is what makes *Pulse* pulse); a decay of a step or more drops one notch per step when Stepped. (5) Motion does **not** write `Color` (the plan said zone 0); the Spider scopes do not either, and the renderer reads `SegmentColors`. (6) The runner's random stream is seeded from the engine's lazily, so profiles without a stochastic order leave the Spider choreography's seeded sequence untouched (tested).
> - **Validation added before commit:** random decisions are made once per step with one step of look-ahead, so a seed gives one traversal sequence whatever the tick rate, Stepped or Smooth, and across beat-lock loss; an animation that is absent (gradient-only, no bar profile) resets the runner so it returns clean; transitions between very different configurations draw nothing from the engine stream except one lazy seed.
> - **Tests:** `PixelBarMotionTests` (68): invariants, base maths, geometry for every traversal, decay/build, seeded stochastic orders, composition, palette change, Beat/Bar/Timer and the tempo fallback, Smooth, suppression and modulation order, room budget, `ProfileValues`/`ProfileSource`, and a synthetic golden. The 32 Vibe goldens are untouched.
> - **Not verified:** how any of it looks on curtains. Defaults (Smooth vs Stepped, Decay, Width, Strength, drift speed) are provisional until the fixture is lit (§8.1).

* **Scope — implement immediately.**
  * `PixelBarSettings` / `PixelBarBase` / `PixelBarAnimation` records and `MotionProfile.PixelBar` (§4.3–4.4), built
    only from scalars, enums and nested records.
  * `PixelBarPatterns`: pure functions for the base gradient field (Off, Solid, Gradient 2- and 3-colour, `Spread`,
    `Drift`, `Level`, `Blend` HSV/RGB), the runner's per-zone heat (`Heads`, `Width`, `Decay`, `Occupancy`,
    `Order` Sequential/Random/RandomWalk/Shuffle, `Direction`, `Mirror`, `Opposed`), and the composition formula
    (`Colour`, `Strength`, Dark).
  * `MotionEngine.ApplyPixelBarAnimation` and one state object (§4.6); Stepped **and** Smooth motion; timing via the
    shared `MusicalClock` / a per-consumer `StepClock`.
  * `PixelBarPresets` as data (Chase, Comet, Ripple, Crossing, Alternating, Build & Release, Scatter, Sparkle,
    Shuffle fill, Pulse — §4.4). Presets are authored **parameter sets**, not behaviour.
  * `Describe(MotionProfile)` clause; equality and emission verified (no new `ProfileSource` case needed).
  * **Synthetic profiles in tests only.** No catalog Motion profile and no Vibe changes.
* **Deferred (do not build in M2).** The generative layer (M5); cross-fading the eight colours across a Vibe
  handover; any per-zone White, Amber or UV from Motion; glide/ease between steps; a second animation layer;
  tempo-locked Base drift; role *lists* in the record. Default values for `Smooth`, `Decay`, `Width`, `Strength`
  and drift speed are provisional and are set after the hardware pass.
* **Likely files.** `Models/Profiles.cs`; new `Engines/PixelBarPatterns.cs` and `Catalog/PixelBarPresets.cs`;
  `Engines/MotionEngine.cs` (one call + state); `ProfileSource.cs` (`Describe` only); `Specs/Show/03-Engines.md`,
  `Specs/07-Profiles.md`. **No change** to `WashPatterns`, `SpiderPatternGenerator`, `AdvanceLensPhase`, Stage,
  Color, Transition or Effects.
* **Depends on.** M1 (done). Nothing else.
* **Automated acceptance criteria.**
  1. **Invariants:** every producer returns exactly eight colours with every channel in [0, 1]; the engine never
     activates a fixture Stage left inactive; `PixelBar == null` leaves every output byte-identical (all golden
     hashes unchanged).
  2. **Base:** hand-computed values — Solid; static two- and three-colour gradient endpoints and midpoints for both
     `Blend` modes (e.g. zone 0 = A, zone 7 = B, zone 3 is the t = 3/7 blend); `Level` scales toward black keeping
     hue; `Off` is black; a drift of `DriftSeconds` returns to the identical output after exactly one cycle and is
     seamless across the wrap; Forward and Reverse mirror; PingPong turns at the ends.
  3. **Runner geometry:** head positions for Forward / Reverse / PingPong at stated steps; `Mirror` output is
     symmetric about the centre at every step; `Opposed` with two heads crosses at the expected step; `Heads`
     spacing (Heads 4 gives odd/even); `Width` wrap; `Decay` fades linearly over the stated number of steps;
     `Occupancy` Build and BuildRelease sequence lengths and ends in darkness (or full) as specified.
  4. **Stochastic order:** Random never repeats a zone twice running; RandomWalk moves at most one zone and stays in
     range; Shuffle visits all eight exactly once per eight steps then reshuffles; all are reproducible from a seed
     and differ between seeds.
  5. **Composition:** `Strength 0` returns the base exactly; `Strength 1` replaces on fully active zones; `Dark`
     darkens only active zones; zones with zero heat equal the base.
  6. **Colour:** a palette change mid-run changes colours and not geometry; a Complementary palette's Primary →
     Accent → Secondary gradient equals the Primary → Secondary gradient (the hue-path coincidence in §4.7).
  7. **Timing:** Beat, Bar and Timer steps land on the expected ticks; unlocking the beat falls back to the
     last-heard tempo and relocking resumes without a double step (same fixtures as `MusicalSteppingTests`);
     Smooth reaches each zone on the step boundary.
  8. **Composition with the rest of Motion:** intensity modulation composes (level scales, colours untouched);
     `Suppression` makes the whole bar inactive; Stage's band and ceiling still bound the master; the room budget
     counts an animated bar below a solid one (M1's contribution function applied to the pattern's output).
  9. **Plumbing:** `ProfileValues` equality, Tuned detection, `ProfileSource` emission (and that the emitted source
     rebuilds an equal profile) and `Describe` text for a bar profile; **new synthetic golden** for one profile so
     later edits cannot drift it silently.
* **Physical validation (after the fixture arrives; none blocks M2).** §8 items H1–H8 (beam overlap, hotspots,
  base-fill, layering, speed legibility, Smooth vs Stepped, low-level behaviour, fabric tint), and the default
  values listed above.
* **Stop point.** Review the implemented parameter set and presets against the demonstration mapping (§9) before any
  Studio work.

### M3 — Studio Motion authoring: PIXEL BAR (revised 2026-10-26)

> **Superseded 2026-10-26 (operator decision).** There is **no sixth tab** and no separate PIXEL BAR workspace. Pixel Bar authoring is added to the existing Motion capabilities: **Lenses** gets a Spiders / Pixel Bar target selector (Base, gradient anchors, HSV/RGB, level and drift, animation preset, colour role, Heads / Width / Decay / Strength, traversal and direction, Beat / Bar / Timer, Stepped / Smooth); **Choreography** gets Pixel Bar as a separate target for authored sequencing and coordination, without duplicating the Lenses editor. Spider authoring and the five existing tabs are unchanged. The text below describes the superseded tab design and is kept for the controls it lists. The Lenses / Choreography split and any choreography behaviour beyond M2 will be proposed at the start of M3.

> **Implemented 2026-10-26 and committed in Motion → Lenses; refined after the first review.** Two enable states, kept apart: the card header decides whether Motion authors the bar at all (off: Stage's normal solid colour), the Animation section's own Enabled decides whether a pattern runs over the Base (off: Base alone); neither clears the other's settings. Base shows only the controls of its source (Off: none; Solid: colour, Level; Gradient: From, To, Through, Blend, Spread, Drift, Level) and keeps hidden values. Animation is grouped Pattern, Traversal, Appearance, Timing under one heading. `Controls/Show/MotionEngineControl.PixelBar.cs` (new), a target selector and Pixel Bar panel in `MotionEngineControl.xaml`, `PixelBarPresetMatching` / `PixelBarRules` in `Catalog/PixelBarPresets.cs` (pure, tested), `Group` / `Pair` and a `compact` slider in `MotionRows.cs`. Presets load the shape only; Choreography is untouched (Spider-only until M5). The whole editor fits the 70/30 panel at the 95% window without scrolling, with every group visible.

* **Scope.** The sixth Motion capability, **PIXEL BAR**, with Base / Animation / Timing as in §5: preset picker that
  fills editable parameters, "Custom" state, applicability gating from §4.5, load / edit / Tuned / Reset / promote.
* **Likely files.** `MotionEngineControl.xaml(.cs)` and a new `MotionEngineControl.PixelBar.cs` partial (mirroring
  `…Washes.cs` / `…Choreography.cs`); `Specs/08-UI.md`, `Specs/UI/05-Pages.md`.
* **Depends on.** M2.
* **Acceptance.** Every field of the record is editable and round-trips through Tuned / Reset / promote; choosing
  a preset fills exactly its parameters and any edit marks it Custom; disabled combinations cannot be selected;
  layout holds at the approved 95% window and 70/30 split with no nested scrolling at 1440p; six tabs fit; no change
  to the other five tabs.
* **Automated tests.** Pure-logic tests for the preset→parameter mapping, the "is this preset?" detection and the
  applicability rules (these live in a testable helper, not in the control); the rest by screenshots, as for earlier
  Studio work.
* **Physical validation.** The operator walks every control against the lit bar.
* **Stop point.** UX review.

### M4 — Integration validation

> **Revised 2026-10-26 (operator decision) — M4 is Effects → UV.** Pixel Bar joins the existing UV capability: **Pixel Bar UV** (UV across all eight zones, RGBWA optionally suppressed for UV-only light, configurable intensity, other fixtures independent) and **Full Room UV** (the bar is an eligible fixture; existing precedence and darkening behaviour preserved). Lasers stay a separate capability — no combined Pixel Bar UV + Lasers preset; they coexist through existing composition. Effects owns UV; Motion generates no per-zone UV; manual overrides keep precedence; Blackout always disables Pixel Bar UV. The bar is **not** added to white-strobe bursts. UV intensity and curtain fluorescence remain uncalibrated. Q7–Q9 below are resolved by this.

> **Implemented 2026-10-26 (uncommitted, awaiting final review).** Effects → UV only, one behaviour for all seven UV fixtures (WL, WR, L1, L2, R1, R2, Pixel Bar): `UvProfile.UvOnlyNames` (generic, by name), applied in `ShowDirector.WithUv` (colour and every SegmentColors zone faded to black, dimmer to full, `SegmentUv` cleared). Studio: one checkbox per fixture laid out like the rig, plus one global **UV Only** (`UvSelection`). Catalog: **Pixel Bar UV** (bar, UV Only, 50%) and **Full Room UV** (six washes + bar, UV Only, 50%, Spot and Spiders dark); the older wash profiles are additive. Stage: the Pixel Bar card shows `UV nn%` like a wash; the per-zone violet bars were removed. Q7 resolved (UV via Effects only), Q9 resolved (Full Room includes the bar); Q8 unchanged (white strobe excludes the bar). Existing precedence kept: Effects after Motion; Manual replaces the final intent; Blackout replaces everything. Tests: `PixelBarEffectsTests` (27). Hardware: UV level, fluorescence and dimmer-scales-UV are unmeasured (BACKLOG item 9).

* **Scope.** Transition, Effects and manual-override behaviour with the pattern running; resolve the Effects
  decisions (UV, strobe, Full Room); representative synthetic profiles; regression suite; documentation.
* **Likely files.** `ShowDirector.cs` (`ApplyEffects`), `Catalog/Profiles/UvProfiles.cs` (only if the operator
  approves the bar joining a UV profile), tests, specs.
* **Depends on.** M1–M3 and the Effects answers (Q7–Q9).
* **Acceptance.** (1) Forced handover with the bar active: dimmer and palette ease, pattern changes cleanly, no
  frame with a stale or out-of-range zone. (2) Independent Color/Stage cadences: the pattern keeps running while
  only one layer regenerates. (3) Blackout and Suppression darken the bar with no residual zones. (4) Manual
  override wins and releases cleanly. (5) Effects behave as decided. (6) All Vibes unchanged.
* **Automated tests.** Handover/cadence/blackout/override scenarios on a rig including the bar; effects precedence;
  budget with the pattern running; full-suite golden.
* **Physical validation.** 10–15 minute soak with music: pattern readability from the room, smoothness, brightness
  against the washes, Strobe/UV on the real unit, thermal behaviour of a 24 × 18 W LED source (120 W listed supply) under a long party.
* **Stop point.** Operator sign-off before any catalog Vibe uses the bar.

### M5 — Generative Pixel Bar choreography (deferred; do not start before the hardware pass)

* **Scope.** A `PixelBarChoreographySettings` of pools and ranges — allowed Runner presets or parameter ranges
  (Heads, Width, Decay, Occupancy), allowed `Order` / `Direction` / `Mirror` / `Opposed` combinations, density,
  lifetime, hold duration, allowed animation colours and strength — and a small machine that **emits a
  `PixelBarSettings` plan** on a regeneration clock. It replaces nothing: it feeds the M2 engine a plan, the way the
  Spider machine feeds its consumer.
* **Gate.** Build it only if, after the fixture is lit and a real catalog of bar profiles exists, long sessions
  still read as repetitive. Every pool and range would otherwise be a guess.
* **Depends on.** M2–M4 and physical validation.
* **Acceptance (when authorised).** Seeded determinism; pools respected (nothing outside them is ever chosen);
  lifetime and hold respected; regeneration never produces a frame with a non-8-zone result; no timing enters the
  Color Engine.
* **Stop point.** Operator decision to proceed after the hardware pass.

---

## 7. Transition and Effects integration

| Concern | Finding | Needed? |
|---|---|---|
| Palette change under a running pattern | Follows automatically (§4.7) | No change |
| Independent Color/Stage cadences | Motion reads the live palette each tick and Stage's activity; neither clock restarts it | No change |
| Forced handover | Pattern geometry snaps at the instant the new Motion profile applies; dimmer/palette ease. Same as lens animation | Measure on rig; cross-fade optional (Q13) |
| Blackout | Covered | No change |
| Motion suppression | Whole bar inactive; zone-dark is a pattern output | No change |
| Room budget | Needs the bar (M1) | Yes |
| Manual overrides | Covered | No change |
| **UV** | Name-based; a `UvProfile` that lists `"Pixel Bar"` sets scalar `UV` (and force-lights a dark bar at dimmer 1 — an all-UV "blacklight bar" over black colour) | Decision (Q7). Also: `SegmentUv`, if ever authored by Show, would silently override this scalar |
| **Strobe** | Wash-only by `isWash`. The hardware strobe is global, so a bar would strobe whole. A white-strobe burst *replaces the intent* (`Color = White`, no `SegmentColors`), so the bar would flash solid white | Decision (Q8) |
| **Full Room UV** | Darkens Spot and Spider by profile id; the bar is not included | Decision (Q9) |

**No new Transition or Effects controls are proposed.** The decisions above are routing choices inside existing
effects, not new surface.

---

## 8. Validation

**Automated (all milestones).** Keep `GoldenRegressionTests` intact: the 32 recorded hashes pass on the Spider C
test rig and the active-rig set pass; a Motion change that does not touch the bar must leave both unchanged. Add a
synthetic-profile golden for the bar in M2 so later edits cannot drift it silently. `PixelBarShowTests` already pins
"dark unless named" and must keep passing.

**Physical (cannot be done until the fixture arrives).** The extraction's open items (strobe-off value; master
dimmer response; pixel order; low-level colour response; mode retained across power cycles) and these specific to
this plan: `WhiteDepth`/`AmberDepth` look on gradients and pale colours; whether the Rig page's measured aperture
order matches the physical left-to-right; real-world smoothness of a wave at the DMX refresh (~44 Hz) against the
Show tick; room brightness versus the washes (sets `PixelBarWeight`); 50 cm clearance and heat in the curtain
position; whether a stepped chase reads at party distances.

### 8.1 Physical hypotheses to test when the fixture arrives (from §4.9)

| ID | Prediction | How to check |
|---|---|---|
| H1 | Beams overlap more with height; zone edges are crisp only near the bottom of the fabric | Light one zone at a time; photograph the fabric at the bottom, middle and top; measure footprint width against height |
| H2 | The lowest fabric is brightest and most saturated (hotspot pools) | Solid white at fixed level; read brightness against height |
| H3 | Dark zones leave visible dark stripes, so a low base is necessary | Chase with `Base = Off`, then with `Level 0.1–0.3` |
| H4 | One animation over a base reads; a second moving layer would not | Run the preset library over a base; judge from the party viewing position |
| H5 | Steps shorter than ~150 ms read as shimmer, not movement | Chase at 1, ½, ¼ beat; Sparkle at several rates |
| H6 | `Smooth` reads better than `Stepped` on fabric | A/B the same preset |
| H7 | Dim colours step or lose W/A balance at 8-bit; the preview gamma does not match the fabric | Fade a base from 100% to 5%; compare with the Stage card |
| H8 | Fabric tints and washes out saturated colours; UV may fluoresce | Primary, Secondary, Accent and UV on the actual curtain |

Results set the provisional defaults named in M2 and may change the preset list.

---

## 9. External demonstration review — mapping step

**The pattern catalog is still not final.** The M2 parameter set above is built to cover the looks named in the
design brief, so that the demonstration review becomes a *mapping* exercise rather than a redesign. No demonstration
clips were available when this revision was written. When they are, express each clip in the parameters and record
the outcome:

| Brief's look | Expressed as | Status |
|---|---|---|
| Smooth two- or three-colour gradient | Base Gradient, 2 or 3 roles, static | Covered |
| Slowly evolving gradient | Base Gradient with `DriftSeconds` ≫ 1 | Covered |
| Traveling colour wave | Base Gradient with `DriftSeconds` of a few seconds | Covered |
| Chase | Runner: Heads 1, Width 1–2, Decay 0–2 | Covered |
| Ripple | Runner + `Mirror` + Reverse | Covered |
| Crossing / dual inward / dual outward | `Opposed` / `Mirror` + direction | Covered |
| Alternating / odd-even | Runner: Heads 4, Width 1 | Covered |
| Build & Release | `Occupancy BuildRelease` | Covered |
| Scatter / Sparkle / Shuffle | `Order Random` / `Shuffle` + `Decay` | Covered |
| Pulse | Runner: Width 8, Decay < 1 | Covered |
| Moving shadow | `Colour = Dark` | Covered |

For each clip, note: which parameters reproduce it; what it does that the parameters cannot; and whether the gap is
(a) a missing parameter (small, M2-compatible), (b) a missing *layer* (the single-Animation limit — the biggest
decision), or (c) a capability Motion deliberately lacks (per-zone White / Amber / UV, §4.8). Candidates already
suspected to fall outside: **layered** looks (a slow wave plus a fast chase), **independent per-zone accents in W/A/UV**,
and **texture** that is neither random activation nor a gradient. Manufacturer effects are inputs, not targets: the
goal is the best result Aurora can generate, not a copy of the built-in programs (which 50CH mode cannot reach
anyway).

---

## 10. Implement now, defer, risks and decisions

### 10.1 What to implement immediately and what to defer

| Immediately (M2/M3, no hardware needed) | Deferred until the fixture has been seen lit |
|---|---|
| Base: Off, Solid, Gradient (2 and 3 colour), Spread, Drift, Level, Blend HSV/RGB | Default values: Smooth vs Stepped, Decay, Width, Strength, drift speed |
| Runner with Heads, Width, Decay, Occupancy | Preset *list and tuning* (the presets exist; their numbers are provisional) |
| Traversal: Order (Sequential / Random / RandomWalk / Shuffle), Direction, Mirror, Opposed | Generative choreography (**M5**) |
| Composition: Colour (roles / Dark) and Strength | Handover cross-fade of the eight colours |
| Stepped **and** Smooth motion, Beat / Bar / Timer | Per-zone White / Amber / UV from Motion; Effects routing decisions (Q7–Q9) |
| Presets as data; Describe / equality / emission; synthetic tests and golden | A second animation layer (only if the demonstration mapping demands it) |
| Studio PIXEL BAR workspace (M3) | Catalog Vibes that use the bar (creative work) |

### 10.2 Architectural risks

1. **Handover change is instant** (the new profile's base and animation replace the old at once; dimmer and palette
   ease). Accepted for lens animation; may be more visible on a long linear bar. Measure first.
2. **Parameter space contains meaningless combinations** (e.g. `Order Random` with `Occupancy Build`). Mitigation:
   the applicability table in §4.5 is enforced in one testable helper used by both engine validation and Studio
   gating, not left to the UI alone.
3. **One-record-for-all-looks is more abstract than a pattern list.** The mitigation is the preset layer: operators
   see names; the record stays small. If presets prove too coarse, add parameters before adding kinds.
4. **Budget normalisation** shift from M1 still applies to tuned budget profiles; the weight is uncalibrated.
5. **Effects replacing the intent** (white strobe sets `Color = White` and drops `SegmentColors`) would wipe a
   pattern for the burst — acceptable by design, but a conscious yes (Q8).
6. **Eight-cell constants are Spider-named** (`SpiderLensLayout.CellCount`); the bar uses `PixelBarPayload.PixelCount`.
7. **Unmeasured fixture.** Every look decision rests on a unit nobody has seen lit; M2 is deliberately reversible
   (data, presets, defaults) rather than hard-coded.
8. **Smooth motion at the Show tick** (~30 Hz) against DMX at ~44 Hz: expected fine, unverified.

### 10.3 Questions requiring operator approval

| # | Question | Recommendation |
|---|---|---|
| Q1 | Architecture C — a dedicated `PixelBarPatterns` over shared primitives, with **no** change to `WashPatterns`, Spider code or `AdvanceLensPhase`? | Yes |
| Q2 | Is *blending between palette colours* an acceptable extension of Motion's remit (no new hues, no new roles; Color unchanged)? | Yes |
| Q3 | Base + **at most one** Animation, one composition formula, no stack or graph? | Yes |
| Q4 | Express named looks as **presets over parameters**, with no per-look enum values? | Yes |
| Q5 | Drop "Alternating Ends" as redundant with PingPong / `Opposed`? | Yes |
| Q6 | Implement `Smooth` in M2 (default chosen after the hardware pass)? | Yes |
| Q7 | Should the bar join a UV profile, and may Motion ever author per-zone UV? If both set UV, which wins? | UV via Effects: yes; no Motion UV until the review |
| Q8 | Should white strobe bursts include the bar? | Decide when seen; default exclude |
| Q9 | Should Full Room UV darken the bar like Spot / Spider? | Likely yes |
| Q10 | Base drift on the wall clock, not beat-locked? | Yes |
| Q11 | A Solid base whose `RoleA` is unset uses the colour Stage rolled for the look? | Yes |
| Q12 | Defer the generative layer (M5) until after the hardware pass? | Yes |
| Q13 | Defer a handover cross-fade of the eight colours until measured? | Yes |
| Q14 | Default `PixelBarWeight`, once the unit can be compared with a wash | After arrival |
| Q15 | Is the preset list (Chase, Comet, Ripple, Crossing, Alternating, Build & Release, Scatter, Sparkle, Shuffle fill, Pulse) the right starting vocabulary for Studio? | Review at the demonstration mapping |

---

## Appendix — files read for this assessment

`Aurora.Show/ShowDirector.cs`, `Engines/{StageEngine,MotionEngine,MusicalStepping,WashPatterns,SpiderPatternGenerator,SpiderTopology,TransitionEngine}.cs`,
`RoomBrightness.cs`, `Models/Profiles.cs`, `ProfileValues.cs`, `ProfileSource.cs`, `Aurora.Rig` Pixel Bar files,
`Aurora.UI/Controls/Show/{StageEngineControl,MotionEngineControl}*.cs`, `Controls/Rig/FixtureRoster.xaml.cs`,
`Aurora.Show.Tests/PixelBarShowTests.cs`, `Specs/Planning/Aurora-Engine-Implementation-Plan.md` (milestone format).
