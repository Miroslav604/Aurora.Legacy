# Antari Z-350 Fazer — DMX / Fixture Specification Extraction

Source manual: Z-350 Fazer Machine User Manual (Rev.06), © 2026 Antari Lighting and Effects Ltd.
Source datasheet: `antari.com/products/z-350/`

> **This is the `Atmosphere` family's fixture, decided 2026-09-26 and patched the same day.** DMX
> address 510 (channels 510–511) is assigned, and `FixtureFamily.Atmosphere`, the
> `atmosphere.fazer.2ch` profile, `AtmosphereRenderer` and the `Haze` entry in `CreateDefaultRig()`
> all exist. See `Specs/05-Rig.md`, "Atmosphere is a fifth fixture family", for the design and the
> rulings behind it, and `BACKLOG.md`, "Commission the hazer", for what still waits on the room.
>
> **Commanded, and now selectable.** Aurora.Show restates an `AtmosphereIntent` on `Haze` every tick
> and starts on the `atmosphere.off` profile, so Aurora holds CH1 = 0, CH2 = 0 until the operator picks
> another rung on Live's Fog/Haze card — which exists as of 2026-09-26, though the rungs it offers are
> uncommissioned placeholders. The unit is safe to address to 510 and switch into
> DMX mode now; on `Off`, expect a warm machine with an audible fan producing nothing, which is what
> that profile means rather than a fault. The level is operator-selected, not engine-driven: no Vibe or Party Phase
> authors it.
>
> Sections 3–7 below are all "None", which is the substantive content rather than a gap: this device
> has no colour, no dimmer, no strobe, and no motion. It is not a light.

---

## 1. Full DMX channel table

### 2 Channel Mode (only mode) ← the mode the machine has

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Faze Output Level | 000–004 | Faze off |
| 1 | Faze Output Level | 005–255 | Faze output 1–100% |
| 2 | Fan Output Level | 000–004 | Fan 20% |
| 2 | Fan Output Level | 005–255 | Fan output 21–100% |

The machine has one DMX mode. There is no channel-count selection and no extended mode.

**Aurora note — channel order is pump first, fan second.** CH1 is the pump (fluid vaporised,
i.e. density); CH2 is the fan (dispersal). Density and dispersal are independently controllable, which
is what makes a low-output/high-fan setting possible. `Specs/05-Rig.md` and `BACKLOG.md` recorded
these in the opposite order until 2026-09-26 and have since been corrected — treat this document as
authoritative if any other file disagrees.

**Aurora note — both channels have a 000–004 deadband, so linear byte scaling is wrong.** `005` is
the first live value on either channel, and it means 1% (CH1) or 21% (CH2). A naive
`(byte)(level × 255)` map silently misrepresents the entire bottom of the range. The correct shape is
an explicit off case plus an offset span:

```
CH1:  0%      → 0
      p%      → 5 + round((p - 1) × 250 / 99)        for 1 ≤ p ≤ 100
CH2:  ≤20%    → 0                                     (cannot go lower; see below)
      p%      → 5 + round((p - 21) × 250 / 79)        for 21 ≤ p ≤ 100
```

Resolution is ~2.5 DMX units per 1% of pump output. `Specs/05-Rig.md` expects this room's useful
density to sit well below the machine's rating, so the whole operating window is likely around
**CH1 = 5–30**. That is roughly 25 discrete steps across 1–10%, which is enough to commission
against, but it means the level wants to be authored and displayed in percent, never as a raw byte.

**Aurora note — the fan has no off.** CH2 = 0 yields fan 20%, not fan stopped. Two consequences:

- The accidental-zeroing failure described in `Specs/05-Rig.md` and `BACKLOG.md` does not present as
  dead hardware. `DmxRenderer` clears the universe each render and the transport sends all 512 bytes,
  so an unpatched DMX-mode unit on Aurora's line sits at CH1 = 0, CH2 = 0 — **pump off, fan running
  at 20%**. The symptom is a warm machine with an audible fan producing nothing, which is a more
  misleading thing to diagnose than silence.
- The hardware makes it impossible to pump with the fan stopped. That rules out the visible-plume
  failure mode `Specs/05-Rig.md` warns about ("a visible plume near the unit rather than an even
  medium") arising from a fan-at-zero command specifically.

### DMX connector pin assignment

| Pin | Function |
|---:|---|
| 1 | Ground |
| 2 | Data − |
| 3 | Data + |

**3-pin XLR DMX IN and DMX OUT** — the unit passes DMX through and can be daisy-chained onward, so it
need not sit at the end of a line or on its own spur.

Confirmed on the unit. The manual obscures this: its parts list numbers both connectors as a single
item ("08 — XLR 3-Pin Connector (DMX)"), exactly as it numbers the two rotary knobs as a single item
05, and §9.1's "The machine has a XLR 3-Pin for DMX connection" describes the connector type rather
than the count. Do not infer connector counts from that parts list.

The DMX IN has a protective cap fitted from the factory that must be removed before use.

---

## 2. Operating modes

| Mode | Channels | Selection method | Notes |
|---|---:|---|---|
| Manual | — | Default when no signal source is attached | Two rotary knobs, `SMOKE` and `FAN` |
| DMX512 | 2 | 3-pin XLR + DIP address | Status LED goes solid amber in this mode |
| Cable Remote | — | Z-3 plugged into rear remote connector | Optional accessory, not included |

**Only one signal type at a time.** The manual states the machine "can only accept 1 type of signal
at a time" — the three modes do not blend or merge, and there is no priority/takeover table. In
practice this means Aurora cannot hold the level while leaving the knobs live as an operator
override: whichever source is connected owns the machine outright.

### DMX presence is a power state, not only a control path

*Antari's datasheet and product copy state this; manual Rev.06 does not. Recorded as
manufacturer-stated — a tier below §1's channel table and a tier above §11's unknowns.*

| Signal | What the machine does |
|---|---|
| DMX arrives | Powers up and begins heating automatically |
| DMX stops | Runs its self-cleaning cycle, then enters **Sleep** |

Antari sells both as energy-saving and "No Mess" convenience. For Aurora they are something else:
**the DMX stream is this machine's on-switch, and Aurora's sender loop owns it.** Four consequences,
none of which need code.

- **The 4.5-minute warm-up is paid when Aurora starts sending, not when the operator picks a
  profile.** Nothing has to be pre-warmed by hand — starting Aurora with the unit in DMX mode heats
  it. The flip side: the first rung of the night is only instant once Aurora has been up that long.
- **`atmosphere.off` really does hold the machine hot, and now for a structural reason rather than
  an assumption about the heater.** Aurora sends all 512 channels every frame whatever the profile
  is, so `Off` — and the Crown's Blackout, and a Show-level Blackout — never interrupt the signal.
  None of them can trip the sleep cycle. The 2026-09-26 ruling that `Off` is a closed pump and not a
  power-down is simply what the hardware does.
- **Aurora's existing shutdown is the right end-of-night sequence, by accident rather than design.**
  `Specs/Dmx/04-SenderLoop.md` sends a final all-zero frame and then closes the transport: the zero
  frame closes the pump, and the stream ending is what tells the machine to clean itself and sleep.
  Nothing to add.
- **Restarting Aurora mid-party is not free on this fixture, unlike every other one.** Dropping the
  stream starts a self-clean and a sleep, and coming back pays the reheat. A light returns in a
  frame; the hazer returns in minutes.

What none of this licenses is using signal loss as a way to stop haze. Closing the pump is immediate
and free to undo; dropping the stream costs the reheat to undo and is not addressable per fixture.

### Addressing

Addressing is by a 9-position DIP switch, binary-weighted:

| DIP switch | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Channel value | 1 | 2 | 4 | 8 | 16 | 32 | 64 | 128 | 256 |

The start address is the sum of the switches set ON, and is the first channel the device responds to.
Each device occupies 2 channels. The manual notes the usual constraint that addresses must not
overlap other fixtures on the link.

The manual illustrates per-device switch positions as a graphic rather than a value table; the binary
weighting above is the rule it states, and is sufficient to derive any address.

**Aurora address: 510 — channels 510–511. DIP switches 2–9 ON, switch 1 OFF** (2 + 4 + 8 + 16 + 32 +
64 + 128 + 256). Every switch up except the first, which is the easiest pattern on this switch to set
and to verify later without counting.

Parked at the top of the universe, clear of the light-fixture block that `Specs/Rig/02-Models.md`
addresses from 10 to 283. The reasoning is in `Specs/05-Rig.md`, "Atmosphere is a fifth fixture
family": address 1 is where stray data lands and this is the worst fixture to trigger by accident;
284–509 stays free for future light fixtures; and a high address costs nothing because Aurora always
transmits all 512 channels. Earlier drafts proposed 300, then 1, then 500 — **510 supersedes all
three.**

### Manual operation sequence

As documented in manual §7, for reference when running standalone:

1. Flat, level, hard, well-ventilated surface; at least 50 cm clear on all sides; no flammable
   material nearby.
2. Fill the tank with Antari fluid; check the tube is not twisted.
3. Connect power, having checked the rear technical label against the outlet voltage.
4. Power on. Warm-up takes approximately 4.5 minutes. Status LED goes **solid green** when ready.
5. Turn the `SMOKE` and `FAN` knobs to set output.
6. To stop, turn both knobs fully left.
7. Power off only when not producing. Unplug if not in use for an extended period.

### Z-3 cable remote (optional)

1. Plug into the rear remote connector — red indicator lights (power).
2. Press the switch (orange indicator lights), then turn the knob to set output.
3. Press the switch again (orange indicator out), or turn the knob fully left, to stop.

**The Z-3 has no timer, interval, or duration function** — it is a power switch plus a single output
knob. There is no burst/cycle scheduling anywhere in the machine's own control surface.

---

## 3. Context-sensitive channel behaviors

**None.** CH1 and CH2 are fully independent. There is no function-selection channel, no mode gate,
and no channel whose meaning depends on another's value.

This is worth stating explicitly because it is unlike the rest of the rig: the Betopper LPC1218
requires CH9 = 0 to stay in direct-control mode, and the Ehaho L2600's banks gate each other through
CH1/CH18. The Z-350 has no equivalent trap — there is nothing to hold at a fixed value to keep it out
of an internal program, because it has no internal programs.

---

## 4. Shutter / strobe / dimmer behavior

**None.** No strobe channel, no shutter channel, no dimmer channel, and no built-in strobe program.

CH1 is the only output-magnitude channel and is the nearest structural analogue to a dimmer, but it
drives a pump against a heat exchanger, not a light source. It must not be treated as a dimmer: see
§11 on time constants.

---

## 5. Head / beam control channels

**None.** No pan, tilt, zoom, focus, iris, frost, prism, or gobo. Fixed nozzle; aim is set by
physically placing and pointing the unit.

CH2 (fan) changes how widely and how far output is thrown, but it is dispersal, not aim — it cannot
direct output at a target.

---

## 6. Color channels

**None.** The machine has no light source of any kind.

---

## 7. Auto / macro / sound-active channels

**None.** No auto program, no sound-active mode, no master/slave mode, and no macro ranges on either
channel. The three modes in §2 are the complete control surface.

**Self-cleaning has a stated trigger, and it is not a DMX range.** Antari's product copy says the
machine "automatically begins the self-cleaning process and then goes into 'Sleep' mode" when the DMX
signal goes off — so the trigger is **loss of the DMX stream**. That closes the gap this section used
to record. Manual Rev.06 still gives no DMX range and no sequence, and neither is needed: there is
nothing here for Aurora to command. The status LED table (§10) puts the cycle at around 3 seconds
(flashing green), and the same copy attributes the cleaning to the air-pump design pushing through the
heater — the mechanism it also credits for staying clog-free.

Two things stay unstated and are tracked in §11: **whether the cycle emits anything** into the room
while it runs, and what waking from Sleep costs. See §2, "DMX presence is a power state", for what the
trigger means for Aurora — nothing to build, but it changes what restarting the app costs.

---

## 8. Safety / reset / interlock notes

| Item | Details |
|---|---|
| Indoor use | "The machine is for indoor use only." |
| Clearance | At least 50 cm of open space on all sides; do not cover the heat-dissipating parts |
| Hot nozzle | On-machine label: "HOT NOZZLE! KEEP AT LEAST 50CM DISTANCE" — do not touch |
| Aiming | Do not point at people, animals, or fire |
| Orientation | Do not operate upside down or tilted — may cause damage or malfunction |
| Dry running | On-machine label: "DO NOT OPERATE WITHOUT LIQUID" |
| Flammables | "NEVER ADD FLAMMABLE SUBSTANCES" to the tank; no flammable gas or material nearby |
| Filling | Always power off before filling the tank |
| Grounding | Must be on a protected, properly grounded circuit — see manual Appendix I (p. 15) |
| Power cord | Do not operate with the cord bundled/coiled (fire hazard); replacement only by Antari or dealer, or warranty is void |
| Voltage stability | Do not operate in any area with unstable voltage |
| Unattended | Do not leave running unattended; power off when leaving |
| Supervision | Adults or professionals only; on-machine label: "USE ONLY WITH ADULT SUPERVISION" |
| Water | Not waterproof — keep dry, no rain/moisture/splash |
| Servicing | "NO USER SERVICEABLE PARTS INSIDE"; disconnect power before servicing or cleaning |
| Fuse | Disconnect power before changing; replace with same size and type only |
| Transport | Drain the fluid and empty the tank before transporting; original packaging recommended |
| Ambient max | 40 °C (104 °F) |
| Fluid contact | Eye contact or ingestion — seek medical attention immediately; store out of reach of children, ventilated, out of direct sunlight |
| Malfunction | On strange noise or malfunction, power off, unplug, contact dealer |

**No reset channel and no documented overheat recovery.** There is no DMX-addressable reset and no
interlock exposed to DMX. The status LED reports overheat (solid red, "machine can't be operated") and
heater failure (flashing red/green), but the manual gives no recovery procedure, no cool-down time,
and no indication whether recovery is automatic. See §11.

### Maintenance (manual §11)

- Keep clean and dry. Remove dust with compressed air, a vacuum, or a soft brush; casing with a
  slightly damp cloth.
- Drain fluid completely before storage and after use.
- **Run the machine at least once a month** to maintain output condition.
- Excessive dust and liquid residue reduce performance and cause overheating.

### Fuse specification

| Supply | Fuse |
|---|---|
| 110–120 V | T7A250V |
| 220–240 V | T4A250V |

---

## 9. Physical specs

| Spec | Value |
|---|---|
| Type | "Fazer" — heat exchanger plus fan, producing fine haze-like particles |
| Input voltage | US model: AC 100–120 V, 50/60 Hz, 6.0 A · EU model: AC 220–240 V, 50/60 Hz, 3.5 A |
| Rated power | **700 W at 120 V · 750 W at 240 V** |
| Warming-up time | 4.5 minutes (approx.) |
| Fluid consumption | 3 ml/min at 100% output |
| Fluid tank capacity | 1.3 litres (0.34 gallon) |
| Operating time | 7 hours at 100% output |
| Compatible fluid | FLG, FLH (see note below) |
| Ambient temp. range | 0 °C – 40 °C (32 °F – 104 °F) |
| Control methods | Manual, DMX512, Cable Remote (optional) |
| Interface | XLR 3-pin DMX IN **and OUT** (the manual's table lists only IN — see §1), IEC (power) |
| DMX channels | 2 |
| Output volume | **Not published by Antari** — no CFM or m³/min figure exists in either the manual or the datasheet |
| Dimensions | L 320 × W 153 × H 391 mm (L 12.60 × W 6.02 × H 15.39 in) |
| Weight | 8.7 kg (19.18 lbs) |
| Package contents | 1 × Z-350, 1 × IEC power cable |
| Optional accessories | Z-3 Cable Remote, FZ-350 Flight Case, FX-4 Flight Case |
| Warranty | 1 year materials and workmanship; void if non-Antari fluid is used |

**Rated power note.** Retail listings describe this unit as "800 W". That figure appears nowhere in
Antari's documentation — both the manual's specification table and the product datasheet state
700 W at 120 V and 750 W at 240 V. This puts the Z-350 in the same power class as the Chauvet DJ
Hurricane 700 already on hand, despite producing a completely different medium
(`Specs/05-Rig.md`, "Atmosphere").

**Fluid compatibility is internally inconsistent in the manufacturer's own documentation, and it is
not a settled question.** Antari's specification table and product page both list **FLG and FLH** as
compatible. The machine's own printed labels are narrower: the top cover reads "PLEASE USE ANTARI FLG
FLUIDS ONLY" and the tank label reads "PLEASE USE ANTARI FLG FLUID ONLY". The warranty clause is
written against "fog fluid not manufactured by Antari", which both FLG and FLH satisfy.

The two fluids behave differently in exactly the dimension this room is sensitive to — Antari
describes FLG as regular density / regular dissipating, and FLH as "extremely thin, fast
dissipating". `Specs/05-Rig.md` records that haze here scatters onto cream and taupe walls and that
past some density the room flattens to grey and beams dissolve; a fast-dissipating fluid reaches a
self-limiting equilibrium instead of accumulating, which suits that constraint better. That makes FLH
worth considering rather than assuming the denser fluid — **but the label/table contradiction should
be resolved with the dealer before running FLH**, given the warranty is at stake. Do not mix or
dilute fluids, and drain the tank fully before switching.

**Fluid *quantity* is not a constraint here; fluid *choice* still is.** 3 ml/min is the figure at 100%
output, and this room's window is expected around 1–12% pump (§1). Even assuming consumption scales
considerably worse than linearly with the pump byte — which is unmeasured — a 1.3-litre tank covers a
night over many times; the published 7-hour operating time is the *continuous maximum-output* case,
which is not this one. Tank capacity therefore never enters the density decision, and the
commissioning in `BACKLOG.md` can be run without watching the level. The FLG/FLH question above is
untouched by this: it is about how the haze behaves, not how much of it there is.

Antari's product copy also gives the weight as 8.5 kg against the manual's 8.7 kg, and rounds the
operating time up to "more than 7 hours". Neither matters to anything Aurora does — recorded only
because this manufacturer's own figures have disagreed with each other more than once in this
document, so a reader who finds a third number should not take it as a sign the extraction is stale.

---

## 10. Status indicator and machine states

No existing section covers this, and it is the machine's only state readout.

| LED status | Description |
|---|---|
| Flashing green | Machine is heating up |
| Flashing green (3 seconds) | Self-cleaning |
| Solid green | Machine is ready for operation |
| Flashing amber | Producing faze |
| Solid amber | DMX mode |
| Solid red | Heater overheated — machine cannot be operated |
| Flashing red / green | Heater cannot heat up |

**This is local only. There is no feedback path of any kind.** The DMX link is output-only: no fluid
level, no tank-empty signal, no temperature, no ready flag, no fault flag. If Aurora ever drives this
machine, its operator-facing `Status` can report only what Aurora commanded, never what the machine
did — and it must not imply otherwise. Every state in the table above is visible to a human standing
next to the unit and to nothing else.

This is the concrete basis for the "open-loop — Aurora cannot sense density" objection in
`Specs/05-Rig.md`, the one that stands as **real and permanent** — and therefore for why the haze
level is operator-selected rather than engine-computed: the only density sensor in the system is the
person standing in the room.

### Front/rear parts

| # | Part | # | Part |
|---:|---|---:|---|
| 01 | Nozzle | 05 | Rotary knob |
| 02 | Fluid tank cap | 06 | IEC connector |
| 03 | Cable remote connector | 07 | Power switch |
| 04 | DIP switch | 08 | XLR 3-pin connector (DMX) |

**The parts list groups pairs under one number, so it cannot be used to count connectors or controls.**
Item 05 covers both the `SMOKE` and `FAN` knobs (manual §7 names both; there are two, matching the two
DMX channels), and item 08 covers both the DMX IN and the DMX OUT.

---

## 11. Undocumented behaviour — needs empirical testing

Recorded so that the boundary between documented and measured is explicit. The Ehaho L2600 needed a
separate behavioral model for the same reason; this device has the same shape of gap, and these are
the inputs commissioning and the profile defaults depend on.

| Unknown | Why the manual cannot answer it |
|---|---|
| **Volumetric output** | Antari publishes no CFM or m³/min figure at all. Every other fixture in the rig has a quantified output; this one has only a consumption rate |
| **Whether output sustains, and for how long** | The manual documents warm-up (4.5 min) but says nothing about reheat cycling, duty cycle, or output interruption. 3 ml/min against a 700 W element is a very low consumption-to-power ratio, which is the physical reason fazers sustain where foggers cannot — but sustain is not *claimed* anywhere, so it is an assumption until observed |
| **Overheat behaviour and recovery** | Solid red is documented as a state; its trigger conditions, cool-down time, and whether recovery is automatic are not |
| **Whether self-cleaning emits into the room** | The *trigger* is now known — loss of the DMX stream (§2, §7) — and the cycle pushes air through the heater, so residual fluid may leave the nozzle. Antari's copy says nothing either way. Only ever visible at app shutdown, and as a surprise rather than a hazard |
| **What waking from Sleep costs** | DMX arriving powers the machine up and starts it heating (§2), but whether a wake from Sleep pays the full 4.5-minute warm-up or something shorter is not stated |
| **How long a signal gap counts as "DMX off"** | The sleep behaviour has a threshold and Antari publishes no figure for it. This decides whether a transient interface hiccup or a brief transport retry sleeps the hazer, or whether only a real shutdown does — the difference between a harmless glitch and minutes of reheat mid-party |
| **Actual density at low CH1 values** | The useful window is expected around CH1 = 5–30, where a 1% nominal step is a large relative change. Whether output is usefully monotonic and stable down there is unmeasured |
| **This room's density window** | Not a property of the machine. `BACKLOG.md`, "Commission the hazer" — low output with the fan up, watching for an even medium rather than a plume near the unit. Every downstream visual judgement is relative to this setting, so it must be recorded once found |

The last three rows all came out of the DMX-presence behaviour in §2, all three read off the status
LED in §10, and all three need the interface connected — so they are grouped as a single checklist in
`BACKLOG.md`, "Commission the hazer", rather than chased separately.

**The time-constant caveat applies to CH1 specifically.** Haze persists in a room for minutes after
the command that produced it, so pump level cannot be a per-frame parameter regardless of what any
measurement shows — this is a property of the medium, not of the machine, and no empirical result
will change it. CH2 (fan) responds in seconds and is technically well-behaved as a continuous
parameter; what it lacks is an artistic reason, since dispersal rate on its own expresses little.
`Specs/05-Rig.md` discusses this asymmetry in full.
