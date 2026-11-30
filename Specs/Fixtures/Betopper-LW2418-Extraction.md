# Betopper LW2418 24×18W RGBW+Amber+UV Pixel Linear Wash — DMX / Fixture Specification Extraction

> Source: `Betopper-LW2418.pdf`, manufacturer user manual REV 1.00, four PDF pages (printed pages 1–5, with cover and pages 1–5 arranged out of order in PDF). This extraction follows the LM80 specification structure. Values below are transcribed from the manual; ambiguities are identified rather than resolved by assumption.
>
> Aurora representation: 24 physical LED sources, controlled as **8 sections of 3 LEDs**. The UI may depict 8 logical pixels. This grouping is inferred from the 8-section DMX table and the 24-LED specification, rather than explicitly stated in the manual.

## 1. Full DMX channel table

All channel values are decimal, 0–255 unless stated otherwise.

### 6 Channel Mode — whole lamp

| CH | Name | Value range | Function/notes |
|---:|---|---|---|
| 1 | Red | 000–255 | Red dimming, dark to bright |
| 2 | Green | 000–255 | Green dimming, dark to bright |
| 3 | Blue | 000–255 | Blue dimming, dark to bright |
| 4 | White | 000–255 | White dimming, dark to bright |
| 5 | Amber | 000–255 | Amber dimming, dark to bright |
| 6 | UV/Violet | 000–255 | Violet dimming, dark to bright |

### 8 Channel Mode — whole lamp

| CH | Name | Value range | Function/notes |
|---:|---|---|---|
| 1 | Master dimmer | 000–255 | Total dimming, dark to bright |
| 2 | Strobe | 005–255 | Total strobe, slow to fast; behavior for 000–004 not stated |
| 3 | Red | 000–255 | Red dimming |
| 4 | Green | 000–255 | Green dimming |
| 5 | Blue | 000–255 | Blue dimming |
| 6 | White | 000–255 | White dimming |
| 7 | Amber | 000–255 | Amber dimming |
| 8 | UV/Violet | 000–255 | Violet dimming |

### 11 Channel Mode — basic function

| CH | Name | Value range | Function/notes |
|---:|---|---|---|
| 1 | Master dimmer | 000–255 | Total dimming |
| 2 | Strobe | 005–255 | Total strobe, slow to fast; 000–004 unspecified |
| 3 | Program selection | 000–009 | Perform static dimming via CH6–CH11 |
| 3 | Program selection | 010–019 | Static color; CH4 selects effect color |
| 3 | Program selection | 020–029 | Breathing effect; CH5 selects color |
| 3 | Program selection | 030–039 | Jump change effect |
| 3 | Program selection | 040–049 | Gradient change effect |
| 3 | Program selection | 050–059 | Pulse change effect; CH5 selects color |
| 3 | Program selection | 060–069 | Autorun effect 1; CH5 selects color (cycle autorun) |
| 3 | Program selection | 070–079 | Autorun effect 2; CH5 selects color |
| 3 | Program selection | 080–089 | Autorun effect 3; CH5 selects color |
| 3 | Program selection | 090–099 | Autorun effect 4; CH5 selects color |
| 3 | Program selection | 100–109 | Autorun effect 5; CH5 selects color |
| 3 | Program selection | 110–119 | Autorun effect 6; CH5 selects color |
| 3 | Program selection | 120–129 | Autorun effect 7; CH5 selects color |
| 3 | Program selection | 130–139 | Autorun effect 8; CH5 selects color |
| 3 | Program selection | 140–149 | Autorun effect 9; CH5 selects color |
| 3 | Program selection | 150–159 | Autorun effect 10; CH5 selects color |
| 3 | Program selection | 160–169 | Autorun effect 11; CH5 selects color |
| 3 | Program selection | 170–179 | Autorun effect 12; CH5 selects color |
| 3 | Program selection | 180–189 | Autorun effect 13; CH5 selects color |
| 3 | Program selection | 190–199 | Autorun effect 14; CH5 selects color |
| 3 | Program selection | 200–209 | Autorun effect 15; CH5 selects color |
| 3 | Program selection | 210–239 | Autorun effect 16; CH5 selects color (full color effects) |
| 3 | Program selection | 240–244 | Sound mode 1; CH5 selects color |
| 3 | Program selection | 245–249 | Sound mode 2; CH5 selects color |
| 3 | Program selection | 250–255 | Sound mode 3; CH5 selects color |
| 4 | Effect control | 000–255 | Static color mode: red, green, blue, white, yellow, purple, cyan, RGBWAUV. Autorun: speed slow to fast. Sound: sensitivity low to high; maximum sensitivity set in menu. Manual describes this channel as CH4 even where some CH3 descriptions refer to CH5. |
| 5 | Color selection | 000–031 | Default color |
| 5 | Color selection | 032–063 | Red (manual CH3 color selection) |
| 5 | Color selection | 064–095 | Green |
| 5 | Color selection | 096–127 | Blue |
| 5 | Color selection | 128–159 | Yellow |
| 5 | Color selection | 160–191 | Purple |
| 5 | Color selection | 192–223 | Cyan |
| 5 | Color selection | 224–255 | White |
| 6 | Red | 000–255 | Red dimming |
| 7 | Green | 000–255 | Green dimming |
| 8 | Blue | 000–255 | Blue dimming |
| 9 | White | 000–255 | White dimming |
| 10 | Amber | 000–255 | Amber dimming |
| 11 | UV/Violet | 000–255 | Violet dimming |

**Manual inconsistency:** CH3 descriptions sometimes say CH5 selects the color, while CH4's description also states it selects static colors. Verify actual CH4/CH5 behavior before implementing 11CH macros.

### 48 Channel Mode — eight sections

Each section has six color channels in the order **Red, Green, Blue, White, Amber, UV/Violet**, all `000–255` (dark to bright). There is no documented global dimmer or strobe in 48CH mode.

| Pixel / section | Red | Green | Blue | White | Amber | UV/Violet |
|---:|---:|---:|---:|---:|---:|---:|
| 1 | 1 | 2 | 3 | 4 | 5 | 6 |
| 2 | 7 | 8 | 9 | 10 | 11 | 12 |
| 3 | 13 | 14 | 15 | 16 | 17 | 18 |
| 4 | 19 | 20 | 21 | 22 | 23 | 24 |
| 5 | 25 | 26 | 27 | 28 | 29 | 30 |
| 6 | 31 | 32 | 33 | 34 | 35 | 36 |
| 7 | 37 | 38 | 39 | 40 | 41 | 42 |
| 8 | 43 | 44 | 45 | 46 | 47 | 48 |

### 50 Channel Mode — eight sections plus master controls (Aurora target)

| CH | Name | Value range | Function/notes |
|---:|---|---|---|
| 1 | Master dimmer | 000–255 | Total dimming, dark to bright |
| 2 | Strobe | 005–255 | Total strobe, slow to fast; 000–004 not documented |

Each pixel uses six channels, `000–255`, in **R, G, B, W, Amber, UV/Violet** order:

| Pixel / section | Red | Green | Blue | White | Amber | UV/Violet |
|---:|---:|---:|---:|---:|---:|---:|
| 1 | 3 | 4 | 5 | 6 | 7 | 8 |
| 2 | 9 | 10 | 11 | 12 | 13 | 14 |
| 3 | 15 | 16 | 17 | 18 | 19 | 20 |
| 4 | 21 | 22 | 23 | 24 | 25 | 26 |
| 5 | 27 | 28 | 29 | 30 | 31 | 32 |
| 6 | 33 | 34 | 35 | 36 | 37 | 38 |
| 7 | 39 | 40 | 41 | 42 | 43 | 44 |
| 8 | 45 | 46 | 47 | 48 | 49 | 50 |

Formula for 1-based pixel `p` (1–8): Red = `3 + 6*(p-1)`, then offsets +1 Green, +2 Blue, +3 White, +4 Amber, +5 UV.

## 2. Operating modes and onboard menu

| Menu display | Value/range | Function / notes |
|---|---|---|
| `A001` | `001–512` | DMX512 starting address (valid maximum depends on channel mode) |
| `11CH` | `6/8/11/48/50` | Channel mode selection; manual prints `6/8/11/48/50` |
| `R255` | `000–255` | Standalone red dimming |
| `G255` | `000–255` | Standalone green dimming |
| `B255` | `000–255` | Standalone blue dimming |
| `W255` | `000–255` | Standalone white dimming |
| `B255` | `000–255` | Standalone amber dimming (duplicated `B255` label in manual) |
| `W255` | `000–255` | Standalone violet dimming (duplicated `W255` label in manual) |
| `F000` | `005–255` | Total strobe, slow to fast (display says F000 despite listed minimum 005) |
| `CL01` | `01–08` | Preset color: red, green, blue, white, yellow, purple, cyan, RGBWAUV |
| `EF01` | `01–20` | Up to switch the effect; ENTER to set speed `SP01–SP15` |
| `SU01` | `01–03` | Sound mode; ENTER to set sensitivity `SE01–SE15` |

**Display buttons:** MENU = select function; UP = increment; DOWN = decrement; ENTER = confirm/save.

**DIP switches:** None documented. The manual describes a digital display and four buttons, not DIP-switch addressing.

## 3. Context-sensitive channel behaviors

| Dependent channel | Controlling channel / mode | Behavior |
|---|---|---|
| 50CH CH3–50 | 50CH CH1 master dimmer | Manual calls CH1 'total dimming'; exact multiplication/low-end response not characterized |
| 50CH output | 50CH CH2 strobe | Hardware strobe slow to fast for 005–255; 000–004 unspecified |
| 11CH CH4–CH5 | 11CH CH3 program | Meaning depends on selected static/autorun/sound program; manual has CH4/CH5 references that need hardware confirmation |
| 11CH CH6–CH11 | 11CH CH3 000–009 | Manual static dimming mode |
| 48CH channels | 48CH mode | Direct per-section six-emitter control; no global dimmer/strobe listed |

## 4. Shutter / strobe / dimmer behavior

| Mode | Channel | Value range | Function / notes |
|---|---:|---|---|
| 6CH | — | — | No global dimmer or strobe listed |
| 8CH | CH1 | 000–255 | Master dimmer |
| 8CH | CH2 | 005–255 | Strobe slow to fast |
| 11CH | CH1 | 000–255 | Master dimmer |
| 11CH | CH2 | 005–255 | Strobe slow to fast |
| 48CH | — | — | No global dimmer or strobe listed |
| 50CH | CH1 | 000–255 | Master dimmer |
| 50CH | CH2 | 005–255 | Strobe slow to fast |

**Commissioning requirement:** Determine a reliable *strobe off/open* value (likely within 000–004 but **not documented**) before implementing default steady output. Do not assume that DMX `0` is confirmed off for strobe until tested. Verify whether master dimmer `0` fully blacks out all pixels and whether CH2 has any effect when pixels are zero.

## 5. Head / beam control channels

No pan, tilt, focus or zoom DMX channels are documented. This is a **static, manually aimable linear wash bar**. The manual specifies a **30° angle**, without clarifying whether this is full beam angle, field angle, or another measure. No per-section physical movement is documented.

## 6. Color channels

- Six independent emitters per logical section: **Red, Green, Blue, White, Amber, UV/Violet**.
- Each emitter channel is `000–255`, dark to bright.
- 24 × 18W physical light sources; the 48CH and 50CH maps expose eight six-channel sections.
- No fixture-level RGBWA mixing algorithm, gamma curve, calibrated white point, or per-emitter activation threshold is specified.
- 50CH supports independent UV/Violet for **each of eight pixels**; it is not limited to one global UV channel.
- The manual's standalone menu uses duplicated labels for amber and violet; do not infer channel ordering from those menu labels. The DMX tables explicitly name the order.

## 7. Auto / macro / sound-active channels

- **11CH CH3:** Static color, breathing, jump, gradient, pulse, 16 autorun effects, and 3 sound modes, with the ranges detailed in Section 1.
- **11CH CH4/CH5:** Effect/color/speed/sensitivity controls, with inconsistent cross-references in the printed manual; hardware verification recommended.
- **Onboard `CL01`–`CL08`:** Preset colors.
- **Onboard `EF01`–`EF20`:** Built-in effects with speed `SP01`–`SP15`.
- **Onboard `SU01`–`SU03`:** Sound programs with sensitivity `SE01`–`SE15`.
- **50CH:** No program or macro selection channel documented; all eight sections are directly addressable.

## 8. Safety / reset / interlock notes

From the manual's Safety Notes (PDF page 3, printed page 1):

| Type | Instruction |
|---|---|
| Supply | Use outlet voltage within fixture nameplate rating |
| Environment | Indoor use only; do not expose to rain or moisture |
| Flammability | Keep flammable materials away during operation |
| Ventilation | Maintain at least **20 inches (50 cm)** from adjacent surfaces; do not block ventilation slots |
| Power | Disconnect from power before cleaning or replacing fuse; use same fuse type/rating |
| Mounting | Overhead mounting requires safety cable |
| Temperature | Maximum ambient temperature 104°F (40°C) |
| Fault response | Stop using immediately for serious operating problems |
| Cable | Do not use damaged/crimped power cable or pull by cable to unplug |
| Eye safety | Avoid direct eye exposure to illuminated fixture |
| Interlock / reset | No dedicated DMX interlock, shutter-open value, or reset channel documented |

**Note:** Technical specifications separately state an operating temperature of `-20°C–50°C`, which conflicts with the safety note's maximum ambient temperature of 40°C. Treat 40°C as the conservative operational ceiling pending manufacturer clarification.

## 9. Physical specs

| Spec | Value |
|---|---|
| Manufacturer | BETOPPER |
| Model | LW2418 |
| Manual revision | REV 1.00 |
| Description | 24×18W RGBW+Amber+UV Wash Light |
| Light source | 24 × 18W RGBW+Amber+UV 6-in-1 |
| Logical DMX sections | 8 (six channels per section) |
| Supply voltage | AC 100–240V, 50/60Hz |
| Listed power supply / consumption | 120W (despite 24×18W LED source rating; manual does not reconcile these figures) |
| Control modes | DMX512 / Auto / Master-slave / Sound |
| DMX channel modes | 6 / 8 / 11 / 48 / 50 |
| Angle | 30° (type unspecified) |
| Operating temperature | -20°C to 50°C per technical table; safety notes specify maximum ambient 40°C |
| Net weight | 2 kg |
| Dimensions | Not specified in provided manual |
| DMX connector type | Not specified in provided manual |
| DIP-switch settings | Not specified; digital menu provided |
| Recommended Aurora mode | 50CH, eight addressable RGBWA+UV sections |

## 10. Aurora implementation and commissioning notes (not manufacturer specifications)

- Represent as **one PixelBar fixture** with eight logical sections, not 24 individually addressable LEDs.
- Starting address **300**, covering DMX **300–349** (the slot the retired Spider C held), validated against the full rig patch by `RigValidator` and `ActiveRigTests`.
- UI image `Aurora.UI/Assets/Fixtures/PixelBar.png` intentionally shows eight logical lenses.
- Preserve independent six-channel output for each pixel; any global UV behavior is an Aurora authoring choice, not a hardware limitation.
- Manual commissioning should verify pixel order left-to-right, the strobe-open value, dimmer interactions, low-level color response, and whether the display's mode selection is stored after power cycling.
- For placement behind curtains, verify the manual's **50 cm clearance requirement** and fixture ventilation before committing to a location.

## README entry (suggested)

| File | Fixture | DMX modes | Primary Aurora mode | Notes |
|---|---|---|---|---|
| [Betopper-LW2418-Extraction.md](Betopper-LW2418-Extraction.md) | Betopper LW2418, 24×18W RGBWA+UV pixel linear wash | 6 / 8 / 11 / 48 / 50 | 50CH | 8 RGBWA+UV sections, global dimmer and strobe; manual REV 1.00; strobe-off value unverified |
