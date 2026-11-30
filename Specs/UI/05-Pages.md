# Aurora.UI — Pages

Five pages. Live is the default on launch. Navigation is always visible.

Full layout detail for Live page and Stage control is in `Specs/08-UI.md`. This file captures the purpose, data sources, and interaction model for each page.

---

## LivePage

**Purpose:** Primary performance page. Phase/Vibe selection, effect triggers, live rig preview.

**Data sources:**
- `AuroraSessionService.LatestFrame` → Stage control
- `IShowService.Status` → Phase/Vibe display, active effects
- `AuroraSessionService.AppliedProfiles()` → engine summary — the profiles actually driving the rig, override-resolved, not the active Vibe's own bindings
- `AudioUiSampler.Latest` → compact `MusicActivityControl`

**Right panel (top to bottom):** Phase selector, Vibe selector, engine summary, effects toggles, compact `MusicActivityControl`.

**Interaction:**
- Phase selector tiles — **Context Selection** — calls `IShowService.SetPhase(phase)`
- Vibe selector tiles — **Scene Selection** — calls `IShowService.SetVibe(vibeId)`
- Effect buttons — **Toggle Controls**. Strobe alone calls `IShowService.TriggerEffect(request)`, a momentary burst that decays on its own. UV left that path 2026-10-01, and Laser followed 2026-10-02: both are held targets now, not momentary triggers — UV via `IShowService.SetUvProfile(...)`, the same category Fog/Haze is in below, and Laser via `IShowService.SetProfileOverrides(...)` (`ProfileOverrides.Effects`), the same field Studio's Effects/Laser tab has always written. Blackout is not among any of these: it is a global safety cutoff on the Crown, not a Show effect, reachable from every page rather than only Live. See `Specs/UI/02-Shell.md`, "Blackout toggle."
- Fog/Haze card — a profile picker plus an `ON`/`OFF` pill where `OFF` selects the `Off` profile. It is the **primary** haze control rather than a shortcut to one: no Vibe authors a haze level, so there is nothing here to override. Like UV and Laser, and unlike Strobe's momentary burst, it holds a sustained selection rather than triggering a decaying instrument — UV and Fog/Haze fade toward a newly picked selection over a fixed ~1s rather than snapping to it (closed 2026-10-01 and 2026-10-02 respectively); Laser's selection switches outright, since its baseline content is categorical and has no in-between value to fade toward. See `Specs/08-UI.md`, "Effects."

**Constraints:**
- No editing controls. Read-only display of active profiles.
- No time scale control — always real-time.
- Stage control is display-only — it has no interaction surface on any page.
- `MusicActivityControl` read-only — no interaction.
- **No `SessionControl` footer** — deliberate, and the reason the other four constraints hold. Live is the only page without one; the compact `MusicActivityControl` occupies that band instead. Manual, Reset and `Next` are therefore unreachable from Live by design. Manual and Reset are editing affordances; `Next` is an authoring accelerator. During a show the look is moved by selecting a Phase or a Vibe — Live needs no separate way to skip ahead. `Next` lives on Vibes and Studio because those pages author bindings, where the operator wants to see how the rig will look without waiting out the transition timer. An override being *active* is still visible here: `AuroraCrown`'s override badge reads `MANUAL` or `TUNED` in Solar Gold on every page, so the operator is never seeing something other than the show's own decisions without knowing. Clearing it means returning to the page that made it.

---

## VibesPage

**Purpose:** Vibe experimentation surface. The operator selects a Phase, selects a Vibe, and swaps any of its five profile bindings to explore different combinations. The Stage control shows the result running live. Everything is temporary — the catalog is unchanged until the operator edits and recompiles the source.

Vibes page answers: "what happens if this Vibe uses a different profile?" Studio page answers: "what happens if I tune this parameter?" Both pages are experimentation surfaces. Neither persists anything.

**Data sources:**
- `IShowService.GetPhases()` → Phase list and Vibe list per phase
- `IShowService.GetVibeProfiles()` → catalog-authored profile bindings for the active Vibe (used to populate the pickers on load)
- `AuroraSessionService.LatestFrame` → Stage control (shared pipeline, same frame source as all pages)
- `AudioUiSampler.Latest` → compact `MusicActivityControl`

**Right panel (top to bottom):** Phase selector, Vibe selector, five profile pickers (one per engine), compact `MusicActivityControl`.

**Interaction:**
- Phase selector tiles → **Context Selection** — filters Vibe list; calls `IShowService.SetPhase(phase)`
- Vibe selector tiles → **Scene Selection** — activates the Vibe; calls `IShowService.SetVibe(vibeId)`; reloads catalog profile bindings into the pickers
- The tile grid is four columns wide and as many rows as the largest phase needs (three for Sunset's twelve positions, two for the other phases' eight); the panel grows downward and the controls under it move with it (`PhaseVibeSelector` reserves the height from the largest phase). Sunset's first row holds four inert **Draft** tiles — subdued, no image, no hover, no click, never passed to `SetVibe` — for slots reserved for opening Vibes not yet designed; they are drawn from `IShowService.GetSlotsForPhase`, and `GetVibesForPhase` (what activation and the pickers use) never includes them. Other phases show no draft tiles.
- Profile pickers (Color, Stage, Motion, Transition, Effects) → **Context Selection** — each lists all named profiles from the catalog for that engine type; selecting a profile immediately previews it via session override
- Time scale control → **Continuous Control** — `AuroraSessionService.SetTimeScale()`
- `SessionControl` at page bottom in `Tuning` mode — Pause/1×/10×/50×/Next (**Action Controls**), Reset (**Action Control**), `TUNED` (**Action Control** — copies a `VibeDefinition` with the five current bindings to the clipboard)

---

### Experimentation Model

Vibes page is an experimentation surface, not a catalog editor. Profile picker changes are temporary — they are forwarded as session overrides for preview and have no other effect. The compiled catalog is the only source of truth.

When the operator finds a combination worth keeping, they update `Catalog/Vibes/{Phase}Vibes.cs` to record the new profile bindings and recompile. That is the only persistence mechanism.

There is no save step, no discard step, no dirty state, and no unsaved-changes prompt. Navigating away simply clears the overrides.

This is the same philosophy as Studio: discover through experimentation, then update source code.

---

### Preview Model

Preview uses session profile overrides — the same mechanism as Studio page.

**The page is always in edit mode.** Selecting a profile picker value immediately forwards that profile instance as a session `ProfileOverride` for that engine. The Stage control updates on the next tick (~33 ms). The operator sees the Vibe running with the swapped profile. There is no Manual gate — see `Specs/08-UI.md`, "Editing on `Tuning` pages".

**`TUNED` appears** once any override is active, and is derived from `CurrentProfileOverrides` rather than tracked by the page. Clicking it copies a `VibeDefinition` carrying the five current bindings, ready to paste into `Catalog/Vibes/{Phase}Vibes.cs`.

**Reset (SessionControl):** clears all session overrides, returns time to 1×, and repopulates the profile pickers from `GetVibeProfiles()`. The rig reverts to catalog-driven Vibe state on the next tick. This is a **whole-Vibe** reset by design — one footer shared by Studio, Vibes and Rig — and on Studio it is labelled **Reset Vibe**. Studio also offers **Reset &lt;Engine&gt;** beside it (M11): it removes only the selected tab's override, so that engine returns to the active Vibe's own profile while the other four stay as tuned, and it is disabled while that engine has no override. The profile picker can reach the same state only by choosing the Vibe's own catalog entry, which it does not mark; the engine reset is the one-click form of that. Neither touches UV, Haze or Strobe previews except the whole-Vibe reset, which clears them as before.

**Time scale** matters here as much as on Studio: a swapped `TransitionProfile` may take tens of seconds to show what it does, and `10×`/`50×` are how the operator sees it without waiting out real time.

Session overrides from Vibes page and Studio page share the same `ProfileOverrides` slot. Only one page's overrides are active at a time.

> **Superseded:** this page previously gated picker changes behind Manual, holding them locally until it was armed. That gate never worked — `PushAllOverrides` read `CurrentProfileOverrides ?? GetVibeProfiles()` and never read the pickers, so arming Manual after changing a picker applied the *vibe's* profile while the picker still showed the operator's choice. Removing the gate removes the second copy of state that made the bug possible.

---

### Relationship to Studio

The two pages are parallel experimentation surfaces operating at different levels:

| Question | Page |
|---|---|
| What if this Vibe used a different ColorProfile? | Vibes |
| What if this ColorProfile had a different BaseHue? | Studio |
| What if this Vibe used a different MotionProfile? | Vibes |
| What if this MotionProfile swept faster? | Studio |

Studio changes parameter values within a profile. Vibes swaps which profiles a Vibe uses. Neither page does both.

A natural workflow: tune a new profile variant in Studio → navigate to Vibes → swap it into the target Vibe → preview the full five-engine result → if it works, update `Catalog/Vibes/` and `Catalog/Profiles/` in code.

---

**Constraints:**
- Vibes page swaps profile bindings only — it does not edit profile parameter values.
- No save, discard, or unsaved-changes behavior — changes are always temporary.
- Stage control is display-only — it has no interaction surface on any page.
- `MusicActivityControl` read-only — no interaction.

**Detail:** deferred pending implementation

---

## StudioPage

**Purpose:** Design-time profile authoring. Edit individual engine profiles and watch the running rig reflect the change immediately.

**Data sources:**
- Shared `IShowService` via `AuroraSessionService` — the same running show used by all pages
- `AuroraSessionService` session profile overrides — held in session, forwarded to `IShowService` before each tick
- `AuroraSessionService.LatestFrame` → Stage control (same frame source as all other pages)
- `AudioUiSampler.Latest` → compact `MusicActivityControl`

**Interaction:**
- Engine tab selector (Color, Stage, Motion, Transition, Effects) — **Context Selection**
- Parameter editors per engine profile type — sliders, pickers, toggles — **Continuous Controls**
- Time scale control → **Continuous Control** — `AuroraSessionService.SetTimeScale()`
- `SessionControl` at page bottom in `Tuning` mode — Pause/1×/10×/50×/Next (**Action Controls**), Reset (**Action Control**), `TUNED` (**Action Control** — copies the active tab's profile record to the clipboard)
- Stage control is display-only — it has no interaction surface on any page

**Key behavior:**

*Editing:*
- Studio page is the only page that constructs profile records from operator input
- **Always in edit mode — no Manual gate.** Editing any parameter immediately calls `AuroraSessionService.SetProfileOverrides(...)` with an updated `ProfileOverrides`; the change is reflected on the next tick (~33 ms). See `Specs/08-UI.md`, "Editing on `Tuning` pages", for why there is no arm-then-apply step
- Because edits apply immediately, the page keeps no pending-edit state: the controls, the session override, and the rig cannot disagree
- Profile overrides survive Phase and Vibe navigation — the operator may explore Vibes while tuning a profile without losing changes
- Overrides are cleared by explicit operator action or app restart; never persisted

*Navigation-in (populate controls):*
- On navigate-in, Studio reads `IShowService.GetVibeProfiles()` to get the current Vibe defaults
- If `AuroraSessionService.CurrentProfileOverrides` has a non-null value for an engine, that engine's control is populated from the override; otherwise from the Vibe default
- This means controls always show the currently effective values, whether they came from the Vibe or an active override

*Override visibility:*
- Studio indicates which engines are overridden using `CurrentProfileOverrides` per-engine null check
- An engine is overridden when its field in `ProfileOverrides` is non-null
- Studio may compare override values against Vibe defaults (from `GetVibeProfiles()`) field-by-field to indicate which specific parameters have changed. **Not plain record comparison (M11):** a record compares its lists and dictionaries by reference, so a profile rebuilt by a control never equals the catalog one it matches. Comparison goes through `ProfileValues.SameSettings` / `ProfileValues.Equal` (`Aurora.Show`), which walk a profile's properties by value — floats within 0.001, a null collection equal to an empty one, lists in order, dictionaries by key; `SameSettings` ignores only the top-level `Name`, `DisplayName` and `Description`

*Motion movement modes (M11):* the Spider Movement editor shows and saves all three modes — Fixed (two tilt sliders, in degrees), Sweep and Beat-stepped — and keeps every mode's parameters when the mode is switched. It edits the `Spiders` scope only; the `Curtain` scope (Spider C's commissioned fixed position) is carried through every edit untouched.

*Profile pickers (M11):*
- Each engine tab's picker names the catalog profile whose **settings** equal what the controls show, else `— custom —`. It is recomputed after every edit as well as on load, so a setting moved back onto a catalog value names that profile again, and an edited profile never keeps the name it started as. Where several catalog profiles configure the same thing, the one the Vibe itself loaded (same name) wins
- A control writes back only what it edits. A tab that shows one scope of a scoped field (Motion: Spider movement for `Spiders`, lens animation for the chosen scope) keeps every other scope from the profile it loaded; settings a tab does not expose (music quantization and minimum reliability on Transition, Stage's per-fixture lens roles and coordination) are carried through untouched

*Motion → Lenses, Pixel Bar (M3, 2026-10-26):* the Lenses capability has a **Spiders | Pixel Bar** target selector (shown only when the rig has a Pixel Bar). Spiders is the existing editor, unchanged. Pixel Bar edits `MotionProfile.PixelBar` in three flat groups — **Base** (Off / Solid / Gradient, Stage's-or-role anchors, HSV / RGB, spread, drift and its direction, level), **Animation** (Animate on/off, a preset picker over the 11 `PixelBarPresets` that reads **Custom** whenever the shape no longer matches one, Heads, Width, Decay, Strength, Occupancy, Order, Direction, Motion, Colour, Mirror, Opposed) and **Timing** (Beat / Bar / Timer and the step value). Controls appear only when they mean something (`PixelBarRules`). A preset loads the cursor's shape only and never changes colour, strength, motion or timing. Switching the target changes what is shown and nothing else — it builds no profile, raises no change and leaves both targets' settings alone; the two sit side by side in one Motion profile. Choreography is Spider-only until the generative layer (M5).

*Motion → Choreography, Spatial Path (M1.5, 2026-11-01):* the Choreography capability has a **Spiders | Spatial Path** target selector. Spiders is the existing Spider Choreography editor, unchanged. Spatial Path edits `MotionProfile.PathChoreography`: an **Enabled** box, an ownership line (the wave owns WL, WR and the bar's zones while on; Stage still decides what is lit), a **live strip** of the ten nodes, a **Preset** picker over `PathPresets.Waves` that reads **Custom** whenever the wave no longer matches one (a preset replaces the wave's behaviour and keeps the chosen route; nothing else in the Motion profile is read or written), a **Path** picker (Curtain / Curtain (bar flipped)) with the route spelled out `WL → PB1 … PB8 → WR`, then three flat groups — **Wave** (Direction, Wrap, Width, Tail, Motion Smooth/Stepped, Between Floor/Dark), **Timing** (Beats / Bars / Seconds and the matching step value, per node) and **Colour** (One colour, or Gradient with From / To / Through / Blend and **Travel**: stays put, with the wave, or against it). Wrap is disabled and shown off for Ping-Pong (the engine drops it too); the stored value is kept for when the direction changes back. Controls appear only when they mean something. Switching the target changes what is shown and nothing else; both targets' settings sit side by side in one profile, and unticking Enabled keeps the editor's values. Loading a profile that has no path starts the editor from the default Forward wave. **Ownership is shown where it bites:** while the path names the bar, the Pixel Bar panel's Animation group is dimmed and non-interactive with a one-line explanation; while it names washes that the Washes choreography also lists, that card says so. Neither editor's settings are cleared. **The strip draws the engine's own output** (`PathDiagnostics`, from `ShowStatus.Path`, refreshed on Studio's preview tick) — head with its direction of travel, per-node brightness and colour, absent nodes crossed out; it runs no clock of its own, and the Stage preview remains the authoritative picture.

*Status (2026-11-04):* the Spatial Path editor and the 12-position Sunset grid were exercised in the running app (Live, Vibes, Studio); the strip is proven equal to the engine's output by test, with an unexplained one-frame mismatch against the Stage preview seen twice and not reproduced (see the baseline record). The editor was checked at the default window size only.

*Spatial Path, M2 (2026-11-02):* the editor gained a **Path** picker (Curtain, Extended curtain, Left cascade, Right cascade, Wall dialogue, Custom) with a **Bar flipped** checkbox (disabled for a route with no bar or a custom route), the route spelled out beside it, and a **Gesture** row — **Wave | Converge | Diverge | Call & Response** — with only the controls that gesture uses: Wave keeps Direction and Wrap (Wrap off and disabled for Ping-Pong); Converge / Diverge offer a single **Back and forth** box; Call & Response offers **Calls from** (Start / End), **Answer** (Sequential / Alternating), **Silence between**, **Answer level** and the **Call** and **Reply** roles, and replaces the Colour group, since its two voices take a role each. Width and Tail read in nodes, rings or steps for the gesture on screen and never offer more than the route has. Timing gained **On the bar line** (Beat timing only). The Preset picker now lists seven gestures (the three Curtain Waves, Converge, Diverge, and the two Call & Response orders), applies behaviour only and keeps the chosen route. The strip draws a lead marker per node the gesture reports (two mirrored arrows for converge / diverge). In the **Spiders** editor the Clock section has **Start an execution**: Immediately, On the next phrase, When the path wraps, When the path turns round, When the path starts a cycle; anything other than Immediately keeps the Spiders dark and still between executions until that event.

*Effects → UV (M4, 2026-10-26):* the UV tab's Fixtures card lays the seven UV-capable fixtures out like the rig on Stage — L1 L2 at the left, R1 R2 at the right, the **Pixel Bar** centred between them on the Spiders' row, WL and WR at the bottom corners — each an independent checkbox of the same style. Below the grid, one global **UV Only** checkbox: off, UV is added to each selected fixture's colours (washes and bar alike); on, the colours of every selected fixture are suppressed, leaving only UV. Changing UV Only never changes the selection and ticking a fixture never changes UV Only; both survive editing intensity or other fixtures, and loading a catalog profile sets both. Catalog: Backdrop / T-Bar / Washes Glow (additive), **Pixel Bar UV** (the bar, UV Only) and **Full Room UV** (all seven, UV Only, Spot and Spiders dark). The picker, Tuned and Reset behave as before (UV is not a profile override — Reset Vibe returns the draft to No Effects and turns the preview off). No new tab or level. **Stage:** the Pixel Bar card carries the same violet `UV nn%` readout as the wash cards, beside its name, read from the rendered frame (`lo–hi%` if the eight zones differ), hidden when UV is off or Blackout is on. It is a representation, not proof of physical UV output.
- The director decides whether a tuned Color or Stage profile is a new look with the same value comparison, so an edit that changes nothing (the Studio rebuilds Stage's fixture map on every edit) blends nothing, and clearing an override that equals the Vibe's own leaves the look alone

*Restore Defaults:*
- **Restore one engine:** Studio calls `SetProfileOverrides(current with { Color = null })` — sets that engine's field to null while keeping others unchanged (clearing all overrides if none remain). ShowDirector reverts that engine to Vibe-resolved on the next tick; with separate Color/Stage cadences only the restored layer blends. Surfaced in the footer as **Reset &lt;Engine&gt;** (M11).
- **Restore all engines:** Studio calls `AuroraSessionService.ClearProfileOverrides()` — the five engine overrides only; an experimental Character selection stays (see "Conductor strip").
- Per-engine restore does not require a new API — it is an update to the existing `ProfileOverrides` record.

*Promote workflow:*
- `TUNED` in the footer emits the active tab's profile as a compilable record literal on the clipboard, in the house style of `Catalog/Profiles/{Engine}Profiles.cs`, with `Name`/`DisplayName` as `"TODO"`. The operator pastes it into the catalog and recompiles. That is the whole promote path — there is no save step and no second store.
- The `Description` string is **generated from the field values**, never typed. Hand-typed descriptions drift from the values they describe; Sunset's mid-saturation analogous profile claimed "Brightness 0.20" while setting `0.10f`.
- The diff, if it is ever wanted: `IShowService.GetVibeProfiles()` (base) vs `AuroraSessionService.CurrentProfileOverrides` (changes). The override record already contains exactly what changed.

### Conductor strip — built 2026-11-02 (S4b)

A compact strip between the engine panel and the session footer (`ConductorStrip`). It shows and controls the **Conductor** (Specs/Show/01-Architecture.md, "Conductor") and is purely a window onto the Show: every word comes from `ShowStatus.Conductor` through `ConductorPanelModel`, polled by the preview timer Studio already runs plus `OverridesChanged`. It keeps no time of its own and holds no copy of the lifecycle.

*Layout (top to bottom).* `CONDUCTOR` · Character picker · mode badge; then the current composition (with "· Home") and one line of detail, with **Hold / Next ▶ / Auto**; then a thin presence bar. Recent compositions, the last selection reason and the planned profiles are in the composition's tooltip. Checked at the normal window size and at 95%: no clipping, no extra scrolling.

*Modes.* **NO CHARACTER** (the Vibe has none; nothing to control) · **AUTO** (developing; "Developing · 0:23 left", "Fading out → wave", "Resting · 0:03", "Fading in", "Waiting for the music") · **HELD** ("Held — dwell frozen") · **SUSPENDED** ("Paused by Color + Motion — the Conductor yields while any of these is tuned") · **FAULT** and **INVALID** (the reason, in the detail line).

*Controls — the Show's own semantics, unchanged.*
- **Hold** toggles `IShowService.HoldComposition`; a transition in flight finishes first, then the dwell freezes. Disabled while suspended.
- **Next ▶** is `NextComposition`: enabled only while developing, **works while held and leaves Hold on**, disabled (with a tooltip) during Exit/Rest/Enter and while suspended. It is not the footer's "Next ▶", which advances the *look*.
- **Auto** releases a Hold. While suspended it reads **Resume** and, on explicit click, clears the Color, Stage, Motion and Transition overrides (keeping Effects and the Character) and reloads the editors; the Conductor restarts from Home at presence 0. Nothing is ever cleared implicitly.

*Experimental Character picker.* "Vibe default (no Character)" plus the Characters in `ExperimentalCharacters` (via `IShowService.GetExperimentalCharacters()`). Choosing one sets `ProfileOverrides.Character`: it does not change the Phase or Vibe, occupies no Vibe slot, and appears on neither Live nor Vibes. It is **a selection, not a tuning**: it does not light TUNED, does not suspend the Conductor, and survives Vibe and Phase changes and **Reset** (`ClearProfileOverrides`) — only picking "Vibe default" removes it. `HasAny` still means "an engine profile is overridden"; the TUNED indicators in the footer and the Crown test `AuroraSessionService.HasTuning`, not "overrides exist".

*Viewing Studio creates no override.* The editors' `_loading` guards stop `LoadProfile` echoing back as an edit, so activating Studio and changing tabs leaves the Conductor in AUTO (confirmed in the running app on all five tabs).

*Settling (S5a).* A Character that changes Stage or Color brings a composition in by steps, and the strip says which: "Fading out → opposing" · "Settling → opposing · waiting for the next Stage look" · "… Stage look ready, waiting for its blend" · "… Stage look blending in" · "Resting" · "Fading in" · "Developing". Next is off throughout. While such a Character is active a muted caveat sits under the detail line — "Runs its own Stage — the Stage editor shows the Vibe's." — because Studio's editors show the Vibe's profiles, not the Character's; it disappears when the Conductor is suspended (the Vibe's own profiles are then what runs). The tooltip lists the engines the Character applies versus plans.
*Settling, with the estimate (S5b).* When the Conductor is waiting for a layer's own blend and knows roughly when it comes, the strip says so — "Settling → breath · waiting for the next Stage look (~1:25)" — and, when it has asked for one controlled look change instead, "… Stage look ready, waiting for its blend · Stage look change requested". A Character that owns both Stage and Color carries the caveat "Runs its own Stage and Color — the Stage and Color editors show the Vibe's." The tooltip adds the profiles on stage now against the plan, and what is awaited.
*Known limits.* Studio's engine editors show the profiles the operator would get (Vibe, plus their own overrides) — not the composition the Conductor is currently running — so the Motion tab can read "All Off" while a gesture is playing. Editing any of the four creative engines suspends the Conductor by design. There is no Character editor: the workflow is tune a profile → TUNED → name it in the catalogue → reference it from a Character in `ExperimentalCharacters` → pick it here; `ProfileSource.Emit(Character)` writes the Character's declaration.

**Detail:** deferred pending implementation

---

## RigPage

**Purpose:** Hardware testing and manual fixture inspection at the semantic intent level. The show continues running while the operator is on this page.

Manual is **not** armed on entry. It is session-wide state that `AuroraCrown` advertises on every page, so entering a page must not change it — the page calls `SyncFromSession()` and reflects whatever the session is already in. An earlier version of this spec said Rig "defaults to Manual mode on entry"; that was never implemented, and implicitly arming a session-wide bypass on navigation is the reason.

Manual does not win against the Crown's Blackout toggle. A fixture under Manual override on this page still goes dark while Blackout is engaged — Blackout is enforced after the Manual merge, not before it. See `Specs/UI/02-Shell.md`, "Blackout toggle."

The Rig page operates at the same abstraction level as the show — `FixtureIntent` fields, not raw DMX bytes. Per-channel DMX diagnostics (individual Lime, Amber, UV, raw byte values) are deferred to a future Settings/Diagnostics surface if ever needed. The Rig page is not a DMX console.

**The test is which type the control writes, not whether the number looks like a byte.** Two editors show 0–255 and neither breaks the rule above. Atmosphere's pump and fan sliders are byte-valued because a fazer's density has no semantic unit worth inventing (operator ruling, 2026-09-27). The Laser editor's Geometry sliders are byte-valued because `LaserIntent` is byte-native by the fixture's own design — `Specs/Rig/07-Laser.md` makes `Pattern.Group`, `Pattern.Select`, `Transform.Rotation` and `Transform.Zoom` fixture-native values rather than abstract units, since the content bank is an unordered catalog that no abstraction can describe. A slider on one of those is a slider on a `FixtureIntent` field. A DMX console would be a control that addresses a *channel* — "universe slot 7 on fixture 3" — and nothing on this page does that. If a future control wants a byte for a field Aurora models semantically, that is the violation, and it does not get this paragraph as cover.

**Data sources:**
- `AuroraSessionService.LatestFrame` → Stage control (live display)
- `IRigService.RigDefinition` → fixture list for roster and editor
- Manual beam intent pushed via `AuroraSessionService.SetManualOverrides()`; manual laser intent via `SetLaserPlayback()`, which writes a separate override slot — the tick merges both

**Layout:**
- Stage control (left, read-only — no fixture selection)
- Right panel: static header + FixtureRoster + FixtureEditor + SessionControl
- Four nav sections: `Beams`, `Spiders`, `Laser`, `Haze`. Each switches which families the roster offers, and each family set is mutually exclusive — which is what makes "beams, spiders, laser and haze are never co-selected" structural rather than a rule checked per click. `Spiders` split out of `Beams` on 2026-10-12, once a third Spider (Spider C) made the family big enough to earn its own section — it still shows `BeamEditor`/`ChannelsEditor` exactly as `Beams` does, since `FixtureEditor` switches on the selection's `ProfileId`, not on which nav section is active. Selecting a chip shows the matching editor inside `FixtureEditor`: `BeamEditor`, `LaserEditor` or `AtmosphereEditor`. See "Haze is a chip" below

**Header:**
- No selection: "Fixture Control" / "Select one or more fixtures to inspect, test, or adjust"
- Single fixture: fixture name / "Family · Role · U{universe} {start}–{end}"
- `Haze` needs no special case — it is a single fixture like any other: "Haze" / "Atmosphere fixture · Room fazer · U1 …"
- Multi-select: "N Fixtures Selected" / fixture IDs · "shared controls only"
- Whole section selected: "All Beams Selected" / "All Spiders Selected" / "All Lasers Selected" — never "All Fixtures Selected" or "Full rig". The test is `selection.Count == Roster.OfferedFixtureCount`, scoped to what the active section is offering, because a sectioned roster can never produce a rig-wide selection: the rig is 13 fixtures and the largest reachable selection is the 7 chips in `Beams`. An earlier version of this bullet compared against a rig-wide total with Atmosphere excluded; that branch was simply dead, and excluding Atmosphere did not rescue it — `Laser` is a section of its own too

**Interaction:**
- Fixture selection entirely via FixtureRoster chips — **Context Selection** (stage cards are not clickable)
- Stage card name labels reflect selection state: violet (primary), cyan (selected), muted (unselected). Every fixture in the rig is repainted on each selection change, including the ones the active section is not offering — those stay muted
- `SessionControl` at bottom in `Fixture` mode — Manual (**Toggle Control**), Pause and Reset (**Action Controls**). No time-speed selector: speeding the show up tells the operator nothing about a fixture's response
- Manual mode: FixtureEditor becomes editable — parameter fields are **Continuous Controls**; intent pushed each change. Arming also applies what is already on screen, which for `LaserEditor` is the only thing that does — see `Specs/08-UI.md`, "Live / Manual model"
- Live mode: controls are read-only. `BeamEditor` tracks `RigIntent` values at ~30 Hz; `LaserEditor` only disables, because reverse-mapping laser payload bytes into its selectors is a separate piece of work and commissioning happens armed. `AtmosphereEditor` is outside the distinction entirely
- Pause exists because Manual is a **per-fixture merge**, not a global bypass: the show keeps driving every fixture the operator has not selected. Pausing stills that background so the fixture under test is the only thing changing

**Selection rules:**
- Beam fixtures (Wash/Spot/Spider) and Laser cannot be mixed in the same selection — structurally, because they live in different nav sections, not by a rule checked per click
- An editor the panel is no longer showing has its selection released, not merely hidden: each one owns its own `_selection` and the footer's Manual arm reaches all of them at once, so a collapsed editor still holding fixtures would arm an override on a fixture with no visible control. See `Specs/08-UI.md`, "FixtureRoster"
- First selected = primary; Ctrl+click promotes any selected fixture to primary
- Primary fixture drives FixtureEditor display values
- `Haze` is selectable like every other fixture, but its nav section holds only Atmosphere, so it is always a sole selection. Deselecting it does **not** stop the pump. See below

### `Haze` is a chip like every other fixture — built 2026-09-30

Ruled on this page 2026-09-26; built 2026-09-30. Two of the ruling's three choices had been overtaken by later decisions and were changed. The third — the roster chip — was dropped during the build and restored the same day, so the ruling stands on it. What shipped:

**A roster chip in the `Haze` nav section — as the 2026-09-26 ruling asked.** The first build dropped the chip and made `Haze` a body-swapping mode instead, reasoning that a fixture which cannot be co-selected has only one reachable chip state and so does not need a selector. That reasoning did not survive review: the mode still wanted an on/off control beside the sliders, which is the chip's slot under another name, so the page gained a bespoke idiom and lost nothing. Operator ruling 2026-09-30: consistency wins. `Haze` is a chip, `AtmosphereEditor` is the third sibling of `BeamEditor` and `LaserEditor` inside `FixtureEditor`, and nothing on this page is special-cased for the fact that exactly one Atmosphere fixture is patched today.

**Deselecting the chip does not stop the pump.** The one place where this chip does not behave like a beam chip. Deselecting a wash releases it back to the show; haze has no show to be released back to, and a sustained target must survive losing focus — the room integrates density over minutes, so a level that evaporated when the operator clicked elsewhere would be unusable. The chip selects *what the editor is looking at*, never *what is running*.

**Two sliders and nothing else — no Off/On.** Pump at DMX 0 is already a real off (`AtmosphereProfile` pump `0f`, mapper closes the pump), so a second control for it would be one control under two names. The first build carried an Off/On segment justified as an arming gate — the reasoning being that haze is the one fixture whose accidents take minutes to undo. Withdrawn 2026-09-30 on two counts: the chip occupies exactly that slot, so "no chip needed" and "it needs an arming gate" were never independent wins; and Live's Fog / Haze pill opens the pump in one click with no arming step at all, so arm-first here would be *stricter on the commissioning page, where the operator is deliberately standing in the room, than on the one used mid-party*. Accepted cost: reaching off by dragging Pump to 0 discards the number being commissioned. Every other slider on this page makes the same trade.

**DMX-byte-native sliders, not pump % / fan %.** Superseded by the operator ruling of 2026-09-27, one day after this page's ruling and already in force on Studio's Fog / Haze panel: haze sliders read 0–255, matching the Z-350 manual's own DMX Channel Function table 1:1 (`Specs/05-Rig.md`, "The hazer is an operator instrument…"). `Aurora.UI.Infrastructure.AtmosphereDmxScale` is the one boundary where a byte becomes a fraction, shared by both surfaces so a mapper change cannot correct one page and silently skew the other. The 20% fan floor is still there — it is what bytes 0–4 invert to, rather than a slider minimum.

**Not Manual-gated — it writes the held selection directly.** This reverses the 2026-09-26 bullet that made the sliders a transient per-fixture override releasing back to Live. Two reasons, both structural:

- There is nothing for a Manual override to sit in front of. No Vibe and no Party Phase authors a haze level (`Specs/03-Show.md`, "Atmosphere"), so this page's Manual/Live distinction — *your value versus the value Aurora is deciding* — has no second term for Atmosphere. The operator's selection **is** the live value. A Manual gate would be a switch between the operator's number and the operator's number.
- A transient override contradicts what Atmosphere is. Density is a sustained target the room integrates over minutes, never an impulse (`CLAUDE.md`, "Fixture families"). An override that snaps back when Manual is un-armed, or that `SessionControl`'s Reset clears along with the wash overrides, would throw away minutes of the room's work on a control whose entire purpose is to find a level and hold it. So Reset is deliberately **not** wired to haze.

`AtmosphereEditor` therefore drives the same held `AtmosphereProfile` that Live's Fog / Haze pill and Studio's panel drive, through `IShowService.PreviewAtmosphereProfile`. Every drag reaches the room; there is no arm step in front of it, matching Live. This also keeps haze clear of the override set entirely — it needs no slot of its own alongside `_beamOverrides` and `_laserOverrides` (`Specs/08-UI.md`, "One override slot per editor"), and it was never exposed to the shared-dictionary collision those two slots replaced. `FixtureEditor.SetManualMode` deliberately does not forward to this editor, and `SessionControl`'s Reset does not clear haze.

It does not contradict `Specs/05-Rig.md`, "The hazer is an operator instrument, held by `EffectsEngine` rather than decided by any engine": the instrument is exactly what this page now reaches. Studio tunes a *named catalog entry*; this page is where the operator stands in the room with the fazer running and finds the numbers that **become** those entries — which is why it offers no preset picker, only the two channels. The fixture's DMX address is not repeated inside the editor either — selecting the chip puts it in the page header, the same as for every other single-fixture selection. `BACKLOG.md`, "Commission the hazer", step 7 is the workflow it serves.

**The chip needs no special case in the header count, because there is no rig-wide count left.** An earlier build kept a `RigPage._totalFixtures` that excluded Atmosphere, first because `Haze` was unselectable and later because it sits alone in its own nav section. Both readings missed that `Laser` is its own section too: once the roster is sectioned at all, *no* rig-wide total is reachable, so excluding one fixture from it changed a dead branch into a differently dead branch. `_totalFixtures` is gone; the header compares against `FixtureRoster.OfferedFixtureCount` and names the section. `Haze` never reaches that branch anyway — one chip means it always takes the single-fixture path.

#### A second fazer gets a chip for free, but not independent control

Asked 2026-09-30, and the answer the chip provides is only half of it. Nothing rules out a second unit (see `Specs/08-UI.md`, "There is no separate Atmosphere row"), and nothing in `FixtureRoster` or `FixtureEditor` is written for a count of one — a second fazer patched into `RigDefinition` appears beside the first automatically, and the all-Atmosphere test in `UpdateVisibleEditor` is written as `All` rather than `Any` so selecting both lands in the same editor.

What it would **not** get is a second level. `ShowDirector` writes the *same* held `effects.Atmosphere` into every Atmosphere-family fixture it walks, so two fazers would receive identical Pump and Fan by construction. Driving them apart needs per-fixture atmosphere in Aurora.Show first, exactly parallel to the per-fixture laser independence item in `BACKLOG.md`.

It is not obvious that per-fixture haze is even wanted. Density is a property of the room rather than of a position in it, and the realistic reason for a second unit is coverage or volume, not independent control. On that reading one shared level stays correct, and the chip is honest about what it does: it selects which fixture the editor is describing, and the editor describes a room-level target either way.

**Known gap: cross-surface read-back.** `ShowStatus` carries the held profile as an id only, so an uncatalogued draft (`AtmosphereDmxScale.CustomDraftId`) tuned on one surface cannot be recovered by another. `AtmosphereEditor.SyncFromShow` therefore adopts a catalog entry only while haze is actually *running* — which covers Live's picker, since it only ever sets catalog entries — and otherwise leaves the operator's in-progress draft alone rather than resetting it to Off's zeros. Closing this properly means `ShowStatus` carrying Pump/Fan alongside the id; Studio has the same gap and neither surface misreports a running pump today.

---

## AudioPage

**Purpose:** Trigger characterization tool for profile authoring. The operator uses this page while designing transition profiles that respond to musical input — to validate that candidate triggers fire consistently on real music and feel right timing-wise.

Not a general audio diagnostics dashboard. The key question it answers: "does this trigger work well enough to build a profile around?"

**Data sources:**
- `AudioUiSampler.Latest` → all display data

**Layout:**
- Large `MusicActivityControl` (left) — wide time window, reveals pattern and regularity
- Compact `MusicActivityControl` (right) — tight time window, reveals timing precision
- Raw per-detector diagnostics below (BPM confidence, DetectorA/B/C, signal quality) — secondary troubleshooting surface

**Interaction families:** Audio page is observation-only — no Selection or Action controls. All surfaces are read-only display. No Workbench interaction is defined until `MusicActivityControl` baseline is settled.

**Detail:** deferred — baseline visual design of `MusicActivityControl` must be decided first; see `Specs/08-UI.md`
