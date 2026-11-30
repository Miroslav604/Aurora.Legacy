# Aurora.Show — Internal Models

Internal types owned by `ShowDirector`. These types do not cross the Show→Rig boundary. Boundary types (`RigIntent`, `FixtureIntent`, `ColorPalette`, all profile types) are defined in `Specs/07-Profiles.md` and `Specs/Rig/02-Models.md`.

---

## ColorLook and StageLook

Color and Stage are independent layers (M10). Each keeps its own current and next look, is blended on its own clock, and is regenerated on its own cadence; `ShowDirector` merges them into one frame each tick. This replaced the single `GeneratedLook` that carried both and was blended on one shared clock.

```csharp
internal sealed record ColorLook
{
    public ColorPalette   Palette     { get; init; }
    public float          SeedHue     { get; init; }
    // The ColorEngine seed this look was generated from, so preview surfaces can
    // simulate future looks forward from it.
    public DateTimeOffset GeneratedAt { get; init; }
}

internal sealed record StageLook
{
    public StageComposition Stage       { get; init; }
    public DateTimeOffset   GeneratedAt { get; init; }
}
```

A Stage look stores **roles, not colours**: each colour-weighted fixture's palette role is rolled when Stage composes (`StageFixtureState.Role`) and holds for as long as that composition does. The colour a fixture shows is resolved at frame time, against whichever palette is live — so a new palette changes what a role looks like and never which role a fixture wears, and a new composition never re-rolls the palette. Neither layer is pre-assembled into a `RigIntent`: the merge interpolates per fixture and must handle fixtures that change active state between the two compositions.

ColorEngine and StageEngine still run once per look of their own layer, not once per tick.

---

## StageComposition

Output of `StageEngine` for one look. There is no group concept anywhere in this type — every
fixture is sampled independently from its own authored `StageFixtureRules` (see
`Specs/07-Profiles.md`). Replaced the pre-M2 group-keyed composition (`StageGroupState`, keyed by
`GroupId`, resolved per fixture at read time by a hardcoded priority array) — see
`Specs/Planning/Aurora-Engine-Implementation-Plan.md`, M1/M2, for why.

```csharp
internal sealed record StageComposition
{
    public IReadOnlyDictionary<Guid, StageFixtureState> Fixtures { get; init; }
    // Keyed by fixture Id. A fixture absent from this map is inactive — there is no implicit
    // default participation and no group that could "claim" it instead.
}

internal sealed record StageFixtureState
{
    public bool  IsActive  { get; init; }
    public float Intensity { get; init; } = 1f;   // [0..1]
    // Sampled (or taken directly, for Fixed) from this fixture's own StageFixtureRules —
    // never shared with any other fixture except through an explicit Coordination reference.

    public ColorWeights                ColorWeights { get; init; }
    public PaletteRole                 Role         { get; init; }
    // Rolled from ColorWeights when the composition is planned; unused by a fixture with LensRoles.
    public IReadOnlyList<PaletteRole>? LensRoles    { get; init; }
    // Carried directly from this fixture's own rules — no spatial distribution concept exists.
}
```

---

## ShowDirector Internal State

`ShowDirector` owns the following mutable state. These fields are private — no sub-type is formally defined.

- **Active phase and vibe** — current `PartyPhase` and `vibeId`
- **Resolved profiles** — five direct profile references, resolved once when the active vibe changes
- **Current / next Color look** — `ColorLook?`; null until the first look is generated after startup; the next is generated ahead of time
- **Current / next Stage look** — `StageLook?`; the same, for Stage
- **Transition progress** — one `[0..1]` blend position per layer (Color's, Stage's); 0 when that layer is not transitioning. While the two are linked they are one clock and always equal
- **Linkage and forced-blend flags** — whether Stage rides Color's clock, and whether a forced blend is in flight on each layer (a held Spider arm is released only when none is)
- **Active effects** — set of currently-applied `LiveEffectType` values with their remaining durations
- **Time scale** — current multiplier for show-time progression; 1.0 = real-time
- **Atmosphere profile** — the operator's current `AtmosphereProfile` selection; starts at `Off`. Held by
  `EffectsEngine`, the same as Active effects above — refined 2026-09-27, see `Specs/Show/03-Engines.md`,
  "EffectsEngine"

**The atmosphere profile is state, not a look.** It is deliberately *not* a field on a Color or Stage look, and
is not blended, interpolated, or regenerated at a transition. A look is what the rig expresses at one
transition point; haze is what the room is holding across all of them — the room integrates it over
minutes, so a value that changed with every look would be meaningless. It is also not touched by time
scale: accelerating show time must not accelerate haze, because the room's physics do not accelerate with
it. See `Specs/03-Show.md`, "Atmosphere".
