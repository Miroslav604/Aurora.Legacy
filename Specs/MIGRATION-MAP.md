# Migration map — old `Specs/` to new `Specs/`

Where each pre-reset document stands. Every document below is in this directory unchanged. "Promoted" means a reviewed replacement exists in `../Specs/`; until then the old document is a reference only, not a requirement, and may contain known errors (see `../Specs/Discrepancies.md`).

Source-code comments and `BACKLOG.md` that cited `Specs/<path>` were redirected mechanically to `Specs.Reference/<path>` in the reset commit. They are repointed to a new specification when that specification is promoted.

| Old path | Status after the reset | Notes |
|---|---|---|
| `README.md` | Renamed `README.pre-reset.md` (content identical) | Replaced by `../Specs/README.md` |
| `00-Stable-Truths.md`, `01-Product-Model.md` | Not yet promoted | To be replaced by a new Product Vision |
| `02-Architecture.md` | Not yet promoted | To be replaced by a new Architecture |
| `03-Show.md`, `07-Profiles.md`, `Show/` | Open for reconsideration | Nothing promoted |
| `04-Audio.md`, `Audio/` | Not yet promoted | Stage 1 complete; Stage 2 plan promoted (below) |
| `Audio/11-Stage2-Plan.md` | **Active copy in `../Specs/Audio/`** | This copy is frozen and identical except that the active copy carries a migration note |
| `05-Rig.md`, `Rig/` | Next to be promoted | Known errors logged |
| `06-Dmx.md`, `Dmx/` | Next to be promoted | Known errors logged |
| `Fixtures/` | Promoted with Rig and DMX | Measured and empirical facts must be preserved verbatim |
| `08-UI.md`, `UI/` | Open for reconsideration | Current layout is implemented behavior, not a requirement |
| `Planning/` | Historical | Studies, plans and records. Several cite code; none is a requirement |
| `Screenshots/` | Local, git-ignored | See `Assets/MANIFEST.md` |

## Promotion order

1. Product Vision and Architecture (new documents)
2. Rig, then DMX, with the hardware references
3. Audio
4. Show, Vibes, Profiles and UI, after a separate architectural review

When a subsystem is promoted: update this table, repoint the code and documentation references for that subsystem, and close the matching entries in `../Specs/Discrepancies.md`.
