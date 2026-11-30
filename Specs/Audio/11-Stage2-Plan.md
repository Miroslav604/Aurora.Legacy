# Aurora.Audio — Stage 2: Lighting-Driven Plan

**Status: PLAN — approved; final decisions incorporated (section 8). Nothing in this document is implemented.** Stage 1 (`09-Stage1-Foundation.md`) is the foundation and is complete for Aurora's intended use.

**Guiding principle.** Aurora is DJ lighting software, not an audio analyzer. The success criterion is *better lighting synchronized to music*, not more elaborate analysis. Every capability below answers three questions: what musical behavior must Aurora recognize, what lighting experience does that enable, and how will we measure that the experience improved.

Audio reports musical facts; Show decides what they mean. Audio never prescribes fixtures, counts, arrangements or brightness.

---

## 1. Where we start (measured and read, not assumed)

| Capability | Today | Evidence |
|---|---|---|
| BPM and beat sync | Works on steady 128 BPM: exact BPM, `Locked` in 2.8 s, beat scatter 2.5 ms. Fails elsewhere. | `08-Stage0-Baseline.md` (synthetic): half-time 77-100 % on 120/140/150 BPM; no sustained exact tempo in 6 of 15 steady scenarios; a new tempo is never published after a step; a 126 to 132 cross-fade takes 9.6 s; a quarter-beat phase error at 85 BPM. |
| Rhythm activity | **Absent.** Nothing says the rhythmic foundation is present or gone. | Inside a breakdown 20 beats are still flagged and reliability stays at least `Approximate` 100 % of the time; noise reads `Approximate` 87 % of the time. |
| Musical energy | Crude and absolute. | `Overall` is absolute RMS; `EnergyDelta` is one hop against a 5.8 s average (spikes on every kick); `Section` is only Silent / LowEnergy / Groove; thresholds are absolute (the same mix at -40 dB yields nothing). |
| Accents | Kick is precise when it fires; it misses many hits. | Drums-only precision 100 %, delay 5-11 ms; mixed-material recall 30-61 %; `Transient.IsHit` precision 17-87 %. |

**The largest gap is consumption, not detection.** In code today:

- Show derives beats from a sampled wrap of `Beat.Phase` at the host tick (`MusicalStepping`), i.e. quantized to about 33 ms, and ignores the Stage 1 `BeatGrid` and timeline.
- `TransitionEngine` reads the one-frame flags `Beat.IsBeat` and `Transient.IsHit` by polling; Stage 0 measured such flags as seen by only 12-30 % of polls. This also contradicts `04-Audio.md`, which says to use the `BeatCount` delta and never poll `IsBeat`.
- Nothing in Show reads the event journal or `Percussion`.
- Bars are counted (`BarSource.Counted`), not detected.

Detector improvements are invisible until Show can see them, so C0 comes first.

---

## 2. Architecture rules this plan must respect

Reconciled with `00-Stable-Truths.md`, `02-Architecture.md`, `04-Audio.md`, `Audio/01..07`, `Show/01-Architecture.md` and `CLAUDE.md`, and with the principles of the Aurora Architecture Design Charter (kept outside this repository). From the Charter only its relevant *principles* are used: a single authoritative `ShowDirector`; immediate musical synchronization; controlled darkness and fixture participation; and support for intentionally timer-driven Vibes. The Charter's unresolved Show-architecture ideas are **not** treated as requirements here, and this plan does not redesign Show or the Vibe architecture.

1. **Layering.** Audio does not control lights, know fixtures, Vibes or Party Phases, or write DMX. Show does not touch DMX. Show interprets; Audio describes.
2. **Show stays pure and testable.** The host assembles `ShowContext { Now, Audio }` once per tick and calls `IShowService.Tick`; Show never reads Audio services directly and runs without audio hardware. Therefore the host (not Show) drains the journal and reads the grid, and hands Show an immutable per-tick slice.
3. **Graceful degradation is unchanged.** Signal ladder: Quiet/Silent suppresses; stable rhythm drives timing from beat/BPM; weak rhythm from energy signals; weak energy from the timer. Beat sync improves the show but is never required. Null or stale audio must keep working. **Timer-driven Vibes are legitimate, not only a fallback:** nothing in Stage 2 may make a Vibe depend on audio, and a Vibe that ignores audio behaves exactly as before.
3a. **One authoritative director.** Audio facts enter Show only through `ShowContext`, to the single `ShowDirector`; no engine reads an Audio service on its own.
4. **Immutable snapshots; additive contracts.** New fields and journal kinds are added; nothing is renamed or renumbered. Stage 1 timing, epoch, `BeatGrid` and journal contracts are preserved. Synthetic hops never produce percussion or accent events.
5. **Detector independence** (`03-RhythmPath.md`): detectors stay algorithmically independent and do not share internal state. They may share the same input frame.
6. **Non-goals** (`04-Audio.md`): no tap-tempo handler, no external BPM source, no music-information-retrieval. Any operator tempo guidance is therefore a *bias on ambiguous octaves*, not a BPM source.
7. **Naming** (`CLAUDE.md`): `State`, `Snapshot`, `RuntimeConfig` suffixes; Party Phase; Vibe. No legacy DTO names.
8. **Explicitness over extensibility.** A few accurate outputs; no speculative abstraction.

Delivering an event is not triggering an effect. Audio delivers every event it detects (perishable events carry the stale limit below). **Show decides** which events trigger anything. Rate limits apply to **hard flashes and strobes**, not to musical events in general (section 4, C0).

---

## 3. Checkpoints at a glance

| | Musical behavior | Lighting experience | Depends on |
|---|---|---|---|
| **C0** Reliable Show integration | Every accent and beat reaches Show on time | Pulses land on the kick and steps on the beat, not about one in four | none |
| **C1** BPM and beat sync | Correct tempo, steady phase, quick recovery | Movement stays locked at 120/140/150 BPM and recovers after a track change | C0 (to be visible) |
| **C2** Rhythm activity | The beat foundation is present, gone or back | Lights turn intimate in a breakdown and snap back on the drop, BPM unchanged (the size of the return comes from C3's `Intensity`) | C0, C1 (magnitude: C3) |
| **C3** Musical energy | Continuous, context-relative intensity | Fixture participation, room brightness and movement follow how the music feels | C0 |
| **C4** Musical accents | Meaningful kicks and onsets, fewer misses and false flashes | Cleaner pulses | C0 (informs C1, C2) |

Not in Stage 2: snare, clap and hi-hat classification (optional; revisited only if a Vibe demonstrates a lighting benefit); downbeat detection; physical latency calibration; tension, drop *prediction* and phrase prediction; a new Section taxonomy; per-class evaluation matrices; Show/Vibe redesign.

---

## 4. Checkpoint specifications

### C0 — Reliable Show integration

*Behavior:* every accent and every beat position is available to Show without loss. *Experience:* accents on every kick; beat steps within a tick of the true beat. *Measure:* delivery ratio, beat-position error, hard-flash rate.

**Scope**
- The host holds a journal cursor and reads the Stage 1 `EventStream` once per tick, passing Show an immutable slice of events since the last tick, and the current `BeatGrid`. Show computes beat position at tick time from the grid (`BeatPositionAt`), so ticks no longer quantize beats.
- **Stale-event limit: 150 ms initially**, applied to *perishable* accents (kick, transient and the other perishable kinds) when the host reads the journal. Explicit discard behavior: an accent older than the limit at read time is **discarded**, never replayed late and never delivered out of order; each discard is **counted** (the journal already reports skipped-stale) and surfaced in diagnostics. **Retained** events (availability, epoch, grid state and, from C2, rhythm activity) are never discarded by age and are delivered in order. The limit is tuned only on evidence.
- **The `BeatGrid` is independent of the stale limit.** Beat position is computed from `AudioTime` and the grid at tick time, so a stalled or late tick never makes a beat late or replays it; grid state, epoch and confidence are handled as Stage 1 defines them.
- **Baseline and boundary.** `master` is the implementation baseline; C0 integrates with the existing `master` Show (`ShowContext`, `MusicalStepping`/`MusicalClock`, `TransitionEngine`). The experimental branch `arch/vibe-show-unification` is historical and is not a baseline, and its Show redesign is not reopened. The integration is kept to a **narrow, replaceable boundary**: one immutable audio-feed type carried in `ShowContext`, and one reading point in Show that turns it into the existing signals. Nothing else in Show learns about the journal or the grid, so the feed can be replaced without touching engines or Vibes.
- `ShowContext` gains an immutable audio-events slice and the grid; existing fields stay. `Beat.Phase`, `IsBeat` and the snapshot remain for the UI and as fallback when the grid is `None`.
- **Show safety, not a new subsystem.** Rate limits apply to **actual hard flashes and strobes** (a high-contrast intensity step across a large share of the rig, or a strobe channel), **not** to every musical event; ordinary accent pulses and soft modulation are not rate-limited. Existing Show mechanisms come first. What exists today: Strobe is an operator-triggered, Wash-only, self-expiring burst that no audio event fires; Blackout is operator-triggered; Vibe cadence (`MusicSettings.Cooldown` and quantization) already spaces transitions; beat-driven motion is bounded by tempo. C0 begins with a short audit of these. An audio-driven hard-flash cap is added **only** on a path the audit finds uncovered, and it reuses existing cooldown settings where possible. Initial value: no more than 3 hard flashes per second (common photosensitivity guidance), confirmed during the audit.
- Gating otherwise stays in the existing engines (TransitionEngine, EffectsEngine, MotionEngine): Quiet/Silent suppress, accents require live availability, as the signal ladder says.
- No Vibe, Party Phase or Profile redesign. Timer-driven Vibes are untouched.

**Acceptance**
- In a replay with a 30 Hz tick (jitter, dropped ticks, a 400 ms stall), at least 99 % of Audio-emitted kick/transient events younger than the 150 ms limit reach Show exactly once; older ones are discarded and counted, never replayed (baseline for polled flags: 12-30 %). Retained events are 100 % delivered in order.
- Show's beat position error against the grid's truth is at most 5 ms, with no tick quantization, including across a 400 ms stalled tick.
- A synthetic stream of 12 accents/s is delivered in full, and produces ordinary accent pulses for each; the number of **hard flashes or strobes** it can cause never exceeds the cap.
- With audio null, stale, `Interrupted` or `Silent`, Show behaves as today; a timer-driven Vibe is unchanged (existing Show tests green).

**Validation:** consumer-simulation tests in Show.Tests (no audio); replay of the dataset through the pipeline into Show and inspection of the `RigFrame` preview (no DMX hardware). A live rig check only with approval.
**Specs to amend when implemented:** `02-Architecture.md` (ShowContext), `Show/01-Architecture.md`, `04-Audio.md` (consumption guidance).

### C1 — BPM and beat synchronization

*Behavior:* correct tempo (including half/double), stable phase, quick recovery, honest confidence. *Experience:* movement and effects stay on the beat through ambiguity and track changes. *Measure:* octave-correct BPM, phase error, re-acquisition time, stability.

**Approach:** automatic detection is the foundation. **No fixed BPM range is required for normal operation.**

**Scope**
1. **Diagnose first (offline, no audio).** Hypotheses to confirm on the dataset and the Stage 0 scenarios: (H1) the fusion engine's anti-thrash gate and stale timeout reject genuine tempo steps, explaining "never re-acquires"; (H2) octave selection in the periodicity detectors favours the half-time period on dense or syncopated material. The fix follows the finding; no algorithm is chosen in advance.
2. **Half/double handling.** Detect octave ambiguity (octave-related candidates with comparable support) and prefer one octave only where the evidence supports it. Beats at half or double rate coincide on kicks, so phase stays valid in either octave.
3. **Ambiguity is reported through the existing reliability and confidence** (`RhythmReliability`, `Beat.Confidence`, `Bpm.Confidence`, `Tempo`), which already feed Show's signal ladder. A new ambiguity field is added **only if** the diagnostics show these cannot express it.
4. **Optional operator guidance — design deferred to C1.** Automatic detection remains primary and sufficient for normal operation. If the C1 diagnostics show that automatic handling cannot resolve some ambiguous half/double cases, C1 designs a minimal optional guidance input (default *none*) that biases only among octave-related candidates, never overrides a clear detection, and is not a BPM source (consistent with the `04-Audio.md` non-goals). No form, name or API is fixed by this plan.
5. **Tempo-change recovery.** Faster re-acquisition after cuts and after beat-matched drifts, with reliability and confidence dropping honestly while uncertain.
6. **Deferred, not in Stage 2:** downbeat detection. Bars stay counted from beats; this plan makes no claim about phrase alignment.

**Acceptance** (per clip, on the dataset)
- Octave-correct BPM (within 2 %) within 8 s on at least 90 % of the non-ambiguous steady clips, **with no guidance set**.
- On the designated ambiguous clips Audio may pick either octave but must show reduced reliability/confidence while ambiguous; if guidance is introduced in C1 it is honored within 2 s of being set.
- After a hard tempo change the new tempo is published within 6 s (baseline: never).
- Beat phase error after lock: median at most 20 ms, p95 at most 40 ms; the fixed capture bias (about +16.5 ms synthetic) is a calibration offset, not an error. Drift at most 5 ms per minute.
- At most 0.5 spurious re-locks per minute on steady clips.
- Noise and pad-only inputs are not rated `Stable`/`Approximate` for more than 5 % of the time (baseline: 87 % on noise); reliability falls within 2 s when the rhythm stops.
- Stage 0/1 synthetic results do not regress except where intentionally improved (`KnownLimitation_*` tests are flipped deliberately, one by one).

**Validation:** offline replay of the dataset and the synthetic catalogue (no audio); preview of a Vibe with beat-driven movement on a recorded clip.
**Specs to amend:** `Audio/03-RhythmPath.md`, `Audio/05-Models.md`, and `04-Audio.md` if guidance or a new field is introduced.

### C2 — Rhythm activity

*Behavior:* the rhythmic foundation becomes active, disappears or returns, independently of tempo. *Experience:* breakdowns, builds and drops change the room even when BPM is constant. *Measure:* loss and return latency, false changes.

**Scope**
- A small `RhythmActivityState` in the snapshot: `Activity` (`Absent` / `Present`), time in state and a confidence. It is a *fact about the rhythm*, separate from `Reliability` and `Tempo`.
- Evidence is the presence of regular low-band pulses over the last several beats (this tolerates the current kick recall; accents need far more recall than presence does), supported by bass-band energy relative to context. Grid evidence is used when available.
- A retained journal event `RhythmActivityChanged` (same pattern as `AvailabilityChanged`) so a *return* is never missed by a sampling consumer. **It is minimal: its value is the new state and nothing else** (the event time is when the change was recognized). It carries no magnitude. How strong a return or drop is comes from the continuous `Intensity` (C3), which Show reads at that moment; Audio does not scale drops.
- **Builds and drops are Show's interpretation:** Show combines `Activity` (Absent or Present), `Intensity` (C3) and its own timing. Audio does not label "build" or "drop" and does not predict them.
- Show's signal ladder is amended: `Present` keeps beat/BPM-driven timing; `Absent` moves timing to energy signals even if the beat tracker is still extrapolating.

**Acceptance** (annotated breakdown/build/drop clips)
- Loss detected within 2 s and return within 0.5 s of the annotated times.
- At most 1 false state change per 2 minutes of steady music.
- No `Present` on pad-only or noise inputs beyond 5 % of the time.

**Validation:** offline replay; Show preview of a breakdown/drop clip.
**Specs to amend:** `00-Stable-Truths.md` (signal ladder), `04-Audio.md`, `Audio/05-Models.md`.

### C3 — Musical energy

*Behavior:* how energetic the music feels now, relative to this set, and how that changes. *Experience:* Show scales fixture participation, room brightness, movement and visual intensity; darker, more intimate moments become possible. *Measure:* agreement with annotated levels, volume invariance, stability.

**Scope**
- `Intensity` (0-1), a continuous, **context-relative** energy measure: smoothed multi-band energy ranked against the recent history of the set (a few minutes) with slow adaptation and hysteresis, independent of playback volume. A sensible cold-start behavior (absolute floors with fast adaptation) for the first minutes of a session. It is also the magnitude signal that complements the state-only rhythm-activity event.
- The existing `Overall`, `EnergyDelta`, `EnergySlow`, `Section` and `QuietState` remain unchanged and keep their meaning; `Quiet` thresholds are not altered by this checkpoint.
- Audio does **not** prescribe fixture counts, brightness or arrangements. Show maps `Intensity` to participation and brightness.
- **Deferred:** tension scores, drop-size prediction, any build/drop labelling. Revisit only after C2 and C3 behave reliably.

**Acceptance**
- `Intensity` class (low / mid / high) matches the annotated class on at least 80 % of 8-bar blocks.
- A change of +/-12 dB in playback level changes the class in at most 5 % of blocks.
- At most 1 class change per 16 bars without an annotated change.

**Validation:** offline replay with digitally scaled copies of the clips; Show preview of fixture participation following `Intensity`.
**Specs to amend:** `Audio/02-EnergyPath.md`, `Audio/05-Models.md`, `04-Audio.md`.

### C4 — Musical accents

*Behavior:* meaningful kicks and strong onsets. *Experience:* clean, convincing pulses; fewer missed hits and false flashes. *Measure:* kick recall and precision, delay, false accents per minute.

**Scope**
- Improve kick and strong-onset detection **only as far as it produces a visible benefit** once C0 delivers events. Candidate work: a level-invariant, mix-robust low-band onset signal replacing the current whole-hop zero-crossing and fixed-ratio gates. Evaluate whether the same signal also helps C1 and C2 before committing (detector independence applies).
- `Transient` is derived from a better basis only if the gain is visible. `Percussion` snare/hat/impact fields are **left as they are**: not removed, not improved, not consumed.

**Acceptance**
- On 4-on-the-floor clips: kick recall at least 85 % and precision at least 90 %; median delay at most 15 ms, p95 at most 30 ms (baseline 5-11 ms median, must not regress).
- At most 1 false accent per minute inside breakdowns (baseline kick precision 40 % in synthetic breakdowns).
- Cost at most +100 microseconds per hop and no steady-state allocation (baseline 44 microseconds, about 5 kB per hop).

**Validation:** offline replay; Show preview.

---

## 5. Dataset and validation method

A **small** local dataset; audio stays git-ignored, annotations are committable. About 12 clips of about 90 s (roughly 20 minutes):

| Role | Clips |
|---|---|
| Steady 4-on-the-floor (house, techno) | 3 |
| Octave tests: about 120 BPM and about 140 BPM | 2 |
| Half/double ambiguity: drum & bass, hip-hop | 2 |
| Slightly variable live-drum or funk | 1 |
| Festival-style with build, breakdown and drop | 2 |
| Beat-matched cross-fade, and a hard cut to a new tempo | 2 |
| Quiet intro / low energy | included in a clip above or one extra |

Hold out 4 clips and use them only at checkpoint close-out. Report **per-clip** results; the set is too small for averages to claim general accuracy.

**Annotation (cheapest sufficient):** the existing `real` runner format (`bpm` + `firstBeatSeconds`, or a beat list). For 4-on-the-floor clips the beat list is also the kick truth. New, small text files: breakdown/build/drop times (`sections`) and a low/mid/high label per 8-bar block (`energy`). Kick onsets are tapped only for the 1-2 clips that are not 4-on-the-floor. Estimated effort for you: about 1-1.5 hours. Annotators snap labels to the waveform and re-annotate one clip to check consistency.

**Method:** all checkpoint evaluation is offline replay (deterministic, no audio device). The synthetic catalogue and the Stage 1 tests remain a regression gate, not the target. Tolerances live in the evaluator and are fixed, never tuned per clip. Anything that needs the live device, speakers or the rig is a separate step that requires explicit approval.

---

## 6. Dependencies and sequence

C0 first (plumbing, immediate visible benefit, no new detection). C1 next (highest musical priority, benefits from C0). C2 then builds on C1's grid evidence and C0's retained events; it ships with state-only events, and Show uses C3's continuous `Intensity` for magnitude once that exists. C3 is independent of C1/C2 and may be scheduled in parallel with C2 once C0 is in. C4 last, informed by what C1 and C2 reveal.

Every checkpoint ends with: tests for its acceptance criteria, the relevant spec amendments, a recorded dataset result, and a short note of what changed in the lighting.

---

## 7. What this plan deliberately does not include

The earlier analyzer-heavy proposal's snare/clap/hat classification, per-class confusion matrices, public drum datasets and a 24-clip two-tier annotation project, multi-band onset events, an overlapped-STFT front end as a given, a shared "signal floor" refactor as a step in itself, tension/drop prediction, downbeat detection, physical latency calibration, a rate limit on every event, and a fixed tempo range have all been removed or deferred. Any of them may return only with a demonstrated lighting benefit.

---

## 8. Decisions incorporated

| # | Decision | Where applied |
|---|---|---|
| 1 | Rate limits apply to actual hard flashes and strobes, not to every musical event; existing Show safety mechanisms are preferred. | C0 (audit first; a cap only on an uncovered audio-driven hard-flash path; initial value 3 per second, confirmed in the audit) |
| 2 | 150 ms initial stale limit for perishable accents with explicit, counted discard; retained events never discarded by age; `BeatGrid` timing independent. | C0 |
| 3 | `TempoGuidance` design deferred to C1; automatic BPM detection stays primary. | C1 scope items 3-4 |
| 4 | Reuse existing reliability and confidence reporting; add ambiguity information only if proven necessary. | C1 scope item 3 |
| 5 | `RhythmActivityChanged` is minimal (new state only); continuous `Intensity` represents magnitude. | C2, C3 |
| 6 | Downbeat detection and physical latency calibration deferred. | C1 item 6; section 3 |
| 7 | Charter principles (single authoritative `ShowDirector`, immediate musical sync, controlled darkness and fixture participation, intentionally timer-driven Vibes) are honored; its unresolved Show ideas are not requirements. | Section 2 (rules 3, 3a), C0 acceptance |

## 9. Remaining open items (none blocks approval)

These are implementation-time details, each owned by a checkpoint.

- **C0:** the audit's finding on uncovered audio-driven hard-flash paths, and the final cap value if one is needed.
- **C0:** whether 150 ms needs adjusting once measured against real tick and output latency (changed only on evidence).
- **C1:** whether the diagnostics justify any operator tempo guidance, and if so its minimal form; whether reliability/confidence is sufficient to express octave ambiguity.
- **Dataset:** which clips you supply, and the short annotation pass.
