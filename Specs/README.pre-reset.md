# Aurora — Specifications Index

Start here. This file tells you which documents describe Aurora **as it is built**, which describe **approved work not yet built**, and which are **history**. It does not repeat their content.

`master` is the implementation baseline. The experimental branch `arch/vibe-show-unification` is retained as history only; its documents and code are not requirements.

## 1. Document status

| Status | Meaning | How to use it |
|---|---|---|
| **Authoritative** | Describes the intended design and contracts (or approved requirements) the code is held to | Follow it. If the code disagrees, flag the discrepancy (section 2); do not decide silently which one is right. |
| **Active planning** | Approved work that is not implemented | A plan, not behavior. It never overrides an authoritative spec until the work is built and that spec is amended. |
| **Historical** | A completed study, experiment, investigation, baseline or measurement | Context and rationale only. Never a requirement. Its own "Status" line describes the day it was written and may be stale. |
| **Design guidance** | The Architecture Design Charter, kept **outside this repository** | Shapes new design. Not an implementation specification, and it does not override implemented specs. Its unresolved Show ideas are not requirements. |

## 2. What establishes what (and what to do when sources disagree)

Each kind of source answers a different question. There is no ranking that lets one silently overrule another.

| Source | Establishes |
|---|---|
| **`CLAUDE.md`** | Development workflow and navigation: how to work in this repository and where to look. It is **not** the source of architectural truth, even though it summarizes some of it for convenience. |
| **Current `master` source code and tests** | **Implemented behavior**: what Aurora actually does today. |
| **`00-Stable-Truths.md`, `02-Architecture.md` and the subsystem specifications** (`03`-`08` and their domain folders) | **Intended design and contracts**: layer boundaries, the DTO chain (`AudioSnapshot → RigIntent → RigFrame → DmxUniverse`), naming, behavior the code is expected to meet. Within a subsystem, a detail file refines its overview, a file that names itself the source of truth wins for type definitions (`Audio/05-Models.md`, `Rig/02-Models.md`), and a stage document governs only what it explicitly supersedes (for example `Audio/09-Stage1-Foundation.md` for capture, time and availability). |
| **`Fixtures/*-Extraction.md`** and the L2600 behavioral model | Hardware facts for each device. |
| **Active plans** | **Future work**, until it is implemented and the relevant specification is amended. A plan never describes current behavior and never overrides a specification. |
| **Historical documents** | Reference material: context, rationale, measurements. **Never active requirements.** Their own "Status" lines describe the day they were written. |
| **The Architecture Design Charter** (external) | Design guidance. Not an implementation specification. |

**When the implementation and a specification disagree, flag the discrepancy; do not resolve it silently by deciding that one source outranks the other.** Say what each source says, where (file and line), and which looks stale or wrong, then let the maintainer decide whether to fix the code or amend the specification. The same applies when two documents disagree. Section 6 lists the discrepancies known today.

**`master` and the experimental branch.** Current `master` is the baseline for all of the above. The branch `arch/vibe-show-unification` is retained as history only; its documents and code are not requirements and are not consulted to settle a question about `master`.

**Implemented versus proposed.** A document that says "nothing here is implemented", "proposal" or "plan" is a proposal even if it is old; a document marked implemented is only as current as its last commit. Check the code (`git log -- <file>` shows when a document last changed).

## 3. Authoritative specifications

| Subsystem | Overview | Detail | Notes |
|---|---|---|---|
| Product and principles | [01-Product-Model](01-Product-Model.md), [00-Stable-Truths](00-Stable-Truths.md) | | Party model, Vibes; the stable architectural truths |
| System architecture | [02-Architecture](02-Architecture.md) | | Runtime flow and threading. The `IShowService` member list is known to be stale. |
| Show | [03-Show](03-Show.md) | [Show/01-Architecture](Show/01-Architecture.md), [02-Models](Show/02-Models.md), [03-Engines](Show/03-Engines.md), [07-Profiles](07-Profiles.md) | Mechanism complete, not operationally calibrated. Describes `master`, including the Conductor and experimental Characters. |
| Audio | [04-Audio](04-Audio.md) | [Audio/01-Architecture](Audio/01-Architecture.md), [02-EnergyPath](Audio/02-EnergyPath.md), [03-RhythmPath](Audio/03-RhythmPath.md), [04-Verification](Audio/04-Verification.md), [05-Models](Audio/05-Models.md), [06-Tests](Audio/06-Tests.md), [07-App](Audio/07-App.md), [09-Stage1-Foundation](Audio/09-Stage1-Foundation.md) | Stage 1 (capture, timing, epoch, journal) is complete for Aurora's intended use. `Audio/09` supersedes older capture and timing statements. |
| Rig | [05-Rig](05-Rig.md) | [Rig/01-Architecture](Rig/01-Architecture.md), [02-Models](Rig/02-Models.md), [03-Coloring](Rig/03-Coloring.md), [04-Renderers](Rig/04-Renderers.md), [05-Validation](Rig/05-Validation.md), [06-Tests](Rig/06-Tests.md), [07-Laser](Rig/07-Laser.md) | |
| DMX | [06-Dmx](06-Dmx.md) | [Dmx/01-Architecture](Dmx/01-Architecture.md), [02-Universe](Dmx/02-Universe.md), [03-Transport](Dmx/03-Transport.md), [04-SenderLoop](Dmx/04-SenderLoop.md), [05-Mappers](Dmx/05-Mappers.md), [06-Tests](Dmx/06-Tests.md) | Six tests are documented skipped stubs. |
| UI | [08-UI](08-UI.md) | [UI/00-Design-System](UI/00-Design-System.md), [01-Interaction-Language](UI/01-Interaction-Language.md), [02-Shell](UI/02-Shell.md), [03-Architecture](UI/03-Architecture.md), [04-Services](UI/04-Services.md), [05-Pages](UI/05-Pages.md) | |
| Fixtures (hardware) | [Fixtures/README](Fixtures/README.md) | one extraction or behavioral-model file per device | Manuals are git-ignored; see section 7 |

**The 32-Vibe catalog.** [Planning/Aurora-32-Vibe-Catalog-V1](Planning/Aurora-32-Vibe-Catalog-V1.md) describes the catalog implemented on `master` (live source: `Aurora.Show/Catalog/Vibes/`). It is **implemented and validated by automated tests, but not physically validated on the rig**: it is a testable catalog, not a tuned one. It lives in `Planning/` for now and is treated as current for `master`, not as history.

## 4. Active planning

| Document | Status |
|---|---|
| [Audio/11-Stage2-Plan](Audio/11-Stage2-Plan.md) | Approved; nothing implemented. Checkpoints C0-C4. C0 integrates with the existing `master` Show through a narrow, replaceable boundary. |

## 5. Historical reference

None of these is a requirement. All are in `Planning/` unless noted. Several "Status" lines are stale (they describe the day of writing): `Show-Architecture-Review` ("nothing implemented", though the S1-S5b work was later built), `Creative-Architecture-Implementation-Baseline` ("S1 has not started"), `Engine-Requirements` ("not yet implementation-authorized"), `Pixel-Bar-Engine-Integration-Plan` (M4 "uncommitted").

| Family | Documents |
|---|---|
| Engine program (M0-M11, completed; **not validated end to end**) | `Aurora-Engine-Requirements`, `Aurora-Engine-Implementation-Plan`, `Aurora-Architecture-Review`, `Aurora-Pixel-Bar-Engine-Integration-Plan`, `Aurora-Choreography-Evolution-Plan` (M0-M2 built; the rest is an unimplemented original plan), `Aurora-Integration-Test-Plan` (prepared, never executed) |
| Show composition experiment (superseded on the experimental branch) | `Aurora-Creative-Architecture-Roadmap`, `Aurora-Creative-Composition-Architecture`, `Aurora-Creative-Architecture-Implementation-Baseline`, `Aurora-Creative-Composition-P0-Results`, `Aurora-Pre-Composition-Director-Baseline`, `Aurora-Show-Architecture-Review`, `Aurora-Luminance-Coordination-Study`, `Aurora-S5a-Wall-Atmosphere-Prototype` and `Aurora-S5b-Curtain-Atmosphere-Prototype` (implemented in simulation, not yet seen in a room) |
| Studies and records | `Aurora-Stage-Layout-Assessment` (its decision, that the Stage stays fixed-pixel, is recorded only here and in memory), `Aurora-Fixture-Capability-Gap-Assessment`, `Aurora-Fixture-Creative-Capability-Matrix`, `Aurora-Vibe-Redesign-Audit`, `Aurora-Legacy-32-Vibe-Catalog-Record` |
| Audio measurement records | [Audio/08-Stage0-Baseline](Audio/08-Stage0-Baseline.md) (the Stage 2 comparison reference), [Audio/10-Stage1-Benchmarks](Audio/10-Stage1-Benchmarks.md) |

## 6. Known documentation drift (not yet corrected)

- `02-Architecture.md`: the `IShowService` member list is stale. `Show/01-Architecture.md`: the `Plan` signature does not match the code. `07-Profiles.md` and `Show/02-Models.md`: records other than Stage and `GeneratedLook` have not been audited against the code. (From `BACKLOG.md`, "Spec drift".)
- `Audio/04-Verification.md` names 119 test cases; 7 are not in `Aurora.Audio.Tests`, including `Process_HalfTimeKicks_DisambiguatesTo128`.
- `04-Audio.md` tells Show to use the `BeatCount` delta and never poll `IsBeat`; the `master` Show polls `IsBeat`. Audio Stage 2 C0 addresses this.
- `Fixtures/README.md` lists manuals (LPC1218, ADJ Saber Spot, Ehaho L2600) that are not present on this machine.

## 7. Assets that exist only on this machine

`Specs/Screenshots/` (about 224 MB, 203 files) and the fixture PDFs in `Specs/Fixtures/` are **git-ignored and untracked**. They exist only on this PC. **Back them up outside git before any move, reorganization or cleanup**; deleting them loses them for good. `Aurora Icon/Aurora Icon.psd` may be the only copy of that source art (the other icon files are duplicated in the tracked `Aurora.UI/Assets/AppIcon`).

## 8. References that must survive archiving `Planning/`

Source and spec files point at these documents by path. When any is moved, update the reference (comment-only for code) in the same commit. Cross-links between the Planning documents themselves (about 54) must be rewritten too.

| Planning document | Referenced from |
|---|---|
| `Aurora-Engine-Implementation-Plan` | `Aurora.Show/Catalog/Profiles/StageProfiles.cs:4`, `Aurora.Show/Models/Profiles.cs:128`, `Aurora.Show/Models/ShowDirectorModels.cs:36`, `Aurora.Show.Tests/StageEngineTests.cs:7`, `Aurora.Show.Tests/ColorEngineProgressionTests.cs:8`, `07-Profiles.md:340`, `Show/02-Models.md:40`, `Show/03-Engines.md:41` |
| `Aurora-Legacy-32-Vibe-Catalog-Record` | `StageProfiles.cs:5`, `Aurora.Show/Catalog/Vibes/SunsetVibes.cs:7`, `MoonlightVibes.cs:5`, `Aurora.Show.Tests/CatalogV1Tests.cs:6` |
| `Aurora-32-Vibe-Catalog-V1` | `Aurora.Show/Catalog/Vibes/MoonlightVibes.cs:4`, `AfterglowVibes.cs:6`, `StarboundVibes.cs:5`, `SunsetVibes.cs:6` |
| `Aurora-S5a-…` and `Aurora-S5b-…` prototypes | `Show/01-Architecture.md:331` and `:335` |
| `Specs/Screenshots/` | named in `Aurora-Choreography-Evolution-Plan`, `Aurora-Show-Architecture-Review` and a comment in `Aurora.Show.Tests/Measurement/P0Runner.cs` |

References to the authoritative specs (for example `Specs/Rig/07-Laser.md` or `Specs/Fixtures/*` from Rig and DMX code) are unaffected.

## 9. Keeping this index honest

When a document changes status (a plan is implemented, a study is superseded), update its row here in the same commit. A new document gets a row on the day it is added.
