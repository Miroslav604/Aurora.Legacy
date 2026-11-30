# Real-music benchmarking

Benchmarks the production Audio pipeline against music you supply, using **your annotations as ground truth**. The
detectors' own output is never used as truth. Audio files stay local: `audio/` and `reports/` are git-ignored.

```
RealMusic/
  audio/          ← your WAV files (ignored by git — never commit copyrighted audio)
  annotations/    ← ground truth, one set per track, named after the WAV (committable if you wish)
  reports/        ← generated Markdown reports (ignored by git)
```

## 1. Add a track

Copy `my-track.wav` into `audio/`. Any sample rate and channel count; 16/24/32-bit PCM or float. Convert other formats
to WAV first. Short excerpts (60–180 s) are enough and run far faster than real time.

## 2. Annotate it (pick the cheapest that is true for the track)

**Constant tempo (most dance music).** `annotations/my-track.json`:

```json
{ "bpm": 128.0, "firstBeatSeconds": 0.352, "notes": "club mix, 4/4, steady" }
```

`firstBeatSeconds` must be the time of a real beat (a kick), found by ear or in an editor — not read off the analyser.
Optional tempo changes (the grid continues phase-continuously from the last beat before each change):

```json
{ "bpm": 126.0, "firstBeatSeconds": 0.40, "tempoChanges": [ { "atSeconds": 96.0, "bpm": 132.0 } ] }
```

**Variable tempo or live drums.** `annotations/my-track.beats.txt` — one beat time in seconds per line (an Audacity or
Sonic Visualiser label export works: the first column is read, the rest ignored). Explicit beats take precedence over
the JSON.

**Optional percussion** — same text format, one onset time per line:
`my-track.kick.txt`, `my-track.snare.txt`, `my-track.hat.txt`. Only annotated kinds are scored. Downbeats, if you want
them recorded for later stages: `my-track.downbeats.txt`.

Tip for accurate beat times: in Audacity, enable *Label Track → Add label at selection* while playing and tapping
`Ctrl+B` on each kick, then nudge labels onto the transient on the waveform and *Export Labels*.

## 3. Run

```
dotnet run --project Aurora.Audio.Bench -- real
```

It replays every `audio/*.wav` that has annotations through the production pipeline (ideal and 10 ms capture
patterns), prints the report and writes it to `reports/`. Re-running on the same files and annotations gives identical
numbers (the replay is deterministic). Tracks without annotations are skipped with a message saying what to add.

## What is reported

For each track: published-BPM accuracy (exact / half / double / other / inactive shares, time to first sustained
correct BPM, time to first `Tempo = Locked`), beat-timing bias and scatter against your beat times, drift, and — for
annotated kinds — percussion precision/recall with delay. Tolerances are fixed in `Metrics.Config` and are not tuned
per track.

## Synthetic fixtures remain the regression baseline

Real music supplements the generated scenarios (`dotnet run --project Aurora.Audio.Bench -- bench`); it does not
replace them, because it cannot be committed and depends on annotation quality.
