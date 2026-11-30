# Aurora — Stage Scaling & Layout Assessment

**Status:** investigation only. No production code, XAML, tests or other specs were changed. Nothing here has been implemented, and **nothing was observed in a running app** — every behavioural statement is derived from reading the source and from arithmetic on its constants. Where that matters it is marked *(inferred)*.

**Labels.** **[Verified]** = read directly in source (file and line cited). **[Calculated]** = arithmetic from verified constants. **[Estimate]** = a number I could not measure statically. **[Recommendation]** = my judgement.

**Assumptions used in every table:** 100% display scaling (the operator's 2560×1440 setup), a ~48 px taskbar, the 64 px Crown above every page, and page width = window client width. Sizes are in DIPs. At other scale factors see §6.

---

## 1. Executive summary

1. **The Stage is not "scaled badly"; it is not scaled at all.** [Verified] It is a fixed-pixel diorama (cards 200–300 px wide, fixed 60/120/24 px gaps) placed in a Grid whose only elastic parts are three star-width columns and a star-height bottom row. There is no `Viewbox`, `ScaleTransform`, `SizeChanged` handler or logical coordinate system anywhere in `Aurora.UI` (searched). The sole thing that adapts to window size is the backdrop photo (`UniformToFill`).
2. **The Stage needs about 1106 DIP of height and 1484–1684 DIP of width to render without overlap or loss** [Calculated, §3]. The 75/25 split hands it 75% of the page, so it needs a **page ≥ ~2245 × 1170** (centre-column limited) or ≥ ~1980 wide (T-bar limited). The operator's maximised 2560×1328 page satisfies this; the default windowed launch (85% of the work area ≈ 2176×1119) satisfies it only by ~13 px vertically and fails the Spider C slot by ~10 px; **every smaller window clips**.
3. **The window floor is not honest.** [Verified] `AuroraWindow.ApplyDefaultSize` sets a 1280×800 minimum "below which cards collide". At that floor the Stage is 960×736 against a required ~1484×1106: it has already lost roughly a third of its height and the T-bars are ~40% too narrow. The floor is also expressed in *physical* pixels while the layout is in DIPs.
4. **Fixture interaction is not coordinate-based, so scaling carries no hit-testing cost.** [Verified] Cards are display-only; selection lives entirely in `FixtureRoster` chips in the control panel. The Stage has no pointer handlers.
5. **Recommendation [Recommendation]: Option B — one uniform scale of the whole fixture layer (a `Viewbox` over a fixed design size), keep 75/25.** It is the smallest change that gives "stable positions and proportions" and "reasonable window resizing". It lowers the usable window from ~2245 px wide to ~1760 px (a maximised 1080p display), and 75/25 gives the smallest joint minimum window of the three ratios. This **reverses the September 2026 decision** to keep the Stage fixed-pixel; §9.1 says why the premise changed.
6. **The binding constraint on a wider control panel is the nav strip, not the sliders.** The Studio nav strip is ~460 DIP wide [Estimate] and does not wrap or scroll, so the panel is unusable below that; at 75/25 that is a 1840 px page. Making the strip scroll/wrap is a cheaper way to buy panel room than changing the ratio.

---

## 2. Current layout architecture [Verified]

### 2.1 Page structure

| Page | Columns | Source |
|---|---|---|
| Live | `3* | 1* (MinWidth 260)` | `Pages/LivePage.xaml:11-14` |
| Vibes | `3* | Auto (empty) | 1* (MinWidth 280)` | `Pages/VibesPage.xaml:11-15` |
| Studio | `3* | Auto (empty) | 1*` | `Pages/StudioPage.xaml:10-14` |
| Rig | `3* | Auto (empty) | 1*` | `Pages/RigPage.xaml:12-16` |
| Audio | no Stage; `3* | 1* (MinWidth 200)` per half | `Pages/AudioPage.xaml:19-22` |

So the ratio is 3:1 = **75/25** on all four Stage pages. Two things are not consistent with "one ratio, no splitter":
- The `Auto` middle column on Studio/Rig/Vibes has no content — a vestigial splitter slot (zero width). Harmless; worth deleting when the layout is touched.
- `MinWidth` on the panel column differs per page (Live 260, Vibes 280, Studio/Rig none). It only takes effect when the panel's 25% falls below it — i.e. page width < 1040 / 1120 — which the 1280 window floor already excludes, so today it is dead code, but it is a latent page-specific ratio.

The window: `AuroraWindow.xaml` is a 64 px Crown row plus a `*` content row; page content fills it. Default size = 85% of the display work area, minimum 1280×800 (`AuroraWindow.xaml.cs:85-108`). Those are `AppWindow` values in **physical pixels**; layout is in DIPs.

### 2.2 The Stage control

`Controls/Rig/Stage.xaml` is a `Grid` of: backdrop `Image` (`Rig1.png`, 1536×1024, `Stretch="UniformToFill"`, opacity 0.32) → sparkle `Canvas` → a dim `Rectangle` → `StageFixtureGrid`.

`StageFixtureGrid` (`Stage.xaml:31-48`):
- `Padding="32,24"`, `ColumnSpacing="60"`
- Columns `2* | 1* | 2*`
- Rows `36 | Auto | Auto | Auto | *`

`Stage.xaml.cs` `BuildStage` (lines ~108-136) fills it in code from `RigDefinition` placement zones:

| Slot | Content | Placement |
|---|---|---|
| Left/Right T-bar (col 0 / 2, rows 1-3 spanned) | projection card (Spot / front laser), wash pair, Spider | inner 3-row Auto grid, each card centred; wash pair `StackPanel` spacing 120; 24 px row margins |
| Centre column | mirror ball (180 px, row 1), Spider C (row 3, bottom-aligned, body rotated 90°) | |
| Backdrop row (row 4, `*`) | WL (left, margin 60), Haze (centred in col 0, offset by `2 × 160`), laser B (centred col 1), WR (right, margin 60) | |

Card sizes are hard-coded in each card's XAML: Wash/Spot/Laser/Haze `200×200`, Spider `300×350` (`WashCard.xaml:8`, `SpiderCard.xaml:8`, etc.); inner lenses 40×40, Spider body 202×269, arms 70×299, mirror ball 180 with 144/118 overlays. `WashPairSpacing=120`, `CardWidth=200` are constants in `Stage.xaml.cs`.

### 2.3 Answers to the ten questions

1. **Viewport dimensions** — not calculated by Stage. It takes whatever the page Grid gives it (75% of width, full page height). There is no `SizeChanged`, `ActualWidth` use or measure override; the only `ActualWidth` read is `SparkleLayout.GetOrCreate((float)ActualWidth)` once, at first load (`Stage.xaml.cs:74`).
2. **Coordinate system** — absolute DIPs for card geometry; star-proportional only for column widths and the bottom row. No logical coordinate system.
3. **Fixture image sizes** — fixed in each card's XAML (see above).
4. **Do positions and sizes scale together?** No. Sizes are fixed; positions of the T-bar blocks and the gap between them *stretch* with width (star columns), while the contents of each block do not.
5. **Aspect ratio** — preserved only for the backdrop photo (cropped, `UniformToFill`) and for each card's own bitmap (`Stretch="Uniform"`). The composition as a whole has no aspect ratio.
6. **On resize** — columns/gaps re-flow; cards keep their size; the backdrop crops differently. Sparkle drift width does not change (see §3).
7. **Clip / overflow / reposition** — fixtures never reposition or resize. When space runs out they overflow their grid slot; horizontally the overflow runs into the control panel's column, which paints over it (the panel has an opaque background and is later in the tree); vertically it runs off the window. `AuroraWindow.xaml.cs:73-84` says "they clip rather than reflow". *(Inferred — I did not run it.)*
8. **Mouse / selection / hit testing** — none on the Stage. No pointer or tap handlers exist in `Stage.xaml(.cs)` or any card; every fixture-related `IsHitTestVisible` in the card XAML is `False` on decoration. `FixtureCardBase` states "all selection state lives in `FixtureRoster`". `SetFixtureNameColor` only recolours a label from roster state.
9. **Unused/incorrect scaling mechanisms** — (a) `SparkleLayout.GetOrCreate(stageWidth)` caches a static singleton and ignores its argument after the first call (`SparkleLayout.cs:17-23`), so the sparkle drift half-width is fixed by whichever page's Stage loads first and never follows a resize; (b) sparkle vertical spread is a constant 0–1200 px (`SparkleLayout.cs:36`); (c) the empty `Auto` columns and per-page `MinWidth`s above. Nothing else.
10. **Adding/replacing fixtures** — `BuildStage` is zone-slot code, not data-driven layout: a new fixture of an existing kind in an existing zone changes nothing; a new *slot* (another row of a T-bar, a fourth column) means editing `BuildStage` and re-checking the totals in §3. See §8.

---

## 3. Root causes of the scaling and clipping problems

### 3.1 Required Stage size [Calculated from the constants above]

**Height.** Top padding 24 + spacer 36 + T-bar block + backdrop row + bottom padding 24, where the T-bar block is the inner stack of (projection 200 + 24 margin) + (wash row 200 + 24 margin) + Spider 350 = **798**, and the backdrop row needs card 200 + 24 top margin = **224**.
**Required height = 24 + 36 + 798 + 224 + 24 = 1106 DIP.**

**Width.** Padding 32+32, two column gaps of 60 → **184 DIP of fixed overhead**; the `2*/1*/2*` split then gives the T-bar columns `0.4 × (W − 184)` each and the centre `0.2 × (W − 184)`.
- T-bar column must hold the wash pair: 200 + 120 + 200 = **520** → `W ≥ 184 + 520/0.4 = 1484`.
- Centre column must hold Spider C's 300 px slot → `W ≥ 184 + 300/0.2 = 1684`. Its *visible* graphic, rotated 90°, is about 350 wide, so the real figure is higher; layout reserves 300. [Estimate for the visual]

**Required Stage ≈ 1484–1684 × 1106 DIP** (the earlier note recorded "~1440×1150" as the design size; this agrees).

### 3.2 Why it clips

1. **Everything that matters is fixed, everything elastic is only gaps.** Shrinking the window shrinks only the 60 px gaps and the star-sized slack; below ~1484 DIP of Stage width the star columns drop under their contents and the fixtures overflow their slots.
2. **Height has no elasticity at all.** The Auto rows total 798; the `*` backdrop row gets whatever remains and collapses to zero below 1106 — the back row (WL, WR, laser B, Haze) is the first thing lost.
3. **The ratio multiplies the problem.** The Stage gets only 75% of the width but 100% of the height, so on most windows it is the *width* that runs out first (the Stage region is typically 1.3–1.5 : 1 against a content aspect of ~1.5 : 1, and the 25% panel is taken from width only).
4. **The enforced floor is below the render floor** (§1.3): `PreferredMinimumWidth/Height = 1280/800` in physical pixels versus a render requirement of ~2245×1170 at 75/25.
5. **Secondary:** static sparkle layout (§2.3.9) — cosmetic only.

Nothing here says fixed coordinates are wrong in themselves. For one rig on one known display they are fine, and the earlier decision was reasonable for that case. They are wrong *for the stated goals now* — support for reasonable window resizing and stable proportions — because with fixed sizes the only available behaviours are "fits" and "clips".

### 3.3 Fit table (75/25) [Calculated]

Stage width = 0.75 × page width; page height = window − 64.

| Window (client) | Page | Stage | Width needed (T-bar / centre) | Height needed | Result |
|---|---|---|---|---|---|
| 2560×1392 (maximised, 1440p) | 2560×1328 | 1920×1328 | 1484 / 1684 ✓ | 1106 ✓ (+222) | Fits, with slack |
| 2176×1183 (default 85%) | 2176×1119 | 1632×1119 | ✓ / ✗ (−52 vs 1684) | ✓ (+13) | Fits except Spider C slot tight |
| 1920×1032 (maximised, 1080p) | 1920×968 | 1440×968 | ✗ (−44) / ✗ | ✗ (−138) | Clips rear row and T-bar width |
| 1600×852 | 1600×788 | 1200×788 | ✗ / ✗ | ✗ (−318) | Heavy clipping |
| 1280×800 (floor) | 1280×736 | 960×736 | ✗ (−524) / ✗ | ✗ (−370) | Unusable Stage |

*The smaller window from your UX review is not recorded in the repository. Read its size off this table, or give it to me and I will add the row.*

---

## 4. Comparison of scaling approaches

### A. Current implementation (fixed pixels, star gaps)
- **Fidelity:** exact at ≥ ~2245 px page width and ≥ 1170 height, because it is what the cards were drawn for. Degrades abruptly (clipping), not gracefully.
- **Complexity:** none (zero change). Cost is the large minimum window.
- **Interaction:** unaffected (none).
- **Performance:** unchanged.
- **Extensibility:** adding a slot means editing `BuildStage`; fit must be re-checked by hand.
- **Supported windows:** effectively "maximised on a ≥1440p display". The advertised 1280×800 is not supported.
- **Control panel:** unaffected.

### B. Uniform Stage scaling (design-size canvas + `Viewbox`)
- **Fidelity:** composition and proportions identical at every size; only the scale changes. Text scales with it — fixture name labels are 11 px, so below ~0.75 they approach 8 px and below ~0.6 become unreadable (§5). Bitmaps are 512–1024 px sources shown at 176 px, so scaling up to ~1.3 is clean.
- **Look change:** the 2*/1*/2* "gap stretches with width" behaviour is replaced by a fixed gap at the design size. The earlier decision cited this as the reason not to do it; I read it as the *goal* now ("stable fixture positions and proportions").
- **Complexity:** small. Fix the fixture grid at design size (`Width`/`Height`), wrap it (and the sparkle canvas, so sparkle coordinates share the design space) in a `Viewbox Stretch="Uniform"`, leave the backdrop image outside it filling the region. Replace the sparkle singleton's width argument with the design width (removing the stale-width quirk). No card XAML changes. **Estimate:** a few hours including a visual pass at the §5 window sizes; the risks are text crispness under scale (verify), and re-deriving the design size.
- **Interaction:** none exists (§7), so none to repair.
- **Performance:** a composition-level scale transform; the 30 Hz card updates are brush/opacity changes and do not relayout. No expected cost (verify on the rig PC).
- **Extensibility:** the design size becomes the single number to keep honest when the rig changes (§8).
- **Supported windows:** down to a readable-scale floor (§5/§6).
- **Control panel:** unaffected by the mechanism; its width is set by the ratio alone.

### C. Responsive layout (reposition/resize fixtures)
- **Fidelity:** risks breaking the physical spatial relationships the Stage exists to show (T-bar symmetry, Spider C between and level with Spiders L/R, wash pairs); each reflow rule is a decision about the rig's geometry.
- **Complexity:** high. The earlier note's estimate — all five card XAMLs plus `LensVisual` rewritten, Spider card alone with eight hard-coded 40×40 lenses, two 202×269 images and two 70×299 arms — still holds [Verified: those sizes are in `SpiderCard.xaml`]; "days".
- **Interaction / performance:** no direct impact; more layout passes.
- **Extensibility:** worst of the three — every new fixture needs a reflow rule.
- **Supported windows:** the widest in theory, but fixtures shrinking independently of text makes small sizes less readable, not more.
- **Control panel:** none.
- **Verdict:** not recommended; it solves a problem (non-uniform windows) the stated goals do not ask for.

### Summary

| | A Current | B Uniform | C Responsive |
|---|---|---|---|
| Visual fidelity | exact or clipped | exact at every size | variable |
| Implementation | none | small | large |
| Interaction accuracy | n/a | n/a | n/a |
| Performance | baseline | ≈ baseline | slightly worse |
| Rig extensibility | edit + hand-check | edit + one design size | edit + reflow rule |
| Smallest clean window (75/25) | ~2245×1170 | ~1760×960 | n/a |
| Panel effect | none | none | none |

---

## 5. Stage-to-Control Panel ratio assessment

### 5.1 Panel width the controls actually need

- **Nav strip:** the Studio tab strip (`AuroraPanel` template, `Themes/AuroraTheme.xaml:765-780`) is a left-aligned horizontal `ItemsRepeater` with 24 px side margins, buttons content-sized with 14 px label margins, 13.5 px SemiBold. For "Color, Stage, Motion, Transition, Effects" I estimate ≈ 70+70+78+111+86 = 415 plus 48 = **~460 DIP** [Estimate; measure it]. It neither wraps nor scrolls, so a panel narrower than that cuts off the right-hand tabs. **This is the real floor for the panel.**
- **Content:** engine cards use 14 px outer padding, 12 px card padding and two-column slider rows with 8 px spacing. Two columns remain workable down to ~360 DIP, comfortable at ≥ 480 [Estimate]. The panel scrolls vertically, so extra *height* is never the issue; extra *width* mostly reduces slider cramping.

### 5.2 Panel widths [Calculated]

| Page width | 75/25 | 70/30 | 65/35 |
|---|---|---|---|
| 2560 | 640 | 768 | 896 |
| 2176 | 544 | 653 | 762 |
| 1920 | 480 | 576 | 672 |
| 1600 | 400 ✗ | 480 | 560 |
| 1280 | 320 ✗ | 384 ✗ | 448 ✗ |

(✗ = below the ~460 nav-strip floor.)

### 5.3 Stage scale if Option B is adopted [Calculated]

Design size **1760 × 1130** (T-bar and centre columns clear with a little air; height = 1106 + margin). Scale = min(stage width / 1760, stage height / 1130). Readable limit taken as **0.75** (11 px labels → 8.3 px) [Estimate].

| Page (w × h) | 75/25 | 70/30 | 65/35 |
|---|---|---|---|
| 2560×1328 | 1.09 | 1.02 | 0.95 |
| 2176×1119 | 0.93 | 0.87 | 0.80 |
| 1920×968 | 0.82 | 0.76 | 0.71 ✗ |
| 1600×788 | 0.68 ✗ | 0.64 ✗ | 0.59 ✗ |
| 1280×736 | 0.55 ✗ | 0.51 ✗ | 0.47 ✗ |

At every size the binding dimension is **width**, so Stage scale is proportional to the Stage's share of the page: moving 75→70→65 costs 7% then another 7% of fixture size at the same window.

Empty space: the Stage region is typically *taller* than the 1760:1130 design (1.56:1), so letterbox bands appear top and bottom — about 75 px at 2560×1328, 45 px at 1920×968 — over the backdrop photo. That is modest and consistent with the "Stage is a diorama" look; it is not "excessive".

### 5.4 Joint minimum window (Stage ≥ 0.75 *and* panel ≥ 460) [Calculated]

| Ratio | Width needed for Stage scale 0.75 | Width needed for panel 460 | **Minimum page width** |
|---|---|---|---|
| 75/25 | 1760 | 1840 | **1840** |
| 70/30 | 1886 | 1534 | **1886** |
| 65/35 | 2031 | 1314 | **2031** |

**75/25 gives the smallest supported window**, 70/30 is almost identical, 65/35 is clearly worse. Below ~1840 at 75/25 it is the *panel*, not the Stage, that gives out — and that is fixable more cheaply than by changing the ratio (make the nav strip scroll or shrink its margins/spacing).

### 5.5 Does a wider panel materially improve Studio?

On a maximised 1440p display the panel is already 640 DIP at 75/25 — wider than any control in it needs. A wider panel helps only at small windows, which are exactly where the Stage is already the tight resource. [Recommendation] Studio's dominant limitation at small sizes is the unscrollable nav strip, not slider width. I do not see a material Studio gain from 70/30 or 65/35 that is not bought at a 7–14% smaller Stage.

### 5.6 Recommendation on the ratio

**Keep 75/25.** Do not introduce page-specific ratios or a splitter (consistent with your constraints). Remove the per-page `MinWidth`s and the empty `Auto` columns so the ratio is genuinely the same everywhere.

---

## 6. Minimum supported window-size recommendation [Recommendation]

With Option B at 75/25:
- **Supported minimum: 1840 × 1032 client (≈ a maximised 1080p display, 1920×1080 at 100%).** Stage scale ≥ 0.82, panel ≥ 480.
- **Not supported:** anything below that. Set the window floor to it, expressed in **DIPs** (convert with the window's `RasterizationScale`) rather than the current physical 1280×800.
- At 125–150% display scaling the same DIP floor is 2300–2760 physical px; a 1440p display at 150% is only 1707 DIP wide and would fall under the floor — **ask whether any such display is in use** (§10).
- Default launch (85% of work area) is fine on 1440p (2176×1119 → scale 0.93) and gets close to the floor on 1080p (1632×~860 would be *below* it — default should be max(85%, floor) or maximise).

If Option B is **not** adopted, the honest floor is ≈ 2245 × 1170 (§3.1), which excludes everything but a maximised 1440p display.

---

## 7. Interaction and hit-testing implications [Verified]

- The Stage has **no pointer or hit-test logic**. Fixture selection is via `FixtureRoster` chips; the Stage only recolours name labels from roster state (`SetFixtureNameColor`) and displays frames at ~30 Hz. The `RigPage`/`StudioPage` "stage not clickable" decision is already encoded.
- Consequently uniform scaling cannot desynchronise a click target from a drawn fixture — there are none. If the Stage ever becomes clickable, a `Viewbox` keeps hit testing correct automatically (XAML hit-tests through the render transform), which is another point in B's favour over any approach with hand-computed coordinates.
- Other coordinates in play: sparkle canvas positions (fixed width/offset, see §2.3.9) and glimmer (fixed 62 px radius) — decorative; they scale with the Viewbox if placed inside it.
- `AuroraCrown` uses `TransformToVisual` for drag regions in the title bar only; unrelated to the Stage.

---

## 8. Incremental rig extensibility

[Verified] Placement is by `FixtureMountZone` and `GroupIndex`/`Side` from `RigDefinition`; `BuildStage` maps zones to hard-coded slots. Effects of change:

| Change | Today (fixed) | With B |
|---|---|---|
| Replace a fixture with another of the same family | none | none |
| Add a fixture to an existing slot pattern (e.g. a third wash per T-bar) | Must widen the pair/ stack → recompute §3.1 by hand; likely clips on the dev display | Edit `BuildStage`, raise the design width constant; every window rescales |
| Add a new slot/row | Edit `BuildStage`; recompute height; clips more | Same edit; raise the design height |
| Remove a fixture | Gap remains until edited | Same |

[Recommendation] Under B, derive the design size from named constants next to the card sizes (e.g. `StageDesignWidth/Height` with the arithmetic of §3.1 in a comment) and re-check it whenever `BuildStage` changes. The project has no UI test project; a pure helper that computes required width/height from the slot constants could be unit-tested in Aurora.Show.Tests if wanted, but that is beyond the smallest change.

Leave `BuildStage`'s slot structure alone — making it data-driven is not needed for "incremental rig changes" at the current rate of change and would be speculative.

---

## 9. Recommended architecture and implementation scope [Recommendation]

### 9.1 Recommendation

**Adopt Option B; keep 75/25; no splitter; no per-page ratios.**

On the earlier "declined" decision (`Stage` kept fixed-pixel, 2026-09-16): its reasoning was that a single rig on one operator's monitor does not need scaling, plus a look change (gap no longer stretches), plus the cost of the *responsive* path. Those points still hold for Option C. What changed is the requirement: the stated goals now include reasonable window resizing and stable positions and proportions, and the investigation shows the current approach supports only windows ≥ ~2245 px wide while advertising 1280×800. The look change it feared is, under the new goals, the intended outcome. The cost it estimated for a `Viewbox` ("about an hour's work" for the wrap) is consistent with my estimate once the verification is included.

### 9.2 Smallest coherent scope

1. `Stage.xaml`: give the fixture grid a fixed design `Width`/`Height`; wrap it and the sparkle canvas in a `Viewbox Stretch="Uniform"` centred in the Stage; keep the backdrop image and dim overlay outside, filling the region. Decide the maximum scale (§10.3).
2. `SparkleLayout`: take the design width (constant) instead of the first-load `ActualWidth`; the singleton quirk disappears.
3. Pages: remove the empty `Auto` columns and the per-page `MinWidth`s; one `3* | 1*` definition (ideally shared).
4. `AuroraWindow`: set the minimum in DIPs (converted via `RasterizationScale`) to the §6 floor; default size = max(85% of work area, floor).
5. `AuroraPanel` nav strip: make it scroll horizontally (or tighten margins) so a panel below ~460 degrades gracefully rather than losing tabs. Optional but recommended — it is what actually limits the panel.
6. Verify visually (no automated coverage possible): text crispness at scale, the Spider C slot, the backdrop row, sparkle drift across a resize, and each of the §5.3 window sizes. Re-measure the nav strip.

**Explicitly out of scope:** changing the ratio, a splitter, card/`LensVisual` rewrites, data-driven rig layout, Studio redesign.

### 9.3 Risks
- Text under a scale transform may look soft at non-integer scales — check on the target display before committing.
- Under B, fixtures are only as legible as the scale; a small window is *smaller*, not rearranged.
- The design size is a hand-maintained constant (§8).

---

## 10. Open questions for the operator

1. **What window size produced the "smaller window" in the UX review?** (It is not in the repo.) I can add its row to §3.3/§5.3, and it decides whether it is above or below the §6 floor.
2. **What display(s) will Aurora actually run on at the party and when authoring?** Resolution *and* scaling factor (125/150% shrink the DIP space — a 1440p display at 150% is below the §6 floor).
3. **Is upscaling wanted?** On a maximised 1440p display Option B scales the Stage by ~1.09 at 75/25. Allow it (bigger fixtures) or cap at 1.0 (more empty space)?
4. **Is the supported minimum ≈ 1080p maximised acceptable**, or must a smaller laptop-sized window work? If the latter, the Stage would sit at ≤ 0.7 and 8 px labels; that argues for raising label sizes in the card XAML, which is outside "smallest change".
5. **Is the loss of the stretching gap between the T-bars acceptable?** Under B it is fixed at the design ratio.
6. **Do you want the nav-strip scroll fix (§9.2 item 5)** or prefer to accept a ~1840 px floor for the panel?
7. **Backdrop treatment when the Stage is letterboxed:** keep the cropped photo behind the bands (my default), or a flat Chassis colour?
8. **Is the Stage ever going to be clickable** (select-by-clicking-a-fixture)? Today it is not; if it will be, that favours B and constrains how sparkles/overlays are layered.
9. **How often will the rig change shape** (new slots rather than swapped fixtures)? This decides whether the design-size constant is enough or `BuildStage` should be made data-driven.
10. **Should the same ratio be enforced structurally** (one shared two-column definition) so the "same ratio everywhere" rule cannot drift?

---

## Appendix — verification notes

- Not run: the app. All layout behaviour (clipping vs overlap, Spider C vertical placement within the Auto rows, nav-strip width, text sharpness under scale) is from source and arithmetic. The Auto-row distribution for the spanned T-bar container (798 vs the 530 of the singly-spanning rows) was assumed to total 798.
- Taskbar height (48) and 100% scaling are assumptions from the user's environment notes.
- Files read: `Pages/{Live,Vibes,Studio,Rig,Audio}Page.xaml`, `Shell/AuroraWindow.xaml(.cs)`, `Controls/Rig/Stage.xaml(.cs)`, `Controls/Rig/SparkleLayout.cs`, `Controls/Fixtures/*Card.xaml`, `Controls/Fixtures/FixtureCardBase.cs`, `Controls/Common/AuroraPanel.cs`, `Themes/AuroraTheme.xaml` (nav styles), `Controls/Rig/FixtureRoster.xaml`.
