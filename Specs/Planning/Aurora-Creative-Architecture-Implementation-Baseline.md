# Aurora — Creative Architecture Implementation Baseline

**Status:** Checkpoint, 2026-11-02. Consolidation and validation only: no Show, Rig, DMX, catalog, profile or golden change. **S1 has not started.**
**Detail lives elsewhere.** This page summarises; it does not repeat `Aurora-Show-Architecture-Review.md` (governing: its Supplemental Review), `Aurora-Creative-Architecture-Roadmap.md`, `Aurora-Creative-Composition-Architecture.md`, `Aurora-Creative-Composition-P0-Results.md`.

## 1. Repository commit
- Production code is exactly `3134d67`, the recovery point (tag `aurora-pre-composition-director`, unmoved). Everything added on top is the P0 harness (`Aurora.Show.Tests/Measurement/`, `MeasurementTests.cs`), the `artifacts/` ignore rule, and planning documents. The commit that carries this file is the checkpoint; `git log -1 -- Specs/Planning/Aurora-Creative-Architecture-Implementation-Baseline.md` names it.

## 2. Validated architecture recommendation (Supplemental Review S.8)
- **Separate `Conductor`**; `ShowDirector` stays the coordinator.
- **`ProfileResolver`** (director scope; the UI's `AuroraSessionService.Resolve` deliberately stays separate — it expresses operator intent).
- **`EffectsComposer`** and **`LookBlender`** verbatim extractions (golden-gated; `ShowDirector.WithUv` needs a forwarder or four test call-site edits).
- **Four-engine composition model** (Color, Stage, Motion, Transition; never Effects) from the outset; **v1 executes Motion only**.
- **Whole-Conductor suspension** while any of the four creative-engine overrides is active; Effects overrides do not suspend.
- **`MotionCue`** with consumer-specific presence mapping (bar, washes/path, intensity modulation; Spiders deferred).
- **Luminance study**, not a predetermined fix; the merge-point correction is ruled out.
- **Studio:** status strip, Hold, Next composition, experimental Character activation via `ProfileOverrides.Character`.

## 3. P0 findings and limitations
Reproduced at consolidation: seed-1 determinism hash `543924eed48b98e2` identical across runs; 135 runs in 76 s; 20 s coverage A 28 %, B 76 %, C1 24 %, C2 41 %, E1 43 % (0 % in silence), paths 100 %; hue travel, total-luminance max/min (≈ 7×) and seed spreads match the report.
- Findings: static feel is mostly authoring; a luminance gap exists across Color and Stage; ambient Sunset Vibes ignore the music; path choreography loops with hard-cut "Dark" backgrounds.
- Limitations: audio is synthetic, not music; thresholds are provisional placeholders; commanded colours are treated as sRGB; nothing was calibrated against a person in the room. A minor harness inconsistency: `EffectTicks` counts per tick and per sample in different places (only used as a zero check).

## 4. Current Show capabilities
32 Vibes in a 48-slot catalog (16 reserved drafts, non-activatable); five profile types per Vibe; M1–M2 path choreography; Pixel Bar rendered but not addressed by Show beyond the Vibes that name it. **No Vibe authors a laser, UV, strobe, haze or blackout.** Laser Dimension binds `EffectsProfiles.Standard` (verified in source and test); its laser content is the operator-picked `EffectsProfiles.LaserDimension`.

## 5. Known defects and physical validation gaps
- Documentation: the Review's Supplement claimed a Vibe authors lasers; corrected in place (S.1.3, S.3 row 4).
- Total luminance wanders ≈ 7× as hue walks; whether it is noticed is unverified (needs the room).
- Path "Dark" backgrounds hard-cut washes (D1–D3 snap ticks).
- Needs the rig: perceptual thresholds, luminance perception, Spider behaviour, Sunset compositions.

## 6. Approved direction for S1 (extraction only)
`ProfileResolver`, `EffectsComposer` (with `WithUv` forwarder), `LookBlender` loop extraction, plus Motion-switch audit tests as the safety net. All 32 Vibe golden hashes and the M1 synthetic path golden must stay byte-identical. No Conductor in S1.

## 7. Deferred
Conductor itself (S4); `MotionCue`/presence (S3); luminance study (S2); Color/Stage/Transition composition execution; Spider presence; Studio Character UI; Sunset prototypes; any new Vibe or profile; calibration against the room.

## 8. Test and build results (this checkpoint)
| Suite | Result |
|---|---|
| Aurora.Show.Tests | 1007 passed, 0 failed (includes the 32 Vibe golden hashes, M1 path golden, 48-slot integrity, draft non-activation, determinism, Effects operator control, 21 harness instrument tests) |
| Aurora.Rig.Tests | 232 passed |
| Aurora.Audio.Tests | 126 passed |
| Aurora.Dmx.Tests | 148 passed, **6 skipped** (hardware-dependent; not failures) |
| Aurora.UI.Tests (x64) | 50 passed |
| Aurora.UI build (VS MSBuild, Debug x64) | succeeded, no errors |
| P0 runner (`AURORA_P0=1`) | passed; results reproduce the report |

No golden baseline, Rig mapping or DMX mapping was modified.
