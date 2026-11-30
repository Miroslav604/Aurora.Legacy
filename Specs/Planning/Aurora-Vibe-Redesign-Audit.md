# Aurora — Vibe Redesign: Capability & Catalog Audit

**Status:** Technical baseline for the Vibe redesign. Read-only investigation of `master` at `e841a78` (2026-10-26). Nothing in the repository was changed to produce it. It describes what the code does today, not what should be built; it recommends no Vibes.

**Evidence labels.** Every capability below carries one of:

| Label | Meaning |
|---|---|
| **[V]** | Implemented in code and covered by automated tests (unit/integration/golden). Says nothing about how it *looks* in the room. |
| **[U]** | Implemented, but **physically unvalidated** — no measurement or sighting on the real fixture, or placeholder numbers pending calibration. |
| **[P]** | Planned or proposed in a spec/plan; **not implemented**. Not to be treated as available. |
| **[O]** | Operator-controlled at runtime; deliberately not authored by a Vibe. |

File references are repository-relative. "Studio" means the Studio page's five engine tabs.

---

## 1. Executive summary

1. **The 32 Vibes are a placeholder baseline, not a catalog.** `SunsetVibes.cs` and its three siblings were reset to "vanilla" profiles (header comment, `Catalog/Vibes/SunsetVibes.cs:3-8`). Across all 32, **Motion is `AllOff`, Transition is `TimerGentle` and Effects is `Standard` in every case.** Only two axes vary: the Color profile (one per phase) and the Stage profile (four, reused in every phase).
2. **That makes 16 distinct engine configurations, each bound by exactly two Vibes** (§4, §7). Within a phase, the two Vibes in each pair are *identical in all five bindings* and differ only in name and `Id`. Across phases, Vibes with the same Stage profile differ **only** in their Color profile.
3. **Fixture participation is narrow.** Only WL and WR light in all 32. Spot lights in 8, the four T-bar washes in 8. **Spiders, both lasers, the Pixel Bar and (by design) the haze are never lit by any Vibe.** Nothing moves; nothing reacts to music; no Vibe authors baseline laser content.
4. **The engines are far richer than the catalog uses.** Code that exists and is tested but is unreachable from any Vibe: six wash choreographies, Spider arm movement (three modes), five Spider lens patterns × four intensity modes, a generative multi-stage Spider choreography (M6), five intensity-modulation kinds, the whole Pixel Bar Base + Animation engine, curated palettes (16), random hue progression, music-triggered transitions with bar/phrase quantisation, independent Color/Stage cadence, laser clip/geometry shuffle modes.
5. **Autonomous variation today is almost entirely Color.** With the catalog as it stands, a Vibe's only autonomous evolution is a hue drift every ~20 s (§6). Stage levels are fixed; Stage colour *roles* are fixed by weights of 1.0; Motion is off. Variation inside a 10–15 min Vibe is therefore a slow hue walk of one or two palettes' worth of colour on two to six lamps.
6. **Motion has no autonomous layer except the Spider choreography.** Pixel Bar patterns, wash choreographies, Spider lens animation and modulation are authored, deterministic cycles (the Pixel Bar adds optional seeded random *order* and a continuous base drift). The only regenerating machine is `SpiderChoreographyMachine`. **Pixel Bar generative choreography (M5) is not implemented.**
7. **The Pixel Bar is logically complete and physically unproven.** Stage, Motion (Base + Animation, 11 presets), Effects UV (UV Only) and the Studio authoring all exist and are tested; the fixture has not arrived. Every look decision about it rests on the manual and on optics, not observation.
8. **Hard constraints on the redesign are few and mostly bookkeeping:** the tests pin "8 Vibes per phase, 32 total, Names and Ids preserved" (`VanillaVibeCatalogTests.cs`), and the golden regression pins every Vibe's output hash. Both must be deliberately updated when the catalog changes. The engines impose no limit on Vibe or profile counts.

---

## 2. Engine capability inventory

Five engines produce a Vibe; a Vibe is exactly one reference to one profile per engine (`Models/VibeDefinition.cs`). `ShowDirector` (`ShowDirector.cs`) composes them each tick: Color and Stage layers → Motion → Effects → room budget (`ShowDirector.cs:118-141`).

### 2.1 Color Engine — `Engines/ColorEngine.cs`, `ColorProfile` (`Models/Profiles.cs:7`)

Produces a **three-role palette** (Primary / Secondary / Accent), exactly once per *look*. It owns no clock — when a look happens is Transition's decision.

| Aspect | Detail | Status |
|---|---|---|
| Generation | `Procedural` (seed hue + harmony) or `Curated` (a hand-picked palette) | [V] |
| Progression | `Drift` (advance the seed by a Hue Step) or `Random` (jump ≥ the step's minimum away) | [V] |
| Hue Step | Slow 10–30°, Medium 30–90°, Fast 90–180° per look (`ColorEngine.StepBand`) | [V] |
| Harmony | Analogous (±30°), Complementary (+180° secondary, +90° accent), Triadic (+120/+240), SplitComplementary (+150/+210), Monochrome (one hue; secondary/accent at 60%/30% saturation) (`DeriveHues`) | [V] |
| Saturation | [0..1], default 0.9; catalog uses 0.60–0.95. Studio offers 80–100% in steps of 5 but carries any value | [V] |
| Brightness | HSV value [0..1], default 1; catalog 0.85. **Not offered in Studio** (the room's level is Stage's) | [V] |
| Curated | 16 palettes (`Catalog/CuratedPalettes.cs`): 10 "Spider-distinct" (three roles land on three different RGBW emitters) and 6 "wash-leaning". A profile may enable a subset; one is picked per look, equally likely, never the same twice running | [V] |
| Initial hue | Random (`_rng.NextSingle() * 360`); the engine instance persists across Vibes in a session, so a Vibe change continues from the current seed | [V] |
| Hue Oscillate progression | Mentioned in `Aurora-Fixture-Creative-Capability-Matrix.md` §3; **no such enum value exists** | [P] |

**Catalog:** 22 Color profiles (`Catalog/Profiles/ColorProfiles.cs`): Slow/Medium/Fast × harmony combinations plus "Rich/Soft/Muted/Minimal" saturation variants. **All are Procedural + Drift.** No catalog profile uses `Random`, `Curated` or a `Palettes` subset.

**Interactions.** Color generates; Stage decides which role each fixture wears; Rig converts to emitters. A Spider lens drives *one* RGBW emitter (a saturated colour snaps to its largest channel, a pale one to white, white extracted at `0.8 × min(R,G,B)` — `BACKLOG.md` "Rebuild the profile catalog…"), so three roles in the same hue zone look identical on a Spider (`CuratedPalette.SpiderDistinct`).

### 2.2 Stage Engine — `Engines/StageEngine.cs`, `StageProfile` (`Models/Profiles.cs:131`)

Decides, per fixture and per look, **participation, level and which palette role it wears.** Keyed by fixture name; an absent fixture is dark (no implicit participation).

| Per-fixture parameter (`StageFixtureRules`) | Detail | Status |
|---|---|---|
| `Enabled` | participation | [V] |
| `MinIntensity` / `MaxIntensity` | level band [0..1] | [V] |
| `Behavior` | `Fixed` (the `Baseline`, or the band midpoint) or `Random` (uniform in the band, re-rolled **per look**) | [V] |
| `Ceiling` | hard cap after sampling | [V] |
| `Coordination` + `CoordinatesWith` | `Independent` / `Synchronized` / `Opposing` against a named partner's position in *its* band | [V] |
| `ColorWeights` | weighted random pick of Primary/Secondary/Accent, **rolled once per look** | [V] |
| `LensRoles` | per-lens palette role for an 8-lens Spider-shaped fixture; bypasses `ColorWeights` | [V] |
| `Budget` (profile level) | room-brightness budget: weighted estimate of final output, scales master dimmers down (never up) when over `MaxBrightness`; weights **provisional** | [V]/[U] |

Stage has **no time-varying behaviour of its own** — levels are sampled per look. The Matrix doc's "Stage intensity behaviours: Fixed, Random, Rise & Hold, Oscillate, Music Reactive" are, in code, **two** Stage behaviours (Fixed, Random) plus **Motion** modulation kinds (§2.3). [P] for the rest at Stage level.

**Catalog (5 profiles, `Catalog/Profiles/StageProfiles.cs`):** `AllDark`, `BackdropOnly`, `BackdropDuet`, `BackdropAndSpot`, `AllWashesGentle` (§3). All use `Fixed` behaviour at the band midpoint, `Independent` coordination, single-role weights of 1.0, no `LensRoles`, no `Budget`. The file header states they "deliberately omit Spiders, Lasers and Haze".

**Studio** exposes Fixtures (min/max, baseline, ceiling, behaviour, coordination, colour weights, Spider lens roles) and Brightness (the budget). [V]

### 2.3 Motion Engine — `Engines/MotionEngine.cs`, `MotionProfile` (`Models/Profiles.cs:304`)

One `MotionProfile` per Vibe. It **only modifies fixtures Stage lit** (never activates one) and runs on the live blended palette, before intensity modulation. A profile swap at a Vibe handover is **instant** (not cross-faded); Spider arms are *held* through forced blends (`ReleaseSpiderHold`).

| Capability | Fields / behaviour | Status |
|---|---|---|
| **Wash choreography** (`WashChoreography`) | Over any ordered subset of WL, WR, L1, L2, R1, R2: patterns `Chase`, `PairExchange`, `Ripple`, `BuildRelease`, `AlternatingGroups`, `IntensityWave`; `Direction` (Forward/Reverse/PingPong), `Size`, `Levels`; colour modes `Primary`, `Dual`, `Spread`, `Traveling`; timing Beat/Bar/Timer. A pattern darkens or restores washes Stage lit; it never raises a level above Stage's. Pure functions: `WashPatterns.cs` | [V] |
| **Spider movement** (`SpiderMovement`, per scope) | `Fixed` tilt, `Sweep` (sine; Slow 0.15 / Medium 0.35 / Fast 0.7 Hz; base angle, range, mirror), `BeatStepped` (a position walks a band by `StepSize` every N beats; 4 groupings × 3 relationships) | [V] ([U] on real arms) |
| **Spider lens animation** (`SpiderLensAnimation`, per scope) | 5 patterns (`Chase`, `Alternating`, `Mirror`, `CenterOut`, `Converging`) × 4 intensity modes (`OnOff`, `Fade`, `Trail`, `Breathing`); progression Forward/Reverse/PingPong; foreground/background role colours; Beat/Bar/Timer; L/R relationships (Identical, Mirrored, Complementary, Offset, Independent) or a "Global" explicit 16-lens order | [V] |
| **Spider choreography** (`SpiderChoreography`) | **Generative.** Plans an *execution* from pools/ranges (7 ordering families, density 0–16, colour roles and modes, reveal styles, hold/move lengths, lifetime, arm groupings, reposition probability), plays `[Reposition] → Build → (Hold|Move)* → Release` to completion, then plans another. 4 templates in `Catalog/SpiderChoreographyTemplates.cs`. Takes over the `Spiders` scope's lens animation and arm movement | [V] |
| **Intensity modulation** (`Modulation`, list of rules) | Kinds `Pulsation`, `Oscillate`, `RiseAndHold`, `MusicReactive` (overall loudness / energy rises / each beat), `Suppression`; scoped to named fixtures; always **inside Stage's min–max band and ceiling** — a narrow band leaves little to swing | [V] |
| **Pixel Bar** (`PixelBar`) | Base (Off/Solid/2–3-colour Gradient, spread, wall-clock drift, level, HSV/RGB blend) + at most one Animation (one parametric runner: Heads 1–4, Width, Decay, Occupancy, Order incl. Random/RandomWalk/Shuffle/AlternatingEnds, Direction, Mirror, Opposed, colour role or Dark, strength, Stepped/Smooth, Beat/Bar/Timer). 11 presets (`Catalog/PixelBarPresets.cs`). Details §5.3 | [V]/[U] |

**Shared timing.** `MusicalClock`/`StepCounter`/`StepClock` (`Engines/MusicalStepping.cs`): beat steps from the beat-phase wrap, bar steps from `BarIndex`; with no rhythm lock they fall back to a timer at the last-heard tempo (120 BPM if none). Timer mode ignores audio. [V]

**Motion has no cadence of its own.** A Motion profile is static for the life of a Vibe (until an operator edit or a Vibe change). There is no "re-roll Motion on a clock" except inside the Spider choreography machine. [V — absence verified]

**Catalog (18 profiles, `Catalog/Profiles/MotionProfiles.cs`):** `AllOff`, `Pulsation`, `PulsationGentle`, six Spider L/R profiles (`SpidersBeamDance`, `SpidersColorStorm`, `AllSpidersChase`, `SpidersBeatAttack`, `FullThrottleSpiders`, `SpidersLastDance`) and nine **Curtain-scope (Spider C) profiles** (`CurtainStaticPosition…`, `CurtainTimerChase`, `CurtainBeatChase…`, `DiscoFeverCurtain`, `CurtainSlowGroove`, `CurtainVelvetFlow`, `ExperimentalSpiderCCurtainAnimation`). **Spider C is retired and the active rig has no Curtain fixture, so the Curtain-scope settings do nothing** (profiles that also carry `MusicBreath` pulsation still pulse). No catalog Motion profile contains a `WashChoreography`, `SpiderChoreography` or `PixelBar`. With the *current Stage catalog* the only Motion that can reach a lit fixture is the `MusicBreath` pulsation (carried by 8 of the 18 profiles); every Spider setting needs a Stage profile that lights Spiders, and none does.

### 2.4 Transition Engine — `Engines/TransitionEngine.cs`, `TransitionProfile` (`Models/Profiles.cs:1084`)

Decides **when** a new look begins and how long the blend lasts. Modes `Timer`, `Music`, `Manual`.

| Aspect | Detail | Status |
|---|---|---|
| Timer | interval drawn uniformly from `[MinSeconds, MaxSeconds]` per cycle (`SampleTimer`); the timer only runs while *not* blending, so a cycle is interval + blend (`TransitionEngine.Evaluate`) | [V] |
| Blend | `BlendDuration` seconds; look blends are linear in HSV per fixture | [V] |
| Music | triggers `Beat`/`BassHit`/`Transient`/`EnergyRise` (flags), `MinStrength`, `Cooldown`, `FallbackWindowSeconds`, `Quantization` (Immediate/Bar/Phrase4/Phrase8), `MinReliability`; tempo must be Locked to quantise | [V] |
| Manual | only "Next ▶" (`ForceNextLook`) | [V] |
| Quiet suppression | after `QuietSuppressionMinDuration` of silence/quiet, no new looks start | [V] |
| Independent Stage cadence | `StageCadence` (`LayerCadence`) lets Stage run its own trigger/interval/blend; null (every catalog profile) = linked, one clock | [V] |
| Handover | a Vibe change begins a *forced* blend of both layers using the **incoming** Vibe's transition profile; Motion swaps instantly, Spider arms hold until blends settle | [V] |

**Not exposed in Studio:** Music `Quantization` and `MinReliability` (no UI references; `Specs/UI/05-Pages.md` lists them as carried-through). **No cadence for Motion.** **Retuning an interval does not apply until the current blend ends** (`BACKLOG.md` "Retuning a transition interval…").

**Catalog (21 profiles, `Catalog/Profiles/TransitionProfiles.cs`):** all `Timer` mode, intervals 4–32 s, blends 2–12 s. **No `Music` or `Manual` entry; none sets `StageCadence`.** The file header states the music path is unreachable from the catalog.

### 2.5 Effects Engine — `Engines/EffectsEngine.cs`, `EffectsProfile` (`Models/Profiles.cs:1199`)

**A Vibe's Effects profile authors only baseline laser content** (`FrontLaser`, `BackLaser`). UV, strobe, haze and blackout are **operator instruments [O]** — held targets or momentary bursts reachable from Live/Studio, never part of a Vibe (`EffectsProfiles.cs` header; `Specs/07-Profiles.md` "Baseline vs. Temporary").

| Capability | Detail | Status |
|---|---|---|
| Laser baseline | per laser (Front/Back): `Clip`, `Geometry`, `ClipShuffle`, `GeometryShuffle` per bank (A/B); shuffle re-rolls clip/shape/fps/colour every few loops or a random hold; 13 named clips (three are single-frame symbols or a support layer), 25 curated geometry shapes, 7 solid colours + Native/Cycle/PastelCycle (`Aurora.Rig/Models/LaserContentCatalog.cs`). **No strobe channel on the laser.** | [V]/[U] |
| UV | held fading target (~1 s) over named fixtures at one intensity; `UvOnlyNames` suppresses colour on those fixtures; `DarkenSpotAndSpiders`. Catalog: Backdrop / T-Bar / Washes Glow (additive), Pixel Bar UV, Full Room UV (`Catalog/Profiles/UvProfiles.cs`) | [V]/[U] |
| Strobe | wash-only burst (`White` forces the wash on at full white; `CurrentColor` strobes what is lit); 3 catalog profiles | [V] |
| Atmosphere | operator rung: Off, Minimal 0.02, Medium 0.06, High 0.12 pump (`Catalog/Profiles/AtmosphereProfiles.cs`); held, fades ~1 s; "rungs are uncommissioned placeholders" | [V]/[U] |
| Blackout | replaces every fixture's intent; wins over Manual overrides | [V] |

Catalog Effects profiles: `Standard` (no laser), `FrontLaserClipShuffle`, `BackLaserClipShuffle`. **All 32 Vibes bind `Standard`.**

### 2.6 What exists in code but is not exposed in Studio

| Item | Evidence |
|---|---|
| Transition `Music.Quantization`, `Music.MinReliability` | no references under `Aurora.UI` |
| `ColorProfile.Brightness` | documented as "not offered in Studio" (`Profiles.cs`, `ColorProfile.Brightness`) |
| Hue `Random` progression and the curated subset **are** exposed (Procedural/Curated tabs); no catalog profile uses either | `ColorEngineControl` |
| Pixel Bar generative choreography | not implemented (M5), see §5.3 |
| Authored catalog entries for anything beyond `AllOff`/`Timer*` timer/`Standard` | profiles are authored in Studio and **promoted by pasting `ProfileSource.Emit` output into the catalog**; nothing persists (`BACKLOG.md` "Nothing persists") |

Everything else on the five tabs is editable in Studio.

---

## 3. Existing profile catalog

Catalog profiles are `static readonly` instances (`ColorProfiles.All`, `StageProfiles.All`, `MotionProfiles.All`, `TransitionProfiles.All`, `EffectsProfiles.All`). A Vibe holds **references** to them, so one profile instance is shared by every Vibe that binds it.

### 3.1 Stage profiles (the axis that differs most between Vibes)

Levels are `Fixed` at the band midpoint, so these are the actual static levels.

| Profile | Fixtures lit (level) | Roles |
|---|---|---|
| `AllDark` | none | — (bound by no Vibe) |
| `BackdropOnly` | WL, WR (band 30–40% → **35%**) | both Primary |
| `BackdropDuet` | WL, WR (**35%**) | WL Primary, WR Secondary |
| `BackdropAndSpot` | WL, WR (25–35% → **30%**), Spot (10–15% → **12.5%**) | WL Primary, WR Secondary, Spot Accent |
| `AllWashesGentle` | WL, WR (20–30% → **25%**); L1, L2, R1, R2 (10–15% → **12.5%**) | WL/WR Primary; T-bars Secondary |

### 3.2 Color profiles bound by Vibes

| Profile | Harmony | Hue Step | Saturation | Brightness | Bound by |
|---|---|---|---|---|---|
| `SlowAnalogous` | Analogous | Slow (10–30°) | 0.70 | 0.85 | Sunset (8) |
| `SlowSplitComplementary` | SplitComplementary | Slow | 0.70 | 0.85 | Moonlight (8) |
| `MediumComplementary` | Complementary | Medium (30–90°) | 0.85 | 0.85 | Starbound (8) |
| `SlowAnalogousSoft` | Analogous | Slow | 0.65 | 0.85 | Afterglow (8) |

The other 18 Color profiles (Rich/Soft/Muted/Minimal/Fast/Triadic/Monochrome variants) are in the catalog and unbound.

### 3.3 Transition profiles bound by Vibes

All 32 bind `TimerGentle`: `Timer`, interval 12–16 s, blend 6 s, quiet suppression 3 s. The other 20 profiles (intervals from 4–8 s "Beat Attack" to 24–32 s "Final Glow") are unbound.

### 3.4 Motion and Effects

All 32 bind `MotionProfiles.AllOff` (an empty profile) and `EffectsProfiles.Standard` (no baseline laser).

### 3.5 Other catalogs (not bound by Vibes)

`UvProfiles` (5), `StrobeProfiles` (3), `AtmosphereProfiles` (4 rungs), `CuratedPalettes` (16), `WashPresets` (7 fixture orders), `PixelBarPresets` (11), `SpiderChoreographyTemplates` (4).

---

## 4. Current 32-Vibe matrix

Source: `Catalog/Vibes/{Sunset,Moonlight,Starbound,Afterglow}Vibes.cs` (8 each; `Phases.cs`). Stage key: **S1** BackdropOnly · **S2** BackdropDuet · **S3** BackdropAndSpot · **S4** AllWashesGentle. In every row: Motion `AllOff`, Transition `TimerGentle`, Effects `Standard`. "Config" is the distinct engine configuration (§7); Vibes sharing a Config are binding-for-binding identical.

| # | Phase | Vibe (Name) | Color | Stage | Lit fixtures | Config |
|---|---|---|---|---|---|---|
| 1 | Sunset | Color Flow (`ColorFlow`, default) | SlowAnalogous | S1 | WL, WR | Su-S1 |
| 2 | Sunset | Color Duet | SlowAnalogous | S2 | WL, WR | Su-S2 |
| 3 | Sunset | Soft Pulse | SlowAnalogous | S3 | WL, WR, Spot | Su-S3 |
| 4 | Sunset | Pulsating Duet | SlowAnalogous | S4 | 6 washes | Su-S4 |
| 5 | Sunset | Curtain Glow | SlowAnalogous | S1 | WL, WR | **Su-S1** |
| 6 | Sunset | Curtain Duet | SlowAnalogous | S2 | WL, WR | **Su-S2** |
| 7 | Sunset | Curtain Pulse | SlowAnalogous | S3 | WL, WR, Spot | **Su-S3** |
| 8 | Sunset | Pulse Duet | SlowAnalogous | S4 | 6 washes | **Su-S4** |
| 9 | Moonlight | Disco Glow (default) | SlowSplitComplementary | S1 | WL, WR | Mo-S1 |
| 10 | Moonlight | Disco Pulse | SlowSplitComplementary | S2 | WL, WR | Mo-S2 |
| 11 | Moonlight | Curtain Chase | SlowSplitComplementary | S3 | WL, WR, Spot | Mo-S3 |
| 12 | Moonlight | Rhythm Chase | SlowSplitComplementary | S4 | 6 washes | Mo-S4 |
| 13 | Moonlight | Outer Glow | SlowSplitComplementary | S1 | WL, WR | **Mo-S1** |
| 14 | Moonlight | Color Shift | SlowSplitComplementary | S2 | WL, WR | **Mo-S2** |
| 15 | Moonlight | Groove Flow | SlowSplitComplementary | S3 | WL, WR, Spot | **Mo-S3** |
| 16 | Moonlight | Rhythm Flow | SlowSplitComplementary | S4 | 6 washes | **Mo-S4** |
| 17 | Starbound | Dance Pulse (default) | MediumComplementary | S1 | WL, WR | St-S1 |
| 18 | Starbound | Beam Dance | MediumComplementary | S2 | WL, WR | St-S2 |
| 19 | Starbound | Color Storm | MediumComplementary | S3 | WL, WR, Spot | St-S3 |
| 20 | Starbound | Spider Chase | MediumComplementary | S4 | 6 washes | St-S4 |
| 21 | Starbound | Laser Flow | MediumComplementary | S1 | WL, WR | **St-S1** |
| 22 | Starbound | Disco Fever | MediumComplementary | S2 | WL, WR | **St-S2** |
| 23 | Starbound | Beat Attack | MediumComplementary | S3 | WL, WR, Spot | **St-S3** |
| 24 | Starbound | Full Throttle | MediumComplementary | S4 | 6 washes | **St-S4** |
| 25 | Afterglow | Last Dance (default) | SlowAnalogousSoft | S1 | WL, WR | Af-S1 |
| 26 | Afterglow | Slow Groove | SlowAnalogousSoft | S2 | WL, WR | Af-S2 |
| 27 | Afterglow | Disco Echo | SlowAnalogousSoft | S3 | WL, WR, Spot | Af-S3 |
| 28 | Afterglow | Velvet Flow | SlowAnalogousSoft | S4 | 6 washes | Af-S4 |
| 29 | Afterglow | Night Drift | SlowAnalogousSoft | S1 | WL, WR | **Af-S1** |
| 30 | Afterglow | Soft Glow | SlowAnalogousSoft | S2 | WL, WR | **Af-S2** |
| 31 | Afterglow | Midnight Blue | SlowAnalogousSoft | S3 | WL, WR, Spot | **Af-S3** |
| 32 | Afterglow | Final Glow | SlowAnalogousSoft | S4 | 6 washes | **Af-S4** |

**Names no longer describe behaviour.** "Spider Chase", "Laser Flow", "Rhythm Chase", "Pulsating Duet", "Midnight Blue", "Curtain …" and similar describe the *retired* creative assignments (`Specs/Planning/Aurora-Legacy-32-Vibe-Catalog-Record.md`), not anything the current bindings do. `Id`/`Name`/`DisplayName` were deliberately preserved through the reset.

**Per-dimension behaviour of all 32** (derived from the bindings; see §6 for the arithmetic):

| Dimension | Value across the catalog |
|---|---|
| Color generation | Procedural + Drift in every Vibe; 4 distinct profiles (one per phase) |
| Stage | 4 distinct profiles; levels fixed; role weights fixed (no random role change between looks) |
| Motion / choreography | none (all 32) |
| Transition timing | identical (all 32): 12–16 s hold + 6 s blend ≈ 20 s per look |
| Effects participation | none authored (all 32); UV/strobe/haze/blackout/laser content are operator actions |
| Fixtures never lit by any Vibe | Spider L, Spider R, Laser F, Laser B, Pixel Bar (and Haze, by design) |

---

## 5. Active rig capabilities

Source: `RigDefinition.CreateDefaultRig` (`Aurora.Rig/Models/RigDefinition.cs`; "Aurora Home Rig", 13 fixtures), `Specs/05-Rig.md`, `Specs/Fixtures/*`. **Spider C is retired** (2026-10-25) and not in the rig; its slot (DMX 300) is now the Pixel Bar.

### 5.1 Room constraints that shape every look (`Specs/05-Rig.md` "Room")

- The rig stands against a **white sheer-curtain window wall**, the room's largest surface; ~3.5 m wide × 3.5 m tall under a 12 ft ceiling; cream/taupe walls; medium-dark reddish hardwood. Colour reads on cream walls and sheers differently from the Stage preview (`ColorProfile`/`07-Profiles.md` note that the room desaturates twice).
- **Four ceiling pot-light housings carry UV bulbs**, switched outside Aurora, typically left on — standing ambient UV before any fixture adds UV.
- A ceiling fan with a **mirror ball** at the room centre (the Spot is aimed at it).
- Haze has a placement constraint (50 cm clearance, hot nozzle); its siting is unfixed.
- **Nothing is photometrically calibrated** (`BACKLOG.md` "Measure relative luminous output per emitter — critical path"); Stage bands and `RoomBrightnessBudget` weights are provisional.

### 5.2 Fixture families

| Fixture(s) | Hardware | Colour | Stage participation | Motion / choreography | Effects | Constraints / status |
|---|---|---|---|---|---|---|
| **WL, WR** (backdrop washes) | Betopper LPC1218, 12×18 W RGB+Lime+Amber+UV, 10ch | continuous RGB decomposed to R,G,B,Lime,Amber; best colour mixing in the rig | per-fixture rules; lit in all 32 Vibes | wash choreography, modulation | UV (additive; UV Only suppresses colour), white/colour strobe (wash-only), UV Full Room | On the floor **aimed up the side walls** ("wall washes"). In use. [V]; room-level appearance [U] |
| **L1, L2, R1, R2** (T-bar washes) | same LPC1218 | same | lit in 8 Vibes (S4, at 12.5%) | same | same | On the T-bar crossbars facing into the room |
| **Spot** | ADJ Saber Spot RGBL, 5ch | RGB+Lime; **no strobe channel in this mode**; fixed pinspot, 5.7° | lit in 8 Vibes (S3, at 12.5%, Accent) | modulation only; **not part of wash choreography**; cannot move | darkened by Full Room UV; no UV channel; no strobe | Aimed at the mirror ball. [V] |
| **Spider L, Spider R** | Betopper LM80, 8×8 W RGBW per fixture, 36ch | **one RGBW emitter per lens** (8 lenses = A1–A4, B1–B4); palette roles map by largest channel, pale → white; discrete coloured dots, not mixed colour | **lit in no Vibe**; `LensRoles` gives per-lens roles | the richest Motion: arm tilt (Fixed/Sweep/BeatStepped), 5 lens patterns × 4 intensity modes, generative choreography across 16 lenses, templates | strobe not routed (Spider has a strobe channel, Effects does not use it); darkened by Full Room UV | Two motorised bars each, 60°–150°, tilt-inversion setting assumed off. [V]; mechanical behaviour [U] |
| **Pixel Bar** | Betopper LW2418, 24×18 W RGBWA+UV as 8 independent pixels, 50ch, DMX 300 | each of 8 zones mixes R,G,B,W,A continuously (renderer `DecomposeToRgbwa`, depths **estimated**) + per-zone UV | **lit in no Vibe**; needs a Stage profile naming `Pixel Bar` (M1) | Base + Animation (§5.3) | UV and UV Only; **not** in white strobe; global strobe channel unused by Show | Behind the curtain at the floor, lighting it upward (placement not finalised); 30° beam, 50 cm clearance; **fixture has not arrived — nothing measured** |
| **Laser F, Laser B** | Ehaho L2600, 34ch, two banks | content-defined (7 solid colours, Native, two cycles); no continuous colour | outside Stage entirely | none (Effects owns them) | baseline content per laser in the Effects profile (Clip/Geometry/shuffles); operator-activated; **no strobe channel** | Behavioural model from direct testing exists; Show-level content never authored. Haze improves visibility |
| **Haze** (Antari Z-350) | fazer, 2ch pump + fan, 700 W | emits no light | not a Stage fixture | none | operator rung only (Off/Minimal/Medium/High, 0–0.12 pump) | Warm-up ~4.5 min; air integrates over minutes; rungs uncommissioned placeholders. [O][U] |

### 5.3 Pixel Bar in the engines (all [V] logically; physical [U])

- **Stage (M1):** named like any fixture; `PixelBarWeight` 2.0 in the budget is the LED-count ratio to a wash and **uncalibrated**. Dark until a Stage profile names it. No catalog profile does.
- **Motion — Base:** Off, Solid, 2- or 3-colour Gradient from palette roles (or "Stage's colour"); HSV (default) or RGB interpolation; spread; wall-clock drift (static, or one cycle per N s, Forward/Reverse/PingPong — a drifting gradient is a travelling wave); level.
- **Motion — Animation (at most one over the Base):** a single parametric runner (`PixelBarPatterns`/`PixelBarRunner`); the 11 presets are parameter sets, not algorithms: Chase, Comet, Ripple, Crossing, Alternating, Alternating Ends, Build & Release, Scatter, Sparkle, Shuffle Fill, Pulse. Traversal: Sequential, Random (never repeats a zone), RandomWalk, Shuffle (a bag of all eight), AlternatingEnds (1→8→2→7→3→6→4→5); direction; Mirror (outside↔inside); Opposed (crossing). Always exactly eight zone colours.
- **Timing:** Beat/Bar/Timer for the animation (with the usual tempo fallback); `Stepped` or `Smooth`; base drift is wall-clock and never beat-locked.
- **Seeded randomness:** random orders draw one decision per step with one step of look-ahead; a seed gives one sequence regardless of tick rate or Smooth/Stepped (tested). The bar's Random is derived lazily from the engine's stream, so profiles without a random order disturb nothing.
- **Effects:** UV across all eight zones; **UV Only** (one global option on the UV tab: every selected fixture, washes included) fades all eight zones' colour to black and lifts the dimmer to full. `SegmentUv` is cleared so Effects owns the level. Not in white strobe (deferred pending hardware).
- **Studio:** authored in Motion → Lenses (Spiders | Pixel Bar selector); no Choreography integration (deferred with M5).
- **Not validated:** beam overlap on fabric, hotspots, low-level behaviour, smooth vs stepped legibility, 8-bit dimming, fabric tint, UV intensity and fluorescence, whether CH1 scales UV, heat. Preset defaults are provisional (`Specs/Planning/Aurora-Pixel-Bar-Engine-Integration-Plan.md` §4.9, §8.1; `BACKLOG.md` item 9).
- **Planned, not implemented [P]:** M5 generative choreography (pools/ranges that emit a `PixelBarSettings` plan on a clock); a handover cross-fade of zone colours; per-zone White/Amber/UV from Motion; a second animation layer; Pixel Bar strobe.

---

## 6. Autonomous variation assessment

### 6.1 What can change without the operator, by engine

| Engine / capability | Behaviour | Class |
|---|---|---|
| **Color — procedural Drift** | seed hue advances once per look by a random amount in the Hue Step band | **Generates new variations** (every look), on Transition's timer/music trigger |
| Color — procedural Random | jumps to a fresh hue ≥ the step's minimum away | Generates new variations (not used by catalog) |
| Color — curated | a different palette each look, never the same twice running, from 1–16 | Generates new variations (not used by catalog) |
| Color — Hue Oscillate | — | **Planned [P]**, no such mode |
| **Stage — level** | `Fixed` = the same value every look; `Random` re-samples per look within the band | Static (catalog); Random exists |
| **Stage — colour role** | rolled per look from `ColorWeights`; with a single role at 1.0 it never changes | Static (catalog) |
| **Transition** | Timer: a new interval sampled per cycle; Music: triggered by beat/bass/transient/energy rise, bar/phrase-quantised | Changes on timers or musical events |
| **Quiet/silence** | looks stop starting after the quiet window | Audio-conditional |
| **Motion — modulation** | Pulsation/Oscillate/RiseAndHold are periodic cycles; MusicReactive follows loudness/energy/beat continuously | Evolves continuously (periodic or music-driven), bounded by Stage's band |
| **Motion — wash choreography** | fixed pattern cycling at a fixed step | **Repeats a fixed sequence** (direction, size and colour mode do not change) |
| **Motion — Spider Sweep** | sine at a fixed speed, range and mirror | Repeats |
| **Motion — Spider BeatStepped** | bounces across a band by a fixed step | Repeats (grouping/relationship fixed) |
| **Motion — Spider lens animation** | one of five patterns at a fixed step | Repeats |
| **Motion — Spider choreography** | plans a new execution (family, density, colours, reveal styles, arm movement…) after each completes; lifetimes soft | **Generates new variations** on its own clock; equal probability across enabled pools |
| **Motion — Pixel Bar Base drift** | continuous wall-clock gradient motion | Evolves continuously (a fixed, seamless cycle) |
| **Motion — Pixel Bar Animation** | fixed preset cycling; Random/RandomWalk/Shuffle orders vary *which* zone, not the shape | Repeats the shape; varies order. **No regeneration of the pattern itself** |
| **Effects — baseline laser** | ClipShuffle/GeometryShuffle re-roll clip/shape/fps/colour every few loops or a random hold; Clip/Geometry modes cycle fixed content | Generates variation (shuffle) / repeats (fixed). Not authored by any Vibe |
| **Effects — UV, strobe, haze, blackout** | held or triggered by the operator | [O] Static until changed |

### 6.2 What the current catalog actually delivers in 10–15 minutes

Derived from the bindings; counts are estimates from the profile numbers, not measurements.

- One look cycle ≈ 12–16 s hold (mean 14) + 6 s blend = **~20 s**; ~30 new looks in 10 min, in which **~70% of the time is a static hold and ~30% a slow blend**.
- Hue travel per 10 min: **Slow** (Sunset, Moonlight, Afterglow) mean 20° × 30 ≈ **600° (≈ 1.7 trips round the wheel)**; **Medium** (Starbound) mean 60° × 30 ≈ **1800° (≈ 5 trips)**. Pacing is therefore identical in all four phases; only the *size* of each hue step differs in Starbound.
- Within one Vibe nothing else changes: Stage levels are fixed (35 % / 30 % / 25 % / 12.5 %), roles are fixed, nothing moves, nothing responds to the music. A Vibe is "two to six lamps at fixed levels whose hue drifts".
- A Starbound Vibe is not faster than a Sunset one in time (same `TimerGentle`), only in hue step size and saturation (0.85 vs 0.70).

### 6.3 Pixel Bar repetition

- The authored animation is a fixed shape on the musical grid; at 128 BPM and one-beat steps a single head crosses the bar in about 3.75 s, so a chase repeats ~16 times a minute.
- Variation available *now* without M5: base drift (a continuous cycle of any length, so it never lines up with the beat grid), the random orders, `Smooth` vs `Stepped`, the Stage-rolled colour for an unset Solid anchor (`RoleA = null`), Color's own regeneration underneath, and the room's palette changing every look.
- Variation *not* available: changing the preset, width, decay, heads or traversal over time. That would be M5 [P]; the M2–M4 record (`Aurora-Pixel-Bar-Engine-Integration-Plan.md` §4.10, M5) states it is deferred until the fixture has been seen lit and does not exist.

### 6.4 Music responsiveness available to a Vibe

Beat/Bar timing for wash/Spider/Pixel Bar steps; `MusicReactive` modulation (loudness, energy rises, beat) of fixture level; Music-mode Transition triggers (bass/transient/beat/energy rise, optional bar/phrase quantisation). All fall back to timer behaviour at the last-heard tempo (120 BPM if never heard) when the beat is lost. **No catalog profile consumes a beat trigger** except `MusicBreath` in the Pulsation Motion profiles, which no Vibe binds.

---

## 7. Vibe similarity and redundancy analysis

Distance between two Vibes = the number of the five engine slots bound to a different profile. Because only Color and Stage vary, **the maximum possible distance is 2.**

### 7.1 The 16 distinct configurations

| | Stage S1 BackdropOnly | S2 BackdropDuet | S3 BackdropAndSpot | S4 AllWashesGentle |
|---|---|---|---|---|
| **Sunset** — SlowAnalogous | Color Flow · Curtain Glow | Color Duet · Curtain Duet | Soft Pulse · Curtain Pulse | Pulsating Duet · Pulse Duet |
| **Moonlight** — SlowSplitComplementary | Disco Glow · Outer Glow | Disco Pulse · Color Shift | Curtain Chase · Groove Flow | Rhythm Chase · Rhythm Flow |
| **Starbound** — MediumComplementary | Dance Pulse · Laser Flow | Beam Dance · Disco Fever | Color Storm · Beat Attack | Spider Chase · Full Throttle |
| **Afterglow** — SlowAnalogousSoft | Last Dance · Night Drift | Slow Groove · Soft Glow | Disco Echo · Midnight Blue | Velvet Flow · Final Glow |

- **Distance 0 (identical bindings): 16 pairs** — every two Vibes in one cell above. They share the same GUID-independent configuration; they would be indistinguishable apart from the random hue seed.
- **Distance 1:** same Stage profile, different phase (only Color differs) — e.g. Color Flow vs Disco Glow; or same phase, different Stage (only the participation/levels differ).
- **Distance 2:** different phase *and* different Stage.

### 7.2 Observable difference by dimension

| Dimension | What actually differs | What is identical |
|---|---|---|
| 1. Fixture participation | S1/S2 = WL+WR; S3 adds Spot; S4 = 6 washes. Three distinct sets | no Vibe lights Spiders, lasers, Pixel Bar; same sets in every phase |
| 2. Spatial colour distribution | S1 both walls the same hue; S2 WR on the Secondary; S3 adds an Accent Spot; S4 backdrop Primary + T-bars Secondary | Which role differs from which is the same in every phase; *how different* depends on harmony (below) |
| 3. Colour evolution | harmony, saturation, hue step per phase | all Drift; all Procedural |
| 4. Motion / choreography | — | none, all 32 |
| 5. Temporal pacing | — | identical Transition (~20 s per look) in all 32 |
| 6. Intensity / energy | four fixed envelopes (35 / 30+12.5 / 25+12.5 %); saturation 0.65 / 0.70 / 0.70 / 0.85 | all static; Brightness 0.85 |
| 7. Effects participation | — | none authored, all 32 |

**Four of the seven dimensions are constant across the entire catalog; the other three vary on only two bindings.**

### 7.3 How different is a "Duet", really?

Secondary hue minus Primary hue, by phase (from `ColorEngine.DeriveHues`): **Sunset +30°, Moonlight +150°, Starbound +180°, Afterglow +30°**. So `BackdropDuet` (WL Primary / WR Secondary) is a subtle two-tone in Sunset and Afterglow and a strong contrast in Moonlight and Starbound. The Accent offset (relevant to Spot in S3) is −30°, +210°, +90°, −30°. In Sunset and Afterglow the Duet and the single-colour variants are close enough to read as a slight hue gradient.

### 7.4 Phase-level observations

- **Sunset vs Afterglow** differ only in saturation (0.70 vs 0.65); same harmony, hue step, transition. Their Vibes are separated by label, not by lighting behaviour.
- **Moonlight** differs by harmony (split-complementary); **Starbound** by harmony, bigger hue step and higher saturation. Neither differs in pacing or motion.
- The Starbound names ("Spider Chase", "Laser Flow", "Beam Dance", "Beat Attack") describe fixtures and behaviours the current bindings never use.

### 7.5 Redundancy summary

- 32 Vibes = 16 behaviours × 2 duplicates; 16 behaviours = 4 colour characters × 4 participation patterns.
- Underused as *axes of difference*: Motion (1 of 18 catalog profiles bound), Transition (1 of 21), Effects (1 of 3), Color (4 of 22), Stage (4 of 5).

---

## 8. Available but underused capabilities

| Capability | Where | Unused by the catalog because |
|---|---|---|
| Spiders lit with lens roles and movement | Stage `LensRoles`; Motion Spider movement/lens/choreography | no Stage profile lights Spiders; BACKLOG step 1 (Spiders last) |
| Generative Spider choreography + 4 templates | `SpiderChoreography`, `SpiderChoreographyTemplates` | not bound by any Motion profile |
| Wash choreography (6 patterns, 4 colour modes) and 7 presets | `WashChoreography`, `WashPresets` | not bound |
| Intensity modulation (5 kinds) | `Modulation` | only `MusicBreath` exists, bound by no Vibe |
| Stage `Random` behaviour, `Coordination` (Synchronized/Opposing), `Ceiling`, `Baseline`, multi-role `ColorWeights` | `StageFixtureRules` | every rule is Fixed/Independent/single-role |
| Independent Stage cadence | `TransitionProfile.StageCadence` | null in all 21 profiles |
| Music-triggered transitions with bar/phrase quantisation | `TransitionMode.Music` | no Music profile exists in the catalog |
| Curated palettes (16) and Random hue progression | `ColorProfile` | all 22 profiles are Procedural + Drift |
| Hue Step Medium/Fast, Triadic/Monochrome harmonies, high saturation | `ColorProfiles` | bound profiles use only 4 of 22 |
| 20 of 21 Transition profiles (4–32 s ladder) | `TransitionProfiles` | only `TimerGentle` bound |
| Baseline laser content (clip/geometry shuffle) | `EffectsProfile.FrontLaser/BackLaser` | no Vibe binds one; laser content unauthored |
| Pixel Bar Base + Animation (11 presets, gradients, drift, traversal) | `MotionProfile.PixelBar` + a Stage entry | no catalog Stage/Motion profile names the bar |
| Room brightness budget | `StageProfile.Budget` | null in every catalog profile; weights provisional |
| Spot as an accent beyond a static 12.5 % | modulation only | Spot has no motion |
| Pixel Bar UV / UV Only as a *look*, not just an effect | Effects | UV is operator-triggered; Vibes cannot author it |

---

## 9. Technical constraints and gaps

### 9.1 Structural constraints on a Vibe

1. **A Vibe is exactly five profile references.** There is no per-Vibe UV, strobe, haze or fixture-level override outside those profiles. UV/strobe/haze/blackout are session-level operator actions and persist across Vibe changes.
2. **One Motion profile per Vibe**, containing at most one wash choreography, one Spider movement/lens-animation entry per scope, one Spider choreography, one Pixel Bar setting and a list of modulation rules. Motion has no cadence: it does not change within a Vibe except through its own internal generators.
3. **Stage fixes participation for the life of a Vibe's look set**; temporary level changes are Motion's job, bounded by Stage's band. A narrow band leaves modulation little to do.
4. **Stage and Color share one clock by default**; an independent Stage cadence exists but Motion cannot be put on a clock.
5. **Handover:** a Vibe change forces a blend of Color and Stage using the *incoming* transition profile; **Motion swaps instantly** (Pixel Bar and wash patterns included); Spider arms hold until blends settle. A cross-fade of Pixel Bar zone colours is [P].
6. **Profile identity:** catalog profiles are shared references; tuned profiles live in `ProfileOverrides` (one optional profile per engine, session-only, survive Vibe/phase navigation, "TUNED" badge). `ProfileSource.Emit` renders C# for promotion into the catalog. **Nothing persists across restarts.**
7. **No limit on counts in the engines.** Profiles and Vibes are static lists compiled into `Aurora.Show`.

### 9.2 Bookkeeping that a redesign must touch

| Item | Detail |
|---|---|
| `VanillaVibeCatalogTests` | asserts exactly 4 phases, **exactly 8 Vibes per phase, 32 total**, unique `Name`/`Id`, and that Names/DisplayNames/Ids match the legacy record. A redesign changes these tests by design |
| `GoldenRegressionTests` | records a hash for each of the 32 Vibes (seeded script: handover, forced look, tuned override, cleared overrides, second handover) on both the legacy-rig-with-Spider-C and the active rig. Any catalog change requires **re-recording** these deliberately |
| UI tile grids | Live and Vibes use `PhaseVibeSelector` (`Controls/Common/PhaseVibeSelector.cs`): columns come from the XAML grid (4), rows are computed from the count, tile height reserved for the largest phase — a count other than 8 is accommodated; tile art is per phase (`Assets/Phases/{Phase}.png`), not per Vibe |
| Default Vibe | each phase has a `Default` name that must exist |
| Specs | `Specs/07-Profiles.md` "Catalog baseline" and `BACKLOG.md` still describe **eighteen** Vibes and a single profile per axis; they are stale (see §9.4) |

### 9.3 Capability gaps relevant to the redesign

| Gap | Effect | Status |
|---|---|---|
| No Motion cadence / regeneration for wash choreography or Pixel Bar | a pattern is fixed for the life of the Vibe | [P] (M5 for the bar; nothing for washes) |
| Stage levels cannot change within a look except via Motion modulation | "energy" within a Vibe is bounded by modulation and by Stage's band | by design |
| Hue Oscillate | named in a planning doc, absent in code | [P] |
| Stage-level Rise&Hold/Oscillate/MusicReactive | exist only as Motion modulation kinds | by design |
| Quiet suppression "never actually dims" | the path computes but does not reach output (`BACKLOG.md`) | open |
| Transition interval retune applies only after the current blend | affects authoring feel, not Vibe design | open |
| Strobe does not punch through a dark Stage; strobe is wash-only (Spider and Pixel Bar excluded) | limits "strobe look" Vibes | by design / open |
| Per-fixture UV intensity — `UvProfile.Intensity` is one scalar | | open |
| Spider C is gone: Curtain-scope motion settings are inert | 9 of 18 catalog Motion profiles are Curtain-scope; their Spider C settings do nothing on the active rig (those that also carry `MusicBreath` still pulse) | stale catalog |
| Pixel Bar absent from all Stage profiles; no Stage profile lights Spiders, lasers' participation is Effects-only | | catalog gap |
| Colour on the curtain/walls differs from the preview | cream walls, sheer curtain, haze all change perceived colour; Spider extraction pales saturated colour in clear air | [U] |

### 9.4 Specification drift found during the audit (documentation only)

- `Specs/07-Profiles.md` "Catalog baseline" and `BACKLOG.md` "Rebuild the profile catalog…" say **eighteen** Vibes bind the same five profiles (`SlowAnalogous`/`BackdropOnly`/`AllOff`/`Timer`/`Standard`). The code has **32** Vibes and four Color × four Stage profiles, all on `AllOff`/`TimerGentle`/`Standard`.
- `Aurora-Fixture-Creative-Capability-Matrix.md` lists multiple Ehaho lasers, Spider C as a fixture, and Stage-level Rise&Hold/Oscillate/MusicReactive and Hue Oscillate as if they existed. The active rig has two lasers, no Spider C, and those behaviours are Motion modulation or absent.
- `Specs/UI/05-Pages.md` describes Stage lens roles and coordination as "not exposed" in one sentence while the Stage tab exposes both.

### 9.5 Verified versus unvalidated, in one table

| Area | Verified in code/tests | Physically validated |
|---|---|---|
| Color / Stage / Transition / Motion engines | yes (823 Show tests; 32-Vibe golden) | Washes, Spot, Spiders, lasers have been used on the rig; **combined output, brightness budget and colour tiers have not been calibrated** |
| Spider choreography, wash choreography | yes | not exercised in the room by a catalog Vibe |
| Effects: UV, strobe, laser | yes | UV additive behaviour reported fixed, confirmation pending; laser Show content unauthored |
| Haze | yes | integrated, uncommissioned |
| **Pixel Bar** (Stage, Motion, UV, Studio) | yes | **none** — fixture not yet arrived |

---

## 10. Implications for the creative redesign

These are observations from the baseline, not recommendations for specific Vibes.

1. **Almost every axis of difference is open.** Today only participation and colour character vary. Motion, pacing, Stage dynamics, music response and effects posture are available as Vibe identity without any new engine capability — but each needs authoring and judging in the room, which is why the catalog was reset.
2. **A Vibe's identity can come from the combination of five profiles, and most are reusable.** Colour (22), Transition (21) and Stage (5) profiles can be mixed freely; Motion and Effects need new profiles (the catalog has no useful ones for the active rig). A new profile is needed whenever the *behaviour* is new (e.g. a Stage that lights Spiders or the bar; a Motion with a wash choreography), not for a new combination.
3. **Variety within a Vibe has three real sources today:** Color regeneration (the only engine producing new variations in the catalog), Spider choreography (the only generative Motion), and shuffled laser content. Stage `Random` levels and role weights, multi-role `ColorWeights`, Random/curated Color progression and music-triggered Transition are also available and unused. Everything else repeats.
4. **The pacing dimension is unused.** Every Vibe changes look every ~20 s; the Transition ladder (4–32 s) and Music mode (with phrase quantisation) are untouched.
5. **Participation is the strongest differentiator and the most constrained by the room.** Stage band levels are unmeasured; the budget is provisional; nine fixtures never light today. The BACKLOG's own rebuild order is Stage → colour tiers → Transitions → Motion → Effects.
6. **Pixel Bar can be designed in now but not judged.** Its engine, presets and UV are complete; its appearance on the curtain is hypothesis (beam overlap, hotspots, dimming at 8 bits, Smooth vs Stepped legibility). A Vibe that depends on it should treat its numbers as provisional and avoid requiring generative variety the bar cannot yet provide (M5 is not built).
7. **Operator instruments sit outside Vibes.** UV, haze, strobe, blackout and the laser *triggers* are operator actions; only baseline laser content is Vibe-authored. A redesign that wants UV or haze "posture" per Vibe would need a new mechanism, which this audit does not propose.
8. **Mechanical bookkeeping is small but real:** the 8-per-phase / 32-total tests, the legacy-name preservation test and 32 recorded golden hashes will all be rewritten as part of any catalog change, deliberately and not to make tests pass.
9. **The agreed design principles are compatible with the engines as built:** four phases as party progression, a count that need not be 32 or 8-per-phase, per-Vibe fixture subsets, manual Vibe switching, autonomous evolution inside a Vibe, and Pixel Bar considered despite pending calibration. None requires new engine capability. Where a principle would *like* more (e.g. Motion that regenerates over time for washes or the Pixel Bar), that capability is **not** present and is flagged in §9.3.

---

### Appendix — principal sources

`Aurora.Show/Catalog/Vibes/*.cs`, `Catalog/Phases.cs`, `Catalog/Profiles/*.cs`, `Catalog/CuratedPalettes.cs`, `Catalog/PixelBarPresets.cs`, `Catalog/SpiderChoreographyTemplates.cs`; `Models/Profiles.cs`, `Models/VibeDefinition.cs`; `Engines/{ColorEngine,StageEngine,MotionEngine,TransitionEngine,EffectsEngine,PixelBarPatterns,PixelBarRunner,MusicalStepping,WashPatterns,SpiderChoreography}.cs`; `ShowDirector.cs`; `Aurora.Rig/Models/{RigDefinition,LaserContentCatalog}.cs`; `Aurora.UI/Controls/Show/*`, `Controls/Common/PhaseVibeSelector.cs`; `Aurora.Show.Tests/{VanillaVibeCatalogTests,GoldenRegressionTests}.cs`; `Specs/05-Rig.md`, `Specs/07-Profiles.md`, `Specs/Show/03-Engines.md`, `Specs/UI/05-Pages.md`, `Specs/Fixtures/*`, `Specs/Planning/{Aurora-Legacy-32-Vibe-Catalog-Record,Aurora-Fixture-Creative-Capability-Matrix,Aurora-Pixel-Bar-Engine-Integration-Plan}.md`, `BACKLOG.md`.
