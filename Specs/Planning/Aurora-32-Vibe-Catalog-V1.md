# Aurora — 32-Vibe Catalog V1 (Experimental)

**Status:** Implemented, validated by automated tests, **not yet seen on the rig.** This is a physically testable creative catalog, not a tuned one. Physical validation will decide what to retain, tune, replace or expand.
**Replaces:** the vanilla 32-Vibe reset (every Vibe on one of four Stage profiles, `AllOff` Motion, `Standard` Effects). That catalog's names, Ids and bindings are preserved in `Aurora-Legacy-32-Vibe-Catalog-Record.md`, "Vanilla catalog (pre-V1)", and the repository tag `aurora-pre-vibe-redesign` marks the last commit that carried it.
**Code:** `Aurora.Show/Catalog/Vibes/*Vibes.cs` (bindings), `Aurora.Show/Catalog/Profiles/*Profiles.cs` (the profiles), `CuratedPalettes.cs` (two palettes added). **Tests:** `Aurora.Show.Tests/CatalogV1Tests.cs`, `GoldenRegressionTests.cs`.

## 1. Principles the catalog follows

- **A Phase is a stage of the evening, not a palette.** Nothing infers warm colour for Sunset or blue/violet for Moonlight. Procedural profiles drift around the whole wheel; curated sets are chosen for the *relationship* between the three roles, never for a Phase.
- **One dominant visual idea per Vibe**, supported by behaviours that reinforce it. Differences are spatial (which surface is lit), kinematic (what moves and how), and rhythmic (what the music does to it) — never hue or a few seconds of timing alone.
- **Energy is not brightness.** Starbound's eight Vibes are eight different kinds of peak. Every Vibe stays under the default room-brightness ceiling (`RoomBudgetTests`).
- **Autonomy.** Each Vibe varies on its own for 10–15 minutes through some combination of: Random Stage bands, independent Color and Stage cadences, curated-palette rotation, drifting gradients, free-running oscillators, generative Spider choreography, stochastic Pixel Bar orders, and wash patterns that walk the room.
- **Instruments stay the operator's.** No Vibe activates UV, strobe, haze or blackout (verified over 1,800 ticks per Vibe). No Vibe authors baseline laser content either: Laser Dimension binds `Standard`, and its laser content (`EffectsProfiles.LaserDimension`) is picked by the operator from Live.
- **Nothing here is invented.** No Motion cadence, no Pixel Bar M5 generative choreography, no new laser behaviour. Spider C is retired and is not named anywhere.

## 2. The 32 Vibes

Energy is a 0–10 design intent for the room's *activity*, not a lux value. The peak of the evening is Starbound; early Afterglow stays at 6–7 for communal dancing before settling.

| # | Phase | Vibe | Energy | Dominant visual identity |
|---|---|---|:-:|---|
| 1 | Sunset | Immersive Glow | 1 | Broad, cohesive ambient illumination |
| 2 | Sunset | Color Contrast | 1 | Distinct colour regions across the room |
| 3 | Sunset | Living Gradient | 1 | Slowly evolving curtain colour field |
| 4 | Sunset | Islands of Light | 2 | Pools of light surrounded by darkness |
| 5 | Sunset | Breathing Atmosphere | 2 | Gentle, continuous intensity modulation |
| 6 | Sunset | Curtain Serenity | 1 | Curtain-dominant, minimal surrounding light |
| 7 | Sunset | The Invitation | 2 | The dance area becomes emphasised |
| 8 | Sunset | Musical Undercurrent | 3 | First subtle music-responsive lighting |
| 9 | Moonlight | Disco Spark | 4 | Mirror-ball reflections and playful accents |
| 10 | Moonlight | Deep Groove | 4 | Smooth, sustained rhythmic movement |
| 11 | Moonlight | Rhythm Exchange | 5 | Alternating illumination across room regions |
| 12 | Moonlight | Liquid Motion | 4 | Spatial colour movement across the curtains |
| 13 | Moonlight | Finding the Groove | 5 | Coordinated musical pulses across fixture groups |
| 14 | Moonlight | Floating Beams | 4 | Slow Spider sweeps through the room |
| 15 | Moonlight | Disco Celebration | 6 | Fuller festive disco lighting and reflections |
| 16 | Moonlight | Immersive Club | 6 | Enveloping movement across multiple layers |
| 17 | Starbound | Rhythm Machine | 9 | Strong synchronised musical choreography |
| 18 | Starbound | Chase Mania | 9 | Directional chases across the room |
| 19 | Starbound | Kinetic Energy | 8 | Expansive Spider beam movement |
| 20 | Starbound | Color Explosion | 9 | Rapid colour transformations, spatial contrast |
| 21 | Starbound | Spider Symphony | 8 | Autonomous generative Spider choreography |
| 22 | Starbound | Laser Dimension | 7 | Laser geometry dominates a darker room |
| 23 | Starbound | Pixel Mayhem | 8 | Fast, contrasting Pixel Bar animation |
| 24 | Starbound | Shadow Strike | 9 | Darkness interrupted by sharp rhythmic accents |
| 25 | Afterglow | Dark Energy | 7 | Sparse, high-contrast, strongly rhythmic |
| 26 | Afterglow | Festive Dance | 6 | Broad, lively light for communal dancing |
| 27 | Afterglow | Midnight Disco | 4 | Relaxed mirror ball, subdued support |
| 28 | Afterglow | Gentle Landing | 3 | Movement becomes slower and less prominent |
| 29 | Afterglow | Fading Rhythm | 3 | Gentle musical responsiveness remains |
| 30 | Afterglow | Afterhours Drift | 2 | Sparse, deliberate movement over a calm background |
| 31 | Afterglow | Soft Conversation | 1 | Comfortable, stable illumination returns |
| 32 | Afterglow | All Black | 0 | RGB black; manual UV and lasers available |

**Defaults:** Sunset *Immersive Glow*, Moonlight *Disco Spark*, Starbound *Rhythm Machine*, Afterglow *Festive Dance* (entering Afterglow should still support dancing). **All Black** is an operational Vibe, selectable at any point in the evening; it sits last only by convention.

**Worst-case room brightness** (every enabled fixture at the top of its band in white, as a fraction of the room budget; the default ceiling is 0.50): Sunset average 0.19, Moonlight 0.28, Starbound 0.31, Afterglow 0.23. Rhythm Machine, Chase Mania, Color Explosion and Shadow Strike are the highest (0.45–0.48); their bands were trimmed during validation because the first draft exceeded the ceiling. Asserted in `WorstCaseBrightness_risesThroughTheEvening_andPeaksInStarbound`.

## 3. Engine profile bindings

| # | Vibe | Color | Stage | Motion | Transition | Effects |
|---|---|---|---|---|---|---|
| 1 | Immersive Glow | SlowAnalogous | ImmersiveWash | AllOff | Meander | Standard |
| 2 | Color Contrast | CuratedContrast | RegionContrast | AllOff | SlowField | Standard |
| 3 | Living Gradient | SlowSplitComplementary | CurtainField | GradientSpan | SlowField | Standard |
| 4 | Islands of Light | MediumAnalogous | LightIslands | IslandsDrift | Inhale | Standard |
| 5 | Breathing Atmosphere | MediumMonochrome | BreathingRoom | BreathingAntiphase | Inhale | Standard |
| 6 | Curtain Serenity | CuratedSerene | CurtainOnly | AllOff | Tide | Standard |
| 7 | The Invitation | MediumAnalogous | DanceFloorGlow | InvitationSwell | Gather | Standard |
| 8 | Musical Undercurrent | SlowTriadic | UndercurrentRoom | UndercurrentSwell | Undertow | Standard |
| 9 | Disco Spark | CuratedDisco | MirrorBallRoom | DiscoSparkle | SparkTimer | Standard |
| 10 | Deep Groove | MediumSplitComplementary | GrooveSway | GrooveWave | GroovePhrase | Standard |
| 11 | Rhythm Exchange | MediumComplementary | SideBySide | SideExchange | GroovePhrase | Standard |
| 12 | Liquid Motion | MediumTriadic | CurtainFlow | LiquidCurrent | Current | Standard |
| 13 | Finding the Groove | MediumAnalogous | UnisonRoom | GroovePulse | GroovePhrase | Standard |
| 14 | Floating Beams | CuratedSpiderDistinct | BeamRoom | FloatingSweep | FloatTimer | Standard |
| 15 | Disco Celebration | CuratedFestive | DiscoFullRoom | FestiveSpin | GroovePhrase | Standard |
| 16 | Immersive Club | MediumSplitComplementary | ClubLayers | ClubLayers | GroovePhrase | Standard |
| 17 | Rhythm Machine | CuratedSpiderDistinct | MachineRoom | MachineUnison | PhraseDrive | Standard |
| 18 | Chase Mania | MediumTriadic | ChaseRoom | ChaseSweep | PhraseDrive | Standard |
| 19 | Kinetic Energy | CuratedSpiderDistinct | BeamHall | KineticBeams | PhraseDrive | Standard |
| 20 | Color Explosion | FastRandomTriadic | ExplosionRoom | ExplosionBar | BarFlip | Standard |
| 21 | Spider Symphony | CuratedSpiderDistinct | SymphonyStage | SymphonyGenerative | Composed | Standard |
| 22 | Laser Dimension | CuratedSerene | LaserNight | AllOff | Tide | Standard (laser content is operator-selected) |
| 23 | Pixel Mayhem | CuratedContrast | BarStorm | PixelMayhem | PhraseDrive | Standard |
| 24 | Shadow Strike | CuratedStrike | DarkHits | StrikePulsation | PhraseDrive | Standard |
| 25 | Dark Energy | CuratedSpiderDistinct | SparseStrike | DarkStep | EncoreDrive | Standard |
| 26 | Festive Dance | CuratedFestive | FestiveRoom | FestiveGlide | EncoreDrive | Standard |
| 27 | Midnight Disco | SlowSplitComplementary | BallAndShadow | BallShimmer | Settle | Standard |
| 28 | Gentle Landing | SlowAnalogousRich | LandingWashes | LandingTide | Settle | Standard |
| 29 | Fading Rhythm | MediumAnalogous | EchoRoom | EchoBeat | Ebb | Standard |
| 30 | Afterhours Drift | SlowMonochromeSoft | DriftStage | SparseDrift | Settle | Standard |
| 31 | Soft Conversation | CuratedSoft | ConversationRoom | AllOff | Stillness | Standard |
| 32 | All Black | CuratedBlack | BlackRoom | AllOff | BlackFade | Standard |

**Profile counts (bound by this catalog):**

| Engine | New | Reused (already in the catalog) | Distinct bound | Notes |
|---|:-:|:-:|:-:|---|
| Color | 9 | 10 | 19 | New: eight `Curated*` sets and `FastRandomTriadic`. Reused: the existing procedural profiles. |
| Stage | 32 | 0 | 32 | Stage is where a Vibe's *spatial composition* lives, so each Vibe has its own; none is padding. |
| Motion | 26 | 1 (`AllOff`, used by 6) | 27 | |
| Transition | 18 | 0 | 18 | All use independent Color/Stage cadences; five are shared across several Vibes (PhraseDrive ×5, GroovePhrase ×5). 18 includes `Meander`, added by the Sunset review (§12). |
| Effects | 1 | 1 (`Standard`, used by 31) | 2 | |
| **Total** | **86** | | | Not 160. Curated sets and transitions are shared wherever behaviour is genuinely shared. |

The unreferenced pre-V1 profiles (Backdrop*, the legacy Spider C motion profiles, the old Timer ladder…) are **kept**: they are reusable and are the pool the next tuning pass draws from. Two additions outside the profile files: curated palettes `all-black` (Value 0 on all three roles) and `linen` (three pale tints for comfortable light).

## 4. Fixture participation

`●` lit by Stage · `◐` lit, modulated or moved by Motion · `–` dark. Washes: WL/WR backdrop; L1 L2 / R1 R2 T-bar; Spot is assumed aimed at the mirror ball (see §8). Lasers appear only in #22; Haze and UV are never Vibe-driven.

| # | Vibe | WL WR | L1 L2 R1 R2 | Spot | Spider L/R | Pixel Bar |
|---|---|:-:|:-:|:-:|:-:|:-:|
| 1 | Immersive Glow | ● | ● | – | – | ● |
| 2 | Color Contrast | ● | ● | – | – | ● |
| 3 | Living Gradient | ● | – | – | – | ◐ still ramp |
| 4 | Islands of Light | ◐ | ◐ | – | – | – |
| 5 | Breathing Atmosphere | ◐ | ◐ antiphase | – | – | ◐ |
| 6 | Curtain Serenity | ● | – | – | – | ● |
| 7 | The Invitation | ● dim | ◐ swell | ◐ | – | – |
| 8 | Musical Undercurrent | ● | ◐ loudness | – | – | ◐ comet |
| 9 | Disco Spark | ● faint | L1 R2 faint | ● lead | – | ◐ sparkle |
| 10 | Deep Groove | ◐ | ◐ | – | – | ◐ drift |
| 11 | Rhythm Exchange | ◐ | ◐ | – | – | ◐ crossing |
| 12 | Liquid Motion | ◐ antiphase | – | – | – | ◐ travelling gradient |
| 13 | Finding the Groove | ◐ | ◐ | ◐ | ◐ | ◐ |
| 14 | Floating Beams | ● faint | – | – | ◐ slow sweep | – |
| 15 | Disco Celebration | ◐ | ◐ | ● | ◐ | ◐ |
| 16 | Immersive Club | ◐ | ◐ | – | ◐ | ◐ |
| 17 | Rhythm Machine | ◐ | ◐ | ● | ◐ | ◐ |
| 18 | Chase Mania | ◐ | ◐ | – | ◐ | ◐ |
| 19 | Kinetic Energy | ● faint | – | – | ◐ wide sweep | – |
| 20 | Color Explosion | ◐ | ◐ | ● | ● | ◐ |
| 21 | Spider Symphony | ● faint | – | – | ◐ generative | ● low |
| 22 | Laser Dimension | ● barely | – | – | – | – (+ both lasers) |
| 23 | Pixel Mayhem | ● faint | L1 R2 faint | – | – | ◐ lead |
| 24 | Shadow Strike | ◐ | ◐ | – | ◐ | ◐ |
| 25 | Dark Energy | ● hint | – | – | ◐ stepped | ◐ |
| 26 | Festive Dance | ◐ | ◐ | ● | ● gentle | ◐ |
| 27 | Midnight Disco | ● faint | L2 R1 faint | ● lead | – | – |
| 28 | Gentle Landing | ◐ | ◐ | – | – | – |
| 29 | Fading Rhythm | ● | ◐ | ◐ | – | ◐ |
| 30 | Afterhours Drift | ● | – | – | ◐ sparse | – |
| 31 | Soft Conversation | ● | ● | ● faint | – | ● |
| 32 | All Black | ● black | ● black | – | – | ● black |

## 5. Per-Vibe design: identity, movement, rhythm, variation, neighbour

Closest-neighbour column is the Vibe a guest is most likely to confuse it with; "Why different" is the perceptual reason, stated in room terms.

| # | Vibe | Primary surface | Movement | Rhythm | Autonomous variation | Closest neighbour | Why a guest sees a difference |
|---|---|---|---|---|---|---|---|
| 1 | Immersive Glow | Everything, evenly | None | None | Random bands re-rolled; hue drifts (Meander: colour 26–38 s, composition 90–120 s) | #31 Soft Conversation | Dimmer and drifting; #31 is brighter, steady and near-white. |
| 2 | Color Contrast | Three regions (backdrop / left / right) | None | None | Curated palette rotates; regions keep their roles | #1 | One colour vs. three clearly different colours at once. |
| 3 | Living Gradient | Curtain + bar | A still Primary→Secondary ramp across the bar, bridging WL and WR | None | The whole field (WL, bar, WR) evolves with the palette; WL ≠ WR | #6 | Visibly multi-colour field joining both walls vs. one still colour. |
| 4 | Islands of Light | Two washes at a time, rest dark | Pair exchange every 18 s: outer → backdrop → inner | None | Pairs walk the room; colour 30–45 s, 30–90° a look | #5 | Light *relocates* (and the room goes mostly dark) vs. everything breathing. |
| 5 | Breathing Atmosphere | Whole room | 9 s sine, backdrop against T-bars | None (timer) | Oscillator free-runs; levels re-rolled; a new hue each look (Medium step) | #4 | Continuous swell and fade, nothing goes dark, nothing relocates. |
| 6 | Curtain Serenity | Curtain only (the bar; WL/WR are side-wall uplights kept low) | None | None | Curated sets rotate every ~45 s, blend 18 s | #3 | Single still colour led by the bar, dark T-bars; no gradient. |
| 7 | The Invitation | The Spot on the mirror ball, T-bars supporting | 18 s swell, hold, ease (Spot and T-bars) | None | Swell repeats; colour 28–40 s | #1 | Light gathers on the ball and the floor, backdrop recedes. |
| 8 | Musical Undercurrent | T-bars | Loudness swell; a faint smooth comet once per bar | Overall loudness | Music-phrase colour change (fallback 50 s) | #29 | Follows loudness (swells) rather than the beat (ticks). |
| 9 | Disco Spark | Spot / mirror ball | Bar zones sparkle | Every beat | Spot level re-rolled; curated palette | #27 | Bright ball *plus* sparkling bar; busy and playful. |
| 10 | Deep Groove | Six washes | Wave pings left–right, 4 levels | Every 2 beats | Phrase-driven look changes | #28 | Beat-locked sway with all washes lit; #28 is a slow fill/empty. |
| 11 | Rhythm Exchange | Left 3 vs. right 3 | Hard left/right swap | Every 2 beats | Complementary palette re-dealt on phrase | #10 | One side at a time (hard swap) vs. a travelling wave. |
| 12 | Liquid Motion | Curtain | Travelling 3-colour gradient (16 s) + WL/WR slosh | None | Colour 12–18 s | #3 | Much faster, with brightness sloshing side to side. |
| 13 | Finding the Groove | Whole rig | None spatial | Every group steps together on the beat | Phrase-driven | #11 | Everything pulses at once; nothing alternates. |
| 14 | Floating Beams | Spider beams | Slow mirrored fan, ±0.5 | Free (timer) | Spider-distinct palettes; lens runner | #19 | Slow and gentle vs. wide and fast. |
| 15 | Disco Celebration | Spot + colour wheel round the room | 4-wide chase with travelling colour | Every 2 beats | Random roles; festive sets | #9 | Whole room is lit and colourful; #9 is a dark room with a ball. |
| 16 | Immersive Club | Layers | T-bar wave (4 beats), backdrop breath (11 s), Spiders (0.15 Hz), bar comet (2 bars) | Slow, layered | Four independent periods never re-align | #10 | Several things moving at different speeds. |
| 17 | Rhythm Machine | Whole rig | Pair exchange, stepped arms, converging lenses | Every beat, in unison | Phrase-driven | #18 | Hits in place; #18 is a line travelling. |
| 18 | Chase Mania | Line across the room | 2-wide chase ping-pongs; bar comet follows | Every beat | Phrase-driven | #17 | One directional line vs. synchronised pairs. |
| 19 | Kinetic Energy | Spider beams | ±0.9 mirrored, 0.7 Hz | Lenses converge on the beat | Spider-distinct palettes | #14 | Fast, wide, brighter. |
| 20 | Color Explosion | Wash colours | Comet over a 3-colour bar | Colour *and* composition flip every bar | Random hue jumps; roles re-dealt | #17 | Constant *transformation* of colour and layout, not motion. |
| 21 | Spider Symphony | Spider lenses | Generative choreography: all families, 3–12 lenses, dark repositioning | One step per beat | Never repeats; regenerates | #17 | Spiders write their own pictures; washes barely lit. |
| 22 | Laser Dimension | Air (lasers) | Slow rotation / drift; shapes change every 8–14 s | None | Shape/colour shuffles | #24 | Geometry in the haze, almost no fixture light. |
| 23 | Pixel Mayhem | Pixel Bar | 3 random zones per beat | Every beat | Stochastic order | #20 | Bar is the show; washes are a frame. |
| 24 | Shadow Strike | Whole rig in bursts | Level kicks to the top and decays to black | Every 2 beats | Phrase-driven | #25 | Room *flashes and falls to black*; #25 is stepped geometry. |
| 25 | Dark Energy | Spiders + bar | Stepped arms (opposed), alternating lenses, ends-in walk | Every beat | Phrase-driven; Spider-distinct palettes | #24 | Patterned geometry in near-dark vs. whole-room hits. |
| 26 | Festive Dance | Whole room, comfortably lit | Colours travel one place per 2 bars | Light beat lift | Festive sets incl. red-blue-white | #15 | Calm, no strobe, no dark floor, no laser. |
| 27 | Midnight Disco | Spot / ball | 14 s slow brighten | None | Slow colour; Spot band re-rolled | #9 | Dim, slow, no sparkle bar. |
| 28 | Gentle Landing | Six washes | Fill and empty in order, 7 s a step, ending in darkness | Timer | Pairs advance | #10 | Light *recedes*; no beat. |
| 29 | Fading Rhythm | T-bars + Spot | Soft heartbeat every 4 beats; slow comet | Every 4th beat | Phrase-driven (60 s fallback) | #8 | A pulse on the beat, not a loudness swell. |
| 30 | Afterhours Drift | Backdrop + Spider beams | One lens fades along each arm every 7 s; drift ±0.35 | Timer | Slow | #14 | Sparse, one gesture at a time, very dim. |
| 31 | Soft Conversation | Whole room | None | None | Near-static (colour 2–3 min, blend 60 s) | #1 | Brighter, steady, pale. |
| 32 | All Black | — | None | None | None | #31 | Black. |

### Differentiation assessment (flagged pairs)

Pairs most likely to look alike, and what separates them in the room. These are the first things to check on the rig.

| Pair | Risk | Separator |
|---|---|---|
| #1 Immersive Glow / #31 Soft Conversation | Both "even washes, no motion" | Level (≈0.2 vs. 0.34), drift speed (40 s vs. 2–3 min), palette (analogous procedural vs. pale curated), Spot + bar in #31 |
| #3 Living Gradient / #6 Curtain Serenity | Both curtain-led | Gradient drift vs. single still colour; T-bars dark in both |
| #8 Musical Undercurrent / #29 Fading Rhythm | Both subtle music response on the T-bars | Loudness-following swell (#8) vs. beat-locked decaying pulse every 4 beats (#29). **Weakest pair** — the music-reactive vocabulary is small |
| #9 Disco Spark / #27 Midnight Disco | Both Spot-led | Sparkling bar and brighter ball vs. slow shimmer, no bar |
| #10 Deep Groove / #28 Gentle Landing | Both wash waves | Beat-locked wave (all lit) vs. timer-driven fill/empty ending in darkness |
| #17 Rhythm Machine / #18 Chase Mania | Both full-rig on the beat | Stationary pair hits vs. a travelling line |
| #14 Floating Beams / #19 Kinetic Energy / #30 Afterhours Drift | All Spider sweeps | 0.15 Hz ±0.5 vs. 0.7 Hz ±0.9 vs. very dim single lens; lens animation differs |
| #24 Shadow Strike / #25 Dark Energy | Both dark and rhythmic | Wash flash-and-decay vs. Spider/bar stepped geometry |

None of the 32 differs from another **only** in hue, brightness or a few seconds of timing. Where the design first produced such a pair, it was resolved by changing the lit surface or movement (e.g. Islands of Light was made a travelling pair-exchange rather than a dim Immersive Glow; Gentle Landing a fill/empty tide rather than a dimmer Deep Groove).

## 6. Autonomous variation, in one place

| Mechanism | Used by |
|---|---|
| Random Stage bands (re-rolled every look) | 1, 4, 9, 15, 20, 26, 28 |
| Independent Color / Stage cadence (all Vibes) | all |
| Curated palette rotation (never the same one twice running) | 2, 6, 9, 14, 15, 17, 19, 21, 22, 23, 24, 25, 26, 31 |
| Procedural hue drift / random jumps | 1, 3, 4, 5, 7, 8, 10–13, 16, 18, 27–30; jumps: 20 |
| Free-running oscillators (timer) | 5, 12, 16, 27 |
| Wall-clock drifting Pixel Bar gradient | 3, 10, 12, 16, 21, 26 |
| Stochastic Pixel Bar order (Sparkle / Scatter) | 9, 23 |
| Spider generative choreography | 21 only |
| Wash patterns that walk the room | 4, 10, 11, 15, 16, 17, 18, 28 |
| Music-triggered transitions (phrase / bar) with timer fallback | 8, 10, 11, 13, 15–20, 23–26, 29 |

Pixel Bar M5 generative choreography is **not** used (not implemented). Motion has no independent cadence; Motion stays continuous and only Color and Stage turn over.

## 7. Provisional intensity assumptions

All of these are guesses until the rig is lit with the bar installed.

- **Bands.** Ambient Sunset 0.10–0.40; Moonlight 0.15–0.50; Starbound washes up to 0.42–0.50, Spiders 0.45–0.55, bar 0.45–0.65 (never full); Afterglow follows its Vibe. Fixed bands sit at their midpoint. Each Vibe stays under the default 0.50 room ceiling.
- **Pixel Bar.** 0.15–0.65 anywhere it appears, 0.5–0.6 as the lead (Pixel Mayhem). Animation strengths 0.4–1.0; Base `Level` 0.15–0.8. *Assumption:* eight RGBWA+UV pixels behind one dimmer read as roughly two washes' worth at the same level (the room model's `PixelBarWeight` is 2.0). The LW2418's real output is unmeasured.
- **Spot.** Assumed aimed at a mirror ball. 0.38–0.70 where it leads (Disco Spark 0.55–0.70, Midnight Disco 0.38–0.52).
- **Spiders.** Sweep amplitude is `SweepRange` either side of centre, so ranges above 1 would run past the hardware limit; the widest is 0.9. Speeds are the engine's 0.15 / 0.35 / 0.7 Hz. Assumes nothing about throw, REV or tilt-inverse settings; the 16-cell topology is an addressing scheme, not a physical claim.
- **Lasers.** Slowest named rotation / drift, size pinned at 70 (as the existing clip shuffles), 8–14 s a shape, solid colours only.
- **Cadences.** Every interval and blend is intent, not measurement. Music-triggered profiles rely on the audio layer's phrase detection and fall back to a timer when tempo is unlocked or the music is off.
- **Palette saturation.** Curated sets use the catalog's existing hand-picked values; procedural profiles keep Brightness 0.85 and Saturation 0.65–0.95 (the catalog constraint).

## 8. Special Vibes

**All Black.** Curated palette `all-black` (Primary = Secondary = Accent = black); Stage enables all six washes and the bar at 0.5 (so each stays *awake* — master dimmer up, colour at zero); Motion `AllOff`; the 6 s `BlackFade` blend is an ordinary Vibe transition into black, not Blackout. Verified in `CatalogV1Tests`:
RGBWA is exactly zero through the real Wash renderer; the washes and bar remain active with a non-zero master dimmer; Full Room UV lights all six washes and the bar over the black; a laser override still produces laser output; Blackout is never invoked; leaving the Vibe restores normal light. Spot and the Spiders are dark and lasers/UV/haze are not touched.

**Festive Dance.** Built for kolo and Serbian celebrations. All six washes are always lit (never below 0.2 Dimmer in the tests), comfortable bands (0.32–0.46), Spot and bar on, Spiders gentle (0.22–0.32), curated festive sets including `red-alert` (red / blue / white tricolour). Colours *travel* round the six washes once per two bars (all six stay lit throughout — a size-6 chase), with a light beat lift (depth 0.25). No strobe, no laser, no dark floor, no aggressive Spider sweep.

**Laser Dimension.** The Vibe is the dark, laser-friendly room only (`LaserNight` Stage, `Standard` Effects). Its laser content is the catalog Effects profile `EffectsProfiles.LaserDimension`, which the operator selects from Live's laser picker when the room is cleared — selecting the Vibe never starts a laser. That profile is `GeometryShuffle` on both lasers from shapes the Rig catalog does **not** flag "unconfirmed" (front: Star, Decagon, Dot Ring, Heart Wheel, Spiral, Figure Eight with slow rotation; back: Ellipse Wide, Dash Bar, Rainbow Bar, Zig-Zag, Sine Wave, Backslash with slow drift), solid colours. Nothing is invented. The room is dark so the beams read.

> **Laser output must remain disabled for physical testing until projection geometry, beam containment and exposure safety have been verified.** No Vibe, Laser Dimension included, starts a laser: laser output happens only when the operator turns Live's Laser on and picks content. Keep both lasers physically disabled (shutter/key/power) when testing the rest of the catalog and do not turn laser content on until the room is cleared. The Vibe is a design hypothesis, not a safety verification.

## 9. Known limitations

- **Music-reactive vocabulary is small.** Overall loudness, energy rises and beat are the only reactive sources (plus tempo-locked stepping); #8 vs. #29 and #13 vs. #17 lean on it.
- **Beat-timed behaviour was validated with no audio.** The tests run on the timer fallback at the engine's default tempo. Behaviour with a locked tempo is by design identical in shape but **not** observed; first physical test must have music.
- **Wash patterns step.** Pair exchange / alternating groups switch a wash on and off at step boundaries; at Sunset's 18 s steps that is an abrupt change rather than a fade. Check #4 on the rig; if it reads as a pop, replace with an `IntensityWave`.
- **Pixel Bar spatial semantics.** Zone order against the physical bar (which end is "zone 1") is unchecked.
- **Spider C scope.** Pair settings and the Curtain scope still exist in the engines; the catalog does not use them.
- **Default-Vibe linkage fix.** Making the default Vibe separate-cadence exposed that `ShowDirector` constructed itself with Stage/Color linked regardless of the default Vibe's cadence, so the first override change (or clear) forced a spurious blend. One line in the constructor now syncs linkage at startup. This is the only engine-code change in the catalog work.

## 10. Physical validation requirements

Recommended order, calmest to most demanding. For each, judge: does it look like its identity; is the lit surface the intended one; is it too bright/too dim; is it distinct from its flagged neighbour.

1. **All Black** (no output risk): select, let the 6 s blend finish, confirm RGBWA is dark, then Full Room UV and the lasers on manually (lasers only if cleared), then leave and confirm lighting returns.
2. **Sunset, 1–8** with no music: composition, levels, the bar's gradient and orientation (#3, #12), Islands step (#4), breathing antiphase (#5).
3. **Bar-led checks:** #3, #9, #12, #23 — confirm real output of the LW2418 at the authored levels, and the zone order.
4. **Moonlight with music:** #8–#16. Confirm tempo lock and phrase-timed transitions; judge #10 vs. #11 vs. #13 and #9 vs. #15.
5. **Spider Vibes with a clear room:** #14, #19, #21, #30. Check sweep range against the walls and audience, REV/tilt-inverse, and Spider-distinct palettes.
6. **Starbound peak:** #17, #18, #20, #23, #24. Check room brightness (all four under the 0.50 ceiling in the worst case), no flicker perceived as strobe in #24, and #20's constant transformation is not nauseating.
7. **Afterglow:** #25–#31 in order, then #26 with real dancers.
8. **Laser Dimension (#22)** last, and only after the laser safety checks above.

Record per Vibe: keep / tune / replace; the profile that needs tuning (the tune-and-promote flow via Studio and `ProfileSource` still applies).

## 11. Test coverage added

`CatalogV1Tests` (structure, safety, rig, ranges, brightness progression, determinism, defining behaviour of ~18 Vibes, the All Black suite). `GoldenRegressionTests` now pins one seeded hash per Vibe (all 32 distinct, identical across processes) and keeps the original single-clock baseline as an unasserted legacy record. Tests that assumed the vanilla catalog (`VanillaVibeCatalogTests`, "no Vibe authors choreography/lasers/Pixel Bar" and "every profile is linked/Drift/procedural") were changed deliberately, as listed in the commit.

## 12. Sunset physical review (2026-10-31)

First physical pass over Sunset #1–8 (in daylight). Findings, split between a defect and tuning, and what changed. Everything below is still unvalidated at night.

**Defect (shared engine) — quiet suppression froze every Timer-mode profile.** `TransitionEngine` applied the quiet gate to all modes, so a silent or quiet audio input stopped Timer looks from starting once `QuietSuppressionMinDuration` (3 s) passed — until a forced blend such as a Vibe change. A quiet room is Sunset's normal state, which is why changes appeared absent at 1× and at 50×, and began only after changing Vibes. It now gates Music mode alone: a Timer profile needs no music, and Music profiles still hold their look when the music stops (Musical Undercurrent is unchanged). Measured before the fix: WL colour travel 0.00 over 900 s at 1× and over 60 s at 50× for every Sunset Timer Vibe with a silent snapshot; with no audio it moved. This affects every phase's Timer-mode Vibes in a quiet room, not only Sunset. Time scale itself was correct: it scales Transition only, and Motion deliberately does not (`Specs/08-UI.md`, Pause: "Motion and effects continue running").

| # | Vibe | Observation | Cause | Kind | Change |
|---|---|---|---|---|---|
| 1 | Immersive Glow | Colour too slow | Tide: 40–55 s hold + 18 s blend, 10–30° a look | Tuning | New transition `Meander`: 26–38 s hold, 14 s blend; Stage cadence unchanged. `Tide` kept for #6 and #22 |
| 2 | Color Contrast | Brightness unsure | Daylight | — | None |
| 3 | Living Gradient | Static; bar unrelated to WL/WR | Bar was a 3-colour **cyclic** drift (Primary→Secondary→Accent→Primary, 90 s): its ends never matched WL/WR and the Accent matches no fixture | Tuning (existing capability) | `GradientSpan`: still two-colour ramp, Primary at zone 1 to Secondary at zone 8, bridging WL and WR |
| 4 | Islands of Light | Colour barely changes | Slow step on a single-role room | Tuning | Colour `MediumAnalogous` (30–90° a look). Wash levels unchanged (36–44%): night check |
| 5 | Breathing Atmosphere | Pale T-bars, repetitive | Monochrome keeps V constant while S falls, so Secondary/Accent are 1.2–2.0× Primary's luminance at equal dimmer; Slow step on one hue | Tuning (see engine proposal) | T-bar band 0.12–0.40 → 0.08–0.28; colour `MediumMonochrome` (30–90°, S 0.80). Modulation itself verified correct (0.15–0.37, true antiphase) |
| 6 | Curtain Serenity | WL/WR stronger than the bar | WL/WR are side-wall uplights; only the bar lights the curtain, yet the profile gave WL/WR 0.35 against the bar's 0.26 | Tuning (hierarchy inverted) | WL/WR 0.35 → 0.14, bar 0.26 → 0.42 |
| 7 | The Invitation | Washes dominate, Spot invisible | Four T-bars swung 0.20–0.42 against a Spot fixed at 0.24; a 5.7° pinspot at that level is lost, and the swell never reached the Spot (min = max) | Tuning (hierarchy inverted) | Spot 0.24 → 0.40–0.70 (swells), T-bars 0.20–0.42 → 0.10–0.26, backdrop 0.12 → 0.06 |
| 8 | Musical Undercurrent | Promising | — | — | Unchanged, deliberately |

**Open (engine proposals, not implemented).** (a) *Luminance-compensated Monochrome roles* — derive Secondary and Accent with V reduced as S falls, so the three roles are roughly equal in luminance. Affects `SlowMonochromeSoft` (#30 Afterglow). (b) Wash decomposition hands half of `min(R,G)` to Lime/Amber, which makes pale warm colours look creamy; this waits on the `SubstitutionDepth` calibration already in `BACKLOG.md`. (c) A WL → bar → WR gradient needs no new capability; its orientation (zone 1 at the left) is a Pass A check.

**Remaining physical validation (Sunset).** None of the Sunset changes has been seen at night; the first review was in daylight, where brightness cannot be judged.
- **Night brightness:** #1 Immersive Glow (WL/WR 20–32%, T-bars 14–24%, bar 15–25%), #2 Color Contrast (washes ~26%, bar ~22%) and #4 Islands of Light (lit washes 36–44%) were left unchanged on purpose; judge them in the dark before touching them. Also confirm #6's bar at 42% and #7's Spot at 40–70% are right in the dark.
- **Pixel Bar orientation (Pass A):** the Living Gradient ramp assumes zone 1 is the bar's left end, beside WL. If it is reversed, swap the ramp's roles, not the Stage roles.
- **Pacing:** is `Meander` (26–38 s hold, 14 s blend) right for #1, and are the 30–90° steps in #4 and #5 too quick for Sunset?
- **Focal hierarchy:** does a 5.7° pinspot on the mirror ball carry #7, and does #6 now read as curtain-led?
- **Audio state:** whether the room's input is silent or quiet-but-live. Timer Vibes no longer care; Music Vibes (#8 Undertow, and Moonlight/Starbound/Afterglow Music profiles) still hold their look when quiet, and `IsQuiet` is true below 0.12 RMS, which soft lounge music may sit under.

## 13. Slots 9–12: reserved, undesigned (2026-11-03)

The catalog has grown from 32 to **48 slots** (12 a Phase), but only the first 32 exist as Vibes. Slots 9–12 of each Phase are `VibeDraft` placeholders — a reserved Id, a placeholder name and a slot number, with **no profile bindings and no behaviour** (see `Specs/07-Profiles.md`, "VibeDraft"). They are not Vibes: they do not appear on the Live or Vibes pages, cannot be activated by name or Id, and are not part of the golden regression (the 32 hashes are unchanged). Nothing about what the sixteen new Vibes will be has been decided; Blackout and All Black are not used as a placeholder behaviour (All Black remains Afterglow slot 8, unchanged).

| Phase | Draft slots | Reserved Ids |
|---|---|---|
| Sunset | 9–12 | `d0010009`, `d0010010`, `d0010011`, `d0010012` |
| Moonlight | 9–12 | `d0020009` … `d0020012` |
| Starbound | 9–12 | `d0030009` … `d0030012` |
| Afterglow | 9–12 | `d0040009` … `d0040012` |

**Display.** Only Sunset shows its drafts, as inert "Draft" tiles — see §14. The other phases still show their eight designed Vibes alone. Code: `Models/VibeDraft.cs`, `Catalog/VibeDrafts.cs`, `Catalog/Phases.cs`, `VibeCatalog.cs`. Tests: `VibeSlotTests`.

## 14. Sunset: twelve positions, four reserved (2026-11-03)

Sunset is to open with four new Vibes, not yet designed. Its grid is therefore **twelve positions in four columns and three rows**: positions 1–4 are the four reserved slots (Draft tiles), positions 5–12 are the eight existing Vibes in their existing order.

| Position | Occupant | Identity |
|---|---|---|
| 1–4 | Draft (reserved) | `d0010009`, `d0010010`, `d0010011`, `d0010012` — reserved slots 9–12 |
| 5 | Immersive Glow | `d0010001` |
| 6 | Color Contrast | `d0010002` |
| 7 | Living Gradient | `d0010003` |
| 8 | Islands of Light | `d0010004` |
| 9 | Breathing Atmosphere | `d0010005` |
| 10 | Curtain Serenity | `d0010006` |
| 11 | The Invitation | `d0010007` |
| 12 | Musical Undercurrent | `d0010008` |

**Reserved identity, display position, draft status and implemented Vibe are four different things.** The eight existing Vibes keep their Ids, names, profile bindings and relative order; only the place they are drawn moved. Sunset's default is still Immersive Glow. The four drafts are reserved by Id, not by name or position: the Vibe designed for a slot takes its Id, and takes that slot's position unless the draft list is changed. A draft is a `VibeDraft`, has no profiles, cannot be activated and is drawn subdued and unclickable; it is removed only when a real Vibe replaces it. `VibeSlotTests` pins all of this.

**Design intentions only (not approved definitions):** the four openings are meant to explore, in order, WL/WR establishing the room with coordinated colour; WL/WR in contrasting or complementary colours; the Pixel Bar joining as a curtain-dominant element; and coordinated WL/WR + Pixel Bar spatial choreography. No names, profiles, intensities or choreography have been assigned.
