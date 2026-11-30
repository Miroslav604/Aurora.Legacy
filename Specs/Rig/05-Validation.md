# Aurora.Rig — Validation

Aurora.Rig distinguishes two validation modes with different failure policies:

- **Authoring-time validation** (`IRigValidator`) — runs at startup before the session begins. Detects structural problems in `RigDefinition`. On failure: session does not start; operator is shown the error list.
- **Render-time validation** — runs inside `RigService.Render` on every tick. Detects missing profiles and unknown families at runtime. On failure: that fixture produces a dark frame and a warning; the rest of the rig continues rendering.

---

## IRigValidator

```csharp
public interface IRigValidator
{
    RigValidationResult Validate(RigDefinition rig, IFixtureProfileStore profiles);
}
```

`RigValidator` is the default implementation. It is injected into `RigService` at construction.

---

## RigValidationResult

```csharp
public sealed record RigValidationResult
{
    public bool IsValid { get; init; }
    // True only when Errors is empty.

    public IReadOnlyList<RigValidationError> Errors { get; init; }
}

public sealed record RigValidationError
{
    public string Message   { get; init; }
    public Guid?  FixtureId { get; init; }  // null for rig-level errors
}
```

`IsValid` is always `true` when `Errors` is empty. There are no warnings — only errors that block session start.

---

## Validation Rules

All rules produce **errors** (not warnings). Any error causes `IsValid = false` and blocks session start.

### Rig-level rules

| Rule | Condition | Error message contains |
|---|---|---|
| No fixtures | `rig.Fixtures` is null or empty | `"no fixtures"` |
| Duplicate fixture ID | Two fixtures share the same `Guid` | `"Duplicate"` |
| Overlapping DMX addresses | Two fixtures' channel ranges overlap in the same universe | `"overlapping"` |

### Per-fixture rules

| Rule | Condition | Error message contains |
|---|---|---|
| Unknown profile | `ProfileId` not found in `IFixtureProfileStore` | `"unknown ProfileId"` |
| Wrong universe | `Universe != 1` | `"Universe"` |
| Invalid start address | `StartAddress < 1` or `StartAddress + ChannelCount − 1 > 512` | `"address"` |

### Notes

**Overlapping address detection:** For each pair of fixtures in the same universe, check whether their channel ranges intersect. Ranges are `[StartAddress, StartAddress + ChannelCount − 1]` (1-based, inclusive). The channel count comes from the fixture's profile. If the profile is not found, the overlap check is skipped for that fixture (the unknown-profile error is already raised).

**Empty rig:** An empty fixture list is an error. A rig must have at least one fixture to be valid.

**Duplicate IDs:** `Guid.Empty` counts as a valid (if unusual) ID. The duplicate check compares ID values — if two fixtures share the same non-empty GUID, that is an error.

**Atmosphere adds no validation rules.** The existing rules cover it as-is: `Haze` at 510 occupies
510–511, which passes the start-address rule (`510 + 2 − 1 = 511 ≤ 512`) and cannot overlap the light
block at 10–283. Nothing about the family needs a new check, and a "this profile has no capabilities"
rule would be wrong — `SupportsAtmosphere` is exactly what makes that capability set deliberate rather
than broken (`Specs/Rig/02-Models.md`).

**What validation still cannot see, and why it matters more here.** The validator checks the *spec*'s
addresses against each other, never against the DIP switches on the hardware. For a light fixture a
mismatch is loud — a wash fed spider data goes berserk. For the Z-350 it is quiet and misleading: an
unpatched or mis-addressed unit in DMX mode sits at CH1 = 0, CH2 = 0, which is **pump off with the fan
audibly running at 20%**. A warm machine making noise and no haze looks like a hardware fault rather
than a patching error. This is a commissioning concern (`BACKLOG.md`, "Commission the hazer"), not
something software can detect.

---

## Authoring vs. Runtime Failure Policy

| Scenario | Mode | Policy |
|---|---|---|
| Rig fails `IRigValidator.Validate` | Authoring | Session does not start; show errors to operator |
| Profile missing at render time | Runtime | Dark frame + `RigRenderWarning`; continue rendering other fixtures |
| No renderer for a family | Runtime | Dark frame + `RigRenderWarning`; continue |
| Renderer throws exception | Runtime | Dark frame + `RigRenderWarning`; continue |

**Authoring failures are hard.** A rig that fails validation should never enter a live session. The validator is called by the App Host (Aurora.UI) at startup, before beginning a live session.

**Runtime failures are soft.** A single fixture that can't render must not crash the show. The session layer can inspect `IRigService.LastRenderWarnings` after each tick for diagnostic display.

---

## RigService Warning Collection

`RigService.LastRenderWarnings` exposes the warnings from the most recent `Render` call:

```csharp
public IReadOnlyList<RigRenderWarning> LastRenderWarnings { get; }
```

Each warning corresponds to one fixture that fell back to dark during the last render. The list is replaced (not accumulated) on each `Render` call. It is empty when all fixtures rendered cleanly.

Aurora.UI should surface persistent warnings to the operator — a fixture that is consistently dark due to a missing profile is a configuration problem, not an expected state.
