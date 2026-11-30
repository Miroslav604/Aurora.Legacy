# Aurora.UI — Shell and Navigation

Covers `AuroraWindow`, `AuroraCrown`, `AuroraPage`, theming, service startup/shutdown, and the navigation model.

---

## Implementation Phasing

The target navigation surface contains five pages:

- **Live** — performance page; Phase/Vibe selection, effect triggers, Stage preview
- **Vibes** — design-time Vibe authoring against isolated `IShowService`
- **Studio** — design-time profile authoring with live preview
- **Rig** — hardware testing; manual fixture control; DMX inspection
- **Audio** — audio signal diagnostics; spectrum, BPM, energy, percussion

The initial implementation slice builds only:

- **Live** — runtime shell and status surface; Stage preview; Phase/Vibe controls may be stubbed
- **Rig** — full manual fixture control and hardware testing
- **Audio** — full signal diagnostics

`Vibes` and `Studio` are deferred until Aurora.Show profile catalogs and authoring workflows stabilize. They remain target pages — navigation entries exist from day one, rendered disabled or hidden during the initial slice.

**During the initial slice:**
- `AuroraSessionService` may operate without a real `IShowService`. In that mode it publishes manually-constructed `RigFrame` output (Rig page overrides), all-dark frames, or stubbed preview frames.
- `Live` may show Stage preview and placeholder controls where Show integration is pending.
- No temporary architecture is introduced solely because Vibes/Studio are deferred.

**When Aurora.Show lands**, `AuroraSessionService` becomes the full runtime coordinator without structural change:
`AudioSnapshot → ShowContext → RigIntent → RigFrame`.

`AuroraSessionService` is designed as that coordinator from day one. It is not a Rig-only manual test service that gets retrofitted later.

---

## Window Layout

`AuroraWindow` is the single application window. Fixed 2-row layout:

```
┌──────────────────────────────────────────────────────┐
│  AuroraCrown                                 64px     │
│  [Nav: LIVE | VIBES | STUDIO | RIG | AUDIO]          │
│  [Aurora watermark center] [TUNED·DMX·Blackout|VU]   │
├──────────────────────────────────────────────────────┤
│  ContentPresenter  (active page)             *        │
│                                                       │
└──────────────────────────────────────────────────────┘
```

`ExtendsContentIntoTitleBar = true` — window chrome extends into title bar row. System title bar buttons are transparent; Aurora draws the full surface.

`RequestedTheme = Dark` on the root Grid — fixed. Aurora never follows system theme.

Background: `AuroraBrush.Chassis` (`#020507`) — near-black.

---

## AuroraPage Enum

```csharp
public enum AuroraPage
{
    Live,
    Vibes,
    Studio,
    Rig,
    Audio,
}
```

Five pages. `Live` is the default on launch.

---

## Navigation Model

Pages are created once at window construction and cached. Navigation switches `ContentPresenter.Content` by direct assignment — no Frame, no navigation stack, no back button.

```csharp
// All five page instances created once in constructor
private readonly LivePage   _livePage;
private readonly VibesPage  _vibesPage;
private readonly StudioPage _studioPage;
private readonly RigPage    _rigPage;
private readonly AudioPage  _audioPage;

private AuroraPage _currentPage;
```

`NavigateToPage(AuroraPage page)`:
1. If `page == _currentPage` → return (no redundant navigation)
2. Assign `MainContent.Content` to the cached page instance
3. Update `_currentPage`
4. Call `TitleBar.SetCurrentPage(_currentPage)` to sync nav button visuals.

**`AuroraCrown` raises `NavigationRequested`** when a nav button is clicked. `AuroraWindow` handles it by calling `NavigateToPage`. The Crown raises events only — it never manages active state. `AuroraWindow` is the single source of truth.

---

## AuroraCrown

`AuroraCrown` is the implementation of the **Crown** — the persistent top strip that owns Aurora's identity, mode selection, and global status. See `Specs/UI/01-Interaction-Language.md` for the Crown's conceptual role.

`UserControl`. 64px tall. Dark background (`AuroraBrush.Chassis`). 1px bottom divider at bottom edge.

### Layout (3 columns)

```
┌──────────────────────────────────────────────────────────────────┐
│ Left (Auto)          │  Center (*)      │  Right (Auto)          │
│ Navigation buttons   │  Drag surface +  │  VU meter │ Caption    │
│ Live Vibes Studio    │  Aurora watermark│  space    │ buttons    │
│ Rig Audio            │  (centered)      │           │ (system)   │
└──────────────────────────────────────────────────────────────────┘
```

**Atmospheric layer** — centered 900px-wide container, full height, non-interactive (`IsHitTestVisible = false`). Holds `AuroraCrown.png` at 80% opacity with an edge-fade gradient overlay that darkens the left and right edges. Creates the aurora atmosphere effect without filling the entire bar.

**Drag surface** — spans all 3 columns, transparent background, `IsHitTestVisible = true`. Hosts the centered Aurora SVG watermark (`AuroraWatermark.svg`, height 18px). The drag surface is what Windows uses for window dragging — nav buttons and VU meter are non-draggable.

**Navigation buttons** — five `CrownNavButton` instances, left-aligned with 40px left padding. Uppercase labels (LIVE, VIBES, STUDIO, RIG, AUDIO), 14.5px, no icons. Buttons raise `NavigationRequested` on click; they do not navigate or toggle themselves. `IsActive` is set by `AuroraWindow` after navigation.

**Status indicators** — right of the nav buttons, before the VU meter. Three indicators driven by the existing 30 Hz timer, evenly spaced (`Spacing="10"`, no divider between any of them) so the group reads as one row rather than sub-clusters:

```
[watermark]         MANUAL  ●  ⏻  ▮▮▮▯▯   [caption buttons]
                    ^^^^^^  ^  ^
             override badge  │  Blackout toggle
                         DMX dot
```

**The badge comes first, and the order is load-bearing.** The group is right-anchored, so a child that grows pushes its *left*-hand siblings along. With the badge outermost it expands into empty watermark space and the DMX dot, Blackout toggle, and VU meter hold still. Placed after the dot — as it originally was — the badge shunted the rest sideways every time an override was armed or cleared, which made a persistent indicator look like it was moving of its own accord. The badge's own text is right-aligned (`TextAlignment="Right"`) for the same reason at the glyph level: `MANUAL` and `TUNED` are different lengths, and right-aligning keeps the label's edge nearest the DMX dot fixed regardless of which word is showing, so the 10px gap to the dot never wobbles.

- **DMX dot** — 8px `Ellipse` with 22px radial glow bloom underneath. Color = DMX state: cyan (`AuroraBrush.Accent`) = Connected, white = Preview, amber = Connecting, red = Faulted, muted = Stopped. Glow bloom matches dot color — reads as an illuminated LED indicator. Hover shows a `ToolTip` with the state name and a one-line explanation (e.g. Preview → "No ENTTEC hardware connected this session — frames render but aren't sent."). Color alone still carries the state at a glance; the tooltip is a hover-only detail for when the operator needs to recall what a color means.
- **Override badge** — small amber text label (`AuroraBrush.Warning`) reading `MANUAL` or `TUNED`, `Collapsed` when the session is autonomous. See [Override badge](#override-badge).
- **Blackout toggle** — the one *interactive* member of this group. A power-glyph `Path` over a glow bloom, same visual construction as the DMX dot (glow + core), wrapped in a plain `Button` so WinUI auto-excludes it from the drag region — no `Passthrough` rect needed, unlike the DMX dot which is a bare `Grid` + `Ellipse`. Muted at rest; `AuroraBrush.Warning` (Solar Gold) — the same accent `MANUAL`/`TUNED` use — when engaged. Click calls `AuroraSessionService.SetBlackoutActive`, toggling session-wide state that forces every fixture dark until clicked again. See [Global Status Indicators](#global-status-indicators) and `Specs/UI/03-Architecture.md`.

Neither the badge nor the DMX dot competes visually with navigation or the VU meter, and the Blackout toggle is deliberately no louder at rest — only Solar Gold engagement should draw the eye. No persistent icon or text for DMX — color alone carries the state at rest.

**VU meter** — `TitleBarVuMeter` on the right. `AuroraCrown` runs a `DispatcherTimer` at ~30 Hz that reads `AudioUiSampler.Latest` and pushes the derived values into `TitleBarVuMeter`. `TitleBarVuMeter` itself has no audio dependency — it accepts `HasSignal`, `Value`, and `Peak` as dependency properties and renders them.

**Caption button space** — `Border` of width set by `SetCaptionButtonsWidth(double)`. Called by `AuroraWindow` after `AppWindow` activation with the actual `TitleBar.RightInset` value. System window buttons render over this space.

### Key APIs

```csharp
void Initialize(AudioUiSampler audioSampler, IDmxService dmxService, AuroraSessionService sessionService);
// Called by AuroraWindow after construction. Connects VU meter, DMX dot, the override
// badge, and the Blackout toggle to their sources. Starts the 30 Hz DispatcherTimer.

void SetCurrentPage(AuroraPage page);
// Sets IsActive on each nav button to match the given page.
// Called by AuroraWindow after every NavigateToPage.
// This is the only active-state entry point — AuroraWindow never touches
// individual buttons directly.

void SetCaptionButtonsWidth(double width);
// Reserves space for system caption buttons. Called after window activation.

Rect GetDragSurfaceBoundsInWindow();
// Returns drag surface bounds in window coordinates for SetDragRectangles.
// Returns Rect.Empty if layout not yet complete.

event EventHandler<AuroraPage> NavigationRequested;
// Raised when user clicks a nav button. Argument is btn.Page.
```

The five `CrownNavButton` instances are private to `AuroraCrown`. `AuroraWindow` never touches them directly.

### AuroraCrown constraints

`AuroraCrown` must not:

- perform navigation or assign `ContentPresenter.Content`
- own `CurrentPage` state or decide which page is active
- read from `IAudioService`, `IShowService`
- walk the visual tree or look up template parts by name
- set `Foreground`, `Opacity`, or any visual property on nav buttons imperatively
- contain per-button click handlers that duplicate the single `NavButton_Click` handler

### CrownNavButton

`CrownNavButton` is a small custom control that owns all active/inactive visual rendering for one navigation entry.

```csharp
public sealed class CrownNavButton : Button
{
    // Identifies which page this button represents.
    // Set once in XAML — never read back for routing decisions.
    public AuroraPage Page { get; set; }

    public bool IsActive { get; set; }  // drives active visual state
}
```

**What `CrownNavButton` owns:**

- Active/inactive foreground (`AuroraBrush.Accent` active, `AuroraBrush.Text` hover, `AuroraBrush.TextMuted` inactive)
- Active state: `ContentGlow` (wide radial cyan light pool, bottom-anchored), `SelectionIndicator` (2px soft horizon line with bright white hot spot at centre), `BottomGlow` (depth whisper)
- Hover state: `HoverGlow` (same shape as ContentGlow, cool white, ~35% brightness), `HoverIndicator` (same bell-curve as SelectionIndicator, cool white)
- Label only — no icons

**What `CrownNavButton` does NOT do:**

- Does not navigate — no `Click` handler inside the control for page routing
- Does not read `Page` to make routing decisions

**Note on imperative foreground:** `CrownNavButton` sets `Foreground` imperatively on its `TextBlock` template child. This is intentional — VSM `ActiveStates` and `CommonStates` are separate groups that cannot observe each other, so a VSM-only approach would lose the active colour on hover.

**Click wiring in `AuroraCrown`:**

```csharp
private void NavButton_Click(object sender, RoutedEventArgs e)
{
    if (sender is CrownNavButton btn)
        NavigationRequested?.Invoke(this, btn.Page);
}
```

One handler, wired to all five buttons.

---

## TitleBarVuMeter

14-segment stereo VU meter. 92px × 22px. Segment height 16px.

```
Segments 0–8:   green  (#4AD67A)
Segments 9–11:  yellow (#E7C64A)
Segments 12–13: red    (#E35D5D)
Off state:      #2A3442
Peak hold:      #00E5FF at 75% opacity
```

- Level mapping: perceptual curve (`Math.Pow(value, 0.55)`) — avoids flat low-level response
- Peak hold: 250 ms, then exponential decay
- Fade to zero when `HasSignal = false`: 650 ms decay — avoids snapping to dark
- Segments generated procedurally on `Loaded`

### Dependency properties

```csharp
bool    HasSignal   // true when audio is active; false fades meter to dark
double  Value       // RMS level [0, 1] — drives segment fill count
double  Peak        // Peak level [0, 1] — drives peak-hold indicator
```

> `Value` and `Peak` are `double` rather than `float` because WinUI dependency properties require the declared type to match the boxed value; `double` avoids silent DP type-mismatch failures.

`TitleBarVuMeter` has no audio dependency. It receives pre-computed values.

### AudioUiSampler → VuMeter field mapping

`AuroraCrown`'s timer tick derives the three properties from `AudioUiSampler.Latest`:

```csharp
AudioSnapshot? snap = _audioSampler.Latest;
if (snap == null)
{
    VuMeter.HasSignal = false;
    return;
}

// HasSignal: any measurable audio above noise floor.
// Not snap.Quiet.IsSilent — that threshold is tuned for beat suppression, not display.
const float SignalFloorDb = -80f;
VuMeter.HasSignal = snap.Level.RmsDb > SignalFloorDb;

// Value: RmsDb is in [-96, 0] dBFS — map to [0, 1] linear.
// Floor at -50 dBFS so normal listening levels (-18 to -12 dBFS) fill ~60-75% of the meter.
const float DbFloor = -50f;
VuMeter.Value = Math.Clamp((snap.Level.RmsDb  - DbFloor) / (-DbFloor), 0f, 1f);

// Peak: same mapping applied to PeakDb
VuMeter.Peak  = Math.Clamp((snap.Level.PeakDb - DbFloor) / (-DbFloor), 0f, 1f);
```

This mapping is owned entirely by `AuroraCrown` — `TitleBarVuMeter` sees only `[0, 1]` floats and `bool`.

---

## Theme

Single resource dictionary: `Themes/AuroraTheme.xaml`. Merged in `App.xaml`. No other theme files.

### Core Brushes

Values live in `00-Design-System.md` § Visual Identity, which is authoritative. Repeated here only for the shell's own surfaces:

| Key | Value | Use |
|---|---|---|
| `AuroraBrush.Chassis` | `#020507` | Window and title bar background, page backgrounds, `AuroraPanel` body |
| `AuroraBrush.Surface` | `#0A0E14` | Cards and inner panels sitting on the chassis |
| `AuroraBrush.Border` | `#1A1E24` | Dividers, card borders |
| `AuroraBrush.Text` | `#E8EEF5` | Primary text, active nav |
| `AuroraBrush.TextMuted` | `#9AAFC4` | Secondary text, inactive nav |
| `AuroraBrush.Accent` | `#00D4EE` | Polar Cyan — active indicators, highlights |

### Key Styles

**`CrownNavButtonStyle`** — default `Style` targeted at `CrownNavButton`. Sets the control template described in the `CrownNavButton` section above:
- Background: transparent at rest
- Foreground: `TextMuted` (Inactive), `Text` (hover), `Accent` (Active) — set imperatively
- Active: cyan light pool (`ContentGlow`) + soft horizon atmosphere (`SelectionIndicator`) + depth whisper (`BottomGlow`)
- Hover: cool-white light pool (`HoverGlow`) + cool-white horizon line (`HoverIndicator`)
- No icons, no border radius, no border stroke

**`PanelNavButtonStyle`** — default `Style` targeted at `PanelNavButton`. Inverted mirror of `CrownNavButtonStyle`:
- Horizon line at top, glow falls downward
- Active accent: `AuroraBrush.Focus` (Aurora Violet)
- Font: 15.5px mixed-case, 44px height
- Right margin on `ItemsRepeater`: 44px (matches glow bleed)

**`AmbientActionButtonStyle`** — standard interactive button:
- Background: `#141A22` (slightly raised on hover/press)
- Border: `#334253`
- Subtle palette sheen overlay

### Fixture Card Tokens

- Padding: 12px
- Corner radius: 8px
- Name label: 11pt SemiBold
- No background and no border: fixture cards are transparent on purpose, reading as light against the chassis rather than as chips

---

## Global Status Indicators

DMX state, session overrides, and the Blackout cutoff are the signals — and one action — that must be reachable from every page. All three live in the title bar right area, to the left of the VU meter. There is no dedicated TelemetryBar strip — the window uses a 2-row layout (title bar + content).

Audio diagnostics (BPM, energy, reliability) belong on the Audio page. They are not globally surfaced.

### DMX dot

8px `Ellipse` with 22px radial glow bloom. Reads as an illuminated LED indicator. Color communicates state — no text, no icon:

| State | Color |
|---|---|
| `Connected` | `AuroraBrush.Accent` (cyan) |
| `Preview` | `AuroraBrush.Text` (white) |
| `Connecting` | `AuroraBrush.Warning` (amber) |
| `Faulted` | `AuroraBrush.Danger` (red) |
| `Stopped` / other | `AuroraBrush.TextMuted` |

### Override badge

One text label in `AuroraBrush.Warning`, labelled by cause. Leftmost in the indicator group — see [AuroraCrown](#auroracrown) for why that position is not arbitrary.

| Session state | Label |
|---|---|
| `IsManualOverrideActive` | `MANUAL` |
| `CurrentProfileOverrides` non-null | `TUNED` |
| neither | `Collapsed` |

**`Collapsed`, not `Opacity="0"`.** `StackPanel.Spacing` still reserves the gap either side of a transparent child, so fading the badge out would leave a hole where it used to be. A collapsed child is skipped in the layout pass, so the hidden state costs nothing.

`MANUAL` outranks `TUNED`: bypassing the show for selected fixtures is a bigger departure from autonomous behaviour than swapping a profile the show still runs.

One zone rather than two, because the badge answers one question — *is what I am seeing the show's own decision?* — and the label says why the answer is no. Both states are derived from session state on each tick; nothing sets the badge, so it cannot claim an override that is not there.

This matters most on Live, which has no footer: there, the badge is the only signal that an override is in force.

### Blackout toggle

The one interactive element among the three. A power-glyph icon (glow bloom + stroked `Path`, the same two-layer construction as the DMX dot) sitting between the DMX dot and the VU meter, evenly spaced with no divider on either side. Click calls `AuroraSessionService.SetBlackoutActive`, which flips session-wide state read once per tick.

| State | Icon color | Glow |
|---|---|---|
| Engaged | `AuroraBrush.Warning` (Solar Gold) | Warning glow |
| At rest | `AuroraBrush.TextMuted` | Muted glow |

Solar Gold, not Danger Red: engaging Blackout is a deliberate operator action, not a fault, and Danger Red is reserved for fault states only. Solar Gold already means "the session is not running the show's own decision" for `MANUAL` and `TUNED` — Blackout is the most complete instance of that, since it wins over both the show and any Manual override.

**This is the only global indicator that is also a control.** Placed here rather than only on Live's Effects section (see `Specs/UI/05-Pages.md`) because a full-rig cutoff needs to be reachable regardless of which page the operator is on — the failure mode of a page-local Blackout is needing it while on Rig or Studio and not having it. See `Specs/UI/03-Architecture.md` for how `AuroraSessionService` enforces it last, after the Manual merge, so it wins over a fixture a Rig-page override left lit.

**"Every fixture dark" stopped meaning one thing when `Atmosphere` was patched.** For the eleven light-emitting fixtures it means exactly what it says. For `Haze` it means the pump closes — the fan keeps turning at its hardware 20% floor, because the Antari Z-350 has no fan-off position, and haze already in the room drifts for minutes rather than vanishing. Blackout is therefore a cutoff of *production*, not of the room's state, and the toggle must not be described to the operator as clearing the air. `Haze` is **not** exempt from Blackout and there is no purge variant — both were ruled on 2026-09-26; see `Specs/UI/03-Architecture.md` and `Specs/03-Show.md`, "Atmosphere".

This needed no code — but the Crown's own path is worth naming precisely, because it is *not* `EffectsComposer.Apply`. `AuroraSessionService.OnTick` replaces the fixtures of the already-assembled intent by enumerating `intent.Fixtures.Keys`, and that covers `Haze` for a reason with nothing to do with atmosphere: every path that builds a `RigIntent` enumerates `_rig.Fixtures` and writes an entry for each one, `IsActive = false` for those the look omits (`Specs/Show/01-Architecture.md`, "Each tick produces a complete `RigIntent`"). `Haze` is among those keys even on a tick where nothing atmospheric happened — the completeness contract carries it, not `WithAtmosphere`. Worth naming precisely, because the weaker reason (Show restates an `AtmosphereIntent` every tick) is also true and makes the Crown look contingent on an Atmosphere-specific code path that it does not in fact depend on. `AtmosphereRenderer` then renders the inactive intent as a null payload, which Aurora.Dmx maps to a closed pump. The Show-level Blackout *effect* reaches the same place by the other route, enumerating `_rig.Fixtures`. Verified in code 2026-09-26: neither path carries an atmosphere-specific branch, and `Blackout_closesThePump` in `Aurora.Show.Tests` asserts the Show one. Keep it that way — a special case here would be the beginning of exempting it.

**The cutoff stops production without deselecting anything.** The operator's profile survives a blackout, so Live's Fog/Haze pill stays lit for the duration and the same haze level resumes when it is released. Discarding the selection was never a cutoff's job: it would turn releasing Blackout into a second decision the operator has to make under pressure.

---

## Service Startup and Shutdown

All services are created in `App.xaml.cs` — no singletons, no lazy initialization.

### Startup — `OnLaunched`

`OnLaunched` itself cannot be `async`, so service startup runs as a detached task. A startup failure must be *observed* — never left to surface later as an `UnobservedTaskException`.

Holding the task in a `_startupTask` field was the first attempt and is deliberately not what the code does: nothing ever awaited the field, so a failure — no audio endpoint, say — sat unobserved until finalisation and resurfaced during shutdown, far from its cause. `StartServicesAsync` therefore catches and reports at the point of failure instead. Reporting is currently a `Debug.WriteLine`; making it visible to the operator is open work, and belongs in the title bar right area beside the DMX state dot, since there is no dedicated telemetry strip (see above).

```csharp
protected override void OnLaunched(LaunchActivatedEventArgs args)
{
    // 1. Validate rig — throw if invalid, listing every error
    var profileStore = new FixtureProfileStore();
    var rig          = RigDefinition.CreateDefaultRig();
    var validation   = new RigValidator().Validate(rig, profileStore);
    if (!validation.IsValid)
        throw new InvalidOperationException(/* every error, one per line */);

    // 2. Create services. Session before DMX: DMX takes the frame delegate at construction.
    var audioService   = new AudioService();
    var showService    = ShowService.Create(rig);
    var rigService     = RigService.CreateDefault();
    var sessionService = new AuroraSessionService(audioService, showService, rigService);
    var dmxService     = DmxService.Create(rig, sessionService.GetFrameDelegate());

    // 3. UI-facing adapters
    var audioSampler = new AudioUiSampler(audioService);

    // 4. Window
    _window = new AuroraWindow(audioSampler, dmxService, rig, sessionService);
    _window.Closed += OnWindowClosed;
    _window.Activate();

    // 5. Start services — detached, but StartServicesAsync observes its own failures
    _ = StartServicesAsync(audioService, sessionService, dmxService);
}
```

An invalid rig throws rather than exiting: the rig is authored in code, so it is a programming error with nothing to recover from at runtime, and the exception carries the cause where an exit would discard it.

**Startup order inside `StartServicesAsync`:**

```csharp
private async Task StartServicesAsync(
    IAudioService audio,
    AuroraSessionService session,
    IDmxService dmx)
{
    try
    {
        // Each step checks the shutdown guard first: a close landing mid-startup must not
        // start a service that cleanup has already torn down.

        // 1. Audio first — session ticks benefit from snapshots immediately
        if (Volatile.Read(ref _shutdownStarted) != 0) return;
        await audio.StartAsync();

        // 2. Session — begins 30 Hz tick loop; DMX receives null/dark until ready
        if (Volatile.Read(ref _shutdownStarted) != 0) return;
        session.Start();

        // 3. DMX last — safely receives null frames (renders dark) until session produces frames
        if (Volatile.Read(ref _shutdownStarted) != 0) return;
        await dmx.StartAsync();
    }
    catch (Exception ex)
    {
        // Observed here, at the point of failure. See above for why this is not a Task field.
        System.Diagnostics.Debug.WriteLine($"[Aurora] Service startup failed: {ex}");
    }
}
```

### Shutdown — `OnWindowClosed`

Shutdown is guarded by an interlocked flag — window close can race with other disposal paths.

```csharp
private int _shutdownStarted = 0;

private async void OnWindowClosed(object sender, WindowEventArgs args)
{
    if (Interlocked.Exchange(ref _shutdownStarted, 1) != 0)
        return;  // already shutting down

    // 1. Stop session — no new frames produced after this
    _sessionService.Stop();

    // 2. Stop DMX — sends all-zero safety frame, closes transport
    //    Fixture safety is highest-priority shutdown action.
    await _dmxService.StopAsync();

    // 3. Stop audio — no longer relevant to output
    await _audioService.StopAsync();
}
```

**Shutdown order rationale:**
1. Session stops first — no new `RigFrame` values after this point
2. DMX stops second — sends all-zero universe (fixtures go dark) then closes transport; this is the highest-priority safety action
3. Audio stops last — no longer feeds anything once session and DMX are down

### Rules

- No `Instance` singletons anywhere in Aurora.UI
- `App.xaml.cs` is the only place services are created
- Services are injected into `AuroraWindow` and from there into pages via constructor or property
- Pages receive only what they need — no god-object service locator
- Startup failures are tracked and surfaced; never silently swallowed
- Shutdown is idempotent — guarded by interlocked flag against double-stop

---

## Assets

### Loading Rules

**Asset loading is non-fatal.** Missing, corrupt, or unresolvable assets never prevent page or control rendering. Controls render a fallback shape or placeholder instead — no exception propagates to the caller.

**Asset names are deterministic.** For name-derived paths, apply one consistent transform:

```
AssetKey = VibeDefinition.Name
```

`Name` is PascalCase. Phase names and fixture family names are PascalCase enum values. No transform required for any asset key.

### Asset Table

| Asset | Path | Key derivation |
|---|---|---|
| Aurora title bar atmosphere | `Assets/TitleBar/AuroraCrown.png` | fixed |
| Aurora watermark | `Assets/Branding/AuroraWatermark.svg` | fixed |
| Phase images | `Assets/Phases/{PhaseName}.png` | `PartyPhase` enum name — e.g. `Sunset.png`. Used as every Vibe tile's background in that phase; the phase nav strip itself (`PanelNavButton`) has no artwork of its own |
| ~~Vibe icons~~ | `Assets/Vibes/{AssetKey}.png` | On disk, unreferenced — Vibe tiles show the Phase image, not a per-vibe icon (`Specs/08-UI.md`, "Vibe selector") |
| Fixture images | `Assets/Fixtures/{Family}.png` | `FixtureFamily` enum name — e.g. `Wash.png` |
| Spider parts | `Assets/Fixtures/SpiderBody.png`, `SpiderArm.png` | fixed |
| Laser animations | `Assets/Fixtures/Laser/{AnimationName}.001.png` | see `08-UI.md` |
| Stage backdrop | `Assets/Stage/Rig1.png` | fixed, 32% opacity |
| Mirror ball | `Assets/Stage/MirrorBall.png` | fixed, 180px |
