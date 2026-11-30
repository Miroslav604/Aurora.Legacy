# Aurora.Audio — Stage 0 Baseline: Measurement and Test Infrastructure

Stage 0 of the Audio redesign replaces assumptions with measurements. It adds tooling that drives the **production**
pipeline deterministically, measures it against sample-accurate ground truth, and characterises the defects found in the
audit. **No production behaviour was changed** (one behaviour-preserving extraction, below). This document records the
tooling, the method, and the baseline results every later stage will be compared with.

Status: baseline captured on one machine (Windows 11, USB speakers, 48 kHz shared-mode mix). Numbers marked
*(measured)* come from code runs here; *(calculated)* from constants; *(inferred)* from reading code; *(unknown)* not
established. Synthetic results are exactly repeatable; WASAPI results are per machine.

---

## 1. Tooling

### 1.1 The one production change

`AudioService` used to contain the capture-independent half of the system — sample buffering, hop timestamping and the
whole DSP chain — inside its WASAPI callback methods, so nothing could run it without a device. That code was moved,
unchanged, into `Aurora.Audio/AudioPipeline.cs` (`internal`):

| Moved verbatim | Now in |
|---|---|
| `OnDataAvailable` buffering + `DrainCaptureBuffer` | `AudioPipeline.PushSamples` / `DrainCaptureBuffer` |
| `ProcessFrame` (all component calls, snapshot build) | `AudioPipeline.ProcessFrame` |
| Component construction in `StartAsync` | `AudioPipeline` constructor |

`AudioService` still owns the WASAPI capture, `ConvertToMono` (now `internal static`), the snapshot store and the event
bus; per processed hop it receives the snapshot through a callback, writes the store and dispatches events exactly as
before. Other edits: `InternalsVisibleTo("Aurora.Audio.Bench")`, a doc-comment reference. **Equivalence is tested**:
`Replay_ThroughTheExtractedPipeline_MatchesTheOriginalProcessingChain` replays a signal through the new pipeline and
through the test-suite's pre-extraction copy (`PipelineHarness`) and requires identical beats, BPM, reliability,
energy, transient and kick results on every frame; all 126 pre-existing Audio tests are unchanged and pass.
One negligible difference: a new `AudioPipeline` is created per `StartAsync`, so the (<512-sample) leftover of the
capture buffer is no longer carried across a stop/start.

### 1.2 Projects and files

```
Aurora.Audio/AudioPipeline.cs            extracted production pipeline (internal)
Aurora.Audio.Bench/                      NEW — measurement tool (console), never shipped, nothing depends on it
  Signals/   Prng, Voices, TempoMap, ScoreBuilder, Scenarios, GroundTruth   synthetic references + ground truth
  Replay/    PacketPlan, ReplayRunner                                       capture simulation → production pipeline
  Measure/   Metrics, Stats, ConsumerSim, FftProbe, BenchReport             scoring and report generation
  Experimental/ EventJournal, BeatGridModel, ContractSim                    models of the proposed future contracts
  Wasapi/    WasapiProbe                                                    loopback feasibility probe (isolated)
  RealMusic/ RealMusicRunner, README.md, .gitignore                         local WAV benchmarking (audio never committed)
  Program.cs                                                                bench | inspect | contracts | wasapi | watch | real | list
Aurora.Audio.Tests/Stage0/               74 new tests (the existing 126 are untouched)
  SyntheticSignalTests, ReplayHarnessTests, MeasurementTests,
  BaselineCharacterizationTests, ContractModelTests, ToolingSmokeTests
```

### 1.3 Commands

```
dotnet run -c Release --project Aurora.Audio.Bench -- bench [--quick] [--out report.md]   # synthetic catalogue, full report
dotnet run --project Aurora.Audio.Bench -- inspect full-128                               # one scenario, 2-second rows
dotnet run --project Aurora.Audio.Bench -- contracts                                      # experimental delivery-contract models
dotnet run --project Aurora.Audio.Bench -- wasapi [--seconds 4]                           # loopback probe (plays only silence / −50 dBFS tone)
dotnet run --project Aurora.Audio.Bench -- watch 30                                       # interactive: unplug/switch the output meanwhile
dotnet run --project Aurora.Audio.Bench -- real                                           # your WAV files vs your annotations (RealMusic/README.md)
dotnet test Aurora.Audio.Tests --filter "FullyQualifiedName~Stage0"                       # the Stage 0 tests
```

The full catalogue (26 scenarios, 20–68 s each) runs in about 13 s in Release (≈240× real time). Use Release for the
performance numbers; Debug is ~2× slower.

---

## 2. Method

**Replay.** `ReplayRunner` cuts a signal into simulated capture packets (`PacketPlan`: frames per packet, latency,
jitter, interruptions), encodes each packet in the chosen wire format (float32 or int16, 1–6 channels) and calls the
production `AudioService.ConvertToMono` and `AudioPipeline.PushSamples` with a **virtual arrival time**: end of the
packet's last sample + latency + |jitter| (callbacks cannot arrive before their data exists; order is preserved). Time
is computed, never slept. Interruptions drop the source samples inside them (the device delivered nothing).

**Ground truth.** Scenarios are rendered from a score (tempo map + patterns + drum voices built from sine sweeps and
shaped noise); beats, bar starts, hits, tempo changes, silences and breakdown spans are recorded from the score. Nothing
comes from a detector. The generators are checked not to reference Aurora.Audio's processing types. A deterministic
PRNG is used so a seed yields the same signal on every runtime.

**Scoring** (`Metrics.Config`; fixed for the baseline, never tuned to results):

- *Percussion*: greedy one-to-one match; a detection counts for a true onset if reported from 20 ms before to 100 ms after it.
- *Tempo*: published `Rhythm.Bpm` (when `IsActive`) versus the reference tempo at the hop's source time. **Exact** ±3%;
  **Half**/**Double** = ±3% of ×0.5 / ×2. Shares are over frames after 10 s. *First exact* = start of the first ≥2 s run
  of Exact. *First Locked* = first frame with `Tempo == Locked` (a claim by Audio, not a correctness judgement).
- *Beat timing*: each `IsBeat` after the first `Locked` against the nearest reference beat; bias = median error,
  residual = scatter about the bias (MAD, p95), aligned = within ±⅛ beat of the bias, drift = error trend.
- *Published BPM versus emitted beats*: implied tempo from the last three `IsBeat` intervals versus `Bpm`.
- *Timing decomposition* per matched event: **total** (reported time − true onset) = **algorithm** (hop end − true onset:
  hop quantisation + detector delay) + **timestamp offset** (reported time − hop end: callback batching and jitter).
- *Consumers*: `ConsumerSim` ticks at 30/44 Hz (± jitter, dropped ticks, stalls) and reads the latest snapshot, as Show's
  `ShowContext.Audio = Latest` does; counts distinct flagged snapshots seen versus produced.
- *Performance*: real stopwatch time per push that yields exactly one hop (Release), allocation via
  `GC.GetAllocatedBytesForCurrentThread` around the push; analysis is treated as instantaneous in virtual time.

**Limits of the synthetic fixtures.** Drums-only scenarios contain true silence between hits, unlike real mixes, so
`Quiet.IsSilent` flickers and some detector gates behave differently (compare `full-128` with `full-128-bed`, the same
pattern over a continuous pad). They are a regression baseline, not a statement about music in general: real-music runs
(§1.3, `RealMusic/README.md`) supplement them.

---

## 3. Headline results (ideal capture unless stated; details in Appendix A)

### What works

| Capability | Baseline *(measured)* |
|---|---|
| Steady 4/4 kick at 128 BPM | BPM exact 100%; first sustained exact BPM 2.4 s, `Tempo = Locked` 2.8 s; beats: bias +16.5 ms, residual MAD 2.5 ms, p95 5.4 ms, 100% aligned, drift −0.9 ms/min |
| Full pattern 128 / 174 / 85 (double-time) / hat-density | BPM exact ≥98%; first exact 1.7–7.3 s; beat residual MAD 2.7–3.8 ms |
| Kick precision | 100% in every drums-only scenario (96% over a pad bed; 40% in the breakdowns, where the pad's entry and tremolo trigger false kicks) |
| Kick onset delay | median 5–11 ms after the true onset, p95 10–22 ms (DJ cross-fades: p95 45–65 ms) |
| Cost | 44 µs median / ≈55 µs p99 per hop (Release), ≈0.4% of one core, ≈240× real time, ≈475 KiB allocated per audio second (≈5 KiB/hop, Gen0) |

### What fails

| Problem | Baseline *(measured)* |
|---|---|
| **Snare, hi-hat, impact never fire** | Recall **0%** for snares and for hats in every scenario that contains them (e.g. `full-128`: 0 of 42 snares, 0 of 84 hats); no impact is ever reported |
| Kick recall in mixed material | 30–61% with kick + snare + hats (74% kick-only); `full-128-bed`: precision 96%, recall 52% |
| Wrong tempo on constant-tempo material | `full-120`: half-time 77%; `full-140`: half 81%; `full-150`: half 100%; `breakbeat-130`: wrong 100%; no sustained exact tempo at all in 6 of 15 steady scenarios |
| No re-acquisition after a tempo step | `120→150`, `128→174`, `128→100`: the new tempo is **never** published in the remaining 24–38 s; ramp 120→140: exact 3% of the time |
| DJ cross-fade | `126→132` re-acquired after 9.6 s; `124→140` never |
| False rhythm | white noise: `Reliability ≥ Approximate` 87% of the time, 33 beats; a sustained pad: 94 false kicks |
| Level dependence | the same mix at −40 dB: BPM never active, 0 kicks (silence threshold is an absolute RMS) |
| Beat phase | `double-time-85`: locked a quarter-beat early (bias −160 ms, −0.23 of a beat) |
| `IsHit` transient | recall 80–100% but precision only 17–87%, duty 3–22% |

### Capture pattern matters more than any detector tweak

The same scenarios, only the packetisation changed (Appendix A, "Timing decomposition", "Tempo and beat accuracy under
the capture pattern production actually has"):

| `full-128` | Ideal | Event 10 ms | **NAudio default (measured 60 ms callbacks)** |
|---|---|---|---|
| Kick total delay median / p95 | 8.8 / 16.5 ms | 12.5 / 21.5 | **47.1 / 68.1 ms** |
| Beat bias | 16.4 ms | 21.2 | **50.2 ms** |
| Beat residual MAD / p95 | 2.8 / 5.4 ms | 2.5 / 8.8 | **14.6 / 32.9 ms** |
| Hops sharing the previous hop's `CapturedAt` | 0% | 0% | **82%** |

`full-174`: exact tempo 98% (ideal) → 96% (10 ms) → **0%** (NAudio default). `double-time-85`: beat MAD 3.1 → 185.8 ms.
Production uses the third column (§5). The pipeline's sensitivity to packetisation is itself a finding.

---

## 4. Confirmed defects and where they are reproduced

All are in `Aurora.Audio.Tests/Stage0/BaselineCharacterizationTests.cs` (trait `Stage0=Characterization`). They pass
today because they assert the **current** behaviour; each says what to flip when fixed. Nothing was fixed in Stage 0.

| ID | Defect | Status | Evidence / test |
|---|---|---|---|
| D1 | Shared-array corruption: `PercussionDetector` keeps the analyser's own magnitude buffer as "previous", so mid/high flux is always 0 → snare, hat, impact can never fire | **Confirmed at runtime** | 0% recall in every scenario; `D1_Cause_…` shows the same detector firing 4+ snares per 120 frames with distinct arrays and 0 with the shared array |
| D2 | One-frame flags are mostly invisible to polling consumers | **Confirmed (simulated)** | Show 30 Hz sees 30% of `IsBeat`, 33% of `IsKick` (ideal); DMX 44 Hz 50%/55%; under the measured NAudio pattern **17% / 12%**; `BeatCount` differencing recovers 100%; phase wraps 92% (`D2_…`) |
| D3 | Published BPM is not the beat grid's tempo | **Confirmed** | Mismatch >4% for 53% of beats in `ramp-120-140`, 35% `step-128-174`, 100% `dj-124-140`; phantom phase wraps (`D3_…`) |
| D4 | No re-acquisition after an abrupt large tempo change | **Confirmed** | `D4_…` (3 cases): `ReacquireS == null` |
| D5 | A capture interruption leaves `Latest` frozen with no age/availability indicator | **Confirmed** | 0 snapshots during a 4–5 s gap; consumer age 5 s; `AudioSnapshot`/`AudioStatus` have no staleness member (`D5_…`) |
| D6 | The spectral analysis window is one 512-sample hop, not 2048 | **Confirmed** | −3 dB width of a 500 Hz sine 130 Hz vs 36 Hz for a true 2048 Hann; 100+160 Hz tones appear as 1 peak (reference: 2); an 80 Hz tone reads more SubBass (20–60 Hz) than Bass (60–250 Hz); a 0.8-amplitude 1 kHz sine reads `Mid` 0.012, not ≈1.0 (`D6_…`) |
| D7 | Hops carry the callback's timestamp, not the audio's | **Confirmed in replay; cadence measured** | 82% of hop pairs share a timestamp under the 60 ms pattern; beat MAD ×5.8 (`D7_…`) |
| — | White noise reported as rhythmic; −40 dB music treated as silence; `QuietTracker` flickers silent between hits (no hysteresis) | Confirmed | `WhiteNoise_…`, `QuietMusic_…`, `QuietTracker_HasNoHysteresis_…` |

Not reproduced (unmeasured): kick ZCR gate on real mixes (the synthetic `full-*` kick recall of 30–61% is consistent
with it but the cause is not isolated), `IsHit` false-positive rate on real music, Detector B/C octave errors in isolation.

---

## 5. WASAPI feasibility *(measured on this machine)*

Probe: `Aurora.Audio.Bench wasapi` (NAudio 2.2.1 `AudioClient`/`AudioCaptureClient` on the default render endpoint,
loopback; plays only digital silence or a −50 dBFS 440 Hz tone). Raw table in Appendix B.

**Verified capabilities**

| Question | Result |
|---|---|
| Mix format | 48 000 Hz, 2 ch, 32-bit float. Via `AudioClient.MixFormat` it is `WaveFormatExtensible`; `WasapiLoopbackCapture.WaveFormat` presents it as plain `IeeeFloat`, so production's decode works. Engine period 10.0 ms (min 3.0 ms). |
| **Event-driven loopback** | **Works** (`Loopback | EventCallback`, shared mode): 400 packets in 4 s, every packet 480 frames, interval median 10.0 ms / p95 10.0 / max 14.0 ms, 0 event timeouts while a stream is active. |
| **Per-packet device position and QPC timestamp** | **Available** from `AudioCaptureClient.GetBuffer` (NAudio exposes both). Device-position gaps: 0. QPC advance versus the sample clock: ratio within 20 ppm of 1; residual jitter p95 **45–79 µs**. |
| Discontinuity detection | The `DataDiscontinuity` flag is raised on the first packet only (start); no glitch occurred, so **detection of a real discontinuity is unobserved**. `TimestampError` never raised. |
| **What production's capture delivers** | `WasapiLoopbackCapture()` (default ctor, as `AudioService` uses): **65 callbacks in 4 s, median interval 62.4 ms (p95 64.4, max 66.9), 2880 frames median (2400–3360) ≈ 5.6 hops per callback.** All hops in one callback get one `UtcNow`. |
| Packet timestamps versus arrival | The packet's stamped end (`QPC + duration`) lies **19.9 ms after** the moment our thread woke (median −19.9, p95 −19.6, max −18.7 ms of "delivery delay") — i.e. loopback packets are stamped with their *render* time and reach the capture client ≈20 ms before it. *(inferred interpretation; the −19.9 ms is measured)* |
| Idle device | With nothing rendering: **0 packets in 4 s** (20 wakes, all timeouts). |
| Silent stream | An open stream of digital zeros keeps packets coming (401 in 4 s); the `Silent` flag is **not** set on them. |
| Playback stops | 1.5 s of tone then stop: **38 packets (≈380 ms) flagged `Silent`, then delivery ceases.** |

**Experimental / not established**

- Default-device change, device removal and capture recovery: **not exercised** (no way to trigger them non-interactively).
  `watch` is provided: it logs endpoint notifications (`IMMNotificationClient`) and any exception from the capture loop.
- Behaviour under heavy CPU load, other endpoints (Bluetooth, HDMI, exclusive mode), other Windows versions.
- Whether a media player that *pauses* keeps an open silent stream (some do, some close it).
- Real glitch behaviour (`DATA_DISCONTINUITY` after a dropout).

---

## 6. Timing and latency

| Quantity | Value | Basis |
|---|---|---|
| WASAPI engine period | 10.0 ms | measured |
| Callback cadence, production capture | ≈62 ms batches of ≈5.6 hops | measured |
| Callback cadence, event-driven loop | 10.0 ms (p95 10.0, max 14.0) | measured |
| Stamped packet time → arrival | −19.9 ms (data arrives ≈20 ms before its stamped render time) | measured; interpretation inferred |
| Hop | 512 samples = 10.67 ms at 48 kHz | calculated |
| **Kick: algorithm delay** (hop end − onset) | median 5–11 ms, p95 11–22 ms | measured (replay) |
| `IsBeat` bias versus the true beat | +16.5 ms (one extra confirmation frame) | measured (replay) |
| **Timestamp offset** (callback batching) | 0 ms ideal, 4.7 ms event-10 ms, **31–35 ms** NAudio default (median), 47–51 ms for 100 ms polling | measured (replay) |
| Kick total delay, NAudio default | median 38.6–47.1 ms, p95 65–68 ms | measured (replay) |
| Pipeline processing | 44 µs median, ≈55 µs p99 per hop; occasional 1–9 ms outliers (JIT/GC) | measured (Release) |
| Snapshot age when Show reads it | median 5.3 ms ideal; **31.7 ms, max 66.5 ms** under the NAudio pattern (30 Hz Show) | measured (simulation) |
| Show tick (30 Hz) + DMX (44 Hz) + fixture response | 0–33 ms + 0–23 ms + fixture | calculated / unknown |
| Output (speaker/DAC/USB) latency after the loopback tap | — | **unknown, hardware-dependent** |

The proposal's "≤30 ms detection latency" target is **not supported by a 2048-sample causal window**: that window alone
spans 42.7 ms at 48 kHz. Today's pipeline reaches a 12 ms p95 for kicks *because* it analyses only the last 10.7 ms —
which is also why its frequency resolution is poor (D6). Any design that improves resolution must buy it back with a
shorter low-band path or a different latency definition; this has to be measured, not assumed.

---

## 7. Real-music support

`dotnet run --project Aurora.Audio.Bench -- real` benchmarks WAV files in `Aurora.Audio.Bench/RealMusic/audio/`
(git-ignored) against annotations in `RealMusic/annotations/` (beat times as `.beats.txt`, or `{bpm, firstBeatSeconds,
tempoChanges}` as `.json`; optional `.kick/.snare/.hat/.downbeats.txt`). Ground truth is only what a person annotated;
tracks without annotations are skipped with a message. See `RealMusic/README.md` for adding and annotating tracks.
Tested end-to-end on generated WAV fixtures (`ToolingSmokeTests`), not yet on copyrighted music.

---

## 8. Test execution

| Suite | Result |
|---|---|
| `Aurora.Audio.Tests` (126 existing + 74 Stage 0) | **200 passed, 0 failed** |
| `Aurora.Dmx.Tests` / `Aurora.Rig.Tests` / `Aurora.Show.Tests` | unaffected (Audio's public surface unchanged) |

Stage 0 tests cover: generator determinism and ground-truth geometry (15), replay fidelity and equivalence (10),
measurement code on hand-made inputs (9), defect characterisation (16), delivery-contract models (18),
tooling end to end (6).

---

## 9. Outstanding measurement gaps

1. **Real music.** No annotated tracks yet; kick-gate and `IsHit` behaviour, octave errors and breakbeat handling on
   real material are unmeasured.
2. **Device change / removal / default switch / recovery** (`watch` provided; needs a person).
3. **End-to-end hardware latency**: click → loopback → snapshot → Show → DMX → fixture, and the speaker output delay.
4. **Capture under load** (busy UI thread, CPU contention) and **GC pause distribution** in the running application.
5. **Other endpoints**: Bluetooth, HDMI/DisplayPort audio, exclusive mode.
6. **A real `DATA_DISCONTINUITY`**: no glitch was observed.
7. **Interpretation of the −19.9 ms packet-timestamp offset** (render time versus capture time) should be confirmed
   with an external loop (microphone or loopback cable) before it is used to align lights with sound.
8. Whether the synthetic drum voices over- or under-state real-kick difficulty (the `full-128-bed` pair is a first probe).

---

## 10. Recommendations for Stage 1 (for review; nothing started)

Ordered by measured impact:

1. **Take timing from the stream, not the callback.** 82% of hops share a timestamp, beat scatter is ×5.8 and tempo can
   collapse (`full-174`: 98% → 0%) under the capture pattern production actually has. The probe shows per-packet QPC
   stamps are available with ≈50–80 µs jitter and 0 position gaps. This single change is likely to move more of the
   baseline than any detector change.
2. **Replace the polled `WasapiLoopbackCapture()` with an event-driven loop** (verified feasible here: 10.0 ms cadence).
3. **Make staleness explicit**: gap-fill/availability/epoch. Measured: an idle device delivers *nothing*, playback stop
   yields ≈380 ms of `Silent` packets then nothing, and today's snapshot freezes silently.
4. **Replace one-frame flags with sequenced events + a beat timeline** (baseline: 12–30% of flags observed). The
   experimental models show the delivery semantics work: `EventJournal` invariant held in every case;
   beat-number-cursor crossings produced 0 duplicates / 0 skips across phase, tempo and renumbering revisions where the
   time-window design duplicated and skipped. **Beat crossings are not lossless across revisions unless beats keep a
   stable number**, a revision that lowers position must never re-emit, and a numbering discontinuity must be an
   explicit epoch change (proposed reconciliation rules in Appendix C).
5. **Fix D1** (trivial in isolation) and add the replay-based snare/hat tests alongside it; then address kick recall
   (30–61%) and the level-dependent silence threshold.
6. Then tempo: octave policy, re-acquisition after steps (D4), false rhythm on noise, bar/phase alignment on 16th-note material.
7. **Re-derive the Stage 1 acceptance numbers from this baseline** (e.g. the 30 ms detection-latency target, §6), keeping
   the ideal-capture column as the algorithmic reference and the NAudio-default column as the production reality.

---

# Appendix A — Generated baseline results (synthetic catalogue)

Produced by `dotnet run -c Release --project Aurora.Audio.Bench -- bench --out report.md` on the machine described above.

### A. Scenario catalogue

| Scenario | Category | Length (s) | Kick | Snare | Hat | Ref. beats | Description |
|---|---|---|---|---|---|---|---|
| kick-128 | steady | 39.4 | 84 | 0 | 0 | 84 | Kick only, four on the floor, 128 BPM |
| snare-backbeat-128 | steady | 39.4 | 0 | 42 | 0 | 84 | Snare on beats 2 and 4 only (no kick) |
| hats-8ths-128 | steady | 39.4 | 0 | 0 | 168 | 84 | Hi-hat on every eighth only |
| full-100 | steady | 38.4 | 64 | 32 | 64 | 64 | Kick + backbeat snare + offbeat hats at 100 BPM |
| full-120 | steady | 40.0 | 80 | 40 | 80 | 80 | Kick + backbeat snare + offbeat hats at 120 BPM |
| full-128 | steady | 39.4 | 84 | 42 | 84 | 84 | Kick + backbeat snare + offbeat hats at 128 BPM |
| full-140 | steady | 39.4 | 92 | 46 | 92 | 92 | Kick + backbeat snare + offbeat hats at 140 BPM |
| full-150 | steady | 40.0 | 100 | 50 | 100 | 100 | Kick + backbeat snare + offbeat hats at 150 BPM |
| full-174 | steady | 40.0 | 116 | 58 | 116 | 116 | Kick + backbeat snare + offbeat hats at 174 BPM |
| full-128-bed | steady | 39.4 | 84 | 42 | 84 | 84 | Full pattern at 128 BPM over a continuous pad (no true silence between hits) |
| breakbeat-130 | steady | 38.8 | 63 | 42 | 168 | 84 | Syncopated kick (1, a-of-2, and-of-3), backbeat snare, eighth hats |
| hat-density-128 | density | 60.0 | 128 | 0 | 288 | 128 | Kick steady; hats 8ths → 16ths → none → 16ths (8 bars each) |
| half-time-140 | steady | 39.4 | 46 | 23 | 184 | 92 | Half-time feel: kick on 1 and a-of-3, snare on 3, eighth hats; grid 140, felt 70 |
| double-time-85 | steady | 39.5 | 56 | 28 | 224 | 56 | Double-time feel: four-floor kick, backbeat snare, sixteenth hats; grid 85, felt 170 |
| ramp-120-140 | tempo-change | 59.3 | 128 | 64 | 128 | 128 | Tempo ramps 120 → 140 BPM over 16 bars (holds before/after) |
| step-120-150 | tempo-change | 57.6 | 128 | 64 | 128 | 128 | Abrupt change 120 → 150 BPM after 16 bars (phase-continuous at the bar line) |
| step-128-174 | tempo-change | 52.1 | 128 | 64 | 128 | 128 | Abrupt change 128 → 174 BPM after 16 bars (phase-continuous at the bar line) |
| step-128-100 | tempo-change | 68.4 | 128 | 64 | 128 | 128 | Abrupt change 128 → 100 BPM after 16 bars (phase-continuous at the bar line) |
| breakdown-128 | breakdown | 45.0 | 64 | 32 | 64 | 96 | 8 bars groove, 8 bars pad only (no drums), 8 bars groove |
| breakdown-hats-128 | breakdown | 45.0 | 64 | 32 | 96 | 96 | 8 bars groove, 8 bars pad + offbeat hats, 8 bars groove |
| dj-126-132 | dj-transition | 55.0 | 142 | 68 | 118 | 119 | DJ cross-fade 126 → 132 BPM over 16 s (both decks audible; reference grid switches at the mid-point) |
| dj-124-140 | dj-transition | 55.0 | 144 | 69 | 121 | 122 | DJ cross-fade 124 → 140 BPM over 16 s (both decks audible; reference grid switches at the mid-point) |
| low-volume-128 | steady | 39.4 | 84 | 42 | 84 | 84 | Full pattern at 128 BPM, master −40 dB |
| silence-digital | silence | 20.0 | 0 | 0 | 0 | 0 | Digital silence (all zeros) |
| noise-white | noise | 30.0 | 0 | 0 | 0 | 0 | Stationary white noise (no rhythm) |
| pad-only | noise | 30.0 | 0 | 0 | 0 | 0 | Sustained chord with slow tremolo (no onsets, no rhythm) |

### A. Percussion detection (ideal capture: one hop per callback, arrival at hop end)

Match window: detection reported from 20 ms before to 100 ms after the true onset. Delay = detection time − true onset time.

| Scenario | Kick P/R (TP/FP/FN) | Snare P/R (TP/FP/FN) | Hat P/R (TP/FP/FN) | Kick delay med/p95 ms | Transient P/R | IsHit duty |
|---|---|---|---|---|---|---|
| kick-128 | 100%/74% (62/0/22) | – | – | 7.6 / 12.2 | 27%/100% (84/227/0) | 8% |
| snare-backbeat-128 | – | –/0% (0/0/42) | – | – / – | 40%/100% (42/64/0) | 3% |
| hats-8ths-128 | – | – | –/0% (0/0/168) | – / – | 76%/100% (168/52/0) | 6% |
| full-100 | 100%/48% (31/0/33) | –/0% (0/0/32) | –/0% (0/0/64) | 5.3 / 10.7 | 67%/100% (160/80/0) | 7% |
| full-120 | 100%/38% (30/0/50) | –/0% (0/0/40) | –/0% (0/0/80) | 5.3 / 10.7 | 59%/100% (200/140/0) | 9% |
| full-128 | 100%/39% (33/0/51) | –/0% (0/0/42) | –/0% (0/0/84) | 8.8 / 16.5 | 61%/99% (207/130/3) | 9% |
| full-140 | 100%/39% (36/0/56) | –/0% (0/0/46) | –/0% (0/0/92) | 7.6 / 12.2 | 62%/97% (222/134/8) | 10% |
| full-150 | 100%/49% (49/0/51) | –/0% (0/0/50) | –/0% (0/0/100) | 10.7 / 10.7 | 66%/80% (200/102/50) | 8% |
| full-174 | 100%/41% (47/0/69) | –/0% (0/0/58) | –/0% (0/0/116) | 7.7 / 22.2 | 65%/97% (282/149/8) | 11% |
| full-128-bed | 96%/52% (44/2/40) | –/0% (0/0/42) | –/0% (0/0/84) | 10.1 / 51.8 | 57%/99% (208/158/2) | 10% |
| breakbeat-130 | 100%/46% (29/0/34) | –/0% (0/0/42) | –/0% (0/0/168) | 9.6 / 12.1 | 70%/93% (254/109/19) | 10% |
| hat-density-128 | 100%/60% (77/0/51) | – | –/0% (0/0/288) | 9.3 / 12.3 | 60%/99% (411/272/5) | 12% |
| half-time-140 | 100%/61% (28/0/18) | –/0% (0/0/23) | –/0% (0/0/184) | 7.0 / 12.2 | 74%/97% (246/86/7) | 9% |
| double-time-85 | 100%/30% (17/0/39) | –/0% (0/0/28) | –/0% (0/0/224) | 10.7 / 22.6 | 87%/93% (286/42/22) | 9% |
| ramp-120-140 | 100%/38% (48/0/80) | –/0% (0/0/64) | –/0% (0/0/128) | 7.8 / 12.1 | 62%/98% (315/194/5) | 9% |
| step-120-150 | 100%/44% (56/0/72) | –/0% (0/0/64) | –/0% (0/0/128) | 10.7 / 10.7 | 62%/90% (288/177/32) | 9% |
| step-128-174 | 100%/39% (50/0/78) | –/0% (0/0/64) | –/0% (0/0/128) | 9.0 / 22.3 | 63%/98% (312/180/8) | 10% |
| step-128-100 | 100%/43% (55/0/73) | –/0% (0/0/64) | –/0% (0/0/128) | 9.0 / 11.7 | 64%/99% (317/182/3) | 8% |
| breakdown-128 | 40%/41% (26/39/38) | –/0% (0/0/32) | –/0% (0/0/64) | 8.3 / 19.8 | 17%/99% (158/754/2) | 22% |
| breakdown-hats-128 | 41%/41% (26/37/38) | –/0% (0/0/32) | –/0% (0/0/96) | 8.3 / 19.8 | 29%/99% (190/459/2) | 15% |
| dj-126-132 | 100%/38% (54/0/88) | –/0% (0/0/68) | –/0% (0/0/118) | 9.1 / 45.4 | 59%/98% (320/221/8) | 10% |
| dj-124-140 | 100%/35% (51/0/93) | –/0% (0/0/69) | –/0% (0/0/121) | 8.8 / 64.7 | 61%/97% (325/206/9) | 10% |
| low-volume-128 | –/0% (0/0/84) | –/0% (0/0/42) | –/0% (0/0/84) | – / – | 61%/99% (207/130/3) | 9% |

### A. Tempo (published `Rhythm.Bpm`), ideal capture

Exact = within ±3% of the reference tempo; Half/Double = within ±3% of ×0.5 / ×2. Shares are over frames after 10 s. "First exact" = start of the first run of ≥2 s of Exact; "First Locked" = first frame with `Tempo == Locked`.

| Scenario | First exact (s) | First Locked (s) | Exact | Half | Double | Other | Inactive | Locked-but-wrong | Median |err| |
|---|---|---|---|---|---|---|---|---|---|
| kick-128 | 2.4 | 2.8 | 100% | 0% | 0% | 0% | 0% | 0% | 0.1% |
| snare-backbeat-128 | – | 12.2 | 0% | 94% | 0% | 0% | 6% | 100% | 50.1% |
| hats-8ths-128 | – | 13.1 | 0% | 0% | 0% | 100% | 0% | 100% | 53.1% |
| full-100 | 3.9 | – | 100% | 0% | 0% | 0% | 0% | – | 0.4% |
| full-120 | 3.2 | – | 5% | 77% | 0% | 18% | 0% | – | 49.9% |
| full-128 | 3.0 | 7.2 | 100% | 0% | 0% | 0% | 0% | 0% | 0.1% |
| full-140 | – | 10.0 | 0% | 81% | 0% | 19% | 0% | 100% | 49.8% |
| full-150 | – | – | 0% | 100% | 0% | 0% | 0% | – | 50.0% |
| full-174 | 1.7 | 2.2 | 98% | 0% | 0% | 2% | 0% | 1% | 1.0% |
| full-128-bed | 3.0 | 4.2 | 100% | 0% | 0% | 0% | 0% | 0% | 0.1% |
| breakbeat-130 | – | – | 0% | 0% | 0% | 100% | 0% | – | 36.5% |
| hat-density-128 | 2.4 | 2.8 | 100% | 0% | 0% | 0% | 0% | 0% | 0.1% |
| half-time-140 | 3.1 | – | 0% | 70% | 0% | 30% | 0% | – | 50.1% |
| double-time-85 | 7.3 | 20.4 | 100% | 0% | 0% | 0% | 0% | 0% | 0.3% |
| ramp-120-140 | 3.2 | 25.7 | 3% | 50% | 0% | 47% | 0% | 100% | 50.7% |
| step-120-150 | 3.2 | – | 3% | 35% | 0% | 62% | 0% | – | 55.2% |
| step-128-174 | 3.0 | 7.2 | 48% | 0% | 0% | 52% | 0% | 49% | 25.9% |
| step-128-100 | 3.0 | 7.2 | 34% | 0% | 0% | 66% | 0% | 63% | 27.8% |
| breakdown-128 | 3.0 | 7.2 | 67% | 0% | 0% | 33% | 0% | 29% | 0.1% |
| breakdown-hats-128 | 3.0 | 7.2 | 78% | 0% | 0% | 22% | 0% | 19% | 0.1% |
| dj-126-132 | 2.4 | 2.8 | 80% | 0% | 0% | 20% | 0% | 17% | 0.8% |
| dj-124-140 | 3.1 | 21.1 | 4% | 0% | 0% | 96% | 0% | 5% | 40.2% |
| low-volume-128 | – | – | 0% | 0% | 0% | 0% | 100% | – | –% |

### A. Tempo changes: time to re-acquire the new tempo

| Scenario | Change at (s) | Re-acquired after (s) |
|---|---|---|
| step-120-150 | 32.0 | **never (within scenario)** |
| step-128-174 | 30.0 | **never (within scenario)** |
| step-128-100 | 30.0 | **never (within scenario)** |
| dj-126-132 | 23.0 | 9.6 |
| dj-124-140 | 23.0 | **never (within scenario)** |

### A. Beat timing (published `Beat.IsBeat`), measured from the first `Tempo == Locked`

Error = detection time − nearest reference beat. *Bias* is the median error (algorithm + hop delay, or a phase offset); *residual* is the scatter about it. *Bias/period* near 0.5 would mean locked on the off-beat. *Aligned* = share of beats within ±⅛ beat of the bias. *Drift* = trend of the error.

| Scenario | Beats | Recall | Bias ms | Bias/period | Residual MAD ms | Residual p95 ms | Aligned | Drift ms/min | Note |
|---|---|---|---|---|---|---|---|---|---|
| kick-128 | 78 | 100.0% | 16.5 | 0.04 | 2.5 | 5.4 | 100.0% | -0.9 |  |
| snare-backbeat-128 | 29 | 50.0% | 16.6 | 0.04 | 2.5 | 4.8 | 100.0% | -4.0 |  |
| hats-8ths-128 | 28 | 50.0% | 16.7 | 0.04 | 2.5 | 4.9 | 100.0% | -4.9 |  |
| full-100 | 0 | 0.0 | – | – | – | – | – | – | never reported Tempo=Locked |
| full-120 | 29 | 0.0 | – | – | – | – | – | – | never reported Tempo=Locked |
| full-128 | 68 | 100.0% | 16.4 | 0.03 | 2.8 | 5.4 | 100.0% | -3.4 |  |
| full-140 | 34 | 50.0% | 16.4 | 0.04 | 2.7 | 4.8 | 100.0% | 0.2 |  |
| full-150 | 0 | 0.0 | – | – | – | – | – | – | never reported Tempo=Locked |
| full-174 | 109 | 100.0% | 16.7 | 0.05 | 2.7 | 5.1 | 100.0% | 0.3 |  |
| full-128-bed | 75 | 100.0% | 16.5 | 0.04 | 2.7 | 7.3 | 100.0% | 0.6 |  |
| breakbeat-130 | 33 | 0.0 | – | – | – | – | – | – | never reported Tempo=Locked |
| hat-density-128 | 86 | 61.5% | 16.7 | 0.04 | 3.8 | 232.9 | 69.8% | 17.1 |  |
| half-time-140 | 27 | 0.0 | – | – | – | – | – | – | never reported Tempo=Locked |
| double-time-85 | 27 | 96.3% | -160.0 | -0.23 | 3.1 | 5.0 | 96.3% | 4.6 |  |
| ramp-120-140 | 38 | 50.0% | 16.9 | 0.04 | 2.6 | 4.8 | 100.0% | -4.0 |  |
| step-120-150 | 45 | 0.0 | – | – | – | – | – | – | never reported Tempo=Locked |
| step-128-174 | 78 | 62.5% | 16.8 | 0.04 | 2.5 | 176.2 | 89.7% | 1.6 |  |
| step-128-100 | 64 | 50.0% | 16.0 | 0.03 | 2.8 | 301.3 | 87.5% | -2.8 |  |
| breakdown-128 | 67 | 65.0% | 15.8 | 0.03 | 4.1 | 215.8 | 73.1% | -10.9 |  |
| breakdown-hats-128 | 59 | 60.0% | 18.2 | 0.04 | 3.7 | 163.5 | 76.3% | -12.9 |  |
| dj-126-132 | 107 | 88.5% | 16.7 | 0.04 | 3.1 | 168.6 | 89.7% | 6.4 |  |
| dj-124-140 | 38 | 46.2% | 16.4 | 0.04 | 2.7 | 36.4 | 94.7% | 0.6 |  |
| low-volume-128 | 0 | 0.0 | – | – | – | – | – | – | never reported Tempo=Locked |

### A. Published BPM versus the beat grid actually emitted

*Mismatch* = share of emitted beats (with Reliability ≥ Approximate) whose implied tempo (median of the last 3 beat intervals) differs from the published BPM by more than 4%. *Phase wraps without a beat* = phase decreases while Reliability ≥ Approximate that Audio did not flag as `IsBeat` — each is a phantom beat for a consumer that detects beats from phase, as Show's `MusicalClock` does.

| Scenario | Beats emitted | Mismatch | Phase wraps without beat |
|---|---|---|---|
| kick-128 | 79 | 0% | 0 |
| snare-backbeat-128 | 30 | 0% | 0 |
| hats-8ths-128 | 36 | 100% | 0 |
| full-100 | 0 | – | 0 |
| full-120 | 29 | – | 0 |
| full-128 | 76 | 0% | 0 |
| full-140 | 42 | 0% | 0 |
| full-150 | 0 | – | 0 |
| full-174 | 111 | 0% | 0 |
| full-128-bed | 76 | 0% | 0 |
| breakbeat-130 | 33 | – | 0 |
| hat-density-128 | 87 | 11% | 30 |
| half-time-140 | 27 | – | 0 |
| double-time-85 | 45 | 0% | 0 |
| ramp-120-140 | 53 | 53% | 0 |
| step-120-150 | 45 | – | 0 |
| step-128-174 | 86 | 35% | 13 |
| step-128-100 | 72 | 21% | 56 |
| breakdown-128 | 75 | 30% | 11 |
| breakdown-hats-128 | 67 | 25% | 17 |
| dj-126-132 | 108 | 12% | 4 |
| dj-124-140 | 49 | 100% | 0 |
| low-volume-128 | 0 | – | 0 |

### A. Breakdowns

| Scenario | Beats flagged inside the break | Reliability None inside | Reliability ≥ Approximate inside | First beat after return: error vs. pre-break bias (ms) | Beats until realigned | Reliability ≥ Approximate again after (s) |
|---|---|---|---|---|---|---|
| breakdown-128 | 20 | 0% | 100% | 0.2 | 0 | 0.0 |
| breakdown-hats-128 | 15 | 0% | 100% | 2.0 | 0 | 0.0 |

### A. Silence, noise and non-rhythmic input (false positives)

| Scenario | Beats | Kicks | Snares | Hats | Impacts | IsHit duty | Reliability ≥ Approx | BPM reported active | First `IsSilent` (s) |
|---|---|---|---|---|---|---|---|---|---|
| silence-digital | 0 | 0 | 0 | 0 | 0 | 0.0% | 0.0% | 0.0% | 0.0 |
| noise-white | 33 | 0 | 0 | 0 | 0 | 100.0% | 87.2% | 90.1% | – |
| pad-only | 24 | 94 | 0 | 0 | 0 | 54.2% | 51.8% | 90.1% | 0.0 |

### A. Throughput, per-hop cost and allocation (ideal capture; this machine)

| Scenario | Audio s | Frames | Real-time factor | CPU, one core | Hop p50 µs | Hop p99 µs | Hop max µs | Allocated per audio s |
|---|---|---|---|---|---|---|---|---|
| kick-128 | 39.4 | 3691 | 128× | 0.78% | 75 | 156 | 9260 | 499 KiB |
| snare-backbeat-128 | 39.4 | 3691 | 184× | 0.54% | 48 | 88 | 884 | 486 KiB |
| hats-8ths-128 | 39.4 | 3691 | 279× | 0.36% | 34 | 52 | 1214 | 471 KiB |
| full-100 | 38.4 | 3600 | 252× | 0.40% | 40 | 71 | 1001 | 458 KiB |
| full-120 | 40.0 | 3750 | 252× | 0.40% | 43 | 58 | 1122 | 469 KiB |
| full-128 | 39.4 | 3691 | 248× | 0.40% | 44 | 54 | 697 | 476 KiB |
| full-140 | 39.4 | 3696 | 243× | 0.41% | 44 | 56 | 518 | 474 KiB |
| full-150 | 40.0 | 3750 | 241× | 0.42% | 44 | 87 | 388 | 458 KiB |
| full-174 | 40.0 | 3750 | 236× | 0.42% | 44 | 53 | 418 | 478 KiB |
| full-128-bed | 39.4 | 3691 | 228× | 0.44% | 44 | 74 | 741 | 476 KiB |
| breakbeat-130 | 38.8 | 3634 | 248× | 0.40% | 43 | 61 | 692 | 471 KiB |
| hat-density-128 | 60.0 | 5625 | 247× | 0.41% | 44 | 53 | 1762 | 478 KiB |
| half-time-140 | 39.4 | 3696 | 251× | 0.40% | 38 | 77 | 498 | 467 KiB |
| double-time-85 | 39.5 | 3705 | 257× | 0.39% | 40 | 56 | 524 | 474 KiB |
| ramp-120-140 | 59.3 | 5560 | 237× | 0.42% | 44 | 122 | 933 | 474 KiB |
| step-120-150 | 57.6 | 5400 | 245× | 0.41% | 44 | 61 | 1085 | 469 KiB |
| step-128-174 | 52.1 | 4881 | 233× | 0.43% | 44 | 58 | 5457 | 477 KiB |
| step-128-100 | 68.4 | 6412 | 249× | 0.40% | 44 | 57 | 460 | 478 KiB |
| breakdown-128 | 45.0 | 4218 | 241× | 0.41% | 44 | 57 | 498 | 477 KiB |
| breakdown-hats-128 | 45.0 | 4218 | 240× | 0.42% | 44 | 73 | 701 | 477 KiB |
| dj-126-132 | 55.0 | 5156 | 242× | 0.41% | 44 | 73 | 907 | 477 KiB |
| dj-124-140 | 55.0 | 5156 | 244× | 0.41% | 44 | 55 | 1161 | 469 KiB |
| low-volume-128 | 39.4 | 3691 | 293× | 0.34% | 34 | 45 | 174 | 458 KiB |
| silence-digital | 20.0 | 1875 | 298× | 0.34% | 33 | 43 | 380 | 458 KiB |
| noise-white | 30.0 | 2812 | 218× | 0.46% | 46 | 133 | 246 | 472 KiB |
| pad-only | 30.0 | 2812 | 235× | 0.43% | 44 | 57 | 234 | 469 KiB |

### A. Tempo and beat accuracy under the capture pattern production actually has

The same scenarios replayed through the same pipeline with (a) ideal one-hop callbacks, (b) 10 ms event-driven callbacks, and (c) the callback pattern measured for `WasapiLoopbackCapture()` on this machine (about 60 ms, 2880 frames, σ 3 ms jitter). Only the packetisation and arrival times differ.

| Scenario | Ideal: exact / first exact / beat MAD | Event 10 ms: same | NAudio default 60 ms: same |
|---|---|---|---|
| kick-128 | 100% / 2.4 s / 2.5 ms | 100% / 2.4 s / 2.5 ms | 100% / 2.4 s / 14.6 ms |
| snare-backbeat-128 | 0% / – s / 2.5 ms | 0% / – s / 2.5 ms | 0% / – s / 14.0 ms |
| hats-8ths-128 | 0% / – s / 2.5 ms | 0% / – s / 2.5 ms | 0% / – s / 13.8 ms |
| full-100 | 100% / 3.9 s / – | 100% / 3.9 s / – | 100% / 4.0 s / – |
| full-120 | 5% / 3.2 s / – | 5% / 3.2 s / – | 5% / 3.3 s / – |
| full-128 | 100% / 3.0 s / 2.8 ms | 100% / 3.0 s / 2.5 ms | 100% / 3.1 s / 14.6 ms |
| full-140 | 0% / – s / 2.7 ms | 0% / – s / 2.9 ms | 0% / – s / 16.6 ms |
| full-150 | 0% / – s / – | 0% / – s / – | 0% / – s / – |
| full-174 | 98% / 1.7 s / 2.7 ms | 96% / 1.7 s / 3.1 ms | 0% / – s / 21.1 ms |
| full-128-bed | 100% / 3.0 s / 2.7 ms | 100% / 3.0 s / 2.5 ms | 100% / 3.1 s / 14.4 ms |
| breakbeat-130 | 0% / – s / – | 0% / – s / – | 0% / – s / – |
| hat-density-128 | 100% / 2.4 s / 3.8 ms | 100% / 2.4 s / 5.0 ms | 100% / 2.4 s / 21.0 ms |
| half-time-140 | 0% / 3.1 s / – | 0% / 3.1 s / – | 0% / 3.2 s / – |
| double-time-85 | 100% / 7.3 s / 3.1 ms | 100% / 7.3 s / 4.7 ms | 94% / 11.8 s / 185.8 ms |
| low-volume-128 | 0% / – s / – | 0% / – s / – | 0% / – s / – |

### A. Timing decomposition across capture patterns

*Total* = reported time − true onset. *Algorithm* = (time the hop's last sample existed) − true onset: hop quantisation and detector delay. *Timestamp offset* = reported time − hop end: how late the callback that carried the hop arrived (batching + jitter). Total ≈ Algorithm + Timestamp offset.

| Scenario | Capture pattern | Kick recall | Kick total delay med/p95 ms | Algorithm ms | Timestamp offset ms | Beat bias ms | Beat residual MAD ms | Beat residual p95 ms | First exact (s) | Exact |
|---|---|---|---|---|---|---|---|---|---|---|
| kick-128 | ideal-512 | 74% | 7.6 / 12.2 | 7.6 | 0.0 | 16.5 | 2.5 | 5.4 | 2.4 | 100% |
| kick-128 | event-10ms | 74% | 12.5 / 18.8 | 7.6 | 4.7 | 21.3 | 2.5 | 8.8 | 2.4 | 100% |
| kick-128 | event-10ms-jitter | 74% | 14.9 / 23.3 | 7.6 | 7.5 | 23.6 | 3.2 | 9.0 | 2.4 | 100% |
| kick-128 | naudio-default-60ms | 74% | 38.6 / 65.3 | 7.6 | 31.4 | 50.2 | 14.6 | 32.9 | 2.4 | 100% |
| kick-128 | polled-100ms | 68% | 57.1 / 94.4 | 7.8 | 47.5 | 80.0 | 30.8 | 57.4 | – | 0% |
| full-128 | ideal-512 | 39% | 8.8 / 16.5 | 8.8 | 0.0 | 16.4 | 2.8 | 5.4 | 3.0 | 100% |
| full-128 | event-10ms | 39% | 12.5 / 21.5 | 8.8 | 4.7 | 21.2 | 2.5 | 8.8 | 3.0 | 100% |
| full-128 | event-10ms-jitter | 39% | 15.6 / 24.9 | 8.8 | 7.1 | 23.3 | 3.0 | 8.2 | 3.0 | 100% |
| full-128 | naudio-default-60ms | 39% | 47.1 / 68.1 | 8.8 | 35.5 | 50.2 | 14.6 | 32.9 | 3.1 | 100% |
| full-128 | polled-100ms | 35% | 55.3 / 91.8 | 9.0 | 50.6 | 76.4 | 31.4 | 274.7 | – | 0% |

Timestamp quantisation under the measured NAudio-default pattern (60 ms callbacks) (full-128): 3034 of 3690 consecutive hop pairs (82%) share an identical `CapturedAt`; for those hops the `delta` given to the pipeline is 0.

### A. What simulated consumers observe of one-frame flags

*Seen* = share of the flagged snapshots the consumer ever read (a consumer reads the latest snapshot at each of its ticks). *Count Δ* = beats recovered by differencing `BeatCount` between ticks (the lossless alternative). *Phase wraps* = phase decreases seen ÷ beats produced (Show's `MusicalClock` approach).

| Capture pattern | Consumer | IsBeat seen | IsKick seen | IsHit seen | IsBarBoundary seen | Count Δ | Phase wraps | Observation delay med ms | Max age ms |
|---|---|---|---|---|---|---|---|---|---|
| ideal-512 | Show 30 Hz | 30% of 76 | 33% of 33 | 31% of 337 | 32% of 19 | 100% | 92% | 5.3 | 10.7 |
| ideal-512 | DMX 44 Hz | 50% of 76 | 55% of 33 | 47% of 337 | 47% of 19 | 100% | 92% | 5.3 | 10.6 |
| ideal-512 | Show 30 Hz, jitter 6 ms, 10% dropped | 24% of 76 | 27% of 33 | 26% of 337 | 21% of 19 | 100% | 92% | 5.6 | 10.7 |
| ideal-512 | Show 30 Hz, 400 ms stall every 5 s | 29% of 76 | 33% of 33 | 28% of 337 | 26% of 19 | 100% | 92% | 5.2 | 10.7 |
| event-10ms | Show 30 Hz | 25% of 76 | 30% of 33 | 29% of 337 | 37% of 19 | 100% | 92% | 3.3 | 20.0 |
| event-10ms | DMX 44 Hz | 46% of 76 | 42% of 33 | 48% of 337 | 32% of 19 | 100% | 92% | 4.5 | 19.1 |
| event-10ms | Show 30 Hz, jitter 6 ms, 10% dropped | 30% of 76 | 30% of 33 | 28% of 337 | 26% of 19 | 100% | 92% | 5.3 | 19.5 |
| event-10ms | Show 30 Hz, 400 ms stall every 5 s | 18% of 76 | 36% of 33 | 27% of 337 | 32% of 19 | 100% | 92% | 5.3 | 19.6 |
| naudio-default-60ms | Show 30 Hz | 17% of 76 | 12% of 33 | 18% of 337 | 21% of 19 | 100% | 92% | 31.7 | 66.5 |
| naudio-default-60ms | DMX 44 Hz | 17% of 76 | 12% of 33 | 18% of 337 | 21% of 19 | 100% | 92% | 29.9 | 64.7 |
| naudio-default-60ms | Show 30 Hz, jitter 6 ms, 10% dropped | 16% of 76 | 12% of 33 | 17% of 337 | 16% of 19 | 100% | 92% | 29.2 | 67.4 |
| naudio-default-60ms | Show 30 Hz, 400 ms stall every 5 s | 17% of 76 | 12% of 33 | 16% of 337 | 21% of 19 | 100% | 92% | 30.9 | 65.0 |

### A. Capture interruption (stale snapshot)

Full-128 with the device delivering nothing for 4 s at t = 20 s. Snapshots published during the gap: **0**. The last snapshot before it (t = 19.99 s) reports `Quiet.IsSilent = True` (note: `IsSilent` is a per-frame threshold with no hysteresis, and these drum-only fixtures contain true silence between hits, so 35% of the groove's own frames in the 10 s before the gap are flagged silent; read Tempo/Reliability/BPM instead), `Reliability = Approximate`, `Tempo = Locked`, BPM 127.8; a consumer reading `Latest` at t = 23.9 s sees exactly that snapshot, 4 s old, with no indication of staleness (there is no age or availability field; `CapturedAt` is the only clue and Show does not check it). First snapshot after the gap: t = 24.01 s, `Beat.Phase` = 1.00, `BeatCount` 37 → 37, `Tempo` = Locked.

### A. Spectral resolution (production `EnergyAnalyser` at 48 kHz)

| Measurement | Production (512-sample hop, zero-padded to 2048) | Reference (true 2048-sample Hann) |
|---|---|---|
| Bin spacing (Hz) | 23.4 | 23.4 |
| −3 dB width of a 500 Hz sine (Hz) | 130 | 36 |
| Separate spectral peaks seen for 100 Hz + 160 Hz tones (should be 2) | 1 | 2 |

Named-band attribution: a 40 Hz tone gives SubBass 0.020 / Bass 0.012; an 80 Hz tone gives SubBass 0.023 / Bass 0.020 (SubBass is 20-60 Hz, Bass 60-250 Hz). A 1 kHz sine of amplitude 0.8 (RMS 0.56) reads Mid = 0.012; the code comment says a full-scale sine reads about 1.0.

### A. Experimental contract models (isolated; not production)

**Sequenced event journal** — every perishable event the scenario `full-128` produces (+ a retained state change every 7 s), read by independent cursors; `maxAge` 250 ms; ring capacity 1024 unless noted.

| Consumer | Produced | Delivered | Skipped (stale) | Missed (overrun) | Retained delivered | Duplicates | In order | delivered+skipped+missed(+unread)=produced |
|---|---|---|---|---|---|---|---|---|
| Show 30 Hz | 215 | 215 | 0 | 0 | 5/5 | 0 | yes | holds |
| DMX 44 Hz | 215 | 215 | 0 | 0 | 5/5 | 0 | yes | holds |
| Show 30 Hz, jitter 6 ms, 10% dropped | 215 | 215 | 0 | 0 | 5/5 | 0 | yes | holds |
| Show 30 Hz, 400 ms stall every 5 s | 215 | 211 | 4 | 0 | 5/5 | 0 | yes | holds |
| Show 30 Hz, one 8 s stall | 215 | 173 | 42 | 0 | 5/5 | 0 | yes | holds |
| Show 30 Hz, one 8 s stall, ring of 16 | 215 | 172 | 14 | 29 | 4/5 | 0 | yes | holds |

**Beat crossings under grid revision** — a 128 BPM truth, a tracker model that revises its grid every 1.5–3 s (phase noise σ 15 ms, 5% outliers of ±80 ms), 120 s, consumer polling at 30 Hz with 2 ms jitter. *Time window* reports beats whose time lies in (previous poll, now] on the current grid. *Beat-number cursor* reports each beat number above the last one shown, with its lateness.

| Revision style | Strategy | True beats | Emitted | Duplicates | Skipped | Flagged stale | Latency med ms | Latency p95 ms | Discontinuities |
|---|---|---|---|---|---|---|---|---|---|
| PhaseCorrections | time window | 253 | 252 | 1 | 2 | 0 | 11.5 | 37.4 | 0 |
| PhaseCorrections | beat-number cursor | 253 | 253 | 0 | 0 | 0 | 12.0 | 37.7 | 0 |
| PhaseAndTempo | time window | 253 | 252 | 1 | 2 | 0 | 11.0 | 46.2 | 0 |
| PhaseAndTempo | beat-number cursor | 253 | 253 | 0 | 0 | 0 | 11.0 | 46.1 | 0 |
| WithDiscontinuity | time window | 253 | 252 | 1 | 2 | 0 | 11.0 | 40.1 | 0 |
| WithDiscontinuity | beat-number cursor | 253 | 253 | 0 | 0 | 0 | 11.0 | 40.1 | 1 |
| PhaseCorrections, aggressive (sigma 50 ms, every 0.4-0.8 s) | time window | 253 | 251 | 9 | 11 | 0 | 10.4 | 99.8 | 0 |
| PhaseCorrections, aggressive (sigma 50 ms, every 0.4-0.8 s) | beat-number cursor | 253 | 253 | 0 | 0 | 0 | 11.7 | 103.9 | 0 |

**Recovery after consumer stalls** — same grid model with a 400 ms stall every 5 s (and an 8 s stall):

| Consumer | Strategy | Beats acted on | Beats flagged too old to act on | Duplicates | Skipped | Latency p95 ms |
|---|---|---|---|---|---|---|
| Show 30 Hz, 400 ms stall every 5 s | time window | 252 | 0 | 1 | 2 | 157.8 |
| Show 30 Hz, 400 ms stall every 5 s | beat-number cursor | 243 | 10 | 0 | 0 | 51.6 |
| Show 30 Hz, one 8 s stall | time window | 268 | 0 | 1 | 3 | 5914.1 |
| Show 30 Hz, one 8 s stall | beat-number cursor | 222 | 48 | 0 | 0 | 37.5 |


---

# Appendix B — WASAPI probe output (this machine)

Produced by `dotnet run --project Aurora.Audio.Bench -- wasapi --seconds 4`. Phase A had nothing rendering from this
probe (other applications' audio, if any, would appear as packets). Delivery delay = wake time − (packet QPC + packet
duration); negative means the packet's stamped end lies in the future.

### Endpoint

- Device: Speakers (USB Audio)
- Mix format: 48000 Hz, 2 ch, 32-bit, `Extensible`
- Engine period: default 10.0 ms, minimum 3.0 ms
- Render endpoints present: Speakers (USB Audio); DELL U2719D (NVIDIA High Definition Audio); DELL U2719D (NVIDIA High Definition Audio); DELL U2722DE (NVIDIA High Definition Audio); Realtek Digital Output (Realtek USB Audio)

### Event-driven / polled loopback with per-packet timestamps (our own loop)

| Phase | Mode | Packets | Frames | Frames/packet min/med/max | Packet interval ms med/p95/max | Silent/Discont./TsErr flags | Position gaps | QPC÷sample clock slope / jitter p95 | Delivery delay ms med/p95/max | Wakes |
|---|---|---|---|---|---|---|---|---|---|---|
| A. idle (no stream from this probe) | event | 0 | 0 | – | – | – | – | – | – | 20 wakes, 20 timeouts |
| B. −50 dBFS 440 Hz tone playing | event | 400 | 192000 | 480/480/480 | 10.0/10.0/14.0 | 0/1/0 | 0 | 1.00001 / 57 µs | -19.9/-19.6/-18.7 | 400 wakes, 0 timeouts |
| C. digital-silence stream playing | event | 401 | 192480 | 480/480/480 | 10.0/10.0/10.1 | 0/1/0 | 0 | 1.00000 / 47 µs | -19.9/-19.6/-18.8 | 401 wakes, 0 timeouts |
| D. tone for 1.5 s, then the stream stops | event | 192 | 92160 | 480/480/480 | 10.0/10.0/10.1 | 38/1/0 | 0 | 1.00000 / 45 µs | -19.9/-19.7/-18.7 | 214 wakes, 20 timeouts |
| E. same as B but polled (no event handle) | poll | 400 | 192000 | 480/480/480 | 10.0/10.0/15.0 | 0/1/0 | 0 | 1.00002 / 79 µs | -11.5/-4.4/-0.5 | 256 wakes, 0 timeouts |


### NAudio `WasapiLoopbackCapture()` as production constructs it (default settings), −50 dBFS tone playing

- Format: 48000 Hz, 2 ch, 32-bit `IeeeFloat`
- Data callbacks in 4 s: **65**; frames per callback min/median/max: 2400 / 2880 / 3360
- Callback interval ms median/p95/max: 62.4 / 64.4 / 66.9
- Hops (512 samples) per callback if the same: median 5.6




---

# Appendix C — Proposed reconciliation semantics for beat crossings under grid revision (from the experimental models)

A consumer that asks "which beats crossed since I last looked?" is **not** lossless when the grid is revised in between.
The `time window` strategy (report beats whose time lies in (last poll, now] on the current grid) produced duplicates
and skips in the simulation, because a revision can move a beat across the poll boundary in either direction. The
`beat-number cursor` strategy produced none, under the rules below (`BeatGridModel.cs`, `ContractModelTests`):

1. **A beat's identity is its number**, stable across revisions within an epoch. A revision changes *when* beat *n* occurs, never which beat it is.
2. **The consumer keeps the last beat number it was shown** and receives every number in (cursor, floor(position(now))] exactly once.
3. **A revision that lowers position must not re-emit.** A phase correction that puts beats later moves the position back; the cursor never moves backwards, so already-shown beats stay shown.
4. **A revision that places a not-yet-shown beat in the past delivers it late, with its lateness**, and the consumer decides, via a maximum lateness, whether it is still worth acting on. Beats that fell due during a consumer stall are reported the same way, so they are *flagged too old to act on* rather than replayed as a burst (the time-window strategy replayed an 8 s burst: p95 latency 5.9 s versus 38 ms).
5. **Tempo revisions are position-continuous at their effective time** (re-anchored on a whole beat); phase corrections are not, which is why rule 3 is needed.
6. **A discontinuity (renumbering, octave switch, device restart) is an explicit epoch change.** The consumer re-seats its cursor on the new epoch without emitting, and learns of it (`Discontinuities`).

What the models do **not** establish: how a real tracker's revisions are distributed, and how large a phase correction
may be before slewing (stretching the period over several beats) is preferable to stepping.
