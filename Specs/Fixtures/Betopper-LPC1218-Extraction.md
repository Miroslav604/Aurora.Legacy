# Betopper LPC1218 — DMX / Fixture Specification Extraction

Source manual: LPC1218 User Manual

---

## 1. Full DMX channel table

### 10 Channel Mode (A001) ← Aurora uses this mode

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | Total dimming | 000–255 | Total dimming, from dark to bright |
| 2 | R dimming | 000–255 | Red dimming, from dark to bright |
| 3 | G dimming | 000–255 | Green dimming, from dark to bright |
| 4 | B dimming | 000–255 | Blue dimming, from dark to bright |
| 5 | L dimming | 000–255 | Lime dimming, from dark to bright |
| 6 | Y dimming | 000–255 | Amber dimming, from dark to bright |
| 7 | P dimming | 000–255 | Purple dimming, from dark to bright |
| 8 | Total stroboscopic | 000–255 | Global stroboscopic, from slow to fast |
| 9 | Function selection | 000–019 | **OPEN DMX** — direct color control (required by Aurora) |
| 9 | Function selection | 020–035 | CT OPEN (CH10 Color selection) |
| 9 | Function selection | 036–149 | Color selection |
| 9 | Function selection | 150–200 | Jump |
| 9 | Function selection | 201–249 | Pulse change |
| 9 | Function selection | 250–255 | Music mode 2 |
| 10 | Function speed | 020–035 | CT OPEN (CH10 Color selection) |
| 10 | Function speed | 000–255 | Speed |

**Aurora note:** CH9 must be held at 0 to keep the fixture in OPEN DMX mode (direct per-channel color control). Any value ≥ 20 activates the fixture's internal color programs, bypassing direct channel control. `WashDmxMapper` forces CH9 = 0 unconditionally. CH10 is context-dependent on CH9; with CH9 = 0 it has no effect and is also forced to 0.

**Aurora note:** CH7 is labeled "P dimming" (Purple) in the manual. The emitter is a deep-violet/purple LED that functions as the UV channel in the Aurora model. `WashPayload.UV` maps to this channel.

**Aurora note — measured on the rig, 2026-09-26, contradicts the manual's silence:** CH1 (Total dimming) *does* scale CH7 (UV) on this unit, the same master-dimmer coupling the LM80 spec documents and this manual does not. Confirmed recipe for maximum UV output: CH1 = 255, CH7 = 255, and CH2–6 (RGB/Lime/Amber) = 0 — i.e. black color, dimmer open, UV maxed. Not yet isolated whether CH2–6 being non-zero measurably dims CH7 through the same master-dimmer path, or whether "black color" only matters for visually isolating the UV glow from competing visible light. Aurora's own `ShowDirector.ApplyEffects` already forces `Dimmer = 1f` when UV lights a fixture Stage left otherwise dark, anticipating exactly this coupling — but a fixture Stage has *already* lit gets no such treatment, so UV layered onto an actively-lit fixture is scaled by whatever Dimmer level Stage happened to sample for that look, not by the operator's intended UV level. That gap is not yet fixed. Also see `Specs/05-Rig.md`, "Room" → "Ceiling" — the room already has four house UV bulbs typically on for most of the party, so this fixture's UV is a layer on top of standing ambient UV, not the room's only source.

### 6 Channel Mode (d001)

| CH | Name | Value range | Function/notes |
|---:|---|---:|---|
| 1 | R dimming | 000–255 | Red dimming, from dark to bright |
| 2 | G dimming | 000–255 | Green dimming, from dark to bright |
| 3 | B dimming | 000–255 | Blue dimming, from dark to bright |
| 4 | L dimming | 000–255 | Lime dimming, from dark to bright |
| 5 | Y dimming | 000–255 | Amber dimming, from dark to bright |
| 6 | P dimming | 000–255 | Purple dimming, from dark to bright |

---

## 2. Operating modes

| Mode | Channels | Selection method | Notes |
|---|---:|---|---|
| A001 | 10 | Menu → A001 → 001–512 | DMX512 address setting — 10-channel mode — **Aurora uses this mode** |
| d001 | 6 | Menu → d001 → 001–512 | DMX512 address setting — 6-channel mode |

Note: Manual states "10-channel mode (A001)" and "6-channel mode (d001)". No explicit front-panel navigation workflow beyond menu table.

---

## 3. Context-sensitive channel behaviors

| Dependent channel | Controlling channel | Controlling value range | Dependent behavior |
|---|---|---:|---|
| CH10 Function speed | CH9 Function selection | 020–035 | "CT OPEN (CH10 Color selection)" |
| CH10 Function speed | CH9 Function selection | 036–255 | Speed control for macros/effects |
| Color behavior | CH9 Function selection | 036–149 | Color selection |
| Jump behavior | CH9 Function selection | 150–200 | Jump |
| Pulse behavior | CH9 Function selection | 201–249 | Pulse change |
| Music behavior | CH9 Function selection | 250–255 | Music mode 2 |

---

## 4. Shutter / strobe / dimmer behavior

| Channel | Value range | Effect |
|---|---:|---|
| CH1 | 000–255 | Total dimming, from dark to bright |
| CH8 | 000–255 | Global stroboscopic, from slow to fast |

No additional shutter segmentation documented. CH8 strobe is a single continuous range (no "LEDs off / on / strobe" segments like the ADJ Spot).

**Aurora note — measured on the rig, 2026-09-26:** CH8 flashes whatever CH1–7 are currently outputting — master dimmer, RGBLA color, and UV all stay in effect as the strobe's "on" state; CH8 only sets the flash rate on top of that. It does not substitute white, does not gate CH1–7 to a fixed color, and does not affect UV differently from the rest. CH8 = 0 leaves the fixture steady (matches `FixtureIntent.Strobe`'s own doc comment, "0 = no strobe" — now confirmed against the real fixture rather than assumed from the manual's silence).

---

## 5. Head / beam control channels

None. Manual defines no pan, tilt, zoom, focus, iris, frost, prism, or gobo channels. Fixed LED PAR wash fixture.

---

## 6. Color channels

### Direct color channels (10Ch A001 mode — Aurora)

| Channel | Function | Range |
|---|---|---:|
| CH2 | Red dimming | 000–255 |
| CH3 | Green dimming | 000–255 |
| CH4 | Blue dimming | 000–255 |
| CH5 | Lime dimming | 000–255 |
| CH6 | Amber dimming | 000–255 |
| CH7 | Purple / UV dimming | 000–255 |

### Menu-defined color controls (standalone, not used by Aurora)

| Menu | Range | Description |
|---|---:|---|
| r255 | 000–255 | Red dimming, from dark to bright |
| G255 | 000–255 | Green dimming, from dark to bright |
| b255 | 000–255 | Blue dimming, from dark to bright |
| u255 | 000–255 | Lime dimming, from dark to bright |
| C255 | 000–255 | Amber dimming, from dark to bright |
| y255 | 000–255 | Purple dimming, from dark to bright |
| CL01 | 01–16 | Color output (16 types) |
| CT01 | 01–09 | 9 color temperature outputs (2000K–9000K) |

---

## 7. Auto / macro / sound-active channels

| Function | Code | Range | Notes |
|---|---|---:|---|
| Jump from slow to fast | FF99 | 01–99 | Built-in jump program |
| Gradient, from slow to fast | EE99 | 01–99 | Built-in gradient program |
| Pulse changes from slow to fast | CC99 | 01–99 | Built-in pulse program |
| Stroboscopic, speed from slow to fast | F000 | 01–255 | Built-in strobe program |
| Mode: 1–8 stroboscopic, 9 is jump | Su09 | 01–09 | Combined mode selector |
| Music mode 2 | CH9 250–255 | — | Music-reactive behavior |

Auto programs and macros are not used by Aurora. Aurora uses OPEN DMX mode (CH9 = 0) exclusively.

---

## 8. Safety / reset / interlock notes

| Item | Details |
|---|---|
| Indoor use | "This product is for indoor use only!" |
| Ventilation | At least 20 inch (50 cm) from adjacent surfaces |
| Ambient temperature | Maximum ambient temperature (Ta) is 104°F (40°C) |
| Safety cable | Required for overhead mounting |
| Fuse replacement | Replace with same type and rating |
| Eye safety | "Always avoid direct eye exposure to the light source when it is on." |
| Cleaning | Disconnect power before cleaning |
| Ventilation slots | Must not be blocked |

No reset channel or factory-reset DMX range documented.

---

## 9. Physical specs

| Spec | Value |
|---|---|
| Light source | 12 × 18W RGB + Lime + Amber + UV 6-in-1 |
| LED life expectancy | 50,000 hours |
| Power supply | AC 100–240V / 50–60Hz |
| Rated power | 120W |
| Max slave quantity | 100V AC: 8 units; 220V AC: 16 units |
| Play modes | Auto / Sound / DMX512 / Master-slave |
| DMX channels | 6-channel (d001) or 10-channel (A001) |
| Weight | 2 kg |
