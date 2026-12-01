# Aurora.Legacy

Read-only snapshot of Aurora as it was at the architecture reset: the Aurora repository tag
`aurora-pre-architecture-reset-2026-11-15` (commit `b69f551`, 2026-11-15). This is the "-1" generation.

- Every project of that baseline is here and builds: `dotnet build Aurora.Legacy.slnx -p:Platform=x64`
  (Audio, Audio.App, Audio.Bench, Rig, Dmx, Show, UI and their tests).
- `Specs/` holds the specifications as they stood at that tag (formerly `Specs.Reference/`).
  `Specs/Screenshots/` and `Specs/Fixtures/*.pdf` are deliberately NOT in Git. They may exist on a machine
  as a local reference; they are not required to build.
- Rig and Dmx are the pre-reset versions, not the current ones in `Aurora`.
- Do not edit. Copy code out into `Aurora` when promoting it; never move it.
- `Aurora.Audio.Bench.Historical` in the `Aurora` repository compiles `Aurora.Audio` from here by file link.
- The generation before this one is `Aurora.OldLegacy` (code from Feb to May 2026).

Required layout: clone `Aurora.Legacy` next to `Aurora` (the build and one UI test in `Aurora` depend on it). `Aurora.OldLegacy` is optional; nothing depends on it.
