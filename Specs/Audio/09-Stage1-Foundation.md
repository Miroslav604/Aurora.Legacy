# Audio Stage 1 — Capture, Timing and Synchronization

**Status: COMPLETE for Aurora's intended use (a personal DJ lighting system on a dedicated PC with a fixed audio setup). Not comprehensively hardware-validated.** Automated validation is complete (2026-11-12, Visual Studio MSBuild, Debug x64, `dotnet test --no-build`): Audio 308 of 308, Show 1 242, Rig 244, DMX 165 (+6 skipped), UI 86 all passed, Stage 1 benchmarks match. Live capture timing, timestamp semantics, availability, idle behavior and 15 Start/Stop cycles were validated on this PC (2026-11-12/13). Recovery from *physical device failure* (unplug, hardware switching, disable, sleep/resume) was **deliberately not tested on hardware** and is accepted as out of scope; the implementation and its automated coverage remain in place. See "Validation status". "Measured" figures come from `Aurora.Audio.Bench` on the reference machine (Speakers (USB Audio), 48 kHz, 2 ch, shared mode, engine period 10 ms).

Scope: infrastructure correctness (when audio happened, whether it is trustworthy, how consumers read it). Not musical
detection quality — BPM/percussion algorithms are unchanged (Stage 0 baseline: `08-Stage0-Baseline.md`).

## Architecture

```
capture thread      analysis thread                         any thread
WasapiLoopbackSource → PacketQueue (SPSC) → AudioIngest → AudioPipeline (unchanged DSP)
 (copy + QPC stamp)                          │  → AudioSnapshot (Latest, legacy event bus)
                                             │  → AudioEventJournal  (IAudioEventStream)
                                             └→ GridAdapter → BeatTimeline (IAudioTimeline)
supervisor thread: open/recover device with bounded backoff, watchdog
```

- **AudioTime** — one monotonic time type (`Stopwatch` ticks). All musical timestamps are AudioTime. `DateTimeOffset.UtcNow`
  is never used for musical timing; `CapturedAt` is a compatibility projection `wallBase + (AudioTime − monoBase)`.
- **AudioClock** — linear fit `time(n) = a + b·n` from per-packet device stamps (sample position → AudioTime). Drift is the
  fitted slope (never accumulated; limit ±500 ppm, otherwise rejected and reported). Fallback when no stamps exist:
  arrival-time lower envelope, flagged by `ClockSource.ArrivalLowerEnvelope`.
- **Packet timestamp semantics, measured.** Stage 0 found the loopback packet QPC stamp about 20 ms ahead of callback arrival. Stage 1 (`Aurora.Audio.Bench live semantics`) renders clicks through a shared-mode stream whose own device clock (`AudioClockClient` position + QPC) gives the time each click is played, and compares it with the loopback stamps of the captured clicks: **stamp-derived click time minus render-device play time = +1.34 ms median (p05 1.31, p95 1.38; 20 of 20 clicks)**, while click time derived from packet *arrival* is -18.6 ms (the data reaches the application about 18.6 ms before the device plays it). The packet stamp is therefore the device **presentation time**, agreeing with the render clock to about 1.3 ms. AudioTime is that timeline; the roughly 20 ms lead is *not* compensated and is exposed as `AudioStatus.StampLeadSeconds`; consumers may see event times slightly ahead of `IAudioService.Now`. Verified on one device and driver only.
- **AudioIngest** — runs on the analysis thread. Hop times come from sample positions, never from arrival. Gaps are bridged
  with explicitly `Synthetic` hops (held 60 ms behind real time so late packets win), overlaps are trimmed, a synthetic run
  longer than 1 s or any restart begins a new **epoch** (detectors reset, `FrameId` stays monotonic).
- **Availability**: Starting / Live / Silent / Interrupted / Stopped with hysteresis. `SilenceSource` distinguishes
  `DeviceFlag` (device says silent), `DigitalZeros` (packets delivered, all ~0) and `NoPackets` (device delivers nothing —
  an idle loopback endpoint). Synthetic samples are flagged `FrameFlags.Synthetic` and never generate percussion/transient
  events; genuine device silence is `FrameFlags.DeviceSilent`.
- **AudioEventJournal** — bounded ring, per-slot seqlock, monotonic sequence ids, `EventTime` (when it happened) separate
  from `ProducedAt` (when published), `Retained` events (availability, epoch, grid-state changes — always delivered in
  order) vs `Perishable` (percussion — skipped and counted when older than the reader's max age). Independent cursors;
  reads are non-destructive; results report `Delivered`, `SkippedStale`, `Missed` (overrun). The legacy `AudioEventBus`
  still fires from the analysis thread for existing subscribers.
- **BeatGrid / BeatTimeline** — one immutable linear model (`AnchorTime`, `AnchorBeat`, `PeriodSeconds`) so BPM and phase
  cannot disagree; state (Locked/Holding/Lost) and confidence are *functions of time* (Holding after 1.6 beats without
  evidence, Lost after 8, confidence decay τ = 4 s). `PositionAt(t)` answers for any monotonic time. `Poll(ref cursor, now,…)`
  returns beat crossings per consumer cursor (Appendix C rules: a beat number is emitted at most once; a backward phase
  correction never re-emits; a forward correction delivers late with `LatenessSeconds`; beats older than the consumer's
  limit are `IsStale`; a grid epoch change re-seats the cursor without emitting; the cursor never moves backward).
- **GridAdapter** — fits the grid to the detector's *observed* `IsBeat` pulses (hop end − 1.5 hops; the detector confirms a peak one
  frame late). Period = median of the last 8 pulse intervals (each divided by the beats it spans); phase = latest pulse.
  Fused BPM is only a diagnostic (`PublishedBpm`). Beats are numbered by the grid. Ghost pulses (< 0.5 period) are ignored;
  off-grid pulses are ignored until 4 in a row, then the grid is rebuilt under a new grid epoch — unless the last three agree with each other at whole periods, which is a phase slip and re-anchors the grid as an ordinary revision (same epoch, numbering continues). Bars are `Counted`, never claimed detected.
- **AudioService** — three threads (capture, analysis, supervisor). Start failure throws on first open; later faults →
  `Interrupted`, bounded backoff (8 fast attempts 0.25 → 5 s, then every 30 s), capture-hang watchdog, repeatable Start/Stop.

## Adapter timing contract

1. Every beat the grid reports lies on an observed detector pulse (no invented beats; no dropped pulses except ghosts).
2. Beat identity is stable within a grid epoch: numbers are consecutive, each delivered at most once per consumer.
3. A revision changes future predictions only; it cannot re-emit or renumber delivered beats.
4. Incompatible renumbering (rebuild, restart, audio epoch) is a new grid epoch, announced via `GridStateChanged`/`EpochChanged`
   and by `BeatPollResult.EpochChanged`; consumers re-seat, they do not replay.
5. BPM and phase are one object; `PublishedBpm` may disagree with it and is diagnostic only.

Test coverage for the contract: `Stage1/TimelineTests.cs` (rules on the production timeline), `Stage1/ReplayConsumerTests.cs`
(`GridBeats_AreFaithfulToTheObservedPulses_WhateverTheDetectorGetsWrong`, run on scenarios the detector gets wrong).
Not executed yet — see below.

## Epoch versus grid epoch

- **Audio epoch** (`AudioSnapshot.Epoch`) = continuity of the *captured stream*: a new epoch begins at start, on capture restart after a fault, and when real audio returns after more than 1 s of synthetic audio. Detectors are reset.
- **Grid epoch** (`BeatGrid.GridEpoch`) = continuity of *beat numbering*. It changes on every audio epoch change, and when the adapter abandons and rebuilds a grid (pulses stopped fitting).
- Ordinary grid **revisions** (a pulse refines period/phase), phase corrections and **phase slips** change neither. In this stage the adapter was changed to re-anchor a grid whose last three off-grid pulses agree with each other at whole periods (a phase slip after a detector dropout) as a revision, keeping the epoch and the numbering. Evidence: `full-124` previously produced 4 grid epochs in 28 s from this alone, now 1; a test asserts that `Epoch` is constant and `GridEpochs == 1` on all grid scenarios.

## Defects found by validation and fixed in Stage 1

1. **Idle endpoint reported Interrupted.** A device that never delivers a packet produced no snapshots, so the service's stall check reported `Interrupted` after 1 s. Fixed: once the starting grace passes, the ingest seeds its clock from the monotonic clock and bridges with flagged synthetic silence (`Silent`/`NoPackets`, `Latest` advances). Idle then music after more than 1 s of synthetic audio begins a new epoch.
2. **Late silent bursts corrupted the clock.** After playback stops this device delivers Silent packets in bursts of about 10 every about 110 ms (arrival about 80 ms late, contiguous correct stamps, one packet missing between bursts; `Aurora.Audio.Bench live tail`). Whole-hop synthetic bridging plus a 5 ms gap tolerance left up to 5 ms of sample-count error per burst, which the fit read as +470 ppm drift (live: -107 ppm). Fixed: after synthetic audio the gap/overlap is accounted exactly (half a sample tolerance), and late silent or discontinuous packets no longer feed the stamp-lead diagnostic. Replay of the burst pattern: drift 469.5 to 0.0 ppm; a test covers it.
3. **GridAdapter phase slip** (above).
4. **A restarted epoch could begin with phantom synthetic audio.** `AudioIngest.Pump` measured the starting grace from when the ingest was created, not from the start of the current epoch. After a recovery requested a new epoch, the next pump (which runs before the new source's first packet) found the un-anchored epoch past the grace and anchored it at "now"; the first real packet is stamped about 20 ms later, so `Accept` filled the difference with flagged synthetic zeros at the start of the new epoch (replay: 6 384 samples, 133 ms, in a test). Fixed: the grace is measured per epoch (`_epochStartedAt`, set in `BeginEpoch`), so a restarted epoch is anchored by its first packet. Consequence: a recovered device that then stays idle gets its first synthetic frame after the starting grace again (about 0.57 s), as on a fresh start, still within the 1.0 s stall limit. Epoch numbering, timestamps, the clock fit and the recovery sequence are unchanged. Regression test: `IngestTests.ARestartedEpoch_BeginsFromTheFirstPacket_…`.

### Lifecycle contracts clarified by validation

- **`Availability` can precede the first snapshot.** `Latest` is null until the first hop is processed (`IAudioService`). On an idle device `Availability` becomes `Silent` when the starting grace ends and the first (flagged synthetic) snapshot follows about 70 ms later (fill hold-off plus one hop; measured 320 ms and 400 ms with a 0.3 s grace). Consumers must tolerate `Silent` with `Latest == null`.
- **`Energy.Percussion` is null on an idle device**, as for any silent signal (null during warmup and whenever `isSilent`; `01-Architecture.md`).
- **Bridging starts about 90 ms after a fault** (idle-before-fill 50 ms plus fill hold-off 60 ms). A recovery that opens the new source sooner begins the new epoch first, so the old epoch may carry no synthetic hop at all; this is correct (the gap is discarded with the epoch). The invariant is that synthetic hops of the interruption never appear in the new epoch (`ADeviceFault_RecoversIntoANewEpoch_AndBridgeHopsNeverLeakIntoIt`, run at 50 ms and 400 ms first retry).

## Known limitations (documented, deliberately not fixed in Stage 1)

| Scenario | Observed | Cause |
|---|---|---|
| `full-120` (constant 120 BPM, kick every beat) | legacy `IsBeat` pulses every 1.0 s; fused BPM 60.2, `Tempo = Locking`; grid 60 BPM (half time) | detector octave ambiguity (`Aurora.Audio.Bench s1pulses full-120`) |
| `full-124` | pulses 0.725 s apart (about 1.5 beats) with about 2 s dropouts; grid about 83 BPM, bridged by flagged predictions, re-anchored after three off-grid pulses | same; the adapter stays faithful to the pulses |
| `ramp-120-140`, `step-*` | half-time lock / no re-acquisition after large steps | detector |
| `full-128` | pulses every 0.47 s, fused 127.8, `Locked` | correct |

These are **input** errors: the adapter does not combine or correct tempo estimates. They are preserved as `KnownLimitation_*` characterization tests and Stage 0 accuracy scenarios and must be flipped when the detector is replaced. Accuracy assertions were not weakened: the grid-fidelity contract (`GridChecks`) is that every delivered beat is on an observed pulse or is a whole-period bridge from the newest pulse, nothing else; it is checked on all of them, with 0 violations in the bench run.

Other limitations: the adapter predicts through detector dropouts (flagged `IsExtrapolated` after 1.6 periods); the first seconds of a stream have a noisy slope estimate (live: 288 ppm at 1 s, under 2 ppm by 8 s; position error under 0.5 ms throughout); bars are counted, not detected; device change, removal, disable and sleep/resume were **not** exercised on hardware (the code path is the same fault, supervisor, recovery sequence as tested with fake sources; it needs a manual `Aurora.Audio.Bench watch` session); `AudioPipeline.PushSamples` (arrival-stamped legacy ingestion) is retained only for baseline comparison; `Latest` is not cleared on Stop (check `Availability` / `AgeAt`).

## Behaviour changes versus the Stage 0 baseline

- An idle loopback device yields continuous *synthetic silent* snapshots (flagged, `Availability = Silent`, `SilenceSource = NoPackets`) instead of a frozen `Latest`; the first snapshot after Start on an idle device takes about 0.64 s (starting grace), about 30 ms when audio plays.
- `CapturedAt` is derived from the stream clock, not callback arrival; `FrameId` is monotonic across epochs; `SessionId` is per ingest instance.
- `AudioSnapshot`, `AudioStatus`, `FrameFlags` gained members; none removed. The Stage 0 D5 characterization test was deliberately flipped.
- DSP, thresholds and detectors are unchanged: `Aurora.Audio.Bench s1compat` (26 scenarios, ideal capture) shows **0** differences in beat, reliability, tempo state, energy, percussion and silence flags; published BPM identical to float noise (under 0.0005); extra Stage 1 frames are only the flagged synthetic tail (about 0.9 s after the signal ends).

## Measurements (Release, reference machine)

Benchmark tables: `10-Stage1-Benchmarks.md` (generated by `Aurora.Audio.Bench stage1`). Highlights, full-128, 60 ms NAudio-style batching, legacy to Stage 1: beat MAD 14.6 to 2.8 ms, kick delay 47.1 to 8.8 ms (equal to ideal capture); every consumer profile (30/44 Hz, jittered, stalled) receives each beat once, 0 duplicates, 0 gaps; injected device drift of up to 300 ppm estimated within 1 ppm, hop-time error at most 11 us at 40 s; per-hop cost 43.6 us vs 42.2 us legacy (budget 10 667 us), 8.0 kB/hop allocated vs 11.6 kB.

Live loopback (`live service`, 12 s groove): availability Starting, Silent (NoPackets), Live, Silent (NoPackets) with no spurious Interrupted; clock source PacketTimestamps, drift settles under 2 ppm, residual 22-26 us, stamp lead 19.9 ms, 0 dropped packets; a 30 Hz consumer received 27 beats, 0 stale, 0 duplicates, 0 journal events missed; process CPU 4.9 % of one core during playback (includes the bench's render thread and polling), 7.6 MB allocated in 12 s. `live cycles`: 15 Start/Stop cycles on the real device, epoch advanced every cycle, stop 2-8 ms, first snapshot about 0.64 s on an idle endpoint, thread count constant (16).

## Validation status

**Automated validation — complete** (2026-11-12, this PC, Visual Studio MSBuild, Debug x64, `dotnet test --no-build`; no Windows Application Control block occurred, the builds were unsigned because this machine has no signing certificate configured):

| Suite | Result |
|---|---|
| Audio | **308 passed, 0 failed** of 308 (three consecutive full runs; the lifecycle class eight consecutive runs; each lifecycle test also five times in isolation) |
| Show | 1 242 passed |
| Rig | 244 passed |
| DMX | 165 passed, 6 skipped (of 171) |
| UI (x64) | 86 passed |
| Stage 1 benchmark (`Aurora.Audio.Bench stage1`, Release) | sections A-D identical to `10-Stage1-Benchmarks.md`; section E timings are machine-dependent (this PC: 75.0 / 83.4 / 66.8 µs per hop against 42.2 / 43.6 / 45.4 on the reference machine; allocations identical; far inside the 10 667 µs budget) |
| Stage 0 baseline (`Aurora.Audio.Bench bench`) | all 209 accuracy rows identical to `08-Stage0-Baseline.md`; only the cost table differs (machine-dependent) |

History: the first full run (before the corrections below) was Audio 301 of 304; three `ServiceLifecycleTests` failed. Resolution:

1. Stamp-lead assertion assumed the fake source delivers on time — test corrected (arrival can only be late). Passes.
2. `AnIdleDevice_IsSilentWithNoPackets_AndSnapshotsStillAdvance` — the `SilenceSource` product fix (`NoPackets` when the epoch has had no packets or ends in synthetic audio) was already in. The test additionally assumed `Latest` was non-null the instant `Availability` became `Silent`, and that `Percussion` is non-null on an idle device; both contradict the documented contracts (see "Lifecycle contracts clarified"). Test corrected.
3. `ADeviceFault_BecomesInterrupted_ThenRecoversIntoANewEpoch` — the test's 50 ms first retry raced the ~90 ms before bridging starts, leaving 0-2 synthetic frames to observe. Test now uses a 400 ms first retry, and a theory at 50 ms and 400 ms asserts the real invariant. Writing that invariant exposed product defect 4 above (phantom synthetic audio at the start of a restarted epoch), which is fixed in `AudioIngest`.

**Live hardware validation on the target PC — complete** (2026-11-12/13, `Speakers (USB Audio)`, 48 kHz, 2 ch, shared mode, `Aurora.Audio.Bench` Release). Run on a quiet endpoint: a first run was discarded because other applications were rendering audio through the same device (the "idle" phases reported `Live`), and it was repeated with the PC silenced.

| Check | Observed on this PC | Spec / reference | Result |
|---|---|---|---|
| Loopback capture (`wasapi`) | 10 ms packets, 480 frames each, 0 position gaps, packets stamped about 19 ms ahead of arrival, 1 discontinuity flag at start | same | Pass |
| Packet-stamp semantics (`live semantics`) | stamp minus render-device play time: median **+1.23 ms** (p05 0.78, p95 1.41); 20 of 20 clicks; arrival-derived time -18.67 ms | +1.34 ms median; the stamp is the presentation time | Pass |
| Late silent bursts (`live tail`) | about 10 Silent packets per burst, arrival about 80 ms late, contiguous stamps, 1 packet missing between bursts | same pattern | Pass |
| Availability (`live service`) | idle: `Starting` then `Silent`/`NoPackets` at 0.5 s with 0 packets and no spurious `Interrupted`; groove: `Live` at 2.6 s; stopped: `Silent`/`NoPackets` at 15.1 s | `Starting`, `Silent` (NoPackets), `Live`, `Silent` (NoPackets) | Pass |
| Consumer delivery | 30 Hz consumer: 26 beats (music about 25), 0 stale, 0 duplicate beat ids, 0 journal events missed; 0 dropped packets | 27 beats, 0 stale, 0 duplicates | Pass |
| Idle behavior | synthetic silent snapshots advance continuously (observer: first snapshot about 0.7 s, all flagged Synthetic, no leakage) | first snapshot about 0.64 s on an idle endpoint | Pass |
| 15 Start/Stop cycles (`live cycles`) | epoch advanced 15 of 15, stop 8-11 ms, first snapshot 658-682 ms on the idle endpoint, thread count constant (17) | stop 2-8 ms, first snapshot about 0.64 s, 16 threads constant | Pass (stop is a few ms slower, thread count one higher; both stable, no growth) |
| CPU and allocation during playback | 1.7-3.4 % of one core (includes the bench's render thread and polling), 6.5-7.6 MB in 12 s | 4.9 %, 7.6 MB | Pass |
| Clock settling after idle then music | drift 59-264 ppm at 1 s, 10-45 ppm by 6 s, 2-15 ppm at the end; fit residual about 160 µs (peak 480 µs at 1 s); stamp lead 19.9 ms | drift "settles under 2 ppm, residual 22-26 µs" | **Deviation, not a defect** (see below) |

*Clock-settling deviation.* On the idle-then-music path (more than 1 s of synthetic audio, so a new epoch begins when real audio returns) the clock fit settles more slowly and with a larger residual than the figures recorded earlier. It reproduces across three runs and is **identical on the pre-correction build `a6bae24`** (residual 161-165 µs, drift 11-23 ppm), so it was not introduced by the epoch-initialization fix. Position error stays far inside a hop (160 µs against a 10.67 ms hop), no test or contract is affected, and beat delivery is clean. Left as an observation, not investigated further. The earlier figures were measured on a run that had packets from the start.

**Operational reliability (essential) versus hardware-failure resilience (optional).**

- *Essential for Aurora — validated.* Starting and stopping reliably; correct capture timing and presentation-time stamps; truthful availability (`Live`, `Silent` with its cause, `Starting`); idle and silent endpoints producing an advancing, flagged-synthetic timeline instead of a frozen one; no duplicated or skipped beats at Show and DMX rates; bounded CPU and allocation; stable thread count across repeated restarts; a clean new epoch (and no synthetic-frame leakage into it) when capture is restarted — the last covered by automated tests and the Start/Stop cycles.
- *Optional resilience — implemented and covered by automated tests, not exercised on hardware:* unplugging or disabling the output device, switching the default output while running, and Windows sleep/resume. The mechanism is in place (the capture source faults on default-device change, device state change and removal; the supervisor retries with bounded backoff, then slowly and indefinitely; recovery begins a new epoch) and is tested against fake sources, including the corrections above. It is **not verified** against real Windows device events, and behavior there is unknown. Aurora's setup is fixed (dedicated PC, one output, no mid-party hardware changes), so this is accepted rather than pursued. If it is ever needed, `Aurora.Audio.Bench watch` shows the raw Windows notifications, and a short observer around `AudioService` (availability, epoch, `LastFault`, `RecoveryAttempts`, per-epoch synthetic counts) is enough to verify it.

**Not verified, accepted:** physical device failure and reconnection; default-output switching while running; sleep/resume; other devices and drivers (stamp semantics measured on one device and driver); recovery of a device that stays idle after a restart (the first synthetic frame after the starting grace, about 0.6 s, was observed only for a fresh start); a signed build on a machine that enforces Windows Application Control (this PC ran unsigned builds without a block, and has no signing certificate configured).

**Conclusion.** Audio Stage 1 is complete for Aurora's intended use: a fixed personal rig on a dedicated PC. It is **not** claimed to be comprehensively hardware-validated. Rhythm, percussion and transient detection quality is outside Stage 1; see "Known limitations" and `08-Stage0-Baseline.md`.
