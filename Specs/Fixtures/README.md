# Aurora Fixture Reference

Manufacturer documentation and DMX extraction notes for all six fixture families in the Aurora rig.

| File | Device | Profile ID | Type |
|---|---|---|---|
| `Betopper-LPC1218-Manual.pdf` | Betopper LPC1218 12×18W RGBLAW 6-in-1 LED PAR | `wash.limeamber` | Manufacturer manual |
| `Betopper-LPC1218-Extraction.md` | Betopper LPC1218 — full DMX channel tables and behavioral notes | `wash.limeamber` | Extraction |
| `ADJ-SaberSpot-Manual.pdf` | ADJ Saber Spot RGBL | `spot.rgbl.5ch` | Manufacturer manual |
| `ADJ-SaberSpot-Extraction.md` | ADJ Saber Spot RGBL — full DMX channel tables and behavioral notes | `spot.rgbl.5ch` | Extraction |
| `Ehaho-L2600-Manual.pdf` | Ehaho L2600 RGB animation laser | `laser.34ch` | Manufacturer manual |
| `Ehaho-L2600-Behavioral-Model.md` | Ehaho L2600 — empirical behavioral model from direct fixture testing | `laser.34ch` | Behavioral model |
| `Betopper-LM80-Extraction.md` | Betopper LM80 8×8W RGBW moving bar | `spider.rgbw.36ch` | Extraction |
| `Betopper-LW2418.pdf` | Betopper LW2418 24×18W RGBWA+UV pixel linear wash | `pixelbar.rgbwauv.50ch` | Manufacturer manual |
| `Betopper-LW2418-Extraction.md` | Betopper LW2418 — full DMX channel tables (6 / 8 / 11 / 48 / 50ch) and commissioning notes | `pixelbar.rgbwauv.50ch` | Extraction |
| `Antari-Z-350-Manual.pdf` | Antari Z-350 Fazer (haze) | *tbd — not patched* | Manufacturer manual |
| `Antari-Z-350-Extraction.md` | Antari Z-350 Fazer — full DMX channel table and behavioral notes | *tbd — not patched* | Extraction |

Spec references for all fixtures: `Specs/Rig/04-Renderers.md`, `Specs/Dmx/05-Mappers.md`

---

## Betopper LPC1218 — Key specs

| Spec | Value |
|---|---|
| LEDs | 12 × 18W RGB + Lime + Amber + UV 6-in-1 |
| Total power | 120W |
| Power supply | AC100–240V / 50–60Hz |
| DMX modes | 10ch (A001) — used by Aurora; 6ch (d001) — not used |
| Play modes | Auto / Sound / DMX512 / Master-slave |
| Lifespan | 50,000 hours |
| Net weight | 2 kg |
| CH7 note | Labeled "P dimming" (Purple) in manual; functions as the UV channel in Aurora |
| CH9 note | Must be 0 (OPEN DMX) for direct color control; any value ≥ 20 activates internal programs |

---

## ADJ Saber Spot RGBL — Key specs

| Spec | Value |
|---|---|
| LED | 1×20W RGBL (Red, Green, Blue, Lime) |
| Power draw | 16.7W |
| Beam angle | 5.7° |
| Frost filter | 10° and 45° interchangeable — manually swapped, not DMX-controlled |
| DMX mode used | 5CH RGBL — Aurora uses this mode |
| All available modes | 3CH HSI / 4CH RGBL / 4CH HSI+ / 5CH RGBL / 6CH sRGBLI / 6CH RGBL / 7CH RGBL / 8CH RGBL / 8CH 16bit / 10CH HSI / 12CH sRGBLI / 13CH RGBL |
| Strobe note | No strobe channel in 5CH mode; strobe requires 6CH+ mode and fixture repatch |
| No motorised optics | Fixed pinspot — no pan, tilt, zoom, focus, gobo, or frost via DMX |
| Lifespan | 30,000 hours |
| Weight | 1.45 kg |
| IP rating | IP20 (indoor only) |

---

## Ehaho L2600 — Key specs

| Spec | Value |
|---|---|
| Laser output | RGB animation laser |
| DMX modes | 6CH simple / 34CH professional — Aurora uses 34CH |
| Channel groups | Two independent pattern banks: Bank A (CH1–CH17), Bank B (CH18–CH34) |
| Bank A enable | CH1: 0 = both off, 1–254 = Bank A active, 255 = Bank A disabled (Bank B may run if CH18 > 0) |
| Bank B enable | CH18: 0 = off, > 0 = Bank B active (requires CH1 = 255 or CH1 > 0) |
| Content type | CH3/CH20: 0–239 movie/animation, 240–255 static geometry |
| Frame select | CH4/CH21: frame index within selected content bank |
| Geometry | CH5–CH8 / CH22–CH25: zoom, rotation, X motion, Y motion; upper half (128–255) auto-animates |
| Color | CH11/CH28: palette remap (4×64-value groups); CH12/CH29: fixed color or animation mode |
| No strobe channel | Neither 6CH nor 34CH mode has a DMX strobe channel |
| Scanner budget | Geometry+geometry: stable; movie+movie: flickers (single scanner shared across both banks) |

---

## Betopper LM80 — Key specs

| Spec | Value |
|---|---|
| LED source | 8 × 8W RGBW LEDs |
| Rated power | 100W |
| Power supply | AC 100–240V, 50/60Hz |
| DMX modes | 1CH / 6CH / 12CH / 36CH — Aurora uses 36CH |
| Tilt | 2 independent motorised bars (Tilt 1, Tilt 2); 60°–150° physical range |
| Tilt inversion | Per-unit hardware menu setting (Tilt 1 inverse / Tilt 2 inverse) exists; if enabled on a unit, Aurora's tilt direction is reversed for that bar. Aurora specs assume default (non-inverted) setting. |
| Strobe | CH4 in 36CH mode: 0–7 open, 8–131 slow→fast |
| Control modes | DMX / Master-slave / Sound / Auto |
| Dimensions | 395 × 234 × 180 mm |
| Net weight | 5.3 kg |
| DMX connector | 3-pin XLR |
| REV mode | Controls left-to-right lens direction; manual text for YES/NO appears identical — effect unclear. Does not affect tilt or DMX channel-to-LED mapping. |

---

## Betopper LW2418 — Key specs

**Patched, rendered and manually drivable (Rig only).** `FixtureFamily.PixelBar`, the `pixelbar.rgbwauv.50ch` profile and the `Pixel Bar` entry at 300 exist in `Aurora.Rig`; Show does not address it yet, so it stays dark in Live until Stage lists it.

| Spec | Value |
|---|---|
| LED source | 24 × 18W RGBW+Amber+UV 6-in-1, controlled as **8 pixels of 3 LEDs** |
| Power supply | AC 100–240V, 50/60Hz; listed 120W |
| DMX modes | 6 / 8 / 11 / 48 / 50CH — Aurora uses 50CH |
| 50CH layout | CH1 master dimmer, CH2 strobe (005–255 slow→fast; 000–004 undocumented), CH3–50 = 8 pixels × R,G,B,W,A,UV |
| Per-pixel UV | Yes — each pixel has its own UV channel |
| Motion | None — static, manually aimed; 30° angle (type unspecified) |
| Activation threshold | None documented (unlike the LM80) |
| Control modes | DMX512 / Auto / Master-slave / Sound; digital display and four buttons, no DIP switches |
| Clearance | 50 cm from adjacent surfaces; indoor only |
| Net weight | 2 kg |
| DMX address | **300** (channels 300–349), set from the display menu |
| Physical calibration | **Pending — the fixture has not arrived.** Everything in this table is from the manual and from software; nothing has been measured on the unit |
| Commissioning | Strobe-off value (0 assumed), master-dimmer response, pixel order left→right, whether the mode is retained across power cycles — see the extraction, section 10 |

---

## Antari Z-350 Fazer — Key specs

**Patched, driven and operator-selectable.** `FixtureFamily.Atmosphere`, the
`atmosphere.fazer.2ch` profile and the `Haze` entry at address 510 all exist in `Aurora.Rig`, and
Aurora.Show now restates an `AtmosphereIntent` on it every tick. That intent holds `atmosphere.off`
from startup — pump 0, fan at its 20% hardware floor — until the operator picks another rung on Live's
Fog/Haze card. So the unit can be addressed to 510 and switched into DMX mode safely, and until a rung
is picked what it will do is sit warm with an audible fan producing nothing. **That is the correct
output for `Off`, not a fault**, and it is a more misleading symptom than dead hardware. The rungs
themselves are still uncommissioned placeholders.
See `Specs/05-Rig.md`, "Atmosphere is a fifth fixture family", and `BACKLOG.md`, "Commission the
hazer", for the remaining order.

| Spec | Value |
|---|---|
| Type | "Fazer" — heat exchanger plus fan, producing fine haze-like particles |
| Rated power | 700W @ 120V / 750W @ 240V |
| Input current | 6.0A (US, 100–120V) / 3.5A (EU, 220–240V) |
| Warm-up time | 4.5 minutes approx. |
| Fluid consumption | 3 ml/min at 100% output |
| Tank / run time | 1.3 L → 7 hrs at 100% output |
| Compatible fluid | FLG, FLH per spec table — but machine labels read "FLG ONLY"; unresolved |
| DMX modes | 2ch only — no mode selection exists |
| CH1 note | Pump / faze output. 000–004 = off, 005–255 = 1–100% |
| CH2 note | Fan. 000–004 = **fan 20%**, 005–255 = 21–100% — the fan has no off |
| Channel order note | Pump is CH1, fan is CH2 — this doc is authoritative if any other file disagrees |
| Deadband note | 005 is the first live value on both channels; linear byte scaling misrepresents the low end |
| Feedback | **None.** Output-only DMX — no fluid level, temperature, ready, or fault signal |
| DMX presence | **Also a power state.** Frames arriving wake the machine and start it heating; frames stopping make it self-clean and Sleep. Datasheet-stated, not in the manual. Aurora must never suppress idle frames |
| Output volume | Not published by Antari — no CFM or m³/min figure exists |
| Control modes | Manual / DMX512 / Z-3 cable remote — one signal type at a time, no blending |
| DMX connector | 3-pin XLR **DMX IN and DMX OUT** — passes through, can be daisy-chained onward |
| DMX address | **510** (channels 510–511), DIP switches 2–9 up and switch 1 down — parked above the light block; see `Specs/05-Rig.md` |
| Ambient temp. range | 0°C – 40°C (32°F – 104°F) |
| Clearance | 50 cm on all sides; hot nozzle; indoor only; must not be tilted |
| Dimensions | 320 × 153 × 391 mm |
| Net weight | 8.7 kg |
| Retail "800W" | Not an Antari figure — appears in listings only |

---

## DMX interface

| Device | Part | Connection | Notes |
|---|---|---|---|
| ENTTEC DMX USB Pro | 70304 | USB Type B to host; 5-pin XLR DMX OUT to fixtures; 5-pin XLR DMX IN (unused) | DMX OUT used by Aurora; DMX IN and RDM not used |

---

## Rig inventory

| Name in rig | Model | Profile ID | Count |
|---|---|---|---|
| `WL`, `WR`, `L1`, `L2`, `R1`, `R2` | Betopper LPC1218 | `wash.limeamber` | 6 |
| `Spot` | ADJ Saber Spot RGBL | `spot.rgbl.5ch` | 1 |
| `Spider L`, `Spider R` | Betopper LM80 | `spider.rgbw.36ch` | 2 |
| `Laser F`, `Laser B` | Ehaho L2600 | `laser.34ch` | 2 |
| ~~`Spider C`~~ | Betopper LM80 | `spider.rgbw.36ch` | retired from the active rig 2026-10-25; hardware kept |
| `Pixel Bar` | Betopper LW2418 | `pixelbar.rgbwauv.50ch` | 1 |

PixelBar (physical calibration pending — the fixture has not arrived):

| Name in rig | Model | Profile ID | Channels | StartAddress | Range | Count |
|---|---|---|---:|---:|---|---:|
| `Pixel Bar` | Betopper LW2418 | `pixelbar.rgbwauv.50ch` | 50 | 300 | 300–349 | 1 |

Atmosphere:

| Name in rig | Model | Profile ID | Channels | StartAddress | Range | Count |
|---|---|---|---:|---:|---|---:|
| `Haze` | Antari Z-350 Fazer | `atmosphere.fazer.2ch` | 2 | 510 | 510–511 | 1 |

**A cleared universe is a safe state for this fixture, which is worth stating because it does not
look like one.** `DmxRenderer` clears the universe each render and the transport sends all 512 bytes,
so a unit in DMX mode at any unpatched address sits at CH1 = 0, CH2 = 0 — pump off with the fan
audibly running at its 20% floor. A warm machine making noise and no haze is correct behaviour, not
a fault.

A Chauvet DJ Hurricane 700 fog machine is also on hand and **has no DMX interface, so it can never be
patched** — it stays outside Aurora permanently, and is a different medium that does not serve beam
work regardless. Both are covered in `Specs/05-Rig.md`, "Atmosphere".
