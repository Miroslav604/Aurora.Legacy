# Aurora — Legacy 32-Vibe Catalog Record

**Status:** Historical record only. *(Superseded by Catalog V1 — see `Aurora-32-Vibe-Catalog-V1.md`; the vanilla catalog that immediately preceded it is recorded in "Vanilla catalog (pre-V1)" below.)* Captures the 32-Vibe catalog's engine-profile assignments exactly as they stood immediately before the catalog was reset to vanilla profiles for the M1-cleanup/M2 implementation pass (see `Specs/Planning/Aurora-Engine-Implementation-Plan.md`). Nothing here is live configuration — read `Aurora.Show/Catalog/Vibes/*.cs` for the current catalog.
**Why this exists:** the operator approved resetting all 32 Vibes' authored profiles to simple vanilla configurations so Stage's architecture could be simplified without legacy-compatibility constraints. Vibe identity (`Id`, `Name`, `DisplayName`) was preserved through the reset; only the five engine-profile bindings (Color/Stage/Motion/Transition/Effects) were replaced. This document is the design history for whoever redesigns the creative catalog later (requirements §11, gate 5) — it is not a spec to restore verbatim, since the Stage profiles it references (the old named-group shape) no longer exist in the engine at all.

## Sunset Phase (8 Vibes)

Source: `Aurora.Show/Catalog/Vibes/SunsetVibes.cs`, as last retuned 2026-10-12. Progression intent: "Color Flow, Color Duet, Soft Pulse, and Pulsating Duet represent the first hour of a party... gentle color evolution at the start, building to more vivid, music-responsive movement." The second four ("Curtain Glow/Duet/Pulse/Pulse Duet") introduced Spider C as a curtain-backdrop fixture alongside WL/WR, replacing an earlier "Ember/Velvet/Disco Lounge/Accent" batch.

| Name | Id | Color | Stage | Motion | Transition | Effects |
|---|---|---|---|---|---|---|
| Color Flow | `b0010005-...` | SlowAnalogous | BackdropOnlyUnified | AllOff | TimerGentle | Standard |
| Color Duet | `b0010001-...` | SlowSplitComplementaryRich | BackdropOnlyDuet | AllOff | TimerGentle | Standard |
| Soft Pulse | `b0010002-...` | MediumAnalogous | BackdropOnlyUnified | Pulsation | TimerPulsing | Standard |
| Pulsating Duet | `b0010004-...` | MediumSplitComplementary | BackdropOnlyDuet | Pulsation | TimerPulsing | Standard |
| Curtain Glow | `b0010003-...` | SlowAnalogous | BackdropAndCurtainUniform | CurtainStaticPosition | TimerGentle | Standard |
| Curtain Duet | `b0010006-...` | SlowSplitComplementaryRich | BackdropSplitAndCurtainDuet | CurtainStaticPosition | TimerGentle | Standard |
| Curtain Pulse | `b0010007-...` | MediumAnalogous | BackdropAndCurtainUniform | CurtainStaticPositionWithPulsation | TimerPulsing | Standard |
| Pulse Duet | `b0010008-...` | MediumSplitComplementary | BackdropSplitAndCurtainDuet | CurtainStaticPositionWithPulsation | TimerPulsing | Standard |

Notable detail: Curtain Glow/Duet/Pulse/Pulse Duet all fixed Spider C's arms at Arm A = 0°, Arm B = −6° (damaged Arm A must never move) — this was authored as a `SpiderMovementSettings.Fixed` entry on the `Curtain` scope, identical across every Vibe that touched Spider C anywhere in the catalog. Spider C's `LensRoles`: Glow/Pulse used `LensRoles.Uniform(Primary)` (all 8 lenses one role); Duet/Pulse Duet used `LensRoles.ForArms(Primary, Secondary)` (Arm A/Arm B split).

## Moonlight Phase (8 Vibes)

Source: `Aurora.Show/Catalog/Vibes/MoonlightVibes.cs`.

| Name | Id | Color | Stage | Motion | Transition | Effects |
|---|---|---|---|---|---|---|
| Disco Glow | `b0020001-...` | SlowAnalogous | BackdropAndSpotGlow | AllOff | TimerGentle | Standard |
| Disco Pulse | `b0020002-...` | SlowSplitComplementary | BackdropAndSpotGlow | Pulsation | TimerPulsing | Standard |
| Curtain Chase | `b0020003-...` | MediumAnalogous | BackdropAndCurtainChase | CurtainTimerChase | TimerRhythmic | Standard |
| Rhythm Chase | `b0020004-...` | MediumSplitComplementary | BackdropAndCurtainChase | CurtainBeatChase | Timer | Standard |
| Outer Glow | `b0020005-...` | SlowAnalogous | TBarOutsidePairOnly | AllOff | TimerGentle | Standard |
| Color Shift | `b0020006-...` | SlowSplitComplementary | TBarInsidePairOnly | AllOff | TimerPulsing | Standard |
| Groove Flow | `b0020007-...` | SlowSplitComplementary | TBarOutsidePairAndSpot | AllOff | TimerRhythmic | Standard |
| Rhythm Flow | `b0020008-...` | MediumSplitComplementary | BackdropAndCurtainChase | CurtainBeatChaseWithPulsation | Timer | Standard |

## Starbound Phase (8 Vibes)

Source: `Aurora.Show/Catalog/Vibes/StarboundVibes.cs`. Design intent: peak-energy dance phase, "energy is not brightness... favor movement, beam patterns, lens animations and rhythmic variety," room dark with selective lighting.

| Name | Id | Color | Stage | Motion | Transition | Effects |
|---|---|---|---|---|---|---|
| Dance Pulse | `b0030001-...` | MediumComplementary | BackdropAndOutsidePairPulse | Pulsation | TimerEnergetic | Standard |
| Beam Dance | `b0030002-...` | MediumTriadic | SpidersOnlyBeams | SpidersBeamDance | TimerBeamDance | Standard |
| Color Storm | `b0030003-...` | FastSplitComplementary | OutsidePairAndSpiders | SpidersColorStorm | TimerStorm | Standard |
| Spider Chase | `b0030004-...` | MediumTriadic | AllSpidersChase | AllSpidersChase | TimerChaseSync | Standard |
| Laser Flow | `b0030005-...` | MediumMonochrome | BackdropSubdued | AllOff | TimerLaserFlow | **FrontLaserClipShuffle** |
| Disco Fever | `b0030006-...` | MediumComplementary | SpotWashesAndCurtainDisco | DiscoFeverCurtain | TimerBeamDance | Standard |
| Beat Attack | `b0030007-...` | FastTriadic | SpidersAndOutsidePairAttack | SpidersBeatAttack | TimerBeatAttack | Standard |
| Full Throttle | `b0030008-...` | FastComplementary | FullThrottle | FullThrottleSpiders | TimerBeatAttack | Standard |

Laser Flow was the only one of the 32 Vibes to author baseline laser content (`EffectsProfiles.FrontLaserClipShuffle`) rather than `Standard`.

## Afterglow Phase (8 Vibes)

Source: `Aurora.Show/Catalog/Vibes/AfterglowVibes.cs`. Design intent: wind-down phase, "progressively reduces intensity, movement and visual complexity while preserving visual interest."

| Name | Id | Color | Stage | Motion | Transition | Effects |
|---|---|---|---|---|---|---|
| Last Dance | `b0040001-...` | MediumComplementarySoft | SpidersAndBackdropGentle | SpidersLastDance | TimerLastDance | Standard |
| Slow Groove | `b0040002-...` | MediumAnalogousSoft | BackdropAndCurtainUniform | CurtainSlowGroove | TimerLastDance | Standard |
| Disco Echo | `b0040003-...` | SlowSplitComplementarySoft | BackdropAndSpotEcho | PulsationGentle | TimerDiscoEcho | Standard |
| Velvet Flow | `b0040004-...` | SlowAnalogous | BackdropAndCurtainVelvet | CurtainVelvetFlow | TimerVelvet | Standard |
| Night Drift | `b0040005-...` | SlowSplitComplementaryMuted | BackdropOnlyDuet | AllOff | TimerNightDrift | Standard |
| Soft Glow | `b0040006-...` | SlowAnalogousSoft | BackdropSoftGlow | AllOff | TimerSoftGlow | Standard |
| Midnight Blue | `b0040007-...` | SlowMonochromeSoft | BackdropMidnight | AllOff | TimerMidnight | Standard |
| Final Glow | `b0040008-...` | SlowAnalogousMinimal | BackdropFinalGlow | AllOff | TimerFinalGlow | Standard |

Midnight Blue's own code comment is worth preserving: "`ColorEngine` does not constrain the seed hue to blue. This Vibe evolves through all hues on the wheel over time, using Monochrome harmony to maintain one hue at a time with light-to-dark variation, rather than staying blue specifically."

## What this catalog already proved, worth carrying into the eventual redesign

- 23 distinct `StageProfile` entries and 15 distinct `MotionProfile` entries were in active use across the 32 Vibes — real, differentiated authoring, not a shared baseline (this was independently verified in `Specs/Planning/Aurora-Architecture-Review.md` before the architecture work that led to this reset).
- Every Vibe that touched Spider C used the identical Fixed(0°, −6°) arm rest position — the one hard physical constraint (damaged Arm A) every future Vibe authoring this fixture must continue to respect.
- Spider L/R's Motion profiles (`SpidersBeamDance`, `SpidersColorStorm`, `SpidersBeatAttack`, `FullThrottleSpiders`) varied `Mirror`, `SweepRange`, `BaseAngle`, and `Speed` meaningfully between Vibes — real evidence that Starbound's creative identity depended on genuinely different Sweep parameters, not placeholder values.
- Only one Vibe (Laser Flow) authored baseline laser content; the other 31 left Effects at `Standard`.
- All 23 `ColorProfiles` entries in use pinned `Brightness` at exactly `0.85`, never varying it and never reaching `1.0` — a catalog-authoring fact, not a code constraint (see `Specs/Planning/Aurora-Architecture-Review.md` §2).

## Vanilla catalog (pre-V1)

**Added with Catalog V1.** The catalog the V1 redesign replaced: the vanilla reset described at the top of this record, captured exactly as it stood at tag `aurora-pre-vibe-redesign` (last commit before the redesign). Names, `Id`s and all five bindings per Vibe. Every profile named here still exists in `Aurora.Show/Catalog/Profiles/`; none is deleted.

### Sunset

| Vibe | Name | Id | Color | Stage | Motion | Transition | Effects |
|---|---|---|---|---|---|---|---|
| Color Flow | `ColorFlow` | `b0010005-0000-0000-0000-000000000000` | SlowAnalogous | BackdropOnly | AllOff | TimerGentle | Standard |
| Color Duet | `ColorDuet` | `b0010001-0000-0000-0000-000000000000` | SlowAnalogous | BackdropDuet | AllOff | TimerGentle | Standard |
| Soft Pulse | `SoftPulse` | `b0010002-0000-0000-0000-000000000000` | SlowAnalogous | BackdropAndSpot | AllOff | TimerGentle | Standard |
| Pulsating Duet | `PulsatingDuet` | `b0010004-0000-0000-0000-000000000000` | SlowAnalogous | AllWashesGentle | AllOff | TimerGentle | Standard |
| Curtain Glow | `CurtainGlow` | `b0010003-0000-0000-0000-000000000000` | SlowAnalogous | BackdropOnly | AllOff | TimerGentle | Standard |
| Curtain Duet | `CurtainDuet` | `b0010006-0000-0000-0000-000000000000` | SlowAnalogous | BackdropDuet | AllOff | TimerGentle | Standard |
| Curtain Pulse | `CurtainPulse` | `b0010007-0000-0000-0000-000000000000` | SlowAnalogous | BackdropAndSpot | AllOff | TimerGentle | Standard |
| Pulse Duet | `PulseDuet` | `b0010008-0000-0000-0000-000000000000` | SlowAnalogous | AllWashesGentle | AllOff | TimerGentle | Standard |

### Moonlight

| Vibe | Name | Id | Color | Stage | Motion | Transition | Effects |
|---|---|---|---|---|---|---|---|
| Disco Glow | `DiscoGlow` | `b0020001-0000-0000-0000-000000000000` | SlowSplitComplementary | BackdropOnly | AllOff | TimerGentle | Standard |
| Disco Pulse | `DiscoPulse` | `b0020002-0000-0000-0000-000000000000` | SlowSplitComplementary | BackdropDuet | AllOff | TimerGentle | Standard |
| Curtain Chase | `CurtainChase` | `b0020003-0000-0000-0000-000000000000` | SlowSplitComplementary | BackdropAndSpot | AllOff | TimerGentle | Standard |
| Rhythm Chase | `RhythmChase` | `b0020004-0000-0000-0000-000000000000` | SlowSplitComplementary | AllWashesGentle | AllOff | TimerGentle | Standard |
| Outer Glow | `OuterGlow` | `b0020005-0000-0000-0000-000000000000` | SlowSplitComplementary | BackdropOnly | AllOff | TimerGentle | Standard |
| Color Shift | `ColorShift` | `b0020006-0000-0000-0000-000000000000` | SlowSplitComplementary | BackdropDuet | AllOff | TimerGentle | Standard |
| Groove Flow | `GrooveFlow` | `b0020007-0000-0000-0000-000000000000` | SlowSplitComplementary | BackdropAndSpot | AllOff | TimerGentle | Standard |
| Rhythm Flow | `RhythmFlow` | `b0020008-0000-0000-0000-000000000000` | SlowSplitComplementary | AllWashesGentle | AllOff | TimerGentle | Standard |

### Starbound

| Vibe | Name | Id | Color | Stage | Motion | Transition | Effects |
|---|---|---|---|---|---|---|---|
| Dance Pulse | `DancePulse` | `b0030001-0000-0000-0000-000000000000` | MediumComplementary | BackdropOnly | AllOff | TimerGentle | Standard |
| Beam Dance | `BeamDance` | `b0030002-0000-0000-0000-000000000000` | MediumComplementary | BackdropDuet | AllOff | TimerGentle | Standard |
| Color Storm | `ColorStorm` | `b0030003-0000-0000-0000-000000000000` | MediumComplementary | BackdropAndSpot | AllOff | TimerGentle | Standard |
| Spider Chase | `SpiderChase` | `b0030004-0000-0000-0000-000000000000` | MediumComplementary | AllWashesGentle | AllOff | TimerGentle | Standard |
| Laser Flow | `LaserFlow` | `b0030005-0000-0000-0000-000000000000` | MediumComplementary | BackdropOnly | AllOff | TimerGentle | Standard |
| Disco Fever | `DiscoFever` | `b0030006-0000-0000-0000-000000000000` | MediumComplementary | BackdropDuet | AllOff | TimerGentle | Standard |
| Beat Attack | `BeatAttack` | `b0030007-0000-0000-0000-000000000000` | MediumComplementary | BackdropAndSpot | AllOff | TimerGentle | Standard |
| Full Throttle | `FullThrottle` | `b0030008-0000-0000-0000-000000000000` | MediumComplementary | AllWashesGentle | AllOff | TimerGentle | Standard |

### Afterglow

| Vibe | Name | Id | Color | Stage | Motion | Transition | Effects |
|---|---|---|---|---|---|---|---|
| Last Dance | `LastDance` | `b0040001-0000-0000-0000-000000000000` | SlowAnalogousSoft | BackdropOnly | AllOff | TimerGentle | Standard |
| Slow Groove | `SlowGroove` | `b0040002-0000-0000-0000-000000000000` | SlowAnalogousSoft | BackdropDuet | AllOff | TimerGentle | Standard |
| Disco Echo | `DiscoEcho` | `b0040003-0000-0000-0000-000000000000` | SlowAnalogousSoft | BackdropAndSpot | AllOff | TimerGentle | Standard |
| Velvet Flow | `VelvetFlow` | `b0040004-0000-0000-0000-000000000000` | SlowAnalogousSoft | AllWashesGentle | AllOff | TimerGentle | Standard |
| Night Drift | `NightDrift` | `b0040005-0000-0000-0000-000000000000` | SlowAnalogousSoft | BackdropOnly | AllOff | TimerGentle | Standard |
| Soft Glow | `SoftGlow` | `b0040006-0000-0000-0000-000000000000` | SlowAnalogousSoft | BackdropDuet | AllOff | TimerGentle | Standard |
| Midnight Blue | `MidnightBlue` | `b0040007-0000-0000-0000-000000000000` | SlowAnalogousSoft | BackdropAndSpot | AllOff | TimerGentle | Standard |
| Final Glow | `FinalGlow` | `b0040008-0000-0000-0000-000000000000` | SlowAnalogousSoft | AllWashesGentle | AllOff | TimerGentle | Standard |

### Recorded golden hashes (vanilla catalog)

Seeded 2,400-tick regression script, recorded on the single-clock director (`Golden`, with Spider C) and on the active rig without Spider C (`GoldenActiveRig`). Kept verbatim in `GoldenRegressionTests` as `LegacyVanillaGolden` / `LegacyVanillaGoldenActiveRig`; no longer asserted. To reproduce, check out the tag and run its `GoldenRegressionTests`.

```
ColorFlow=f2dcfc4472fb573d
ColorDuet=e2f89eec6026a224
SoftPulse=bb496bb8896f9dc8
PulsatingDuet=b11065324916e534
CurtainGlow=50eb1f7e0f858b41
CurtainDuet=27906f83393343ae
CurtainPulse=cc3ad51fb05a8425
PulseDuet=856e593e192f379e
DiscoGlow=ae4a5f5f1a03f6af
DiscoPulse=24ae4dadf2035cbc
CurtainChase=f59fcd713a5dc908
RhythmChase=cb45c714520f02f1
OuterGlow=f48d68aaf4ac18a5
ColorShift=c2a2976fc15ed1c2
GrooveFlow=79c3bec7594c3bb8
RhythmFlow=bfbc39b64b1ae6b9
DancePulse=773b504ba7ef2ad9
BeamDance=0a3ddfc916378ef4
ColorStorm=c06a70aa47b6b41b
SpiderChase=be43efc95184cf41
LaserFlow=f5c6ef56ed312917
DiscoFever=d9d903c63512a075
BeatAttack=13769367e1b9fae7
FullThrottle=f3c51f0fa1e0f2f0
LastDance=a31b81f87b042f53
SlowGroove=ca5f90cc3dfedd54
DiscoEcho=9290ba5ffcdf3632
VelvetFlow=3e02b10f8ae2136a
NightDrift=ca95ddfbd3718b5d
SoftGlow=3f62b1b5951f26f8
MidnightBlue=434812f28d0c5513
FinalGlow=aa6fee0188db76e4
```
