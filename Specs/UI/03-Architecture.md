# Aurora.UI — Architecture

Internal architecture spec. Shell, navigation, and visual language are in `Specs/UI/02-Shell.md`. Page inventory is in `Specs/UI/05-Pages.md`. Service responsibilities are in `Specs/UI/04-Services.md`.

---

## Current UI Architecture Scope

This spec currently prioritizes:

- application startup and shutdown
- service construction and ownership
- session-state coordination
- `RigFrame` publication
- shell and navigation structure
- global theme and visual language
- persistent telemetry and status surfaces

**Detailed page content is intentionally deferred.** Individual pages may evolve substantially without changing the core UI architecture as long as they preserve these rules:

- pages receive dependencies through construction or explicit initialization
- pages do not create core runtime services
- pages do not directly access DMX byte state
- pages do not own show orchestration
- pages do not mutate session state except through explicit service APIs
- preview reads from `RigFrame` only

---

## Purpose

Aurora.UI owns application lifecycle, runtime orchestration, operator interaction, and preview rendering. It is a thin coordination layer — it does not generate looks, analyze audio, render fixture payloads, or perform show logic.

---

## Architecture Pillars

### App Lifecycle — `App.xaml.cs`

The composition root. Owns service construction, rig validation, startup sequencing, and shutdown.

- Creates all services — no singletons, no lazy initialization anywhere else
- Validates `RigDefinition` before any service starts — aborts on failure
- Starts services in order: Audio → Session → DMX
- Owns a tracked startup `Task` — failures are observable, never silently swallowed
- Shuts down in order: Session → DMX → Audio
- Shutdown is idempotent — guarded by interlocked flag against double-stop

Full startup and shutdown sequences are in `Specs/UI/02-Shell.md`.

---

### Session State — `AuroraSessionService`

The most important UI service. Owns the 30 Hz runtime tick and is the single coordination point between all runtime layers.

**Owns:**
- 30 Hz `DispatcherQueueTimer` tick loop
- `ShowContext` assembly each tick
- `IShowService.Tick()` → `IRigService.Render()` call chain
- Manual fixture override merge for Rig page (merged into `RigIntent` after `Tick`)
- Session profile overrides for Studio and Vibes pages (forwarded to `IShowService.SetProfileOverrides` as they change, not per tick)
- Blackout — global safety cutoff, enforced last, after the Manual merge
- `LatestFrame` publication via `Volatile.Write`
- `Func<RigFrame?>` delegate exposed to `IDmxService`
- Time scale forwarding to `IShowService`

**Per-tick sequence (target — full Show integration):**
1. Read `IAudioService.Latest` → `AudioSnapshot?`
2. Assemble `ShowContext { Now, Audio }`
3. `IShowService.Tick(context)` → `RigIntent`
   - When `SetTimeScale(0)` is active, `IShowService` does not fire new transitions, but the tick still runs — motion and effects continue.
4. Merge active manual overrides from Rig page → merged `RigIntent`
5. If `IsBlackoutActive`: replace every fixture's intent with `{ IsActive = false }`, discarding the merge above entirely
6. `IRigService.Render(intent)` → `RigFrame`
7. `Volatile.Write(ref _latestFrame, frame)`

Step 5 is why Blackout is a session concern and not a Show effect: it must win over a fixture a Rig-page Manual override left lit, which is only possible after step 4 has already run.

**Step 5 needs no Atmosphere special case, and that is the ruling working as intended — confirmed in code 2026-09-26.** "Every fixture" includes `Haze` because step 5 enumerates the assembled intent's own keys and Aurora.Show restates an `AtmosphereIntent` on `Haze` every tick, so it is always among them; `IsActive = false` closes its pump — everything stops producing light *or* haze, which is what the operator ruled Blackout means. (The Show-level Blackout *effect* is a separate path to the same place, enumerating `_rig.Fixtures` instead. Both are branch-free.) Two things the implementation must not do:

- **Do not exempt `Haze` from the replacement.** A light-only Blackout fails at exactly the case that matters most — a smoke alarm, a guest with asthma, someone reacting badly to the haze — where the thing that needs stopping is the fazer.
- **Do not add a purge.** Pump closed with the fan to maximum was considered and declined: a purge is active clearing, which is not the same as stopping production, and Blackout means the latter.

Blackout cannot clear air already in the room, so haze fades over minutes after the cutoff. The Crown's own indicator stays as it is — it reports that the cutoff is engaged, not that the room is clear — and `Specs/08-UI.md` owns communicating the difference on Live's Fog/Haze card. That card's pill stays lit for the duration, which is correct: step 5 darkens the fixture and does not touch the selection Aurora.Show holds, so releasing Blackout resumes the same profile.

**Initial slice (before Show exists):**
Session operates without `IShowService`. It constructs a `RigIntent` directly — from manual Rig page values, or an all-dark intent when nothing is overridden — and calls `IRigService.Render`. The tick loop structure is identical; Show slots in without architectural change.

```csharp
internal sealed class AuroraSessionService
{
    void Start();
    void Stop();

    void SetTimeScale(float scale);
    // Forwards to IShowService.SetTimeScale. 0 = stopped, 1.0 = real-time, >1.0 = accelerated.
    // Called by SessionControl time selector.

    void SetManualOverrideActive(bool active);
    // Master enable for manual override merge step.
    // When false: stored overrides are not applied; fixtures follow the show.
    // When true: both override slots are merged each tick.
    // Called by SessionControl's Manual toggle, which exists in Fixture mode only —
    // the Rig page. Never armed implicitly on page entry. Disarming clears both slots.

    void SetManualOverrides(IReadOnlyDictionary<Guid, FixtureIntent>? overrides);
    // Replaces the *beam* editor's override slot. Null or empty is a release.
    // Applied after IShowService.Tick — merges into RigIntent before Render.
    // The laser editor writes a second, separate slot via its playback state; the tick
    // merges both. One slot per writer, each replacing only its own — see
    // Specs/08-UI.md, "One override slot per editor". Atmosphere has no slot: haze is
    // not a Manual override.

    bool IsBlackoutActive { get; }
    // True while the Crown's Blackout toggle is engaged.

    void SetBlackoutActive(bool active);
    // Global safety cutoff. Called only by AuroraCrown's Blackout toggle — every page can reach
    // it because the control lives in the title bar, not on a page. Enforced last in the tick,
    // after the Manual merge: replaces every fixture's intent outright rather than merging, so it
    // wins over a fixture a Rig-page Manual override left lit. Session-only, like every other
    // override here — not persisted, cleared by app restart. Does not raise OverridesChanged;
    // nothing outside the Crown currently displays it, so there is nothing else to notify.

    void SetProfileOverrides(ProfileOverrides overrides);
    // Called by Studio page (engine control parameter edits) and Vibes page
    // (profile picker selection) on every change — both pages are always in edit
    // mode and neither has a Manual gate.
    // Null per-engine field means "use Vibe-resolved default for that engine."
    // Forwarded to IShowService.SetProfileOverrides on the spot, not gathered up
    // for the next tick: an edit is already in force by the time the tick runs.
    // When the Color or Stage profile changes by value, ShowDirector regenerates
    // the look; the other three engines read their profile every tick anyway.
    // Overrides survive Phase/Vibe navigation. Cleared only by Reset or app restart.
    // Never persisted.

    void ClearProfileOverrides();
    // Clears all session profile overrides. Called by Studio and Vibes pages
    // on Reset. All engines revert to Vibe-resolved defaults on next tick.

    ProfileOverrides? CurrentProfileOverrides { get; }
    // Current session override state. Read by Studio page (populate engine controls,
    // determine which engines are overridden) and Vibes page (merge picker selections
    // into existing overrides rather than replacing unrelated engines).

    event Action? OverridesChanged;
    // Raised whenever override state changes — Manual arming, or the profile-override set.
    // Subscribed by SessionControl for its TUNED indicator. Exists because TUNED and the
    // Crown's override badge are *derived* from this state: without a notification each page
    // would have to remember to refresh them after every edit, and the one that forgot is
    // exactly how an indicator comes to disagree with what the session is applying.

    RigFrame? LatestFrame { get; }
    // Volatile read. Null until first tick completes.

    Func<RigFrame?> GetFrameDelegate();
    // Delegate for IDmxService to call at its own rate (~44 Hz).
}
```

---

### Shell — `AuroraWindow`

The single application window. Owns navigation, active page state, title bar, and telemetry bar. Injects services into pages at construction — pages do not pull services from a locator.

Full detail in `Specs/UI/02-Shell.md`.

---

### Global Look and Feel — `AuroraTheme.xaml`

Single resource dictionary merged in `App.xaml`. Fixed dark theme — never follows system theme.

Defines:
- Core brushes (`AuroraBrush.Chassis`, `Panel`, `Text`, `TextMuted`, `Border`, `Accent`)
- Shared button styles (`TitleBarNavButtonStyle`, `AmbientActionButtonStyle`)
- Fixture card tokens (padding, corner radius, border thickness)
- Title bar visual language (nav button active state, atmospheric layer)
- Telemetry bar visual language (zone colors, severity states)

Full detail in `Specs/UI/02-Shell.md`.

---

### Persistent Global Status — Title Bar Indicators

DMX state, session overrides, and the Blackout cutoff are surfaced as minimal indicators in the title bar right area (left of VU meter). No dedicated bottom bar.

- **Override badge** — one amber label, text set by cause (`MANUAL` or `TUNED`), collapsed when the session is autonomous. `MANUAL` outranks `TUNED`. Leftmost, so that appearing and disappearing does not shift the indicators to its right.
- **DMX dot** — 6px ellipse, color = state (cyan/white/amber/red/muted)
- **Blackout toggle** — the one indicator that is also a control. Amber (`AuroraBrush.Warning`) when engaged, muted at rest — the same accent as the override badge, since engaging it is the most complete override of all: it beats the show and any Manual override both.
- Sources: `IDmxService.State`, `AuroraSessionService.IsManualOverrideActive`, `AuroraSessionService.CurrentProfileOverrides`, `AuroraSessionService.IsBlackoutActive`

Full detail in `Specs/UI/02-Shell.md`.

---

### Preview Source

`AuroraSessionService` is the single source of `RigFrame` data for all visual preview controls. It exposes:

```csharp
RigFrame?       LatestFrame       { get; }   // Volatile.Read — null until first tick
Func<RigFrame?> GetFrameDelegate()            // delegate for IDmxService and Stage controls
```

- `_latestFrame` is updated via `Volatile.Write` after each `IRigService.Render` call
- `StageControl` and all fixture cards receive the delegate at construction and poll it at ~30 Hz
- No control reads from `IDmxService`, `DmxUniverse`, or raw DMX bytes for display purposes

A separate `RigPreviewService` class was considered but not created — `AuroraSessionService` already owns `_latestFrame` and a thin wrapper would add no value.

---

### Audio UI Adapter — `AudioUiSampler`

Throttled polling adapter over `IAudioService` for display-only consumers.

- Polls at ~15 Hz — sufficient for UI display; does not need every audio frame
- Marks snapshot stale if `CapturedAt` is older than threshold (~500 ms)
- Consumers: `AuroraTitleBar` VU meter + status indicators, `AudioPage`
- `AuroraSessionService` reads `IAudioService.Latest` directly each tick — it does not use `AudioUiSampler`

```csharp
internal sealed class AudioUiSampler
{
    AudioSnapshot? Latest { get; }
    // Null when no snapshot received or snapshot is stale.
}
```

---

## Threading

```
UI thread (~30 Hz)
    AuroraSessionService.OnTick()
        IAudioService.Latest            → AudioSnapshot?
        IShowService.Tick(context)      → RigIntent
        merge manual overrides
        IRigService.Render(intent)      → RigFrame
        Volatile.Write(_latestFrame)

Audio thread (~86 Hz)
    IAudioService publishes AudioSnapshot via Volatile.Write

DMX thread (~44 Hz)
    IDmxService calls Func<RigFrame?> delegate
    DmxRenderer maps RigFrame → DmxUniverse
    transport.TrySend(universe)

UI components (DispatcherQueueTimer)
    StageControl    polls AuroraSessionService.LatestFrame  (~30 Hz)
    AudioUiSampler  polls IAudioService.Latest              (~15 Hz)
```

**Thread safety rules:**
- `_latestFrame` — single writer (UI thread via `Volatile.Write`); multiple readers (`Volatile.Read`). No lock needed.
- `IAudioService.Latest` — written by audio thread (`Volatile.Write`); read by UI thread and `AudioUiSampler`.
- `IShowService`, `IRigService` — called only from the UI thread. No locking required.
- `IDmxService` loop — background thread; accesses only immutable `RigFrame` via delegate.

---

## Time Scale

`AuroraSessionService.SetTimeScale(float scale)` forwards to `IShowService.SetTimeScale(scale)`.

Accelerates show-time progression (look generation intervals, transition timing, motion speed) for Vibes and Studio page authoring. DMX output rate is unaffected.

Must be reset to `1.0` before live show operation. The Live page never exposes a time scale control.
