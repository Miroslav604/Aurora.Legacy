# ADJ Saber Spot RGBL — DMX / Fixture Specification Extraction

Source manual: ADJ Saber Spot RGBL User Manual

---

## 1. Full DMX channel table

### 3 Channel HSI Mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Hue | 000–255 | Hue, 0–100% |
| 2 | Saturation | 000–255 | Saturation, 0–100% |
| 3 | Intensity | 000–255 | Intensity, 0–100% |
| 4 | Dim Modes | 000–020 | Standard |
| 4 | Dim Modes | 021–040 | Stage |
| 4 | Dim Modes | 041–060 | TV |
| 4 | Dim Modes | 061–080 | Architectural |
| 4 | Dim Modes | 081–100 | Theatre |
| 4 | Dim Modes | 101–255 | Default to Unit Setting |

### 4 Channel RGBL Mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Red | 000–255 | Red, 0–100% |
| 2 | Green | 000–255 | Green, 0–100% |
| 3 | Blue | 000–255 | Blue, 0–100% |
| 4 | Lime | 000–255 | Lime, 0–100% |

### 4 Channel HSI+ Mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Hue | 000–255 | Hue, 0–100% |
| 2 | Saturation | 000–255 | Saturation, 0–100% |
| 3 | Intensity | 000–255 | Intensity, 0–100% |
| 4 | Dim Modes | 000–020 | Standard |
| 4 | Dim Modes | 021–040 | Stage |
| 4 | Dim Modes | 041–060 | TV |
| 4 | Dim Modes | 061–080 | Architectural |
| 4 | Dim Modes | 081–100 | Theatre |
| 4 | Dim Modes | 101–255 | Default to Unit Setting |

### 5 Channel RGBL Mode ← Aurora uses this mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Red | 000–255 | Red, 0–100% |
| 2 | Green | 000–255 | Green, 0–100% |
| 3 | Blue | 000–255 | Blue, 0–100% |
| 4 | Lime | 000–255 | Lime, 0–100% |
| 5 | Dimmer | 000–255 | Dimmer, 0–100% |

### 6 Channel sRGBLI Mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Shutter / Strobe | 000–031 | LEDs Off |
| 1 | Shutter / Strobe | 032–063 | LEDs On |
| 1 | Shutter / Strobe | 064–095 | Strobe Effect, slow to fast |
| 1 | Shutter / Strobe | 096–127 | LEDs On |
| 1 | Shutter / Strobe | 128–159 | Pulse Effect in Sequences |
| 1 | Shutter / Strobe | 160–191 | LEDs On |
| 1 | Shutter / Strobe | 192–223 | Random Strobe Effect, slow to fast |
| 1 | Shutter / Strobe | 224–255 | LEDs On |
| 2 | Red | 000–255 | Red, 0–100% |
| 3 | Green | 000–255 | Green, 0–100% |
| 4 | Blue | 000–255 | Blue, 0–100% |
| 5 | Lime | 000–255 | Lime, 0–100% |
| 6 | Intensity | 000–255 | Intensity, 0–100% |

### 6 Channel RGBL Mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Red | 000–255 | Red, 0–100% |
| 2 | Green | 000–255 | Green, 0–100% |
| 3 | Blue | 000–255 | Blue, 0–100% |
| 4 | Lime | 000–255 | Lime, 0–100% |
| 5 | Dimmer | 000–255 | Dimmer, 0–100% |
| 6 | Dimmer Fine | 000–255 | Dimmer Fine, 0–100% |

### 7 Channel RGBL Mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Red | 000–255 | Red, 0–100% |
| 2 | Green | 000–255 | Green, 0–100% |
| 3 | Blue | 000–255 | Blue, 0–100% |
| 4 | Lime | 000–255 | Lime, 0–100% |
| 5 | Shutter / Strobe | 000–031 | LEDs Off |
| 5 | Shutter / Strobe | 032–063 | LEDs On |
| 5 | Shutter / Strobe | 064–095 | Strobe Effect, slow to fast |
| 5 | Shutter / Strobe | 096–127 | LEDs On |
| 5 | Shutter / Strobe | 128–159 | Pulse Effect in Sequences |
| 5 | Shutter / Strobe | 160–191 | LEDs On |
| 5 | Shutter / Strobe | 192–223 | Random Strobe Effect, slow to fast |
| 5 | Shutter / Strobe | 224–255 | LEDs On |
| 6 | Dimmer | 000–255 | Dimmer, 0–100% |
| 7 | Dimmer Fine | 000–255 | Dimmer Fine, 0–100% |

### 8 Channel RGBL Mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Red | 000–255 | Red, 0–100% |
| 2 | Green | 000–255 | Green, 0–100% |
| 3 | Blue | 000–255 | Blue, 0–100% |
| 4 | Lime | 000–255 | Lime, 0–100% |
| 5 | Shutter / Strobe | 000–031 | LEDs Off |
| 5 | Shutter / Strobe | 032–063 | LEDs On |
| 5 | Shutter / Strobe | 064–095 | Strobe Effect, slow to fast |
| 5 | Shutter / Strobe | 096–127 | LEDs On |
| 5 | Shutter / Strobe | 128–159 | Pulse Effect in Sequences |
| 5 | Shutter / Strobe | 160–191 | LEDs On |
| 5 | Shutter / Strobe | 192–223 | Random Strobe Effect, slow to fast |
| 5 | Shutter / Strobe | 224–255 | LEDs On |
| 6 | Dimmer | 000–255 | Dimmer, 0–100% |
| 7 | Dimmer Fine | 000–255 | Dimmer Fine, 0–100% |
| 8 | Dim Modes | 000–020 | Standard |
| 8 | Dim Modes | 021–040 | Stage |
| 8 | Dim Modes | 041–060 | TV |
| 8 | Dim Modes | 061–080 | Architectural |
| 8 | Dim Modes | 081–100 | Theatre |
| 8 | Dim Modes | 101–255 | Default to Unit Setting |

### 8 Channel 16Bit Mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Red | 000–255 | Red, 0–100% |
| 2 | Red Fine | 000–255 | Red Fine, 0–100% |
| 3 | Green | 000–255 | Green, 0–100% |
| 4 | Green Fine | 000–255 | Green Fine, 0–100% |
| 5 | Blue | 000–255 | Blue, 0–100% |
| 6 | Blue Fine | 000–255 | Blue Fine, 0–100% |
| 7 | Lime | 000–255 | Lime, 0–100% |
| 8 | Lime Fine | 000–255 | Lime Fine, 0–100% |

### 10 Channel HSI Mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Hue | 000–255 | Hue, 0–100% |
| 2 | Saturation | 000–255 | Saturation, 0–100% |
| 3 | Intensity | 000–255 | Intensity, 0–100% |
| 4 | CCT | 000 | Off |
| 4 | CCT | 001–042 | 2700K |
| 4 | CCT | 043–085 | 3200K |
| 4 | CCT | 086–128 | 4000K |
| 4 | CCT | 129–171 | 5600K |
| 4 | CCT | 172–214 | 6500K |
| 4 | CCT | 215–255 | 7000K |
| 5 | Macros | 000–255 | Macros; refer to Color Macro Chart section |
| 6 | Shutter / Strobe | 000–031 | LEDs Off |
| 6 | Shutter / Strobe | 032–063 | LEDs On |
| 6 | Shutter / Strobe | 064–095 | Strobe Effect, slow to fast |
| 6 | Shutter / Strobe | 096–127 | LEDs On |
| 6 | Shutter / Strobe | 128–159 | Pulse Effect in Sequences |
| 6 | Shutter / Strobe | 160–191 | LEDs On |
| 6 | Shutter / Strobe | 192–223 | Random Strobe Effect, slow to fast |
| 6 | Shutter / Strobe | 224–255 | LEDs On |
| 7 | Auto Programs | 000 | Off |
| 7 | Auto Programs | 001–020 | Auto Program 1 |
| 7 | Auto Programs | 021–040 | Auto Program 2 |
| 7 | Auto Programs | 041–060 | Auto Program 3 |
| 7 | Auto Programs | 061–080 | Auto Program 4 |
| 7 | Auto Programs | 081–100 | Auto Program 5 |
| 7 | Auto Programs | 101–120 | Auto Program 6 |
| 7 | Auto Programs | 121–140 | Auto Program 7 |
| 7 | Auto Programs | 141–160 | Auto Program 8 |
| 7 | Auto Programs | 161–180 | Auto Program 9 |
| 7 | Auto Programs | 181–200 | Auto Program 10 |
| 7 | Auto Programs | 201–220 | Auto Program 11 |
| 7 | Auto Programs | 221–240 | Auto Program 12 |
| 7 | Auto Programs | 241–250 | Auto Program 13 |
| 7 | Auto Programs | 251–255 | Gradient Effect |
| 8 | Programs Speed | 000–255 | Programs Speed, slow to fast |
| 9 | Programs Fade | 000–255 | Programs Fade, fast to slow |
| 10 | Dim Modes | 000–020 | Standard |
| 10 | Dim Modes | 021–040 | Stage |
| 10 | Dim Modes | 041–060 | TV |
| 10 | Dim Modes | 061–080 | Architectural |
| 10 | Dim Modes | 081–100 | Theatre |
| 10 | Dim Modes | 101–255 | Default to Unit Setting |

---

## 2. Operating modes

| Mode | Channels | Selection method | Notes |
|---|---:|---|---|
| 3Ch HSI | 3 | MENU → CHANNEL → 3Ch HSI → ENTER | HSI control |
| 4Ch RGBL | 4 | MENU → CHANNEL → 4Ch RGBL → ENTER | RGBL control |
| 4Ch HSI+ | 4 | MENU → CHANNEL → 4Ch HSI+ → ENTER | HSI + dim mode |
| 5Ch RGBL | 5 | MENU → CHANNEL → 5Ch RGBL → ENTER | RGBL + dimmer — **Aurora uses this mode** |
| 6Ch sRGBLI | 6 | MENU → CHANNEL → 6Ch sRGBLI → ENTER | Includes strobe/intensity |
| 6Ch RGBL | 6 | MENU → CHANNEL → 6Ch RGBL → ENTER | RGBL + 16-bit dimmer |
| 7Ch RGBL | 7 | MENU → CHANNEL → 7Ch RGBL → ENTER | RGBL + strobe + 16-bit dimmer |
| 8Ch RGBL | 8 | MENU → CHANNEL → 8Ch RGBL → ENTER | RGBL + strobe + dim modes |
| 8Ch 16Bit | 8 | MENU → CHANNEL → 8Ch 16Bit → ENTER | 16-bit RGBL |
| 10Ch HSI | 10 | MENU → CHANNEL → 10Ch HSI → ENTER | HSI + macros + programs |
| 12Ch sRGBLI | 12 | MENU → CHANNEL → 12Ch sRGBLI → ENTER | Extended mode |
| 13Ch RGBL | 13 | MENU → CHANNEL → 13Ch RGBL → ENTER | Full extended mode |

---

## 3. Context-sensitive channel behaviors

| Dependent channel | Controlling channel | Controlling value range | Dependent behavior |
|---|---|---:|---|
| Programs Speed | Auto Programs | 001–255 | Speed only affects built-in auto programs |
| Programs Fade | Auto Programs | 001–255 | Fade only affects built-in auto programs |
| Color Macro Output | Macros | 000–255 | RGBL values determined by Color Macros Chart |
| CCT | CCT Channel | 001–255 | White temperature presets override/generated internally |
| NO DMX behavior | NO DMX menu | Blackout / Hold / LOOK | Fixture response changes when DMX signal lost |
| Dim Modes | Dim Modes Channel | Various ranges | Dimming curve changes based on selected range |

---

## 4. Shutter / strobe / dimmer behavior

### Shutter / Strobe (available in 6Ch sRGBLI, 7Ch RGBL, 8Ch RGBL, 10Ch HSI modes)

| Value range | Effect |
|---:|---|
| 000–031 | LEDs Off |
| 032–063 | LEDs On |
| 064–095 | Strobe Effect, slow to fast |
| 096–127 | LEDs On |
| 128–159 | Pulse Effect in Sequences |
| 160–191 | LEDs On |
| 192–223 | Random Strobe Effect, slow to fast |
| 224–255 | LEDs On |

**Aurora note:** 5Ch RGBL mode has no strobe channel. Strobe requires 6Ch+ modes. If strobe is ever required, the fixture must be re-patched to a 6Ch+ mode and the profile and mapper updated.

### Dim Modes

| Value range | Mode |
|---:|---|
| 000–020 | Standard |
| 021–040 | Stage |
| 041–060 | TV |
| 061–080 | Architectural |
| 081–100 | Theatre |
| 101–255 | Default to Unit Setting |

### Dimming curves (rise / fall times)

| Curve | Rise Time (ms) | Down Time (ms) |
|---|---:|---:|
| Standard (default) | 0 | 0 |
| Stage | 780 | 1100 |
| TV | 1180 | 1520 |
| Architectural | 1380 | 1730 |
| Theatre | 1580 | 1940 |
| Stage 2 | 0 | ambiguous in manual (1100 / 0 / 1660 formatting unclear) |

---

## 5. Head / beam control channels

None. Fixture is a fixed LED pinspot with no pan, tilt, zoom, focus, gobo, or DMX-controlled beam positioning channels. Frost is mechanical only — 10° and 45° filters are manually swapped, not DMX-controlled.

---

## 6. Color channels

### Direct color channels (5Ch RGBL mode — Aurora)

| Channel | Range | Function |
|---|---:|---|
| Red | 000–255 | Red intensity |
| Green | 000–255 | Green intensity |
| Blue | 000–255 | Blue intensity |
| Lime | 000–255 | Lime intensity |

### CCT presets (10Ch HSI mode only)

| Value range | CCT |
|---:|---|
| 000 | Off |
| 001–042 | 2700K |
| 043–085 | 3200K |
| 086–128 | 4000K |
| 129–171 | 5600K |
| 172–214 | 6500K |
| 215–255 | 7000K |

### Color macros

Manual contains a full RGBL macro table for DMX 000–255 (63 built-in color macros). See Color Macros Chart pages 23–24 of the manual. Not reproduced here — Aurora does not use macro mode.

---

## 7. Auto / macro / sound-active channels

| Channel | Value range | Function |
|---|---:|---|
| Auto Programs | 000 | Off |
| Auto Programs | 001–020 | Auto Program 1 |
| Auto Programs | 021–040 | Auto Program 2 |
| Auto Programs | 041–060 | Auto Program 3 |
| Auto Programs | 061–080 | Auto Program 4 |
| Auto Programs | 081–100 | Auto Program 5 |
| Auto Programs | 101–120 | Auto Program 6 |
| Auto Programs | 121–140 | Auto Program 7 |
| Auto Programs | 141–160 | Auto Program 8 |
| Auto Programs | 161–180 | Auto Program 9 |
| Auto Programs | 181–200 | Auto Program 10 |
| Auto Programs | 201–220 | Auto Program 11 |
| Auto Programs | 221–240 | Auto Program 12 |
| Auto Programs | 241–250 | Auto Program 13 |
| Auto Programs | 251–255 | Gradient Effect |

No sound-active DMX channel documented. Auto programs and macros are not used by Aurora.

---

## 8. Safety / reset / interlock notes

| Item | Details |
|---|---|
| Reset menu | RESET → Yes / No restores factory settings |
| Signal loss behavior | NO DMX menu: Blackout / Hold / LOOK |
| Safety cable | Required for suspended mounting |
| Ambient temperature | Maximum 113°F (45°C) |
| Outdoor use | Indoor use only (IP20) |
| Eye safety | "NEVER LOOK DIRECTLY INTO THE LIGHT SOURCE!" |
| Dimmer packs | "Never plug this unit in to a dimmer pack." |
| External beam damage | Direct sunlight / lasers / moving-head beams can damage LED internals |
| Protection class | Protection Class 1 — properly grounded required |

---

## 9. Physical specs

| Spec | Value |
|---|---|
| Light source | 20W RGBL LED |
| LED life expectancy | 30,000 hours |
| Beam angle | 5.7° |
| Frost filters | 10° and 45° (manual swap; not DMX-controlled) |
| LED refresh rate | 3.6 kHz |
| White CCT settings | 2700K, 3200K, 4000K, 5600K, 6500K, 7000K |
| Built-in color macros | 63 |
| Built-in programs | 13 |
| DMX connector | 5-pin DMX In/Out pigtails |
| Input voltage | 100–240V 50/60Hz (auto sensing) |
| Power draw (120V/60Hz) | 16.7W, 0.243A |
| Power draw (230V/50Hz) | 16.7W, 0.147A |
| Power output current | 1.2A (14W) |
| Power linking | 57 units @ 120V; 95 units @ 230V |
| Dimensions | 6.69" × 5.31" × 8.46" (170 × 135 × 215 mm) |
| Weight | 3.2 lbs / 1.45 kg |
| Housing | Black |
| IP rating | IP20 (indoor only) |
| Certifications | CE; ETL pending |
