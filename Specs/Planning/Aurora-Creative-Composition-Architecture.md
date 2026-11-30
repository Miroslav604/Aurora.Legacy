# Aurora — Creative Composition Architecture

**Status:** Architecture assessment and design proposal. **Nothing here is implemented.** No production code, profile, Vibe, test or golden was changed to produce it.
**Baseline:** commit `3134d67`, tag `aurora-pre-composition-director` (see `Aurora-Pre-Composition-Director-Baseline.md`).
> **Supersession note (2026-11-02):** the Supplemental Review in `Aurora-Show-Architecture-Review.md` (S.8) governs where this design differs — a **separate `Conductor`** with `ProfileResolver`, `EffectsComposer` and `LookBlender` extractions, a four-engine composition model with Motion executed first, whole-Conductor suspension on creative-engine overrides, and a luminance study. See `Aurora-Creative-Architecture-Implementation-Baseline.md`. Text below is preserved as written.

**Question:** how can Aurora.Show make coherent creative decisions, develop a lighting experience over 10–15 minutes without DJ intervention, and keep each Vibe's recognisable identity — without becoming random and without disturbing the 32 Vibes that exist?

**Evidence labels.** **[V]** verified by reading the code (file:line at the baseline commit). **[P]** design proposal. **[A]** assumption that needs measurement or the rig. Where I measured nothing, I say so; no simulation was run for this document.

---

## 1. Executive recommendation

1. **Build a small, typed, deterministic Composition Director that *feeds the existing engines* — it does not replace or sit beside them.** It owns a `CompositionPolicy` (what a Vibe fixes, what it may vary, how it should evolve), plans at the existing *look boundary*, and hands the engines ordinary `ColorProfile` / `StageProfile` / `MotionProfile` / `TransitionProfile` records they already understand. Engine ownership, the layer model and the locked DTO chain are untouched. **[P]**
2. **Use a hybrid decision model: hard-constraint filter → preference-weighted, history-penalised, seeded sampling → a light section state machine for long-form shape.** No LLM, no general rules engine, no scripting language. Everything is a typed record, a few hundred lines of planner, and a decision log a human can read. **[P]**
3. **Do not route autonomous decisions through the operator-override path.** Overrides force blends, light `TUNED`, reset Spider holds and are compared by value; the Director is a *third source* in the existing selection chain (`override > director > Vibe base`). Operator override always wins, per engine. **[P]**
4. **Existing Vibes must stay byte-identical.** `VibeDefinition` gains one optional field (`Composition`, null for all 32). With it null, no new code runs and no random number is drawn; the Director gets its own appended seeded stream, so the 32 golden hashes cannot move. **[P]** (the stream mechanism is verified: §2.8)
5. **Challenge the premise before building it.** Much of Sunset #1's brief is achievable *today* with one carefully authored fixed Vibe (random Stage bands, per-look role rolls, a layered Color/Stage cadence, incommensurate breathing). The Director earns its place only for what fixed profiles cannot do: **changing Harmony, saturation band and motion character between looks, keeping the Stage/Motion/Color choices mutually compatible, remembering what it did, and returning to a recognisable "home".** The plan therefore starts with a **measurement harness and a best-effort fixed-profile Sunset #1 as the control** (§10, §11) and has an explicit go/no-go gate.
6. **Add a perceptual proxy, but only as an offline/diagnostic instrument at first** (and a cheap discrete "signature distance" at runtime). It is uncalibrated and must not be presented as a prediction of what a person sees. **[P][A]**

**Decisions that need your approval** are collected in §12.4.

---

## 2. Verified current architecture

### 2.1 How a look is produced and consumed **[V]**

- `ShowDirector.Tick` evaluates each layer's clock once, then `AdvanceColorLayer` / `AdvanceStageLayer`, then `BuildBlendedIntent`, then Effects, then the room budget last (`ShowDirector.cs:119–146`).
- A **look** is generated *once*, at blend completion, and a *next* look is generated immediately, a full hold ahead of use (`AdvanceColorLayer` `:429`, `AdvanceStageLayer` `:454`). First tick primes both; `ForceNextLook` (`:195`) regenerates.
- The profile that parameterises a look is read **at generation time**, from `_colorOverride ?? _vibe.Color` (`GenerateColor`, `:487`) and `_stageOverride ?? _vibe.Stage` (`GenerateStage`, `:493`). There is no other input.
- **So the look boundary is the natural planning point:** it happens at known moments, once per layer per cycle, and everything downstream (blend, Spider hold release) already hangs off it.

### 2.2 Color **[V]**
`ColorEngine.Generate(profile)` is stateful only in `_seedHue` and `_lastPaletteId`, and reads the profile *per call* (`ColorEngine.cs`). Harmony, saturation, brightness, hue-step and progression are re-read every look, so **a different profile each look is safe**: harmony is a pure function of the seed (`DeriveHues`), and switching Curated↔Procedural carries the seed forward (`GenerateCurated` keeps `SeedHue` in step). The hue-step bands are Slow 10–30°, Medium 30–90°, Fast 90–180°.

### 2.3 Stage **[V]**
`StageEngine.Plan(profile, rig)` samples each *enabled* fixture independently (Fixed = baseline or band midpoint; Random = uniform in band), applies `Synchronized`/`Opposing` coordination by the partner's fraction, clamps to `Ceiling`, then rolls a palette **role** per fixture from `ColorWeights` (`StageEngine.cs`). Roles, not colours, are stored; colours resolve against the live palette, which is why Color and Stage can regenerate independently. A fixture absent from the profile is dark; participation is therefore *a property of the generated look*.

### 2.4 Blending **[V]**
`BlendStage` (`ShowDirector.cs:566`) interpolates dimmer linearly and colour through HSV when a fixture is active on both sides; a fixture *appearing* fades up from black, one *disappearing* fades down. **Participation changes made through Stage are therefore already graceful** — no new mechanism is needed for them.

### 2.5 Transition **[V]**
`ActiveTransition` (`:77`) is read into `Evaluate` every tick. `BlendDuration` is taken at `BeginBlend`; the timer interval is sampled uniformly in `[Min, Max]` from the profile at each `ResetTimer` using the engine's own seeded stream (`TransitionEngine.cs`). `SetProfile` (which zeroes the accumulators) is called only on Vibe/Phase change (`RestartClocks`, `:400`) and linkage change (`SyncLinkage`, `:414`). **A different `TransitionProfile` instance handed to `Evaluate` between cycles does not reset anything.** Layers can be **linked** (one shared blend) or **independent** (`StageCadence`); the Sunset Vibes already use independent cadences (`Meander`: Color Timer 26–38 s with a 14 s blend; Stage Timer 90–120 s with a 20 s blend — `TransitionProfiles.cs:339`).

### 2.6 Motion **[V]**
`_motionOverride ?? _vibe.Motion` is read **every tick** and is **not baked into a look and not cross-faded** (`:546`); Stage's profile rides along as the limits Motion may never exceed (`:549`). Modulation state is kept **by rule index**, so retuning rules in place keeps their phase; the phase accumulates at the *current* cycle length, so a cycle change does not jump the phase, but a `Depth` change steps the level immediately. Per-rule `FixtureNames` and first-match claiming mean two rules with different cycle lengths can breathe two fixtures out of step. `Opposing` inversion comes from **Stage's** `Coordination` and requires both fixtures to be claimed by the same rule (`IsOpposed`).

### 2.7 Overrides **[V]**
`SetProfileOverrides` (`:236`) compares by value (`ProfileValues`), stores all five, then calls `ForceLayers` **only if Color or Stage actually changed** — which settles any in-flight blend, starts a forced blend on the named layers and freezes Spider arms until it settles. Motion, Transition and Effects overrides take effect on the next tick with no forcing. `ClearProfileOverrides` forces a blend if the cleared override differed from the Vibe's own. `GetVibeProfiles` (`:282`) returns the Vibe's *bound* profiles — Studio's idea of "the Vibe" is those five records.

### 2.8 Determinism **[V]**
`ShowDirector(rig, seed)` hands out `new Random(seed*31 + _streams++)`: exactly five streams (Color, Stage, Motion, two Transition clocks; `:102–107`), and `_streams` is used nowhere else. **A sixth stream appended after them cannot change any existing stream.** The golden harness replays a seeded 2400-tick script (handover, forced look, tuned override, cleared overrides, second handover) per Vibe and hashes every fixture.

### 2.9 Budget and Effects **[V]**
The room budget is owned by the Stage profile (`.Budget`), is excluded from look generation (`LookPart`), and is applied last to the final intent (`:145`). Effects are selected by `_effectsOverride ?? _vibe.Effects` and are otherwise operator-driven; the catalog test asserts no Vibe activates UV, strobe, haze or blackout. **Budget weights are uncalibrated** (Pixel Bar 2.0 vs wash 1.0 is a LED-count ratio).

### 2.10 What a fixed Vibe can already do for Sunset #1 **[V]/[A]**
| Brief | Available today with one fixed Vibe? |
|---|---|
| Only WL and WR participate | Yes (Stage lists only them) |
| Bounded fixture intensity | Yes (`Ceiling`, band) |
| Room brightness bounded | Yes (`Budget`, uncalibrated) |
| WL/WR relationship varies between looks | **Partly:** `ColorWeights` rolls a role per fixture per look (e.g. 50/50 Primary/Secondary) |
| Intensity varies between looks | Yes (`Random` band) |
| Colour evolves | Yes (hue progression) — but harmony, saturation and step are **fixed for the Vibe** |
| Out-of-phase breathing | **Yes:** two modulation rules with incommensurate `CycleSeconds` for WL and WR (e.g. 17 s and 23 s repeat only every ~391 s), or `Opposing` |
| Independent Color/Stage cadence | Yes (`StageCadence`) |
| Harmony / saturation band / motion character changes over minutes | **No** |
| Choices stay mutually compatible, with memory and a home to return to | **No** (each engine samples blind to the others and to history) |
| Noticeable change about every 20 s | **Probably not as shipped** — analytically, `Meander` moves colour one 10–30° step per ~40–52 s (hold 26–38 s + 14 s blend) and Stage per ~110–140 s **[A: not measured]** |

That table is the honest case for the Director: it is for the bottom four rows.

---

## 3. Creative composition model

### 3.1 Principle
**A Vibe is a creative identity plus a permission to develop it.** The identity is what a listener would recognise after hearing it three times; the permission is the space the Show may wander in; the development is *how* it wanders (pace, memory, return). Today a Vibe is five fixed points. The proposal makes it a **point (the home composition) plus a region around it plus a way of moving through the region.** **[P]**

### 3.2 Three timescales **[P]**
| Scale | Typical span | Owner | What decides |
|---|---|---|---|
| **Fast** | seconds–tens of seconds | **Motion engine, unchanged** | breathing, pulsation, music-reactive level; per tick |
| **Medium — the Look** | ~15–60 s | **Director, per look boundary** | hue move and harmony, Stage relationship and balance, Motion setting, next hold/blend |
| **Long — the Section** | ~3–6 min | **Director, per section boundary** | a *character* for the next few looks: which harmonies, which relationship family, which motion character, how lively; whether to stay near home or stray |

Only the Medium scale feeds the engines directly; the Long scale narrows what the Medium scale may pick. This keeps the planner tiny: a section is a *filter and a weighting*, not a script.

### 3.3 Identity, freedom, constraint, preference **[P]**
| Concept | Meaning | Example (Sunset #1) |
|---|---|---|
| **Fixed identity** | Invariants that are true of every composition; verified by test | WL/WR only; calm; saturation 0.55–0.80; intensity ≤ cap; no Effects |
| **Hard constraint** | A violation is a bug; filtered before scoring and re-checked after | forbidden fixtures stay dark; per-fixture and room caps |
| **Allowed behaviour** | The set the planner may choose from | harmonies {Analogous, SplitComplementary, Complementary, Monochrome}; motions {none, breath, antiphase, music-pulse} |
| **Preferred behaviour** | Weights within the allowed set | Analogous ×3, Complementary ×1 |
| **Compatibility rule** | A pair that is only valid together | `Opposing` Stage ⇒ both fixtures claimed by one oscillating Motion rule; `Dual-role` Stage ⇒ Harmony must separate Primary and Secondary |
| **Evolution strategy** | How the walk is shaped | sections of 3–6 min; change budget of 1–2 dimensions per look; stability windows; return home every third section |
| **Short-term history** | What not to repeat soon | last K = 6 looks' signatures and descriptors |
| **Long-term variety** | What to have visited over the run | coverage counters per harmony / relationship / motion; under-visited options get a boost |
| **Musical responsiveness** | How much audio may steer, gated by reliability | quantise look boundaries to phrases when locked; tie breath cycle to tempo; never required |

### 3.4 Not every Vibe needs it **[P]**
`Composition` is optional. A Vibe without it is exactly today's Vibe. A Vibe *with* it still carries its five base profiles: they are the **home composition**, the fallback if the Director is off or suspended, and what Studio and `GetVibeProfiles` show.

---

## 4. Fixed versus variable Vibe dimensions

| Dimension | Fixed by the Vibe | Free for the Director (within bounds) | Engine that realises it |
|---|---|---|---|
| Fixtures | **Permitted set** (hard) | which permitted fixtures take part this look (for Sunset #1 both always) | **Stage** (`Enabled` per fixture) |
| Intensity | per-fixture Max/Ceiling, room cap (hard) | balance between fixtures inside the band; baseline within band | **Stage** (`Baseline`, bands, `Coordination`) |
| Colour source | allowed generation modes | Procedural vs Curated per section | **Color** (`Generation`) |
| Harmony | allowed set + weights | which, per look/section | **Color** (`Harmony`) |
| Saturation, brightness | band | value within band | **Color** |
| Hue movement | allowed progression, step band | step size and direction per look | **Color** (`Progression`, `DriftSpeed`) |
| Role relationship | allowed relationships | which relationship this look | **Stage** (`ColorWeights`, `Coordination`) |
| Motion character | allowed behaviours, depth cap, cycle band | behaviour, depth, cycle, phase offset | **Motion** (modulation rules) |
| Cadence | hold and blend bands, linkage options | next hold, next blend, linked/independent | **Transition** |
| Effects | **none** (Director cannot touch them) | — | **Effects (operator)** |
| Room budget | Stage's, never altered | — | **Stage / ShowDirector** |

**Participation** can be a free dimension for a Vibe that permits several fixtures (§8). For Sunset #1 it is fixed.

---

## 5. Decision-making and evolution strategy

### 5.1 Approaches compared **[P]**
| | Weighted random profile pick | Constraint satisfaction + preferences | Rule-based state machine | History-aware planner | **Hybrid (recommended)** |
|---|---|---|---|---|---|
| **Compatibility** | none unless profiles pre-paired | strong, declarative | strong but hand-wired | via filter | **filter (hard + pair rules)** |
| **Continuity** | none | none unless a distance term is added | strong, by construction | via change budget | **change budget + section** |
| **Repetition** | weak (needs "not last") | needs history term | weak | strong | **history penalty + coverage boost** |
| **Perceptual variety** | accidental | needs distance term | by design, brittle | via distance threshold | **distance threshold on signature** |
| **Musical alignment** | bolt-on | extra constraints | extra states | extra input | **gating + quantisation inputs** |
| **Determinism** | trivial | deterministic if search is | trivial | trivial | **one seeded stream, ordered candidates** |
| **Debuggability** | poor (why that one?) | medium (which constraint failed) | good (state names) | medium | **good: candidate table with reasons and scores** |
| **Performance** | trivial | search cost grows | trivial | trivial | **≤ ~50 candidates, once per look: negligible** |
| **Authoring burden** | pre-author many profiles | declare constraints | author every transition | declare history rules | **declare ranges and weights** |

**Recommendation:** the hybrid — a *section state machine* (a handful of states with weights and a "home" rule) on top of a *per-look constrained sampler* with a history/novelty term. Pure weighted random is the failure mode to avoid (compatible by luck, repeats, no shape). A full CSP solver is more machinery than 2–10 discrete choices need. **[P]**

### 5.2 The per-look algorithm **[P]**
```
PlanLook(ctx):                                  // once per look boundary
  1  candidates = enumerate(options allowed by policy ∩ current section's filter)   // small, discrete, ordered
  2  drop any candidate that violates a hard constraint               // reason recorded
  3  drop any candidate that breaks a compatibility rule              // reason recorded
  4  drop candidates closer than MinDistance to the last look (unless a stability window is active)
  5  score = preference weight
          − recency penalty (signature seen in last K looks)
          + coverage boost (under-visited options)
          + home affinity (rises with looks since home)
          + music affinity (only if reliability ≥ gate)
          − change-budget penalty (more than N dimensions changed vs last look)
  6  choose by seeded softmax over scores (temperature = policy "variation")
  7  derive engine-facing profiles from the choice; record the decision
```
Steps 1–5 are pure and unit-testable; step 6 is the only random draw; step 7 is data. **Variation** (0–1) is the softmax temperature and the change budget; **stability windows** simply relax step 4 and lower the change budget for a bounded time (the room is *meant* to hold).

### 5.3 Sections and return **[P]**
A section is a *character*: (allowed harmonies subset, relationship family, motion character set, liveliness). Section changes are state-machine transitions with weights and a cooldown; **every Nth section is `Home`**, which re-centres on the Vibe's base profiles. This is what gives recognisability: the listener sees the home composition recur, with excursions between. A **stability window** is a section variant ("hold") with a bounded length; it never switches Motion off, so the room still breathes. **No section has a fixed script**; sections only change *filters and weights*.

### 5.4 Music **[P]**
Used only through signals Aurora already trusts, and only above a reliability gate (`RhythmReliability ≥ Stable`, `TempoState.Locked`):
- **Quantise look boundaries** to bar/phrase using the existing Transition quantisation primitives (this is the engine's own, verified feature, `TransitionEngine.cs` Step 1–2). The phrase index is the bar-count-derived one (baseline limitation).
- **Tie breathing cycle to tempo** (cycle = k bars) when locked; free-run in seconds otherwise.
- **Energy/loudness** may raise liveliness *inside the identity envelope*; it can never lift a cap.
Without a lock the Director behaves as if music were absent. A Vibe with `Musicality = 0` ignores audio entirely (Sunset #1's default).

---

## 6. Engine integration

### 6.1 The shape: a third source in the existing chain **[P]**

```
                  operator override (Studio)   — always wins, per engine
                          │ none
                  Director-composed (if Vibe.Composition != null and engine not overridden)
                          │ none
                  Vibe's bound profile (today's behaviour, byte-identical)
```
The four read sites become one small `ResolveColorProfile() / ResolveStageProfile() / ResolveMotionProfile() / ResolveTransition()` each. With `Composition == null` each returns what it returns today.

| Engine | Hook (verified) | What the Director supplies | Notes |
|---|---|---|---|
| **Color** | `GenerateColor` `:487` | a derived `ColorProfile` for *the next look* | engine state (seed, last palette) untouched; harmony/saturation/step are parameters it already reads per call |
| **Stage** | `GenerateStage` `:493` | a derived `StageProfile` for *the next look* (participation, band/baseline, `ColorWeights`, `Coordination`) | the Vibe's `Budget` is copied unchanged; hard constraints are enforced here by construction |
| **Motion** | `BuildBlendedIntent` `:546` | a derived `MotionProfile` (modulation rules) read per tick | **no blend exists**, so the Director eases `Depth` itself (see 6.3) |
| **Transition** | `ActiveTransition` `:77` | the next cycle's hold band and blend duration | swapping the instance between cycles resets nothing (§2.5) |
| **Budget** | `:145` | nothing — it reads the Stage profile's `Budget` | cap stays Stage-owned; the Director only *verifies* it in simulation |
| **Effects** | — | nothing | the Director has no reference to Effects |

### 6.2 Why not the override path **[V]/[P]**
Routing through `SetProfileOverrides` would: (a) `ForceLayers` on every Color/Stage change → repeated forced blends, Spider arm freezes and the "TUNED" indicator constantly lit; (b) fight Studio's own override semantics and `ClearProfileOverrides`' value comparison; (c) make "operator wins" impossible to distinguish from "director wins"; (d) put autonomous state into `CurrentProfileOverrides`, which Studio reads to show `TUNED` and to decide what a per-engine Reset restores. A separate source avoids all four, and the Director consults the override fields only to *step aside*.

### 6.3 From plan to engine settings without discontinuities **[P]**
- **Plan once per look boundary, at generation time** — the next look is generated one hold early (§2.1), so the plan for it is decided at the start of the hold and takes effect through the **existing blend**, with no new forced blend, no timer reset and no extra random draw outside the Director's stream.
- **Linked cadence (default):** one decision serves both generation sites (`PlanLook` is invoked once per cycle and cached). **Independent cadence:** `PlanColor` and `PlanStage` are called from their own sites; both read the same section and the other layer's *latest* decision so compatibility rules still hold. (A colour-only look change is legal; a Stage change that would break a standing colour requirement waits or adapts the colour step.)
- **Motion:** changes take effect at the look boundary. The Director supplies a derived `MotionProfile` that is *reference-stable between changes* and, during a change, eases `Depth` (and phase offset) over a few seconds by supplying interpolated records for those ticks. Cycle changes need no easing (phase accumulates at the new rate). This keeps `MotionEngine` unmodified; a later optional engine-side ease is possible but not proposed.
- **Vibe change / handover:** `Director.Begin(vibe)` resets planner state and reseeds from its stream; the existing handover (`RestartClocks` + forced blend) is unchanged and is the only forced blend. Entering a composition Vibe starts at its **home** composition.
- **Override while composing:** setting an override for an engine suspends the Director for *that engine only*; clearing it resumes at the next look boundary with no Director-caused blend (the existing clear already forces one if the values differ). History keeps recording what actually aired.
- **Guard:** after composing, a cheap invariant check in the Director's output stage asserts the hard constraints on what the Director produced (forbidden fixture inactive, caps respected). It **binds the Director, not the operator** — an operator Stage override may legitimately enable anything.
- **Thread/ownership:** planning runs on the show-timer thread inside `Tick`, at look boundaries only; diagnostics are published as an immutable snapshot (the `PathDiagnostics` pattern) read by the UI.

### 6.4 Seeded streams **[P]**
The Director takes a **sixth** stream appended after the existing five. It draws nothing until a composition Vibe is active, so **no existing stream, and therefore no existing golden, can change**. Same seed + same audio script ⇒ same decisions, which the decision log (§6.5) makes testable by hashing it.

### 6.5 Diagnostics **[P]**
A `CompositionDiagnostics` snapshot on `ShowStatus` (like `ShowStatus.Path`): the section and look index; for the last decision, the **candidate table** (each option, accepted/rejected + reason, score components), the chosen option, what *changed* versus the previous look, the distance score, the time to the next planned boundary, and the reasons any engine was not under Director control (override, no policy). The same record is the simulation's log line.

---

## 7. Data model **[P]**

Strongly typed C#, all `record`s, serialisable by reflection like `ProfileValues` and `ProfileSource` already treat profiles; no expression language.

```csharp
// On the existing record — null for all 32 current Vibes.
public sealed record VibeDefinition { /* … existing … */ public CompositionPolicy? Composition { get; init; } }

public sealed record CompositionPolicy
{
    public FixtureBounds    Fixtures   { get; init; }   // HARD: permitted names, per-fixture Max, global cap (verified, never exceeded)
    public ColorFreedom     Color      { get; init; }   // modes, weighted harmonies, saturation band, hue-step pool, curated set
    public StageFreedom     Stage      { get; init; }   // relationships (enum, weighted), balance range, participation options
    public MotionFreedom    Motion     { get; init; }   // behaviours (enum, weighted), depth cap, cycle band, tempo-tie option
    public TransitionFreedom Transition { get; init; }  // colour hold band, blend band, stage hold band, linkage options
    public EvolutionPlan    Evolution  { get; init; }   // sections, home rule, stability windows, change budget, history depth
    public MusicPolicy      Music      { get; init; }   // responsiveness 0–1, reliability gate, quantise on/off
    public IdentityEnvelope Identity   { get; init; }   // energy band, saturation band, motion character set — checked by tests
}

public enum StageRelationship { Unison, Dual, Crossed, Counterweight, OpposingBreath }   // closed set, each maps to existing Stage fields
public enum MotionBehaviour  { None, Breath, Antiphase, SubtlePulse, MusicReactive }       // each maps to existing IntensityModulation records
```
- **Closed enums, not strings:** every relationship/behaviour is a function from the policy's numbers to *existing* profile fields, written once, in C#, and tested. Adding one is a code change with tests, which is the right friction.
- **Compatibility rules** live in one static table keyed by the enum pairs (e.g. `OpposingBreath` requires `Motion ∈ {Breath, Antiphase}` and both fixtures permitted), not in per-Vibe data.
- **Planner state** (`CompositionState`, internal): rng, section state, ring buffer of `LookRecord(signature, descriptors, time)`, coverage counters, looks-since-home, last decision. **Plan** (`CompositionPlan`, immutable): section + look index + the four derived profiles + the rationale. **Engine-facing outputs** are only the four existing profile types.
- **Integration with catalogs:** `Composition` references nothing by name except fixtures; the base five profiles stay in the existing catalogs and remain selectable in Studio. `GetVibeProfiles()` keeps returning them.
- **Backward compatibility:** `Composition == null` ⇒ the code path is today's; the golden harness hashes only fixtures, so it cannot see the new field.

---

## 8. Fixture participation

**Recommendation:** let the Director vary participation *only inside the Vibe's permitted set*, and realise it **through Stage look generation** — the derived `StageProfile` simply enables a subset. **[P]**

- **Why Stage:** participation is already a property of a generated look; `BlendStage` already fades appearing/disappearing fixtures; the room budget and ceilings come with the profile; the existing Stage bands/coordination apply. No new mechanism, no new blend.
- **Why not Motion suppression:** `Suppress` is an instantaneous, intra-look darkening primitive deliberately separate from level modulation. Using it for look-level participation would make fixtures *snap* off and would confuse "disabled by Stage" with "dark by Motion" (the engine distinguishes them on purpose, `MotionEngine.Suppress` remarks).
- **Hard constraint:** the permitted set is applied *when the derived profile is built* (forbidden fixtures are never written) **and** verified by the guard and by simulation. For Sunset #1 the set is {WL, WR} and participation is fixed to both.
- **Future example:** a Vibe permitting WL, WR and Pixel Bar chooses among WL/WR-only, bar-only, all-three and "bar leads, walls follow" as **participation × path-choreography** options; the path choreography built in M1–M2 supplies the spatial relationships (`PathChoreography` is already a Motion-level, Stage-respecting feature). The Director would pick a Motion profile containing a path gesture subject to the same Stage guard. Not needed for Sunset #1.

---

## 9. Creative intelligence and perception

### 9.1 Principle
A technically different output is not necessarily a perceptibly different one. The Director therefore needs *some* notion of "different enough" — but an honest, cheap, and clearly-uncalibrated one.

### 9.2 Is a perceptual estimator needed? **[P]**
**Initially, no runtime estimator.** Authored constraints (minimum hue step, minimum saturation/brightness delta, discrete relationship changes) plus the history penalty are sufficient to *drive* variety. A **proxy estimator is needed offline**, in the simulator and in diagnostics, to *measure* whether the result varies and to tune thresholds against rig observation. The runtime uses only a **discrete signature distance** (cheap, deterministic, explainable); the continuous proxy joins the runtime scoring later only if the offline data shows the signature is not predictive.

### 9.3 Proxy metrics **[P][A]**
Computed on the *on-air per-fixture colour and level* (post-Stage, post-blend, pre-DMX), sampled at 1 Hz offline.

| Aspect | Proxy | Range / unit | Limitations |
|---|---|---|---|
| **Colour difference** | OKLab distance between a fixture's colours at two times, averaged over fixtures weighted by luminance | ΔE_ok; ≈ 0.06 for a ~30° hue step at mid chroma | assumes sRGB-like primaries; Aurora's real emitters (RGBWA/Lime) and gamut clipping differ; no adaptation model |
| **Brightness change** | mean \|ΔL\*\| of per-fixture lightness (Y = level × Rec709 luma) | L\* units | luma weights ignore LED spectra; no room, surfaces or eye adaptation; the budget is uncalibrated |
| **Spatial redistribution** | ½ Σ \|share_f(t₂) − share_f(t₁)\| where share = fixture luminance / total | 0–1 | with two fixtures it is just the WL/WR balance; meaningless when one is dark |
| **Motion variation** | std of total luminance over a 10 s window; plus the modulation descriptor (depth, rate, inter-fixture phase) | luminance units | a coarse stand-in for "the room is moving"; ignores waveform shape |
| **Rhythmic change** | change in dominant modulation period in log₂ ratio; locked vs free-run flag | octaves | only meaningful when Motion is rhythmic |
| **Repetition** | (a) discrete signature (harmony, relationship, motion behaviour, hue bucket 30°, saturation bucket) seen in last K looks; (b) continuous distance to nearest of last K looks below ε | count / distance | bucket edges are arbitrary |
| **Overall perceived energy** | E ≈ mean L\* × (1 + α·depth·rate) plus a small \|dL/dt\| term | relative | a *guard* for "stay calm", not a measure; α unknown |

**Perceived-change event (the 20-second test):** a window starting at *t* "changed" if the weighted sum Δ(t, t+20 s) = w_c·ΔE_ok + w_b·ΔL\* + w_s·spatial + w_m·motion exceeds τ. **τ and the weights are placeholders until an observer session sets them (§11.4).**

**Disclaimer, to be repeated wherever a number is shown:** these proxies are computed from commanded colour and level. They do not model Aurora's emitters, the room, the sheer curtain, ambient UV, adaptation or individual observers, and **must not be read as predicted perception without calibration on the rig.**

---

## 10. Studio authoring **[P]**

**Goal:** a designer states *character*, not rules; a DJ can see *why*.

- **Where:** the Vibes page / a "Composition" section for Vibes that have a policy; the five engine tabs keep editing the home profiles unchanged. A Vibe without a policy shows nothing new.
- **Progressive disclosure, three levels:**
  1. **Character** — four controls: *Variation* (how far from home it strays), *Pace* (how often it moves; slow/medium/lively), *Stability* (how long it is willing to hold), *Musicality* (0 = ignores audio). Named presets: "Calm lounge", "Social glow", "Slow burn". These set the numbers in the lower levels.
  2. **Freedoms** — checklists, reusing the existing pool-checkbox idiom: harmonies allowed, relationships allowed, motions allowed, colour source. Weighted by a simple "prefer" toggle, not a number.
  3. **Bounds (hard)** — permitted fixtures (the existing roster chips), intensity ceilings, saturation band, energy band. Visually distinct and labelled "never exceeded".
- **Authoring order:** policies are written in C# first (typed, tested, reviewable); Studio editing is a later milestone. Exposing a rules editor is explicitly **not** proposed.
- **"Why" inspector:** a timeline strip of looks, each chip showing what changed vs the previous look (hue +37°, relationship Dual→Crossed, breath depth ↑), the distance score, the section and whether it was a home/stability look. Selecting a chip shows the **candidate table**: every option, kept or rejected, with the reason ("rejected: too close to look #14", "rejected: Dual needs Secondary hue ≥ 40° from Primary") and the score parts. A header line says who is in control per engine (Director / operator override / no policy).
- **Operator interaction:** tuning an engine in Studio suspends the Director for that engine and the inspector says so; a "Resume composition" action clears the override.

---

## 11. Sunset #1 worked example, prototype and validation

*(Sunset #1 is not named or approved; this is a design case, and every number is a placeholder to be tuned on the rig.)*

### 11.1 Policy **[P][A]**
| Part | Value |
|---|---|
| **Fixtures (hard)** | permitted {WL, WR}; each Max 0.32 (the existing Sunset band); no other fixture ever active; room estimate cap = the Stage profile's existing `Budget` (verified in simulation only — weights uncalibrated) |
| **Identity** | calm lounge: saturation 0.55–0.80, brightness 0.85, motion depth ≤ 0.35, no Effects, no strobe-like change (max level change rate bounded) |
| **Color** | Procedural; harmonies Analogous ×3, SplitComplementary ×2, Complementary ×1 (restrained saturation), Monochrome ×1; progression Drift/Random; hue-step pool {Medium 30–90°} with a **minimum effective step ≥ 35°** per look so a move is noticeable; Curated Serene as a section option |
| **Stage** | relationships {Unison, Dual (WL Primary / WR Secondary), Crossed, Counterweight (WL:WR level ratio 0.6–1.0), OpposingBreath}; both always participate |
| **Motion** | {None, Breath (depth 0.15–0.35, cycle 14–24 s), Antiphase (WL/WR opposed, cycle 12–20 s), IncommensurateBreath (WL 17 s vs WR 23 s style, jittered per look), SubtlePulse/MusicReactive only if locked and reliability ≥ Stable} |
| **Transition** | **colour:** hold 6–12 s, blend 8–12 s ⇒ a colour move begins every ~16–24 s and is in motion for most of that, which is what makes ~20 s visible; **stage:** independent cadence, hold 40–90 s, blend 14–20 s; look boundaries quantised to phrases only when locked |
| **Evolution** | sections 3–6 min; **change budget 2 dimensions/look**; `Home` every 3rd section (home = the base profiles); stability window prob 0.25, 25–45 s (Motion keeps breathing); history K = 6 |
| **Music** | `Musicality` 0.3: tempo-tied breath and phrase-quantised boundaries when locked, otherwise ignored |

**What 20 s means here.** With the colour cadence above, a hue move of ≥ 35° (≈ ΔE_ok 0.07) is under way during most 20-second windows, and the breath makes luminance move inside the rest. The rule the planner and the test both use: *outside a declared stability window, no 20 s window may be below τ_min.* **[A]**

**A limit worth stating.** With two fixtures the vocabulary is small: colour, level balance, role relationship, timing offset, and breath. "Organic" must come mostly from **incommensurate timing and asymmetry**, not spatial movement. That is a creative ceiling of the brief, not of the architecture.

### 11.2 Illustrative decision record (not real output)
```
t=0:00  Section 1 "Warm unison"  (home)        look #1  Analogous s0.68  Unison      Breath d0.22 c18s   hold 9s blend 10s
t=0:19  look #2  hue +41°  Analogous→Analogous  s0.68→0.62  Unison→Dual   Δ=0.10   change-budget 2/2 ✓  rejected: Crossed (recency #?), Complementary (section filter)
t=0:38  look #3  hue +38°  → SplitComplementary  Dual hold                Δ=0.12   coverage boost: SplitComplementary
…
t=3:40  Section 2 "Counterpoint"  stability window 31 s (breath only)
t=6:10  Section 3 HOME → base profiles resume as the anchor
```

### 11.3 Minimal prototype (plan) **[P]**
| Step | Content | Gate |
|---|---|---|
| **P0 — Measure** | A harness that runs any Vibe headless for 10–15 min, logs decisions/frames and computes the §9 proxies. Run it on **Immersive Glow and a best-effort fixed-profile Sunset #1** (random bands, role rolls, layered cadence, incommensurate breathing). **No production change.** | validates the metrics; gives the *control* numbers; **go/no-go**: if the fixed Vibe already meets the variety/compliance targets, ship that and stop |
| **P1 — Types** | `CompositionPolicy` family, `CompositionPlan`, `CompositionDiagnostics`; optional `VibeDefinition.Composition` (null everywhere) | all 32 goldens pass; compile-only |
| **P2 — Planner (pure)** | enumerate/filter/score/sample, sections, history; unit tests (every rejection reason, determinism, no hard-constraint leak); simulated with no engines | planner tests + 100-seed property tests |
| **P3 — Integration** | the four `Resolve…` seams in `ShowDirector`, sixth stream, Motion depth easing, suspend-on-override, diagnostics on `ShowStatus` | goldens unchanged; a *no-policy* director is tick-for-tick identical; policy director passes compliance in simulation |
| **P4 — Sunset #1** | the policy above as an **experimental, non-catalog Vibe** (selectable like the Curtain Wave profiles, *not* placed in a draft slot yet); a Studio "why" strip | rig session (§11.4) |
| **P5 — Decide** | A/B on the rig vs the fixed control; keep, simplify to profile pools (§12.2 option D), or drop | operator decision |

No Vibe slot, catalog entry or profile is added before P5.

### 11.4 Validation **[P]**
**Objective (automated; headless 900 s × 20 seeds × 4 audio scripts: silence, steady 120 BPM lock, lock lost/regained, energy swells):**

| Check | Pass criterion (provisional) |
|---|---|
| **Hard-constraint compliance** | forbidden fixtures inactive on every tick; per-fixture level ≤ cap; room estimate ≤ cap; zero Effects activations; zero Director-initiated forced blends — **zero violations over all runs** |
| **Variation** | outside stability windows, ≥ 95 % of sliding 20 s windows have Δ ≥ τ_min; none above τ_max (not chaotic) |
| **Chaos / discontinuity** | max frame-to-frame Δ below ε (no snaps); max Δ in any 2 s below a ceiling; Motion `Depth` steps eased |
| **Repetition** | no signature repeated within K looks; nearest-neighbour distance among the last K looks ≥ ε_rep; ≥ 1 home return per 12 min; coverage of every allowed harmony/relationship/motion over a 15 min run |
| **Identity** | every look inside the identity envelope (saturation, energy, motion character) |
| **Determinism** | same seed + script ⇒ identical decision-log hash; different seeds ⇒ different hashes |
| **Regression** | 32 goldens identical; a no-policy director identical to today; new synthetic golden over the decision log |
| **Music robustness** | lock loss/regain neither stalls nor jumps the plan |

**Subjective (rig, not automatable):** a seated observer logs every 20 s "did anything change?" (y/n), "pleasant?", "any abrupt change?"; same session, same music, fixed control vs Director, order randomised, ≥ 10 min each. The observer's responses **set τ and the weights** and decide go/no-go. Objective results prove the machine behaves as specified; **only the rig can show it looks good.**

---

## 12. Alternatives, risks, assumptions and open decisions

### 12.1 Integration alternatives compared
| | **A. Director feeds derived profiles (recommended)** | **B. Director post-processes `RigIntent`** | **C. "Playlist Vibe": a list of pre-authored profile sets rotated with history** | **D. Richer profiles: pools/ranges inside the profile records, engine-side sampling** |
|---|---|---|---|---|
| **Idea** | new planning layer picks parameters; engines unchanged | Director edits intents after the engines | Vibe lists N scenes; a rotator picks | `ColorProfile.Harmonies[]`, Stage relationship pools, etc.; engines sample |
| **Advantages** | engine ownership intact; reuses blends; cross-engine compatibility and history; diagnostics | easy to bolt on | tiny; fully authored; easy to reason about | no new layer; Studio already edits profiles; each engine stays self-contained |
| **Disadvantages** | new layer; override-interaction logic; needs the sim | **violates ownership** (Show would be inventing colour/levels after the fact); breaks blends and budget order | variety bounded by authoring effort; no real compatibility reasoning; repeats visibly | no cross-engine coordination or memory; each pool is blind to the others; profile records grow |
| **Complexity** | medium | low initially, high later | low | medium |
| **Regression risk** | low (null ⇒ no new code path; sixth stream) | high | low | **medium** (touches engine inputs and golden-relevant profile equality) |
| **Performance** | negligible (per look) | per tick | negligible | negligible |
| **Maintainability** | good if the option set stays closed and typed | poor | good | good |
| **Studio impact** | new section + inspector | none | list editor | new pool pickers per engine |
| **Migration of existing Vibes** | none | none | wrap a Vibe as a one-scene playlist | add pools gradually, defaults = today |

**Challenge to my own recommendation.** If P0 shows a well-authored **D-style Vibe or even a single fixed Vibe** meets the 20 s variety and identity targets, **the Director is not justified for Sunset #1**, and the right move is to enrich profiles (D) or ship the fixed Vibe. The Director's unique claims — compatibility across engines, memory, sections with return — should be demonstrated by the simulator *and* preferred by an observer, or dropped. A and D are not exclusive: D can supply richer base profiles for a later A.

### 12.2 Risks **[P][A]**
1. **Complexity creep** into a rules engine — mitigated by closed enums, one compatibility table, no scripting; reject features that need a new DSL.
2. **Metrics mistaken for perception** — proxies are uncalibrated; every report carries the disclaimer; τ is rig-set.
3. **Over-variation destroys calm** — change budget, identity envelope, max-rate checks, stability windows.
4. **Override interaction bugs** (suspend/resume, TUNED, blends) — per-engine suspension rule, explicit tests, no use of the override mechanism.
5. **Golden drift** — null policy ⇒ no code path; sixth stream; no-policy-identical test.
6. **Motion discontinuity** — Depth easing in the Director; test for max frame Δ.
7. **Independent-cadence compatibility** — layers decide at different times; compat rules read the other layer's latest decision; add rules only when a real conflict is found.
8. **Combinatorial test surface** — enumerate small option sets; property tests across seeds.
9. **Two fixtures limit "organic"** — mostly timing/asymmetry; set expectations.
10. **Uncalibrated room budget and spectra** — the cap is verified against a model that is itself uncalibrated; physical measurement required before trusting "room brightness bounded".
11. **Studio drift** — Studio shows base profiles while the Director runs; the inspector must state what is on air, or operators will tune the wrong thing.
12. **Phrase timing is bar-count-derived** — quantisation to "phrase" is approximate (baseline limitation).

### 12.3 Assumptions (all unverified)
Hue steps ≥ 35° with 8–12 s blends read as a visible move to a casual observer; incommensurate breathing reads as organic; analytic cadence figures for `Meander` match what the room shows; OKLab/luma proxies track what the rig produces well enough to rank options; a user will prefer evolution to hold-and-drift for this phase.

### 12.4 Decisions requiring approval
1. **Go-ahead for P0 only** (measurement + a best-effort fixed-profile control), with the **go/no-go gate** before any Director code.
2. **Integration approach A** (Director as a third profile source) over B/C/D — and D as the explicit fallback.
3. **Operator-override semantics:** per-engine suspension; operator always wins; Director resumes on clear.
4. **Policy authoring in typed C# first**; no Studio rule editor; Studio gets the Character presets and the "why" inspector later.
5. **Sections with a home-return rule** versus a flat history-only planner (my recommendation: sections, kept minimal).
6. **Perceptual estimator offline-only** at first; runtime uses signature distance.
7. **Director-side Motion easing** (no `MotionEngine` change) versus an optional engine-side ease.
8. **Prototype vehicle:** experimental non-catalog Vibe (recommended) versus occupying a reserved Sunset draft slot.
9. **Scope:** Sunset #1 only; no other Vibe, profile or catalog change until P5.
10. **Provisional numbers** in §11.1 are placeholders; who sets τ and the identity envelope (rig session with the operator).

### 12.5 What this document does not claim
That any of this looks good (nothing has been seen on the rig); that the proxy metrics predict perception; that Sunset #1 needs a Director rather than a better fixed Vibe; or that the numbers in §11.1 are right. The architecture is designed so each of those can be tested, cheaply, before more is built.
