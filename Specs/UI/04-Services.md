# Aurora.UI — Services

Internal services owned by Aurora.UI. All are created in `App.xaml.cs` and injected where needed. See `Specs/UI/03-Architecture.md` for threading model and composition root wiring.

---

## AuroraSessionService

Owns the 30 Hz tick loop and all runtime coordination. See `Specs/UI/03-Architecture.md` for the full per-tick sequence, manual override merge behavior, and threading rules.

**Key owned concerns:**
- Tick loop lifecycle (`Start()` / `Stop()` — synchronous; the loop is a `DispatcherQueueTimer`, so there is nothing to await)
- `ShowContext` assembly each tick
- `IShowService.Tick` → `IRigService.Render` call chain
- Manual override merge for Rig page
- `LatestFrame` publication (Volatile.Write)
- `Func<RigFrame?>` delegate for `IDmxService`
- Time scale forwarding to `IShowService`

---

## AudioUiSampler

Throttled polling adapter over `IAudioService`.

**Poll rate:** ~15 Hz (via `DispatcherQueueTimer`).

**Stale detection:** marks snapshot as stale if `IAudioService.Latest.CapturedAt` is older than a threshold (e.g. 500 ms). Consumers should check `AudioUiSampler.Latest` for null rather than relying on stale data.

**Consumers:** AudioPage, status bar BPM/energy display. Not used by `AuroraSessionService` — that reads `IAudioService.Latest` directly.

---

## Non-Services

These are **not** separate services in Aurora.UI:

- **Rig preview store** — there is no `RigPreviewService`. `AuroraSessionService` already owns `_latestFrame` and publishes it as `LatestFrame` / `GetFrameDelegate()`; a wrapper around a single Volatile field would add no value. Stage controls and fixture cards take the delegate directly. See `Specs/UI/03-Architecture.md`.
- **Manual fixture values** — held by `RigFixtureViewModel` on the Rig page; injected into `AuroraSessionService` by reference when manual mode is active. No separate service.
- **Profile libraries** — owned by Aurora.Show (`IShowService` exposes what UI needs). Aurora.UI does not handle profile objects directly except on Studio page, where temporary session overrides are constructed from operator input and held in `AuroraSessionService`. These overrides are not persisted and do not modify the Vibe catalog.
- **Vibe catalog** — `IShowService.GetPhases()` and `IShowService.GetVibesForPhase()` are the only UI-facing access points. Aurora.UI does not hold or modify catalog data.
- **DMX output mode** — there is no mode enum. The session layer constructs the appropriate `RigIntent` directly (show output, manually-overridden output, or all-dark). See `Specs/UI/03-Architecture.md`.
- **Atmosphere profile selection** — held by Aurora.Show (`EffectsEngine`, specifically), not by the session layer. The Live page's Fog/Haze card calls `IShowService.SetAtmosphereProfile` and reads `ShowStatus.AtmosphereProfileId` back; Aurora.UI keeps no copy. Tempting to put here because the card is a UI surface and the operator owns the value, but the selection has to be re-emitted into `RigIntent` on every tick, which is Show's job — a UI-held copy would mean the session layer writing fixture intent of its own, which nothing else in Aurora does. See `Specs/03-Show.md`, "Atmosphere".
