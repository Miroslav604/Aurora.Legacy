# Aurora.Audio — Stage 1 benchmark comparison

Generated 2026-11-12 00:01 by `Aurora.Audio.Bench stage1` (Release). The Stage 0 baseline report (`08-Stage0-Baseline.md`) is unchanged and remains the reference.
Synthetic scenarios on virtual time; the detectors are the Stage 0 detectors, unmodified. Device stamps are modelled as measured on the reference machine (presentation time, +20 ms).

## A. Sensitivity to capture packetisation (legacy arrival-stamped ingestion vs Stage 1)

Same DSP; the only difference is how hops are timed and fed. If the algorithm were the cause of a difference it would also appear under *ideal-512*.

| Scenario | Capture | BPM exact % legacy → S1 | first exact s legacy → S1 | beat MAD ms legacy → S1 | kick delay ms legacy → S1 |
|---|---|---|---|---|---|
| full-128 | ideal-512 | 100.0% → 100.0% | 3.0 → 3.0 | 2.8 → 2.8 | 8.8 → 8.8 |
| full-128 | event-10ms | 100.0% → 100.0% | 3.0 → 3.0 | 2.5 → 2.8 | 12.5 → 8.8 |
| full-128 | naudio-default-60ms | 100.0% → 100.0% | 3.1 → 3.0 | 14.6 → 2.8 | 47.1 → 8.8 |
| kick-128 | ideal-512 | 100.0% → 100.0% | 2.4 → 2.4 | 2.5 → 2.5 | 7.6 → 7.6 |
| kick-128 | event-10ms | 100.0% → 100.0% | 2.4 → 2.4 | 2.5 → 2.5 | 12.5 → 7.6 |
| kick-128 | naudio-default-60ms | 100.0% → 100.0% | 2.4 → 2.4 | 14.6 → 2.5 | 38.6 → 7.6 |
| full-120 | ideal-512 | 5.3% → 5.1% | 3.2 → 3.2 | – → – | 5.3 → 5.3 |
| full-120 | event-10ms | 5.3% → 5.1% | 3.2 → 3.2 | – → – | 10.0 → 5.3 |
| full-120 | naudio-default-60ms | 5.4% → 5.1% | 3.3 → 3.2 | – → – | 42.1 → 5.3 |
| ramp-120-140 | ideal-512 | 3.2% → 3.1% | 3.2 → 3.2 | 2.6 → 2.6 | 7.8 → 7.8 |
| ramp-120-140 | event-10ms | 3.2% → 3.1% | 3.2 → 3.2 | 2.6 → 2.6 | 11.8 → 7.8 |
| ramp-120-140 | naudio-default-60ms | 3.3% → 3.1% | 3.3 → 3.2 | 12.2 → 2.6 | 38.4 → 7.8 |
| step-120-150 | ideal-512 | 3.3% → 3.3% | 3.2 → 3.2 | – → – | 10.7 → 10.7 |
| step-120-150 | event-10ms | 3.3% → 3.3% | 3.2 → 3.2 | – → – | 20.0 → 10.7 |
| step-120-150 | naudio-default-60ms | 3.4% → 3.3% | 3.3 → 3.2 | – → – | 41.4 → 10.7 |

*Reading:* under *ideal-512* legacy and Stage 1 agree (the algorithms are unchanged). Under realistic capture legacy degrades (beat MAD and kick delay grow with packet size) while Stage 1 matches its own ideal result: the improvement is capture timing, not algorithm. Half-time (full-120) and tempo-step (step-120-150, ramp) failures are identical before and after: detector limitations, preserved for the rhythm redesign.

## B. What Show/DMX-rate consumers receive from the Stage 1 timeline and journal

Beat error is the delivered beat time against the nearest true beat (median / p95, ms). *Gaps* = a beat number skipped inside a grid epoch; *dups* = a beat delivered twice.

| Scenario | Capture | Consumer | beats | dups | gaps | stale | beat err med / p95 ms | kick events | journal skipped-stale | missed |
|---|---|---|---|---|---|---|---|---|---|---|
| full-128 | event-10ms | Show 30 Hz | 76 | 0 | 0 | 0 | 2.8 / 5.9 | 33 | 0 | 0 |
| full-128 | event-10ms | DMX 44 Hz | 76 | 0 | 0 | 0 | 2.8 / 8.5 | 33 | 0 | 0 |
| full-128 | event-10ms | Show 30 Hz, jitter 6 ms, 10% dropped | 76 | 0 | 0 | 0 | 2.8 / 15.7 | 33 | 0 | 0 |
| full-128 | event-10ms | Show 30 Hz, 400 ms stall every 5 s | 75 | 0 | 0 | 2 | 2.8 / 5.9 | 32 | 7 | 0 |
| full-128 | naudio-default-60ms | Show 30 Hz | 76 | 0 | 0 | 0 | 2.8 / 8.9 | 33 | 0 | 0 |
| full-128 | naudio-default-60ms | DMX 44 Hz | 76 | 0 | 0 | 0 | 2.8 / 9.0 | 33 | 0 | 0 |
| full-128 | naudio-default-60ms | Show 30 Hz, jitter 6 ms, 10% dropped | 76 | 0 | 0 | 0 | 2.8 / 8.9 | 33 | 0 | 0 |
| full-128 | naudio-default-60ms | Show 30 Hz, 400 ms stall every 5 s | 75 | 0 | 0 | 2 | 2.8 / 6.2 | 32 | 8 | 0 |
| full-120 | event-10ms | Show 30 Hz | 27 | 0 | 0 | 0 | 4.0 / 4.0 | 30 | 0 | 0 |
| full-120 | event-10ms | DMX 44 Hz | 27 | 0 | 0 | 0 | 4.0 / 4.0 | 30 | 0 | 0 |
| full-120 | event-10ms | Show 30 Hz, jitter 6 ms, 10% dropped | 27 | 0 | 0 | 0 | 4.0 / 4.0 | 30 | 0 | 0 |
| full-120 | event-10ms | Show 30 Hz, 400 ms stall every 5 s | 27 | 0 | 0 | 0 | 4.0 / 4.0 | 25 | 25 | 0 |
| full-120 | naudio-default-60ms | Show 30 Hz | 27 | 0 | 0 | 0 | 4.0 / 6.7 | 30 | 0 | 0 |
| full-120 | naudio-default-60ms | DMX 44 Hz | 27 | 0 | 0 | 0 | 4.0 / 6.7 | 30 | 0 | 0 |
| full-120 | naudio-default-60ms | Show 30 Hz, jitter 6 ms, 10% dropped | 27 | 0 | 0 | 0 | 4.0 / 5.9 | 30 | 0 | 0 |
| full-120 | naudio-default-60ms | Show 30 Hz, 400 ms stall every 5 s | 27 | 0 | 0 | 0 | 4.0 / 6.7 | 25 | 25 | 0 |

*Reading:* every consumer, at any rate, receives each beat once with no gaps; stalls turn into counted *stale* beats and *skipped-stale* events instead of replays. Compare with Stage 0 (defect D2): one-frame flags were seen by only 12–30 % of 30 Hz polls. `full-120` rows show the half-time grid (the detector's pulses), consistent but at half the true tempo.

## C. Audio clock: injected device-clock drift and stamp jitter (full-128, event-10ms)

| Injected drift ppm | Stamp jitter µs | Estimated drift ppm | Fit residual µs | Hop-time error at end (µs) |
|---|---|---|---|---|
| 0 | 0 | -0.0 | 0 | 0 |
| 0 | 60 | 0.2 | 60 | 3 |
| 100 | 60 | 100.2 | 60 | 3 |
| -100 | 60 | -99.8 | 60 | 3 |
| 300 | 60 | 300.2 | 60 | 3 |
| -300 | 200 | -299.3 | 199 | 11 |

*Reading:* the estimated drift follows the injected drift and hop times stay on the device timeline; error does not accumulate over the 40 s run.

## D. Interruptions, restarts and silence (full-128)

| Case | epochs | synthetic s | overlap trimmed samples | grid epochs seen | beat dups | beat gaps (in-epoch) | stale |
|---|---|---|---|---|---|---|---|
| no interruption | 1 | 0.91 | 0 | 1 | 0 | 0 | 0 |
| 80 ms dropout at 14 s | 1 | 0.99 | 0 | 1 | 0 | 0 | 0 |
| 400 ms dropout at 14 s | 1 | 1.31 | 0 | 1 | 0 | 0 | 0 |
| 3 s interruption at 14 s | 2 | 3.83 | 0 | 2 | 0 | 0 | 0 |
| two 3 s interruptions | 3 | 6.74 | 0 | 3 | 0 | 0 | 0 |

*Reading:* short dropouts are bridged with flagged synthetic audio and stay in one epoch; interruptions longer than the 1 s bridge begin a new epoch (detectors reset, grid renumbered under a new grid epoch) and consumers re-seat without replays or duplicates. (`epochs` counts the initial epoch.)

## E. Cost per hop (full-128, 40 s, event-10ms; Release, one core, includes replay harness overhead on both sides)

| Path | µs per hop (10.67 ms budget) | bytes allocated per hop | hops |
|---|---|---|---|
| Stage 0 legacy ingestion | 42.2 | 11586 | 3691 |
| Stage 1 ingest (clock, journal, grid) | 43.6 | 8051 | 3777 |
| Stage 1 + Show 30 Hz and DMX 44 Hz consumers polling | 45.4 | 15436 | 3777 |

Live-device figures (CPU, allocation, packet-timestamp semantics, availability) are in `09-Stage1-Foundation.md` (`Aurora.Audio.Bench live`).

