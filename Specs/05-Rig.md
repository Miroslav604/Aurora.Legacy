# Aurora — Rig

## Purpose

Aurora.Rig owns the physical rig model and fixture rendering semantics. It consumes `RigIntent` — the semantic output of Aurora.Show — and produces `RigFrame` — normalized fixture-domain output for each physical fixture in the rig.

Aurora.Rig does not:
- generate looks or select colors
- schedule transitions
- analyze audio
- know DMX channels or write hardware bytes
- depend on any other Aurora.* project

Aurora.Rig is synchronous and stateless. The same `RigIntent` always produces the same `RigFrame`.

---

## Rig Model

Aurora targets a known fixed rig. Fixtures are defined at startup — no dynamic discovery.

The rig contains thirteen fixtures across six families:

| Name | Family | Zone | Side |
|---|---|---|---|
| `WL` | Wash | Backdrop | Left |
| `WR` | Wash | Backdrop | Right |
| `Spot` | Spot | RoomCenter | Center |
| `L1` | Wash | LeftTBar | Left |
| `L2` | Wash | LeftTBar | Left |
| `R1` | Wash | RightTBar | Right |
| `R2` | Wash | RightTBar | Right |
| `Spider L` | Spider | LeftTBar | Left |
| `Spider R` | Spider | RightTBar | Right |
| `Laser F` | Laser | RoomCenter | Center |
| `Laser B` | Laser | Backdrop | Center |
| `Haze` | Atmosphere | RoomAmbient | Center |
| `Pixel Bar` | PixelBar | CurtainBase | Center |

Six fixture families. Six fixture profiles. Six payload types. Six renderers. One DMX universe.

`Haze`'s zone is `RoomAmbient` because it shapes the whole room rather than pointing anywhere — it is the only fixture whose `Side` carries no rendering meaning. **Its physical siting is not yet fixed**, and it is the one fixture with a placement constraint that is not about sightlines: 50 cm of clearance on all sides and a hot nozzle, in a room with guests in it.

**`Spider C` was retired from the active rig on 2026-10-25** and its patch (300–335) released to the Pixel Bar. What follows describes the hardware and the support that was kept, not a fixture in the rig. Its zone was `CurtainCenter` — the first zone that is neither a T-bar nor `RoomCenter`'s "mounted elsewhere, logically centered" convention. It is a third Betopper LM80 Spider (same model and channel layout as Spider L/R), but mounted behind the window-wall sheer curtain at center stage rather than clamped to either T-bar, and it does not join `FixtureGroup.Spiders` — see that group's remarks in `Aurora.Rig/Models/FixtureGroup.cs` for why joining would silently change the Split/Mirror/Alternating color patterns Spider L/R already use. Tilt arm A on this unit is mechanically broken; Aurora has no fixture-health model, so `MotionEngine` authors both tilts as it does for any Spider and the arm simply does not respond. Physical siting is not yet fixed, same caveat as `Haze`.

---

## Room

Aurora targets one fixed room. Room geometry is not modelled in code, but it constrains every creative decision in Aurora.Show, so it is recorded here as the reference.

**Shell.** The rig stands against the window wall, roughly 3.5 m wide × 3.5 m tall under a 12 ft (~3.66 m) ceiling in that part of the room; the ceiling is lower toward the entry. Walls are cream above the chair rail and warm taupe below, with white chair rail, baseboards and crown molding. The floor is medium-dark reddish hardwood. A black marble fireplace occupies the right-hand wall, and a second tall window sits on the entry side. Room depth is not yet recorded.

**The window wall is the largest surface in the room** — full-height white sheer curtains across its entire width. The sheers diffuse daylight rather than blocking it, so during Sunset the wall reads as one large, softly lit panel.

**Ceiling.** A ceiling fan hangs at room centre with the mirror ball suspended from its hub, so fan rotation drives the ball. Four of the recessed housings carry UV bulbs in place of the house pot lights — switched on/off independently of Aurora, not DMX, and typically left on for most of the party. This is standing ambient UV the room already has before the Wash fixtures' own UV channel adds anything; a Wash at full UV is layering onto that base, not providing the room's only UV source.

### Physical fixture placement

Zone values in `FixturePlacement` are grouping keys, not descriptions of placement.

| Name | Zone | Physical placement |
|---|---|---|
| `L1`, `L2` | LeftTBar | Left T-bar crossbar, facing into the room |
| `R1`, `R2` | RightTBar | Right T-bar crossbar, facing into the room |
| `Spot` | RoomCenter | Left T-bar crossbar, aimed up at the mirror ball |
| `Spider L` / `Spider R` | Left / RightTBar | Clamped to each stand's pole, below the crossbar |
| `Laser F` | RoomCenter | Right T-bar crossbar |
| `WL`, `WR` | Backdrop | On the floor at the base of each T-bar stand, behind the tower speakers, aimed **up the side walls** |
| `Laser B` | Backdrop | Placement not yet recorded |
| `Pixel Bar` | CurtainBase | Behind the window-wall sheer curtain, center stage, between Spider L and Spider R (the slot Spider C held) — on the floor, lighting the curtain upward. Placement not yet finalized |
| ~~`Spider C`~~ | ~~CurtainCenter~~ | Retired from the active rig 2026-10-25 |

`WL` and `WR` are side-wall uplights despite carrying `FixtureMountZone.Backdrop` — `Specs/08-UI.md` calls them "wall washes" for this reason.

At show height the T-bar crossbars put the top fixtures at roughly 2 m. The stands are lowered during DMX setup, which drops the spiders to near eye level — calibration measured in that position does not describe the show configuration.

### Output constraint

The room is small and light-coloured, and the wash fixtures are far brighter than it needs. Low output is not a limitation here: at 10% brightness the wall uplights are plainly visible even against daylight through the sheers.

**Show conditions are a long winter night.** The daylight observation above describes setup and the Sunset phase, not the bulk of the party — for most of the night the room is fully dark and the window wall, the largest surface in it, is dark glass behind sheers rather than a lit panel. That makes the low-output finding stronger rather than weaker, and it means **anything calibrated in daylight does not describe the show.**

**Profiles must not push fixtures toward high brightness.** Several fixtures at high output overpower the room rather than lighting it. The design problem in this room is distributing light across surfaces — the room is under-painted, not under-lit.

### Atmosphere

Recorded here because two families' rendering rationale already depends on it, and because it is a property of the room rather than of any fixture.

**Ambient atmosphere is water-based haze from an Antari Z-350, acquired 2026-09-19, with its matched fluid.** Water-based rather than oil because this is a living room — oil hazers hang longer and give better beams, but they leave a film on furnishings.

The Z-350 is a **"Fazer"**: a heat exchanger plus a fan that breaks fog into fine, haze-like particles. That places it between the two mediums, and much nearer haze — the output is dry and even enough to hang. Fazers are built for continuous low-level output, which is exactly the operating model below.

It exposes **two DMX channels — CH1 pump, CH2 fan** (confirmed against manual Rev.06). Density and dispersal are therefore independent: the pump sets how much fluid is vaporised, the fan sets how widely it is thrown. That separation is what makes the low-output/high-fan setting below possible.

Three details that change how the channels are written, all from `Specs/Fixtures/Antari-Z-350-Extraction.md`, which is authoritative for this device:

- **Both channels have a 000–004 deadband.** `005` is the first live value and means 1% (pump) or 21% (fan), so linear byte scaling misrepresents the entire bottom of the range — which is the only part of the range this room uses.
- **The fan has a hard 20% floor.** There is no fan-off over DMX. The hardware therefore makes it impossible to pump with the fan stopped, which rules out one route to the visible-plume failure described below.
- **The unit has both DMX IN and DMX OUT** and can be daisy-chained onward, so it does not need to sit at the end of a line.

A Chauvet DJ Hurricane 700 (~700 W water-based **fog** machine) is also on hand. **It has no DMX interface and will never be patched**, so it stays outside Aurora permanently — a hardware fact, not a judgement that could be revisited. It is also a different medium and does not serve beam work:

| | Fog (Hurricane 700) | Haze (Z-350) |
|---|---|---|
| Output | dense visible clouds | fine even aerosol |
| Behaviour | billows, rises, dissipates | hangs uniformly |
| What you see | the fog itself | only the beams |
| Density over time | a transient pulse | a steady level, set once |

**What depends on it.** `Specs/Rig/03-Coloring.md` justified the Spider's white content as "appropriate for a beam fixture in haze" — white is what makes a shaft visible in air. (The Spider's white extraction is now plain `W = min(R,G,B)`.) The Laser family (`Specs/Rig/07-Laser.md`) is barely a beam fixture without atmosphere at all; without it a pattern laser is dots on a surface. Both rationales were written before any atmosphere existed, so neither has yet been judged under the condition it assumes. The hazer unblocks that; it does not settle it.

**The fixture is patched as of 2026-09-26, and a cleared universe is a safe state for it — which is worth stating because it does not look like one.** `DmxRenderer` calls `DmxUniverse.Clear()` at the top of every render and the transport sends all 512 bytes, so **Aurora transmits 0 on every channel it is not actively driving, every frame.** Aurora.Show now restates an `AtmosphereIntent` on `Haze` every tick, and it starts on the `atmosphere.off` profile — so until the operator picks another rung on Live's Fog/Haze card, the pump is held at zero and the fan pinned to its 20% floor: a warm machine with an audible fan producing nothing. The unit is therefore safe to address and switch into DMX mode now, but that symptom is a more misleading one than dead hardware, so it is worth recognising rather than diagnosing.

**This room's constraint runs the other way from a club's.** Haze is pure gain against black walls. Here it scatters onto cream and taupe, raising ambient and *reducing* the dark background beams need — past some density the room goes flat grey and the beams dissolve into the glow. Expect the useful density to sit well below the machine's rating, and treat finding it as its own measurement. Low output with the fan up distributes better than high output with the fan down; the failure mode to watch for is a visible plume near the unit rather than an even medium.

**A winter night raises that ceiling but does not remove it.** The bounce depends on how much light is in the air, not on the walls alone — so with no daylight, the window wall dark, and the rig at ~10%, there is far more headroom than the paragraph above implies, and `High` may well be usable where it would not be in daylight. What does not change is the wall reflectance: cream and taupe still set *where* the ceiling is, the night only moves it up. So the constraint is looser than first recorded, not absent.

The operative consequence: **commission in the dark, at show output.** A density found in daylight is measured against a brighter baseline, greys out sooner, and would fix `High` too low for the night the rig is actually for.

Water-based haze also leaves a faint glycol residue over a long night, and a long winter night is the long case. The floor is hardwood, so it is worth checking underfoot rather than assuming.

### Atmosphere is a fifth fixture family

**Decided 2026-09-26 by operator ruling. `Atmosphere` becomes a full fixture family** — patched, rendered, previewed, and present in the roster like any other fixture, with its level flowing through `RigIntent` and changeable at any moment during the party.

Build state, because that sentence is a ruling rather than a report: patched, rendered and flowing through `RigIntent` are **done** (Aurora.Rig, Aurora.Show and Aurora.Dmx, with the level driven from Live's Fog/Haze card). Previewed on the Stage and present in the Rig page roster are **not built yet** — `Specs/08-UI.md`, "Haze Card" and "FixtureRoster", and `BACKLOG.md`, "Commission the hazer", step 7.

Two cheaper options were on the table. Leaving the fixture outside Aurora entirely was declined outright. The second — patching it as a constant the operator sets once, with no Show involvement — ended up closer to what was chosen than it first appeared, and the difference is worth stating precisely rather than blurring: what was rejected is the *single constant*, because the level needs to move during the night. What was accepted from it is that **no engine decides the level.**

The objections that motivated both are recorded at the end of this section because they are still true, and the design has to answer them rather than forget them.

**DMX address 510, channels 510–511. DIP switches 2, 3, 4, 5, 6, 7, 8, 9 ON — switch 1 OFF.** That is every switch up except the first, which is the point: it can be set and audited at a glance, with no arithmetic and nothing to miscount. Decided 2026-09-26. `Haze` is parked at the top of the universe, deliberately clear of the light-fixture block, for three reasons:

- **Nothing lands there by accident.** Address 1 is the factory default for most fixtures and the address an unknown fixture gets bench-tested on, so it is where stray data arrives. Of the fixtures in the rig the hazer is the worst one to trigger accidentally — unwanted haze costs fluid and takes minutes to clear, where an unwanted wash is switched off.
- **Future light fixtures never force a renumber.** 350–509 stays free as one contiguous block, room for three more 50-channel slots under the existing scheme. The addressing rules in `Specs/Rig/02-Models.md` continue to apply to lights only, undisturbed.
- **It costs nothing.** `DmxUniverse.ChannelCount` is a hard `const 512`, `IDmxTransport.TrySend` throws on any input that is not exactly 512 bytes, and the ENTTEC packet is fixed at bytes 5–516. Aurora always transmits the full frame at ~44 Hz regardless of the highest channel in use, so a high address carries no refresh-rate penalty. **That invariant is now load-bearing rather than incidental** — a shortened-universe optimisation would silence this fixture. `Specs/Dmx/02-Universe.md` forbids one explicitly, in the `DmxUniverse` invariants. Sending *continuously* is load-bearing too, for an unrelated hardware reason: the Z-350 treats DMX presence as its power state, heating when frames arrive and self-cleaning into Sleep when they stop (`Specs/Fixtures/Antari-Z-350-Extraction.md`, §2), so skipping unchanged frames would put the hazer to sleep rather than merely leave it stale. `Specs/Dmx/05-Mappers.md` records both prohibitions together.

**A single slot, not a reserved region.** `Haze` is the only Atmosphere fixture this rig will ever have: the Chauvet Hurricane 700 has no DMX interface at all and so cannot be patched at any address. There is no second atmosphere-class device to leave room for.

Three addresses were considered and rejected. **1** is the stray-data problem above. **300** sits inside the region the scheme reserves for 50-channel light slots and would split the free tail in two. **500** was chosen first, to keep 502–509 free for a second atmosphere fixture — that reasoning collapsed once the Hurricane's lack of a DMX port was confirmed, and 510 wins on DIP legibility with nothing left to trade against it. **511** would be simpler still, every switch up, but puts the fan byte on channel 512 with no margin at the edge of the universe.

> **This removes a sequencing hazard rather than creating one.** With `Haze` at 1, `Laser F` would have had to be re-addressed first — it still physically listens across 1–34, so it would have read the pump byte as its own Bank A enable and switched laser content on with garbage parameters whenever haze was commanded. At 510 there is no dependency: the hardware re-address walk in `BACKLOG.md` can be done in any order.

#### The hazer is an operator instrument, held by EffectsEngine rather than decided by any engine

**Refined 2026-09-26 by operator clarification: no Vibe and no Party Phase authors a haze level.** The operator selects a named profile and it holds until they select another. `EffectsEngine` carries the selection; it does not decide it — refined again 2026-09-27, moving the value off `ShowDirector` and into `EffectsEngine`, the same engine that already holds `UvProfile` between triggers (`Specs/Show/03-Engines.md`, "EffectsEngine"). There is still no atmosphere engine: this is a storage move, not new computation, and nothing about the reasoning below changes.

The reason is the reason the control is wanted at all: the level tracks **how guests are reacting to the haze in the room** — whether it is bothering anyone, whether it reads as too much. That is not a function of the music, and it is the one input Aurora has no way to sense. So this follows the 2026-09-26 Effects decoupling — Effects are operator instruments, not vibe-authored — rather than the Color/Motion/Stage profile model.

**A profile pairs pump with fan; it is not a density scalar.** Low pump with the fan up distributes as an even medium; low pump with the fan down gives a plume near the unit. Same density, different room. A single density number discards the axis that decides which one you get, so "minimal, spread" and "minimal, local" are two profiles rather than two values of one.

| Profile | Role |
|---|---|
| `Off` | pump zero, fan at its hardware floor — **not a power-down** |
| `Minimal` / `Medium` / `High` | pump-and-fan pairs, tuned against this room on the Rig page |

Expect variants within that ladder rather than exactly four; the useful set is whatever survives commissioning. Tuning happens through semantic pump and fan percentages on the Rig page, the same way the light-emitting fixtures are tuned, and never as raw channel bytes.

**Operator ruling 2026-09-27: Studio's Haze tab is a scoped exception to that "never as raw channel bytes" rule.** Its Pump/Fan sliders are DMX-byte-native (0–255), matching the Z-350 manual's own DMX Channel Function table (CH1/CH2, the 0–4 deadband, 5–255 rescale) 1:1, rather than the percentage vocabulary the Rig page and every other tunable surface use. The reason is the opposite of a preference for bytes: it is that the manual documents this fixture's behaviour in bytes, and commissioning means finding the lowest byte that still reads as haze — a percentage first, then a private percent→byte conversion in the operator's head, adds a translation step the manual itself does not have. The exception stops at that one widget: `AtmosphereProfile.Pump`/`Fan`, `EffectsEngine`, `AtmosphereIntent` and `AtmosphereDmxMapper` are all still fraction-only, unaffected by this. See `EffectsEngineControl.xaml.cs` (`FractionToPumpByte`/`FractionToFanByte`/`PumpByteToFraction`/`FanByteToFraction`) — a deliberate, commented duplicate of `AtmosphereDmxMapper.MapPump`/`MapFan`, which stays `internal` to `Aurora.Dmx` and is not referenced directly.

`Off` being a profile rather than an absence is load-bearing. The pump stops instantly but the heat exchanger stays hot, so resuming takes seconds — powering the unit down instead costs 4.5 minutes of warm-up. A reversible Off is the whole point when the trigger is a guest's reaction, so `Off` must never be "improved" into something that cools the machine.

#### Why the per-tick contract still holds

`FixtureIntent` promises that "every field expresses a current-tick instruction — renderers hold no memory of prior ticks", while haze persists in a room for minutes after the command that produced it. Both hold on one condition, unchanged by the above: **the selected level is a sustained target, re-emitted every tick, never an impulse.**

This is the pattern `Color` already uses — "Aurora.Show must re-emit the previous color on every tick to maintain a look." `EffectsEngine` restates the current selection every tick; the renderer maps it to two bytes with no memory; the room's integration stays in the room and is never modelled in software. Nothing in the contract bends.

Density as a puff, or density modulated at beat rate, must stay structurally impossible — the room tracks neither, so both would read as a slow random walk rather than as an effect. **A discrete profile selector achieves that with no mechanism at all**: there is nothing to rate-limit when the only writer is a person pressing a control. An earlier draft of this section proposed a `MaxSlew` field for exactly this, plus a separate `MaxDensity` ceiling; **both are dropped.** The profiles *are* the commissioned numbers — `High` is the ceiling — so a clamp guarding against an engine decision has nothing left to guard.

#### Blackout stops production

**Operator ruling, 2026-09-26: the Crown's global Blackout means everything stops producing — light or haze.** It closes the pump alongside every light. Taken knowingly: stopping the pump cannot clear air already in the room, so the visible result is a fade over minutes. That distinction is exact and the UI must carry it — **Blackout stops production; it does not clear the room** (`Specs/08-UI.md`). The fan cannot be stopped at all; its floor is hardware.

A purge variant was considered — pump closed and fan driven to maximum, turning the hardware fan floor into active clearing — and is **declined on the same wording**: a purge is active clearing, which is not stopping production. It would also put full fan noise at the moment someone reaches for an emergency control.

#### The objections this design inherits

These were the arguments for staying out of Aurora. Two are weaker than they read; one is real and is answered above.

| Objection | Pump (density) | Fan (dispersal) | Standing |
|---|---|---|---|
| Open-loop — Aurora cannot sense density | applies | applies | **Real, and permanent.** The DMX link is output-only: no fluid level, no temperature, no ready flag, no fault flag. Answered by keeping the operator in the loop — *they* are the feedback path, which is why the level is selected rather than computed — and by an operator-facing `Status` that reports what Aurora *commanded* and never claims to know what the machine did |
| Time constants unfit for a per-frame fixture | applies | **does not** — fan speed responds in seconds and is a genuinely continuous parameter | **Real for the pump.** Answered by re-emitted targets plus a discrete profile selector, not by avoidance. Warm-up is 4.5 minutes and is a startup cost, not a per-command one; *reheat blocking output is undocumented* — manual Rev.06 makes no duty-cycle claim, and 3 ml/min against a 700 W element is the low consumption-to-power ratio that lets fazers sustain where foggers cannot. That sub-claim should not be repeated as fact |
| Burns consumable fluid through a heating element | applies | does not | **Weak on the numbers.** 1.3 L at 3 ml/min is 7 hours at *full* output; at the ~10% this room will use it is on the order of 70 hours. Not a consumable in any sense that should shape a design |

The fan remains technically well-behaved and artistically thin — dispersal rate on its own expresses little — so its freedom is spent *inside* the profiles, choosing how a given density is distributed, rather than on being driven as a musical parameter.

`CLAUDE.md`'s "explicitness over extensibility" is not overridden by this decision; it is satisfied by it. The family exists because there is a fixture in the rig that needs rendering, not to leave room for one.

### PixelBar is a sixth fixture family

**Decided 2026-10-25 by operator ruling. `PixelBar` becomes a sixth fixture family**, for the Betopper LW2418 linear pixel wash (`Pixel Bar`, `pixelbar.rgbwauv.50ch`, DMX 300–349 since Spider C was retired — first patched at 350–399 — 50-channel mode). It is not a Wash variant and not a Spider: it has eight independently controlled pixels like a Spider's lenses, but each mixes six emitters (R, G, B, White, Amber, UV) *continuously* like a Wash, behind one global master dimmer and strobe.

- **Pixels.** The unit has 24 LEDs controlled as eight groups of three; Aurora models and draws eight pixels, left to right. Per-pixel colour travels as `FixtureIntent.SegmentColors` (the Spider's per-lens channel, index 0 = left-most), per-pixel UV as `FixtureIntent.SegmentUv`, with the fixture-wide `UV` as the fallback. Show authors only `Color`/`UV` for now.
- **Placement.** A horizontal bar on the floor at the foot of the curtain wall, lighting it upward: `FixtureMountZone.CurtainBase`, `Center`, `FloorStand`. It belongs to no `FixtureGroup` yet; one is added when Show first needs to address it.
- - **Position.** Centre stage behind the curtains, on the floor, aimed upward, in the slot Spider C held until it was retired from the active rig (2026-10-25); it took Spider C's patch, now **300–349**. Its physical calibration is pending until the fixture arrives.
**Phase 1 scope (Rig only).** Profile, family, renderer, payload, DMX mapper, default-rig instance, Stage card, Rig-page Bars section and raw 50-channel editing. Stage, Motion, Transition, Effects and Color do not address it yet, so it stays dark in Live: a Stage profile that names `Pixel Bar` is the first Show step, and Effects (UV, strobe), the room-brightness budget and Motion's wash-only filters follow.

See `Specs/Fixtures/Betopper-LW2418-Extraction.md`, `Specs/Rig/04-Renderers.md` (PixelBarRenderer) and `Specs/Dmx/05-Mappers.md` (PixelBarDmxMapper).

---

## Pipeline Segment

Aurora.Rig owns exactly this segment:

```
RigIntent
    │  (Guid-keyed FixtureIntent per fixture instance)
    ▼
IRigService.Render(intent)
    │  routes by FixtureFamily
    ├──→ WashRenderer       → FixtureFrame (WashPayload)
    ├──→ SpotRenderer       → FixtureFrame (SpotPayload)
    ├──→ SpiderRenderer     → FixtureFrame (SpiderPayload)
    ├──→ LaserRenderer      → FixtureFrame (LaserPayload)
    └──→ AtmosphereRenderer → FixtureFrame (AtmospherePayload)
    │
    ▼
RigFrame  →  Aurora.Dmx (byte mapping)
         →  Aurora.UI  (preview)
```

Rendering is synchronous. No background loop. No timer. `IRigService.Render` is called synchronously from the show tick (the UI thread's 33 ms `DispatcherQueueTimer` in `AuroraSessionService`), once per tick.

---

## IRigService

`IRigService` is the public surface of Aurora.Rig.

```csharp
public interface IRigService
{
    RigDefinition CurrentRig { get; }
    // The physical rig model — fixture list, groups, and placement.

    RigFrame Render(RigIntent intent);
    // Synchronous. RigFrame.Sequence echoes RigIntent.Sequence.

    IReadOnlyList<RigRenderWarning> LastRenderWarnings { get; }
    // Warnings from the most recent Render call. Empty if all fixtures rendered cleanly.
}
```

Aurora.UI and Aurora.Show interact with Rig exclusively through this interface.

Validation and profile lookup are not part of `IRigService`. `RigValidator` and `IFixtureProfileStore` are public types in Aurora.Rig, accessed directly when needed (startup validation, Studio page tooling). They are not part of the runtime rendering interface — `IRigService` owns only the hot path.

---

## Color Model Summary

**Wash (RGBLAW):** `RgbColor` is decomposed into R, G, B, Lime, Amber by moving half of the colour's yellow content, `min(R,G)`, to Lime and Amber (split by `R/(R+G)`). No hue lookup and no per-emitter gain: Red is passed at the drive requested. UV passes through from `FixtureIntent.UV` independently.

**Spot (RGBL):** `RgbColor` maps to R, G, B, Lime. Lime is taken out of Green in proportion to the colour's yellow content (`min(R,G)`, cool share only); R and B pass through unchanged and `G + Lime` equals the requested green. Lime is zero for any colour with no red or no green.

**Spider (RGBW × 8):** Each lens converts `RgbColor` or per-lens `SegmentColors` to continuous RGBW with plain white extraction (`W = min(R,G,B)`, subtracted from R, G and B), so emitters mix: yellow lights Red and Green, cyan Green and Blue, white the White emitter alone. A single-emitter look is just a pure palette colour; there is no discrete mode. Per-bar calibration is neutral (1.0). Center lenses (A2, A3, B2, B3) receive ergonomic attenuation at factor 0.7 to reduce glare from fixtures pointing near eye level.

**Laser:** No color or intensity translation. `LaserRenderer` maps `LaserIntent` (two semantic projection banks) to 34 raw DMX bytes. A raw-channel override path is available for experimentation. See `Specs/Rig/07-Laser.md` for channel semantics.

---

## Rendering Rules

1. For each fixture in `RigDefinition.Fixtures` (in order): look up `FixtureIntent` by `Guid`.
2. If not found, or `IsActive = false`: produce dark frame (`Payload = null`, `Dimmer = 0`, `Strobe = 0`).
3. Dispatch to the renderer for that fixture's `FixtureFamily`.
4. If the renderer throws, or the profile is missing: produce dark frame and add a warning.
5. `RigFrame` always contains exactly one `FixtureFrame` per fixture, in rig order. Count and order are guaranteed.

**Invariant:** `Payload == null` requires `Dimmer == 0`. No fixture is ever omitted from `RigFrame`.

**Atmosphere reads "dark frame" as "pump closed."** Rules 2 and 4 are written for light-emitting fixtures; for `Haze` the same path means density zero, which is the correct fail-safe. Note it is not a *silent* fail-safe — the fan floor is hardware, so a dark-framed hazer still runs its fan at 20%. `Dimmer` carries no meaning for this family; how the payload expresses that is `Specs/Rig/02-Models.md`'s decision.

---

## Design Principles

- **Immutable output.** `RigFrame`, `FixtureFrame`, and all payload records are immutable after construction.
- **Synchronous, pure rendering.** Same intent in → same frame out. No side effects outside the return value.
- **Profile-driven dispatch.** Renderers are dispatched by `FixtureFamily`. Adding a new family requires only a new renderer and payload type.
- **Fail safe.** Missing profile or renderer exception → dark frame + warning. Never crashes the session.
- **No Aurora.* dependencies.** Aurora.Rig is a self-contained library. No reference to Aurora.Audio, Aurora.Show, Aurora.Dmx, or Aurora.UI.

---

## Target Platform

| Property | Value |
|---|---|
| Runtime | .NET 10 |
| Target framework | `net10.0-windows10.0.19041.0` |
| Language | C# 13, `<Nullable>enable</Nullable>`, `<ImplicitUsings>enable</ImplicitUsings>` |
| Entry point | None — library |
| Test framework | xUnit + FluentAssertions |
| Dependencies | None |

---

## Detail Specs

- `Specs/Rig/01-Architecture.md` — project structure, component map, data flow, invariants
- `Specs/Rig/02-Models.md` — authoritative C# type definitions for all public types
- `Specs/Rig/03-Coloring.md` — RgbColor, EmitterColor, RGBLA decomposition algorithm
- `Specs/Rig/04-Renderers.md` — IRigRenderer, per-family rendering contracts, calibration
- `Specs/Rig/05-Validation.md` — IRigValidator, validation rules, failure taxonomy
- `Specs/Rig/06-Tests.md` — test project structure, philosophy, named test cases
- `Specs/Rig/07-Laser.md` — evidence-backed channel semantics for the 34ch laser fixture

## Fixture Reference

- `Specs/Fixtures/README.md` — hardware inventory, key specs, DMX modes, and file index for all six fixture families (Wash, Spot, Spider, Laser, Atmosphere, PixelBar)
- `Specs/Fixtures/Antari-Z-350-Extraction.md` — authoritative channel map, deadbands, fan floor, and documentation gaps for the Atmosphere fixture
