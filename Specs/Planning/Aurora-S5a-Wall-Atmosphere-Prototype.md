# Aurora — S5a: Sunset #1 · Wall Atmosphere

**Status:** Implemented and validated in simulation (2026-11-02). **Not yet seen in a room.** Baseline `954dda8`.
**What this is:** the first experimental Character — a Vibe that develops several compatible expressions by itself — and the first composition that changes more than Motion.
**What it is not:** a catalogue Vibe (no slot, no draft activated, no existing Vibe touched), Sunset #2, or a statement that it *looks* good. Everything below marked **[Sim]** is a property of the simulation: the real `ShowDirector` driven for 16 simulated minutes, with synthetic audio. Everything marked **[R]** needs the rig.

---

## 1. Creative brief

> *A calm, welcoming atmosphere created by two illuminated walls, with evolving colour relationships and occasional gentle intensity movement.*

The kind of thing a good lighting director settles into for the opening of a party: two walls, nothing else, restrained, moving slowly enough that you notice it only when you look back.

**Hard constraints, and how they are met:**

| Constraint | Mechanism |
|---|---|
| WL and WR only; no Pixel Bar, T-bar washes, Spot or Spiders | Home's **Stage** names only WL and WR, and the Character *executes Stage*, so choosing it on any Vibe takes every other fixture dark once the handover blend completes (§4) |
| Respect per-fixture ceilings | Band 0.18–0.32, ceiling 0.32 on both walls; every composition's Stage is validated to be no looser; Motion modulates only inside Stage's limits |
| No automatic UV, strobe, laser, haze, blackout | The Character model has no Effects member; tested on the output |
| No abrupt flashes or aggressive movement | Slowest breathing 13–23 s cycles, depth ≤ 0.38 of a 0.14-wide band; fades of 6–10 s; no beat-triggered anything |
| Colour is the DJ's, not "Sunset"'s | Colour is **not executed**: the palette is whatever the selected Vibe generates. Wall Atmosphere chooses where light goes and how it breathes, not what colour it is |

The P0 fixed-profile control supplied the starting numbers (the 0.18–0.32 band, the dual-role colour weights, the incommensurate 17 s / 23 s breaths). They are **provisional** — starting points for the room, not findings.

---

## 2. Experimental Character configuration

Registered as **"Wall Atmosphere"** in `ExperimentalCharacters` (beside the diagnostic *Conductor Demo*). It appears in Studio's Character picker and nowhere else. Definition: `Aurora.Show/Catalog/WallAtmosphere.cs`.

| Setting | Value | Why |
|---|---|---|
| `Executes` | Motion + **Stage** | Stage is what isolates the walls and what *Opposing* changes; Color deliberately not executed |
| Rest | 4–10 s | A pause of calm between gestures |
| Home weight boost / max away | ×2 / return Home after at most **two** expressions | Home is the Character's recognisable self |
| History / recency penalty | last 4 / ×0.4 per recent appearance | Avoid short loops without forbidding repeats outright |
| Music alignment | **four bars**, 12 s grace | Move on at a phrase boundary when there is a beat lock; without one, after a short grace — never wait on a beat that isn't there |
| Look wait | 240 s | The one-off last resort in §4.4; never reached in the simulation |

---

## 3. Compositions

All five use Home's Stage unless stated. Every Motion profile is built from existing capabilities (timer-driven oscillating intensity modulation); **no new Motion pattern was added.**

| Id | Expression | Stage | Motion | Dwell | Entry / exit |
|---|---|---|---|---|---|
| **home** | *Gentle atmosphere.* Each wall breathes on its own cycle, so the pair never lines up the same way twice | Home (WL, WR independent) | WL 17 s, WR 23 s, depth 0.25 | 90–180 s | 6 / 6 s |
| **unison** | *Shared breathing.* Both walls rise and fall together | Home | one rule over both, 20 s, depth 0.22 | 60–120 s | 8 / 8 s |
| **dialogue-left** | *Lead and follow.* WL makes a slow swell, WR holds | Home | WL only, 13 s, depth 0.38 | 60–100 s | 8 / 8 s |
| **dialogue-right** | the mirror: WR leads, WL holds | Home | WR only, 15 s, depth 0.38 | 60–100 s | 8 / 8 s |
| **opposing** | *Antiphase.* The walls trade light | **Opposing** (WR opposes WL) | one rule over both, 16 s, depth 0.30 | 90–150 s | 10 / 10 s |

*Alternating the leading wall* is done with two compositions rather than a new capability: dialogue-left and dialogue-right are separate, equally weighted, and the recency penalty makes the leader tend to change between visits. *Opposing* may only be followed by Home, because Home is what restores Home's Stage.

The Conductor moves between them with its existing machinery: weighted draw, no immediate repeat, recency penalty, forced Home return, rests, presence fades.

---

## 4. Multi-engine activation

### 4.1 The problem

The engines do not change at the same moment:

| Engine | Takes effect |
|---|---|
| Motion | immediately (the Conductor swaps it at presence 0) |
| Color, Stage | when their **next look** — already generated one hold ahead — has been blended in by the layer's own cadence |
| Transition | at its scheduling boundaries (not executed) |

So changing Motion and Stage "together" does not produce one composition. Wall Atmosphere's *opposing* is a Motion gesture that **depends on** a Stage relationship; showing it against the old Stage would be wrong.

### 4.2 What was added (the smallest mechanism that works)

1. **Looks record the profile that generated them** (`ColorLook.Profile`, `StageLook.Profile`) — one property each. The Conductor can now tell whether the look *on stage* is the one a composition planned.
2. **Execution is per Character** (`Character.Executes`, default Motion only). Every S4a Character is unchanged. Color and Stage can be added; Transition cannot (validated).
3. **The Conductor distinguishes the steps** and exposes them (`CompositionEstablishment`):

   | Step | Meaning | Observed as |
   |---|---|---|
   | *Selected* | chosen; the outgoing gesture fades | state Exit |
   | *Planned* | profiles in force at presence 0; no look generated from them yet | Stage's pre-generated next look is still the old one |
   | *Looks generated* | the layer's next look now comes from the planned profile | `Next.Profile` = planned |
   | *Looks becoming active* | the layer is blending toward it | `Blending` |
   | *Looks active* | it is on stage | `Current.Profile` = planned |
   | *Motion entering* | the gesture fades in | state Enter |
   | *Established* | everything in place | state Develop |

4. **The gesture waits.** After its rest, a composition's gesture enters only when every look it depends on is on stage. Until then presence stays 0.
5. **Nothing is forced.** When the Conductor changes a layer's profile it replaces only that layer's **idle, pre-generated, unseen** next look, so that the layer's *next ordinary blend* lands on the new profile. A blend already under way is left alone; the look generated when it completes already uses the new profile. No blend is started and the cadence is untouched. (An operator event — choosing the Character, suspension, resume, a fault — does hand the layer over with a forced blend, exactly as an override does.)
6. **Last resort.** If a look has not arrived after the Character's `LookWaitSeconds`, the Conductor asks for **one** ordinary look change on just the awaited layers, once per composition, and counts it as an intervention. Never triggered in the simulation.

### 4.3 What it costs

The pause. After *opposing* is selected, the walls keep their old relationship and the gesture is off until Stage's next ordinary blend arrives; likewise on the way back. In the simulation (Immersive Glow's own cadence), the wait from "planned" to "looks active" averaged **74–99 s** where it occurred, with a longest stretch of no visible gesture of **99–126 s** (§6). During it the room is calm and unchanged, not dark — but it is a real property of not forcing blends, and the main creative question for the room (§8).

---

## 5. Safety guarantees

All verified on the **RigIntent** a broad Vibe produces, not on the Character's definition. **Character validation alone would not have enforced isolation**: the validator checks that a Character's Stage variants stay inside Home's Stage, but Home's Stage is only applied because the Character *executes* it.

| Guarantee | Verified by |
|---|---|
| Only WL/WR ever active after the handover, on Immersive Glow, Color Contrast, Curtain Serenity and Musical Undercurrent, for ten minutes each | `WallAtmosphereTests` (output of the real director) and all 15 simulation runs: **0 foreign-active ticks** |
| During the handover no other fixture is ever brighter than the Vibe alone would make it | `DuringTheHandover_nothingForeignIsEverBrighter…` |
| Both walls ≤ 0.32 | all runs: max 0.32 / 0.28–0.32 |
| Preserve or tighten Home's ceilings; never add a fixture | `CharacterValidator` (every Stage variant), and *opposing* is checked against Home |
| Motion receives the Stage limits of **the look on stage**; during a blend, the stricter of the two | `StageLimits.Stricter` (unit) and `MotionIsLimitedByTheStricterLook…` (a Character whose second look has ceiling 0.20, observed mid-blend). Catalogue Vibes and Motion-only Characters still receive the profile in force, exactly as before |
| No gesture visible while a look it depends on is off stage | 0 violations in 15 runs; the *opposing* gesture is checked independently against the director's own look |
| No effect ever activated | 0 effect ticks; laser, haze, UV and strobe equal the plain Vibe's tick for tick |
| Suspended by any Color/Stage/Motion/Transition override; Effects overrides do not; Reset keeps the Character and resumes from Home unseen; dropping it gives the Vibe's layout back | `WallAtmosphereTests` |
| Existing Vibes unchanged | all 32 goldens, the M1 golden and every S1–S4 test pass untouched |

*Stage's behaviour was not changed.* The director now only records which profile each look came from and, on a Conductor-driven profile change, replaces an idle pre-generated look.

---

## 6. Simulation results **[Sim]**

Wall Atmosphere chosen on **Immersive Glow** (six washes and the bar) so isolation is a real test. 16 simulated minutes (60 s handover/warm-up, then 15 analysed) × five synthetic audio conditions (none, silence, steady 120 BPM, varying energy, beat-lock loss and recovery) × three seeds = 15 runs. The previous 20-second variation threshold is **not** used as a criterion.

| | result |
|---|---|
| Foreign-fixture active ticks | **0** in all 15 |
| Effect ticks, faults, forced looks | **0, 0, 0** |
| Coordination violations | **0** |
| Max wall level (WL / WR) | 0.32 / 0.28–0.32 |
| Compositions per run | 5–7 (dwell 26–183 s) |
| Home share of time | 40–47 % |
| Repeated 3-composition sequences | none (distinct 3-gram ratio 1.00); never the same composition twice running; Home reached after at most two others |
| Colour evolution (Vibe's palette) | 24–29 °/min |
| Largest single-tick level change | < 0.0005; largest 1 s change 0.014–0.017 (of a 0.32 ceiling) |
| Longest stretch with no gesture visible | 10 s (no Stage composition reached) to 126 s |
| Mean wait for a Stage look (runs that had one) | 74–99 s |

**Breathing, measured at each composition's own period** (amplitude of each wall; phase between walls, +1 together, −1 in antiphase), so Stage's slow level changes do not blur it:

| composition | WL | WR | phase |
|---|---|---|---|
| home | 0.017 | 0.017 | +0.35 (independent cycles) |
| unison | 0.014 | 0.015 | **+0.99** |
| dialogue-left | **0.024** | 0.001 | — |
| dialogue-right | 0.001 | **0.017** | — |
| opposing | 0.019 | 0.019 | **−1.00** |

(Amplitudes are of the dimmer, 0–1; a wall's band is 0.14 wide.)

**Silence and no audio do not freeze it**: compositions, colour and breathing all continue (tested). **Across the five audio conditions the runs are nearly identical.** The compositions run on timers; the only music link is the four-bar alignment, and 120 BPM is also the engine's no-lock default tempo (P0 §1.3), so a locked and an unlocked clock produce the same 8 s phrase grid. Only the varying-energy and lock-loss conditions differ, slightly. This says the Character degrades gracefully; it says **nothing** about how it follows real music **[R]**.

**Seeds** change the order and the timing: different composition sequences, same character.

### Representative timeline (steady 120 BPM, seed 1)

```
   10.0 s  home established            (handover and fade-in done)
  176.0 s  selected dialogue-left (Weighted) after home
  182.0 s  planned: Motion swapped in at presence 0 — Home's Stage already on stage, so no wait
  198.5 s  established
  280.0 s  selected unison (Weighted)         → established 305 s
  376.0 s  selected home (HomeReturn: two away)   → established 400 s
  576.0 s  selected opposing (Weighted) after home
  582.0 s  planned opposing: Opposing Stage profile in force, gesture at presence 0
  582.1 s  looks generated        (the layer's idle next look now comes from the Opposing profile)
  584.5 s  looks becoming active  (Stage's own blend begins)
  604.5 s  motion entering        (the Opposing look is on stage; only now does the gesture fade in)
  614.5 s  established            → dwell 132 s
  736.0 s  selected home (OnlyOption: opposing may only go Home)
  746.1 s  planned home: Home's Stage profile in force
  851.5 s  looks becoming active  (105 s after "planned": the wait for Stage's next ordinary blend)
  871.5 s  motion entering        → established 877.5 s
```

Reading it as a lighting director might: a long, unhurried opening on Home; a lead-and-follow, a shared breath, back to Home; then, mid-set, the walls begin to trade light; a quiet two-minute stretch while the room settles back; Home again. **Plausibly calm and plausibly restrained [Sim]. Whether it is *beautiful* is exactly what the simulation cannot tell.** Two things to watch for in the room: the 100-odd seconds of nothing-in-particular after *opposing*, and whether Home's 90–180 s dwell reads as "settled" or "static".

---

## 7. Known limitations

- **The wait for a Stage look** (§4.3) is the price of not forcing blends. Mitigations deliberately *not* taken in S5a: scheduling the swap against the layer's next blend (needs `TransitionEngine` to expose seconds-to-next-blend), or shortening the wait by forcing.
- **Only Stage is executed by this Character.** The Color path is implemented and tested (`ConductorLookTests`) but no composition uses it yet.
- **Transition cannot be executed** (validated). A composition cannot change Color/Stage clock linkage.
- **Studio's Stage and Color editors show the Vibe's profiles**, not the Character's Stage. The strip says so ("Runs its own Stage — the Stage editor shows the Vibe's."). Editing Stage (or any creative engine) suspends the Character and brings the Vibe's full layout back.
- **Choosing or dropping the Character, suspending and resuming do force a handover blend** (as an override does); the Vibe's other fixtures fade out over that blend, they do not cut.
- **Synthetic audio** only; tempo-following is untested on real music. MusicReactive intensity is deliberately unused: its level is constant in silence (measured in S1).
- **Wall Atmosphere replaces the Vibe's Budget** (the Home Stage has none); catalogue Vibes carry none today.
- The Character's Stage is applied from the moment it is chosen; Home's Stage must be on stage before its gesture enters, so on selection there is a short unseen settle.
- No fixture calibration: WL/WR are assumed "acceptable at moderate intensity" (S2); the T-bar washes' brightness is moot here because they are off.

---

## 8. Physical validation checklist **[R]**

1. **Isolation.** Choose it on a broad Vibe: do the T-bars, Spot, Spiders and bar go fully dark in the room, and over how long?
2. **Level.** Are 0.18–0.32 comfortable for WL/WR in the actual room, with haze as played? Is the ceiling right?
3. **Breath.** Are depth 0.22–0.38 on 13–23 s cycles visible-but-gentle, or invisible, or too much? Does *dialogue* read as lead-and-follow rather than as a glitch?
4. **Opposing.** Does antiphase read as warm trade-off or as flicker? Does the Stage change itself (relationship) read, with Motion off?
5. **The wait.** Does a minute or two of a calm, unchanged room after *opposing* feel like rest, or like the show stalled?
6. **Home.** Is 90–180 s long enough to be recognisable and short enough not to feel static? Is 40–47 % Home about right?
7. **Colour.** With different Vibes' palettes (including curated ones), do the two walls' dual roles still read as related?
8. **Music.** With real music, does four-bar alignment land changes on phrases? Does a lost beat lock ever look wrong?
9. **Handover.** Is the fade from a full Vibe to two walls (and back, on drop/Reset) gentle enough?
10. **Operator.** Hold, Next and Auto in the room; does Next feel immediate and Resume safe?

---

## 9. Implications for S5b

- **Sunset #2** can reuse the whole mechanism; the question it will ask is which engines its compositions change. If one needs Color, the Color path is ready but unexercised on a real Vibe.
- **The Stage-look wait is the thing to design around.** S5b should decide, with the room's verdict on §8.5, whether to (a) accept it, (b) schedule composition changes against Stage's next blend, or (c) author Stage compositions sparingly and prefer Motion-only expressions between them.
- A Character that changes the *layout* (Wall Atmosphere) and one that only changes *gestures* (Conductor Demo) behave differently under Suspend/Resume and Reset; the Studio strip handles both, but the room's verdict on the handover blends matters more for layout-changing ones.
- Calibration (S2 §8) and any luminance work remain independent of this and still pending the room.
