# Aurora — S5b: Sunset #2 · Curtain Atmosphere, and composition timing

**Status:** Implemented and validated in simulation (2026-11-03). **Not yet seen in a room.** Baseline `d53757b`.
**What this is:** the second experimental Character, the first to use all three of WL, the Pixel Bar and WR and the first with a genuine *Color* composition change; and a bounded scheduling policy for the wait S5a measured.
**What it is not:** a catalogue Vibe (no slot, no draft activated), a new Pixel Bar or Spider primitive, or a claim that it *looks* good. **[Sim]** marks a property of the simulation (the real `ShowDirector`, 16 simulated minutes, synthetic audio); **[R]** needs the rig.

---

## 1. Creative identity

> *A calm, immersive curtain-and-wall composition that develops through gradients, gentle spatial movement, coordinated colour relationships and occasional breathing.*

One field of light across WL, the Pixel Bar and WR. The bar is a real contributor — its Stage band is **0.50–0.70** against the catalogue's 0.32 — and it always shows a **ramp between the two walls' actual colours**, so the three read as one surface rather than three lamps.

| Constraint | Mechanism |
|---|---|
| Only WL, WR, Pixel Bar; all eight zones | Home's Stage names exactly those; the Character executes Stage, so on any Vibe everything else goes dark once the handover blend completes |
| Ceilings | Walls 0.32, bar 0.70; every composition's Stage is validated to be no looser (a looser bar is rejected — tested) |
| No UV, strobe, laser, haze, blackout | No Effects member exists in the model; verified on the output |
| No aggressive flashing | Slowest-to-gentlest gestures only (§2); the Floor background means nothing ever cuts to black |
| Colours not inferred from "Sunset" | Home inherits the selected Vibe's palette; only the two Color compositions name a profile of their own |

All numbers are **provisional**. Colour, hue evolution and the Vibe's own cadence belong to the Vibe's profiles.

---

## 2. Compositions

All keep the same **Pixel Bar Base** — a static Primary → Secondary ramp, with WL wearing Primary and WR wearing Secondary — so nothing a gesture does changes the Base, and a gesture fading to presence 0 leaves exactly the curtain. (MotionCue does not smooth a Base change; there is none to smooth.) Gestures lay over it on the **Floor** background: walls dip to their floor and the bar to its base, never to black, so the Dark-background cut does not occur.

| Id | Expression | Built from | Looks | Dwell |
|---|---|---|---|---|
| **home** | *Curtain field.* The ramp between the walls; each wall breathes on its own 17 s / 23 s cycle | Base + two timer oscillations | Home's | 90–180 s |
| **tide-right / tide-left** | *Traveling light.* A soft wave from WL across the bar to WR (or back), 1.4 s a node, width 3 | `Wave` over WL → PB1–8 → WR, Forward / Reverse | Home's | 60–110 s |
| **gather** | *Converge and release.* Light on the bar converges on its centre and goes back out | `Converge`, ping-pong, over the bar | **Color:** curated Serene family | 70–110 s |
| **answer** | *Spatial dialogue.* Emphasis passes between the walls through the bar and back | `CallResponse` (alternating) over WL → bar → WR | **Color:** Split-Complementary | 70–120 s |
| **breath** | *Unified atmosphere.* The bar swells slowly while the walls breathe against each other | bar 21 s and walls 16 s oscillations | **Stage:** WR opposes WL | 70–120 s |

The two directions of *tide* are separate, equally weighted compositions so successive visits tend to travel the other way, without becoming a short loop. *gather*, *answer* and *breath* change a look, so each may be followed only by Home (which restores Home's looks). No new Motion pattern, Pixel Bar primitive or Spider behaviour was added.

---

## 3. Color / Stage / Motion coordination

| Engine | Where | How it takes effect |
|---|---|---|
| **Color** | *answer* (Split-Complementary) and *gather* (Serene) | the ColorEngine generates the palette, as always; the composition only names the profile. It becomes effective at the layer's next ordinary blend (or one controlled blend, §4) |
| **Stage** | *breath* (Opposing) | likewise, via StageEngine |
| **Motion** | every composition | at presence 0; the gesture enters only after the Color/Stage look it depends on is on stage |

The **bridge is exact**: while Home is established, the bar's end zones equal the colours WL and WR wear (maximum error 0.00 across all 15 runs) **[Sim]**. The colours of both Color compositions were found by measurement to matter: see §7, *the 180° bridge*.

---

## 4. Activation scheduling

### 4.1 The problem (S5a)

A composition that changes a look had to wait for the layer's next ordinary blend. S5a measured **74–99 s average, 99–126 s longest** with no gesture visible. That is a property of not forcing blends, not a bug.

### 4.2 What was added

1. **`TransitionEngine.SecondsToNextBlend(profile)`** — a read-only estimate, in show-time seconds, of when the clock will next *start* a blend. Timer: exact (interval minus elapsed). Music: the fallback window minus its accumulator (an upper bound). Manual or quiet-suppressed: unknown (null). While blending: the rest of the blend plus a full interval. It changes no state and draws no random number (tested against an identical control engine). The clocks are not reset.
2. **The director passes each layer's estimate** to the Conductor with its look observation, for Color and Stage separately, honouring independent cadences (Stage's own clock when the Transition gives it one).
3. **A bounded policy** (`ConductorPreferences`): once a composition's look has been generated by an *idle* layer, ask how far its natural blend is.
   - within **`NaturalWaitSeconds`** (default **30 s**): wait for it — natural pacing is the default;
   - further: ask for **one** controlled look transition on that layer, once per composition;
   - a layer still **blending** toward an older look is left alone (its completion generates the new look and the question is asked again);
   - an **unknown** estimate waits, bounded by **`LookWaitSeconds`** (default 240 s) as before;
   - **`NaturalWaitSeconds` = 3600** reproduces S5a's natural-only pacing exactly (Wall Atmosphere keeps this setting, as the measured baseline).
4. The Conductor's steps are reported as before — *selected, planned, looks generated, look transition started* (`LooksBecomingActive`), *looks active, motion entering, established* — and the diagnostics now also carry the estimate, whether a controlled transition was requested, and the profiles on stage versus planned.

A controlled transition is the same operation as the operator's *Next look* on that layer; it restarts that layer's timer (the cadence then continues from there) and holds Spider arms for its duration (no Spiders are active here).

### 4.3 Before and after **[Sim]** (steady 120 BPM, 3 seeds, 16 simulated minutes)

| | looks waited for | mean wait | max wait | time with no gesture (total / run) | longest gap | controlled transitions | blends begun |
|---|---|---|---|---|---|---|---|
| Wall Atmosphere, natural only (S5a) | 4 | 87 s | **125 s** | 150 s | 125 s | 0 | 20.7 |
| Wall Atmosphere, policy | 4 | **21 s** | **23 s** | 69 s | 23 s | 3 | 21.3 |
| Curtain Atmosphere, natural only | 10 | 46 s | **145 s** | 171 s | 145 s | 0 | 20.7 |
| Curtain Atmosphere, policy (default) | 10 | **27 s** | **42 s** | 112 s | 42 s | 3 | 22.0 |
| the Vibe alone | — | — | — | — | — | — | 20.7 |

The longest gesture-free interval falls from 125–145 s to 23–42 s, for **one controlled transition per run on average** and **no more look changes than the Vibe makes by itself** (21–22 blends against 20.7: a controlled transition restarts the layer's timer, so it replaces a natural blend rather than adding to them). Natural pacing survives where it is close: of the look-changing visits, most were waited for.

*Continuity at the boundary.* No bar zone changes by more than 0.081 of full in 0.1 s anywhere in the 15 runs, and no wall by more than 0.05 in a tick. The `HandoverActive` flag is true only during a controlled transition or the activation handover.

---

## 5. Safety **[Sim], on the composed RigIntent**

| Guarantee | Result |
|---|---|
| Only WL, WR, Pixel Bar active after the handover (Immersive Glow, Color Contrast, Musical Undercurrent, Living Gradient; ten minutes each; and 15 sixteen-minute runs) | **0** foreign-active ticks |
| Ceilings | walls ≤ 0.32; bar ∈ [0.50, 0.70] |
| Walls never below their floor / bar never below its floor / no Dark cut | held for 10 minutes; every wall active every tick |
| All eight bar zones used | every zone lit at some time |
| No gesture ahead of its look; *breath* only against the Opposing Stage look; the Color composition's palette is the look on stage while it is established | **0** violations; **0** colour mismatches |
| No effect, no fault | 0 / 0 |
| Motion's Stage limits follow the look on stage, stricter of two mid-blend, **including the bar** | tested with a tighter bar variant |
| Room Budget | the Home Stage carries none; `BudgetScale` stays **1.00** in every run, so no pumping. The estimate (default weights) averages 0.083–0.089 of the whole rig at full white, peak 0.118–0.135 |

---

## 6. Simulation results **[Sim]**

Curtain Atmosphere on **Immersive Glow**, 5 audio conditions (none, silence, steady 120 BPM, varying energy, beat-lock loss/recovery) × 3 seeds. The 20-second variation threshold is **not** a criterion.

| | |
|---|---|
| Compositions per run | 6 (dwell 17–183 s) |
| Home share | 33–53 % |
| Repeated 3-sequences, back-to-back repeats | none |
| Every composition reached | all six across the runs |
| Colour evolution | 29–47 °/min; two Color compositions, both really in force while established |
| Bar vs walls (mean level) | bar **0.32–0.34**, walls 0.22–0.25 — the curtain leads |
| Controlled transitions per run | 0–2 |
| Time with no gesture visible | 89–140 s of 900 s (10–16 %) |

**Spatial behaviour**, measured as each zone's distance from the ramp the Base alone would give:

| composition | bar deviation | travel | other |
|---|---|---|---|
| home | **0.000** — the bar *is* the ramp | — | walls breathe independently |
| tide-right | 0.150 | **373 steps up, 0 down** | |
| tide-left | 0.132 | 105 up, **306 down** | |
| gather | 0.169 | 229 up, 309 down — both ways | converge and release |
| answer | 0.116 | 145 / 148 | emphasis passes between the halves ~15× a minute |
| breath | 0.000 (it breathes level, not colour) | — | walls in antiphase |

Silence and no audio do not freeze it (compositions and colour keep moving); across the audio conditions the runs are nearly identical, for the same reason as S5a — the compositions run on timers and 120 BPM is the engine's no-lock tempo — so this says the Character degrades gracefully and **nothing** about real music **[R]**.

### Representative timeline (steady 120 BPM, seed 1)

```
   10 s  home established
  176 s  selected tide-left → planned 182 s (Home's looks: no wait) → established 198 s
  288 s  tide-right → 312 s       (travels the other way)
  384 s  home (HomeReturn, after two others) → 407 s
  584 s  selected breath
  590 s  planned: Opposing Stage profile in force, gesture at presence 0
  605 s  look transition started (15 s after planning — natural or a controlled one; either way bounded)
  625 s  motion entering          (the Opposing look is on stage)
  635 s  established → dwell 104 s
  728 s  home (breath may only go Home) → planned 738 s → look blending 741 s → established 767 s
  920 s  tide-left
```

and, with the Color compositions (silence, seed 2):

```
  192 s  selected gather            198 s planned (Serene palette family in force at presence 0)
  198 s  looks generated            216 s look transition started        230 s motion entering        238 s established
  320 s  home                       328 s planned → look 364 s → established 370 s      (the Vibe's palette returns)
  486 s  tide-left (no wait)        500 s established
  600 s  answer (Split-Complementary)            650 s motion entering    658 s established
  768 s  home                       776 s → 797 s
```

Read as a lighting director might: a long settled curtain; a soft wave sweeping across the room and back; a return; the walls begin to trade light while the bar breathes; the palette moves to a different family for a conversation between the walls; settle again. **Plausibly cohesive, calm but moving, spatially expressive, non-repetitive and fit to run unattended [Sim].** That is the simulation's opinion about structure; what the room thinks is §8.

---

## 7. Findings worth keeping

- **The 180° bridge.** A first draft used an HSV ramp on the bar and a Complementary palette for *answer*. The simulation showed the middle zones flipping between a green path and a blue path from frame to frame (a 0.27 step). Exactly opposite hues have no shortest way round. Fixed by blending the Base and the paths in RGB (stable for any pair; the midpoint is merely paler) and using Split-Complementary (150°) for the contrast. Because Home inherits the *Vibe's* palette, which may itself be Complementary, the RGB blend is the robust choice, not a workaround.
- **`ColorWeights.Primary` defaults to 1.** `new ColorWeights { Secondary = 1 }` is a 50/50 roll. WR wore Primary half the time until the bridge probe measured an error of 0.15–0.30 against a WR that should have matched the bar's last zone. Now `Primary = 0` is explicit (with a comment).
- **A Floor-background path changes colour, not brightness, on the bar.** The bar's emphasis in *answer* is a colour shift toward the wave's role colour. A luma-based "head position" missed it entirely; deviation from the base ramp measures it.
- **Pixel Bar luminance is dominated by the Stage band, not the gesture** — hence a band of 0.50–0.70, so that a faint-at-half-output bar (S2 observation) is not what the room gets. Value to be set in the room.

---

## 8. Known limitations

- **A controlled transition is a real look change at a time chosen by the Conductor.** It restarts the layer's timer and, linked, changes Color and Stage together; it is the operator's *Next look* by another trigger. Up to 3 per 15 minutes in the simulation.
- **Still a wait, shorter.** Mean 27 s, max 42 s with the default 30 s window; the window trades pause against natural pacing and is a setting.
- **The estimate is exact only for Timer clocks.** A Music-mode Transition gives an upper bound; Manual or a quiet-suppressed clock gives none and falls back to the 240 s last resort.
- **Wall Atmosphere keeps S5a's natural-only pacing** (`NaturalWaitSeconds` = 3600) so the S5a behaviour stays measurable and its tests unchanged; the policy is a one-line change there, shown above.
- **MotionCue does not smooth a Pixel Bar Base change** — which is why every composition shares one Base. A future composition that wants a different Base needs a different approach.
- **The path's orientation** (bar zone 0 nearest WL) is the repository's provisional assumption; if tide reads backwards, flip the bar in the route.
- **Gather's "release"** is Converge in ping-pong, not a separate Diverge gesture.
- **Studio's Stage and Color editors still show the Vibe's profiles** while the Character runs its own; the strip says so and its tooltip lists the looks on stage against the plan.
- **Synthetic audio only**; four-bar alignment is untested on real music. No luminance correction (S2): bar and wall levels are as authored.
- A Stage-and-Color Character replaces the Vibe's Budget with its Home Stage's (none today).

---

## 9. Physical validation checklist **[R]**

1. **Bar level.** Is 0.50–0.70 right — a real contributor without swamping the walls? Does half output still look faint?
2. **The bridge.** Does the bar read as a ramp between WL and WR? Is the RGB (paler-middle) blend acceptable with your palettes, including ones that are near-complementary?
3. **Tide.** Does the wave travel WL → WR as named (or backwards)? Soft enough? Too slow at 1.4 s a node?
4. **Gather.** Does it read as converging and releasing, or as a pulse?
5. **Answer.** Does the emphasis read as a conversation between the walls? Is a Split-Complementary pair a good contrast?
6. **Breath.** Do the walls in antiphase with a swelling bar read as one atmosphere?
7. **Colour changes.** Are the transitions into and out of the Serene family and Split-Complementary gentle? Does Home's palette feel recognisably the Vibe's when it returns?
8. **Waits.** Is a 20–40 s settle between a Color/Stage composition and its gesture comfortable? Do controlled look transitions ever look like the show lurching? Try `NaturalWaitSeconds` 15 / 30 / 60.
9. **Handover.** Fade from a full Vibe to three fixtures, and back, on choose / drop / Reset.
10. **Operator.** Hold, Next, Auto, Resume; Next while settling is refused.

---

## 10. Recommendations for S6

- **Take the room's verdict first** on the bar band, the wait window and the paler RGB midpoint; none of these should be tuned further in simulation.
- If the 20–40 s settle still reads as a stall, the next lever is not a shorter window but *scheduling the swap against the layer's next blend* (the estimate now exists for that), so a look change is planned rather than requested.
- Decide whether a proven Character graduates to a catalogue Vibe; the export already preserves the binding.
- Candidate follow-ups, all gated on the room: a per-composition Base (needs a Base-change transition), a real Diverge release for *gather*, and an operator-facing control for the wait window.
