# Aurora — Pre-Composition-Director Baseline

**Recorded:** 2026-11-04. **Tag:** `aurora-pre-composition-director`. **Purpose:** a clean, tested, recoverable point to return to before Aurora.Show is explored beyond rigid five-profile Vibes (constraint-based composition and autonomous creative evolution). This is a status record, not a design: nothing here proposes the Composition Director. Historical planning documents are not rewritten; this file points at them.

Evidence labels: **Validated** = automated test and/or observed in the running app. **Unvalidated (physical)** = implemented and tested in software, never seen on the rig. **Deferred** = known, not done.

---

## 1. Architecture summary

```
Aurora.Audio → AudioSnapshot → Aurora.Show → RigIntent → Aurora.Rig → RigFrame → Aurora.Dmx → DmxUniverse
                                  (Color, Stage, Motion, Transition, Effects, ShowDirector)         Aurora.UI hosts, orchestrates, previews
```

- **A Vibe is five profile bindings** (Color, Stage, Motion, Transition, Effects) selected by `ShowDirector`; no engine decides which Vibe is active. Profiles are code (catalog) plus in-memory Studio overrides; nothing is persisted to disk.
- **Ownership:** Color → palette (Primary/Secondary/Accent) · Stage → fixture participation, Min/Max/Ceiling, room budget · Motion → movement, spatial choreography, intensity modulation (never colours outside the palette, never above Stage's ceiling, never activates a disabled fixture) · Transition → look evolution and handover, Color and Stage on independent cadences · Effects → operator-controlled (UV, strobe, haze, lasers); no Vibe authors them.
- **Determinism:** each engine gets its own seeded stream (`ShowDirector(rig, seed)`); the 32-Vibe golden regression replays a seeded 2400-tick script per Vibe. New choreography draws no random numbers.
- **Motion is not cross-faded** on a Vibe handover; the profile pointer switches and runner state resets when a feature stops being authored.
- **Preview is first-class:** `RigFrame` is the canonical preview; Studio's path strip reads `ShowStatus.Path` (`PathDiagnostics`), the engine's own per-node output.

## 2. Vibe catalog

**48 slots, 12 per phase; 32 designed Vibes and 16 reserved drafts.** Specs: `Aurora-32-Vibe-Catalog-V1.md` (§13, §14), `Specs/07-Profiles.md` ("VibeDraft").

| Phase | Designed Vibes (existing order, Ids `d00P0001`–`d00P0008`) | Reserved drafts |
|---|---|---|
| Sunset | Immersive Glow, Color Contrast, Living Gradient, Islands of Light, Breathing Atmosphere, Curtain Serenity, The Invitation, Musical Undercurrent | 4, `d0010009`–`d0010012`, **shown** at grid positions 1–4 as inert "Draft" tiles (designed Vibes at 5–12) |
| Moonlight | Disco Spark, Deep Groove, Rhythm Exchange, Liquid Motion, Finding the Groove, Floating Beams, Disco Celebration, Immersive Club | 4, `d002…`, hidden |
| Starbound | Rhythm Machine, Chase Mania, Kinetic Energy, Color Explosion, Spider Symphony, Laser Dimension, Pixel Mayhem, Shadow Strike | 4, `d003…`, hidden |
| Afterglow | Dark Energy, Festive Dance, Midnight Disco, Gentle Landing, Fading Rhythm, Afterhours Drift, Soft Conversation, All Black | 4, `d004…`, hidden |

Phase defaults: Immersive Glow, Disco Spark, Rhythm Machine, Festive Dance. **Identity, position, draft status and implemented Vibe are separate** (reserved `Id`/`Slot`; display `Position`; `VibeDraft` vs `VibeDefinition`). A draft has no profiles, is excluded from every lookup that activates a Vibe, and its tile takes no input. **No Vibe uses the path choreography**; the three Curtain Wave profiles are experimental picker entries bound to no Vibe. **Sunset's four opening slots are undesigned**; design intentions (recorded in the catalog spec §14) are not approved definitions.

## 3. Choreography capabilities

| Capability | Status |
|---|---|
| Wash choreography (six patterns), Pixel Bar base + runner, Spider lens animation, Spider generative choreography, intensity modulation | Validated (pre-existing; golden-covered) |
| **Path choreography**: one cursor over a route of washes and Pixel Bar zones; routes Curtain, Extended curtain, Left/Right cascade, Wall dialogue; bar flip; Stage-disabled nodes close up | Validated in software; **order and look unvalidated (physical)** |
| Gestures: Wave, Converge, Diverge, Call & Response (Sequential / Alternating) | Validated in software; **look unvalidated (physical)** |
| Additive musical clock: bar-aligned beat stepping, bar and phrase signals with timer fallback | Validated with synthetic audio; **not observed against the live tracker** |
| Path events and Spider `StartOn` (Immediately default; phrase / path wrapped / reversed / segment) | Validated in software; **look and feel unvalidated (physical)** |
| Studio: Spiders \| Spatial Path editor, live strip, ProfileSource export | Validated in the running app and by tests |
| Generative variation (M3), per-node span, cross-fade on handover, phrase *detection* | **Deferred** (not started) |

Specs: `Specs/Show/03-Engines.md` ("Path choreography", M1/M1.5/M2), `Specs/UI/05-Pages.md`, `Aurora-Choreography-Evolution-Plan.md` (§0, §0.6, §0.7; historical plan below it).

## 4. Known issues and classification

| # | Issue | Classification | Notes |
|---|---|---|---|
| 1 | Occasional Path Strip vs Stage preview mismatch | **Safe to defer; needs physical/visual confirmation** | Two single frames looked inconsistent and could not be reproduced; two controlled multi-frame captures agreed. Code review found no data race (`PathDiagnostics` is built fresh per tick from arrays not mutated afterwards; the property is a reference assignment). Known structural skew: strip polls at 100 ms, Stage at 33 ms. Not a confirmed correctness defect. |
| 2 | Studio Path editor layout at 95% window | **Safe to defer** | Re-checked at the default window (2432 × 1322): Wave, Call & Response, Converge and the Spider editor all fit without scrolling. Not measured at smaller sizes. |
| 3 | M2 gestures not physically validated | **Requires physical validation** | Checklist: plan §0.7.6. |
| 4 | Phrase timing is `BarIndex / 4`, `/ 8` counted from where tracking began; not musical phrase detection | **Safe to defer** (documented limitation) | Unlocked fallback is a timer at the last tempo. |
| 5 | Spider `StartOn` and its fallback | **Requires physical validation** | Held Spiders are dark lenses on an active fixture, arms still. Path events wait only while a path is playing with a node present, else behave as Immediately. A held Spider's step clock still runs (steps are dropped, not queued). |
| 6 | Room Brightness Budget uncalibrated | **Requires physical validation** | Weights are provisional (Pixel Bar 2.0 vs wash 1.0 is an LED-count ratio and looks inverted against perception). A travelling wave between heavy and light fixtures can make a binding budget pump the whole rig. Untouched in this phase. |
| 7 | Sunset's four opening slots are drafts | **Safe to defer** | By design; awaiting creative design. |
| 8 | M3 generative choreography not started | **Safe to defer** | |
| 9 | A stepped Ping-Pong over two nodes (Wall dialogue) is the same as a forward wrap and reports no turn | **Safe to defer** | Inherent in the head function; documented. |
| 10 | Wash-vs-bar brightness balance, RGB balance, route order, uneven spacing | **Requires physical validation** | Plan §6.4 (P1–P6). |

**Must fix before baseline: none.** The audit and tests found no confirmed correctness defect.

## 5. Test and build results (this baseline)

| Suite | Result |
|---|---|
| Aurora.Show.Tests | 985 pass |
| Aurora.Rig.Tests | 232 pass |
| Aurora.Audio.Tests | 126 pass |
| Aurora.Dmx.Tests | 148 pass, 6 skipped (pre-existing) |
| Aurora.UI.Tests (`-p:Platform=x64`) | 50 pass |
| `Aurora.UI` MSBuild x64 Debug | builds, no errors |

- **32 Vibe golden hashes:** pass, unchanged since before the choreography work; M1 synthetic path golden: pass.
- **Choreography determinism:** every gesture drives identically from a seeded stream and from a `Random` that throws if asked for a number.
- **48-slot integrity (`VibeSlotTests`, 17):** the designed 32 pinned by Id, name and order; four drafts a phase; unique Ids; drafts unlisted, unfindable and ignored by `SetVibe` / `SetVibeFromAnyPhase` (a director asked to play every draft is tick-for-tick identical to one that was not).
- **Effects stay operator-controlled:** the existing catalog test (no Vibe activates UV, strobe, haze or blackout over 1,800 ticks a Vibe) passes; the path writes only `Dimmer`, `IsActive` (darken only), `Color` and `SegmentColors`.
- **No unintended profile or DMX changes:** `git diff 5bd7c9a..HEAD` shows **no change** to `Aurora.Rig`, `Aurora.Dmx`, `Aurora.Audio` or their tests, **no change** to `Catalog/Vibes/`, and only additions to `Catalog/Profiles/` (three experimental Motion profiles and their `All` entries). The deleted lines in the engines are the intentional extractions (the wash level formula, the Spider step line).
- **Running app (Aurora.UI, x64 Debug):** Live grid shows Sunset's four Draft tiles over its eight Vibes; Studio → Motion → Choreography → Spatial Path loads, enables and draws a live strip.
- **Not completed:** anything requiring the physical rig or a live beat tracker; 95% window size exactly (only the default window was checked).

## 6. Physical calibration gaps

Route order and bar orientation (P1); even apparent speed (P2); wash-vs-bar brightness (P3); wall washes and curtain reading as one path (P4); RGB balance of bar and washes (P6); Room Budget weights and pumping; whether Converge, Diverge and Call & Response read as intended on a 3.5 m wall; bar-aligned stepping and phrase events against a real tracker; held-Spider appearance. Procedures: plan §0.5 and §0.7.6.

## 7. Future architectural objectives (not started)

Stated only so the baseline records what it is a baseline *for*: replace rigid per-Vibe five-profile bindings with constraint-based composition and autonomous evolution over the existing layers; keep the layer model, the locked DTO chain, immutable snapshots, Stage's ceilings and operator-owned Effects as invariants; preserve the 32-Vibe golden behaviour as a regression bar for anything that replaces it. How is undecided.

## 8. Recovery

`git checkout aurora-pre-composition-director` restores this state. Earlier anchors: commit `5bd7c9a` (last commit before the choreography work); the vanilla pre-V1 catalog is recorded in `Aurora-Legacy-32-Vibe-Catalog-Record.md` (a tag `aurora-pre-vibe-redesign` is referred to in comments but does not exist in this repository).
