# Specs.Reference — frozen pre-reset specifications

**Status: FROZEN REFERENCE. Not current. Not requirements.**

This directory is the complete content of the old `Specs/` tree as it stood at commit `ba308b7` (git tag `specs-pre-reset`). The authoritative specifications now live in [`../Specs/`](../Specs/README.md).

## What changed during the reset

- Every document here is **unchanged**, with one exception: the old index `README.md` was renamed to `README.pre-reset.md` (content identical) so that this notice can be the `README.md` of the directory.
- Three files were **added** by the reset: this `README.md`, `MIGRATION-MAP.md` and `Assets/MANIFEST.md`. Nothing else was added or edited.

## How to read these documents

- Paths written as `Specs/...` inside these documents mean **this directory**. Read `Specs/05-Rig.md` as `Specs.Reference/05-Rig.md`.
- They may contain errors and stale statements. Known disagreements with the code are recorded in [`../Specs/Discrepancies.md`](../Specs/Discrepancies.md). Many "Status" lines describe the day a document was written, not today.
- They describe `master` as it was, including the experimental Conductor and Character system. The branch `arch/vibe-show-unification` is history, not approved architecture.
- Show, Vibes, Profiles and UI are open for reconsideration. Treat those documents as a description of what exists, not a statement of what should exist.
- **Never cite a document here as a requirement.** For the current specification of a topic, start at [`../Specs/README.md`](../Specs/README.md) and [`MIGRATION-MAP.md`](MIGRATION-MAP.md).

## Local assets

`Screenshots/` and `Fixtures/*.pdf` are git-ignored and exist only on the machine that holds them. [`Assets/MANIFEST.md`](Assets/MANIFEST.md) lists them with sizes and SHA-256 hashes so a copy can be verified.

On a machine that had these files at the old paths (`Specs/Screenshots`, `Specs/Fixtures/*.pdf`), git does not move ignored files when it pulls the reset. Move them by hand:

```
mv Specs/Screenshots Specs.Reference/Screenshots
mv Specs/Fixtures/*.pdf Specs.Reference/Fixtures/
```

The old ignore patterns are kept, so nothing shows up as untracked in the meantime.
