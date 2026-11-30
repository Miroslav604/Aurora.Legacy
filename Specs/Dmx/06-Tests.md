# Aurora.Dmx — Testing Strategy

Internal spec. Overview is in `Specs/06-Dmx.md`.

---

## Philosophy

All Aurora.Dmx functionality must be testable without ENTTEC hardware, FTDI drivers, or a live audio or show session. Tests run on any developer machine in CI.

The key seam is `IDmxTransport` (internal): `FakeDmxTransport` captures sent bytes in memory without USB hardware. `RigFrame` is constructed directly in tests; no Aurora.Show or Aurora.Audio wiring is required. `InternalsVisibleTo("Aurora.Dmx.Tests")` makes all internal types accessible to the test project.

---

## Test Project Structure

```
Aurora.Dmx.Tests/
    GlobalUsings.cs
    DmxUniverseTests.cs
    DmxRendererTests.cs
    WashDmxMapperTests.cs
    SpotDmxMapperTests.cs
    SpiderDmxMapperTests.cs
    LaserDmxMapperTests.cs
    AtmosphereDmxMapperTests.cs
    PixelBarDmxMapperTests.cs
    RigToDmxPipelineTests.cs        ← Aurora.Rig → Aurora.Dmx end to end (references Aurora.Rig)
    DmxServiceWorkerTests.cs
    DmxServiceTests.cs
    EnttecUsbProTransportTests.cs   ← [Skip] when FTD2XX.dll absent
    IntegrationTests.cs
    Helpers/
        FakeDmxTransport.cs
        RigFrameBuilder.cs
        UniverseAssert.cs
```

### Test Helpers

| Helper | Purpose |
|---|---|
| `FakeDmxTransport` | `IDmxTransport` impl; captures sent bytes; controllable `TryOpen` return (`DmxOpenResult`) and `TrySend` return (`bool`) |
| `RigFrameBuilder` | Fluent builder for `RigFrame` with per-fixture `FixtureFrame` entries |
| `UniverseAssert` | Assertion helpers: `AssertChannel(ch, expected)`, `AssertRange(start, bytes)`, `AssertAllZero()`, `AssertBytes(startAddress, bytes[])` |

---

## Test Categories

### `DmxUniverse` Tests

| Test | Expectation |
|---|---|
| `SetChannel_ValidRange_Writes` | CH1–512 set correctly; read back matches |
| `SetChannel_ZeroChannel_Throws` / `SetChannel_OutOfRange_Throws` | CH0 and CH513 throw `ArgumentOutOfRangeException` |
| `GetChannel_ZeroChannel_Throws` / `GetChannel_OutOfRange_Throws` | Same for `GetChannel` |
| `CopyTo_513Byte_Throws` | A 513-byte destination throws `ArgumentException` |
| `Clear_SetsAllZero` | All 512 bytes become 0 |
| `CopyTo_WrongSize_Throws` | 511-byte or 513-byte destination throws `ArgumentException` |
| `CopyFrom_WrongSize_Throws` | Same for source |
| `CopyTo_CopyFrom_RoundTrip` | Filled universe → copy out → copy in → identical |
| `Channels_Span_DirectWrite` | Writing via `Channels[i]` matches `SetChannel(i+1, v)` |
| `ReadOnlyChannels_ReflectsWrites` | `ReadOnlyChannels` sees values written via `Channels` span |

---

### `DmxRenderer` Tests

| Test | Expectation |
|---|---|
| `NullFrame_UniverseAllZero` | `frame` argument is null → universe stays black |
| `FixtureInFrame_MapperCalled` | Fixture with matching profile → `mapper.Map` called; bytes appear at start address |
| `UnknownProfile_FixtureDark` | No mapper for fixture's profile → channels not written |
| `ClearBeforeMappers_NoStaleValues` | Prior tick had non-zero values; next tick null frame → all zero |
| `MultipleFixtures_AllDispatched` | 4 fixtures in frame → all 4 mappers called in index order |
| `FrameCountMismatch_ShorterCountUsed` | `frame.FixtureFrames.Count < rig.Fixtures.Count` → min(frame, rig) fixtures mapped; no exception |
| `MapperException_FixtureStaysDark_OthersUnaffected` | `mapper.Map` throws for one fixture → that fixture stays zeroed; others mapped normally; `Render` returns normally |
| `MapperException_ErrorCallbackInvokedOnce` | `mapper.Map` throws on 3 consecutive ticks → error callback invoked exactly once (first occurrence only); no repeated log entries |
| `MapperException_DifferentFixtures_EachLoggedOnce` | Two different fixtures throw on separate ticks → error callback invoked once per fixture (2 total invocations) |
| `ProfileFromFixture_NotFromFrame` | Mapper resolved via `rig.Fixtures[i].ProfileId`; `FixtureFrame` carries no `ProfileId` |
| `StartAddressFromFixture_NotFromFrame` | Bytes written at `fixture.StartAddress - 1 + offset` |

---

### Mapper Isolation Note

Mapper tests that assert "universe remains zeroed" or "channels stay 0" must construct a `DmxUniverse` that has been pre-cleared before calling `mapper.Map`. This mirrors the production path where `DmxRenderer` calls `universe.Clear()` before dispatching any mapper.

### Write-Bound Invariant Note

Each mapper may only write within its fixture's assigned DMX range: 0-based indices `[startAddress - 1, startAddress - 1 + channelCount - 1]`. The per-mapper `AllChannels_CorrectOffsets` tests implicitly verify this by asserting that all expected bytes land at the correct offsets and that no bytes outside the fixture range are non-zero. Integration tests with multiple adjacent fixtures verify that no mapper corrupts its neighbour's channels.

---

### `WashDmxMapper` Tests

| Test | Expectation |
|---|---|
| `AllChannels_CorrectOffsets` | `Dimmer=1.0, R=1.0` → offset 0 = 255, offset 1 = 255 |
| `DimmerAtHalf_Offset0Is128` | `Dimmer=0.5` → offset 0 ≈ 128 |
| `Strobe_WritesToOffset7` | `Strobe=1.0` → offset 7 = 255 |
| `SafetyChannels_AlwaysZero` | Offsets 8 and 9 (CH9, CH10) = 0 regardless of payload |
| `WrongProfile_NoWrite` | `fixture.ProfileId != "wash.limeamber"` → no bytes written |
| `NullPayload_DimmerWritten_ColorsZero` | `frame.Payload == null` → offset 0 = `Dimmer`; offsets 1–7 = 0 |
| `OutOfRangeFloat_Clamped` | Float > 1.0 → 255; float < 0 → 0 |
| `NonZeroStartAddress` | Every offset is relative to `StartAddress`; nothing outside the 10-channel range is touched |

---

### `SpotDmxMapper` Tests

| Test | Expectation |
|---|---|
| `AllChannels_CorrectOffsets` | R=offset 0, G=1, B=2, Lime=3, Master=4 |
| `MasterIsOffset4` | `Dimmer=1.0` → offset 4 = 255 |
| `MasterNotOffset0` | Master dimmer is not written at offset 0 (that is Red) |
| `NonZeroStartAddress` | Offsets relative to `StartAddress` |
| `WrongProfile_NoWrite` | `fixture.ProfileId != "spot.rgbl.5ch"` → no bytes written |
| `NullPayload_DimmerWritten_ColorsZero` | `frame.Payload == null` → offset 4 = `Dimmer`; offsets 0–3 = 0 |

---

### `SpiderDmxMapper` Tests

| Test | Expectation |
|---|---|
| `TiltA_Center_IsDmxMidpoint` | `TiltA=0.0` → offset 0 = 128 |
| `TiltA_Max_IsDmxMax` | `TiltA=1.0` → offset 0 = 255 |
| `TiltA_Min_IsDmxZero` | `TiltA=-1.0` → offset 0 = 0 |
| `TiltB_Center_IsDmxMidpoint` | `TiltB=0.0` → offset 1 = 128 |
| `Master_WritesToOffset2` | `Dimmer=1.0` → offset 2 = 255 |
| `Strobe_Zero_Offset3IsZero` | `Strobe=0.0` → offset 3 = 0 |
| `Strobe_Full_Offset3Is131` | `Strobe=1.0` → offset 3 = 131 |
| `Strobe_Half_Offset3InRange` | `Strobe=0.5` → offset 3 in [8, 131] |
| `LensA1_CorrectOffset` | `Lenses.A1.R=1.0` → offset 4 = 255 |
| `LensA4_CorrectOffset` | `Lenses.A4.White=1.0` → offset 19 = 255 |
| `LensB1_CorrectOffset` | `Lenses.B1.R=1.0` → offset 20 = 255 |
| `LensB4_CorrectOffset` | `Lenses.B4.White=1.0` → offset 35 = 255 |
| `ThresholdCompensation_LowMaster` | Low master + non-zero color → color byte lifted to meet `masterByte × colorByte ≥ 256` |
| `ThresholdCompensation_ZeroColor_NoLift` | Zero color channel → byte stays 0 (no lift applied) |
| `ThresholdCompensation_FullMaster_NoLift` | Master 255 → colour bytes are the plain scaled value |
| `NullPayload_TiltsAtCenter_LensesZero` | `frame.Payload == null` → tilts 128, master and strobe written, all 32 lens bytes 0 |
| `WrongProfile_NoWrite` | `fixture.ProfileId != "spider.rgbw.36ch"` → no bytes written |

---

### `LaserDmxMapper` Tests

| Test | Expectation |
|---|---|
| `Exactly34Bytes_WrittenVerbatim` | `LaserPayload.Channels` with 34 bytes → bytes at fixture start address, offsets 0–33, byte-for-byte equal |
| `FirstByte_MapsToOffset0` | `Channels[0] = 0xAB` → `universe[startAddress - 1] = 0xAB` |
| `LastByte_MapsToOffset33` | `Channels[33] = 0xCD` → `universe[startAddress + 32] = 0xCD` |
| `NullPayload_AllChannelsZero` | `frame.Payload == null` → all 34 channels at fixture address remain 0 |
| `WrongCount_Fewer_AllChannelsZero` | `Channels.Count < 34` → no bytes written; fixture channels remain 0 |
| `WrongCount_More_AllChannelsZero` | `Channels.Count > 34` → no bytes written; fixture channels remain 0 |
| `WrongProfile_NoWrite` | `fixture.ProfileId != "laser.34ch"` → no bytes written |
| `DimmerIgnored_ZeroDimmer` / `DimmerIgnored_FullDimmer` | Any `Dimmer` with a valid 34-byte payload → bytes written verbatim |
| `NonZeroStartAddress` | Offsets relative to `StartAddress` |

---

### `AtmosphereDmxMapper` Tests

The deadband map is the one piece of byte arithmetic in Aurora that a reader cannot check by eye, so the
boundary cases are the point of this set.

| Test | Expectation |
|---|---|
| `PumpZero_Ch1IsZero` | `Pump = 0f` → CH1 byte 0 (pump closed) |
| `PumpOnePercent_Ch1IsFive` | `Pump = 0.01f` → CH1 byte 5 — the first live value, **not** 3 as `v × 255` would give |
| `PumpFull_Ch1Is255` | `Pump = 1f` → CH1 byte 255 |
| `PumpNeverLandsInDeadband` | For every `Pump > 0f`, CH1 byte is 0 or ≥ 5 — never 1–4. Sweeps 0…1 in 10 000 steps; fails against the unclamped formula, which gives 4 at `0.005f` |
| `FanNeverLandsInDeadband` | Same sweep on CH2; the unclamped formula gives 3 at `0.205f` |
| `FanZero_Ch2IsZero` | `Fan = 0f` → CH2 byte 0, which is the hardware's 20% floor, not a stopped fan |
| `FanTwentyPercent_Ch2IsZero` | `Fan = 0.20f` → CH2 byte 0 — identical to `Fan = 0f`, because the hardware has no lower state |
| `FanTwentyOnePercent_Ch2IsFive` | `Fan = 0.21f` → CH2 byte 5 |
| `FanFull_Ch2Is255` | `Fan = 1f` → CH2 byte 255 |
| `PumpAndFanAreIndependent` | `Pump = 0f, Fan = 1f` → CH1 = 0, CH2 = 255; no channel influences the other |
| `ChannelOrder_PumpIsCh1_FanIsCh2` | `Pump = 1f, Fan = 0.21f` → `universe[startAddress − 1] = 255`, `universe[startAddress] = 5`. Guards the reversal that existed in Aurora's specs until 2026-09-26 |
| `NullPayload_BothChannelsZero` | `frame.Payload == null` → both channels remain 0 (pump closed) |
| `WrongProfile_NoWrite` | `fixture.ProfileId != "atmosphere.fazer.2ch"` → no bytes written |
| `DimmerIgnored` | `Dimmer = 1f`, `Pump = 0f` → CH1 stays 0. Guards routing `Dimmer` to the pump |
| `HighStartAddress_WritesWithinUniverse` | `StartAddress = 510` → writes land at indices 509 and 510, nothing out of range, no exception |
| `OutOfRangeValues_Clamped` | `Pump = 1.5f`, `Fan = -1f` → CH1 = 255, CH2 = 0 |
| `WrongPayloadType_NoWrite` | A `SpotPayload` on an Atmosphere fixture → no bytes written |
| `OnlyTwoChannelsWritten` | Nothing outside 510–511 is touched |
| `RepeatedMap_IsIdentical` | The same payload maps to the same bytes 50 times over — fails if rate limiting or smoothing is ever introduced at the DMX layer |

---

### `PixelBarDmxMapper` Tests

| Test | Expectation |
|---|---|
| `MasterDimmer_IsCh1` | `Dimmer` → offset 0 |
| `Strobe_OffAndFull` | Strobe 0 → CH2 = 0; strobe 1 → CH2 = 255 |
| `Strobe_AnyRunningValue_StaysInTheDocumented5To255` | Every strobe above 0 maps into 5–255, never the undocumented 1–4 |
| `Pixel1_StartsAtCh3_InRGBWAUvOrder` | Pixel 1 occupies CH3–CH8 as R, G, B, White, Amber, UV |
| `Pixel8_EndsAtCh50` | Pixel 8 ends on CH50 |
| `EveryPixel_LandsOnItsDocumentedChannels` | Each of the 8 pixels writes its own 6 channels and no other |
| `UvIsIndependentPerPixel` | Eight different per-pixel UV values each land on their own pixel's UV channel (CH8 + 6p) |
| `StartAddress_OffsetsEverything_AndNothingOutsideTheFixtureIsWritten` | Offsets relative to `StartAddress`; bytes outside the 50 are untouched |
| `ColourBytes_AreNotThresholdCompensated` | Low master with a small colour value → colour byte is the plain scaled value |
| `RawChannels_AreCopiedVerbatim_IgnoringFrameDimmerAndStrobe` | 50 raw bytes copied as-is, master and strobe included |
| `RawChannels_WrongCount_FallsThroughToTheSemanticPath` | Wrong-length raw array is ignored by the mapper |
| `NullPayload_WritesMasterAndStrobe_AndZeroesPixels` | Null payload → master and strobe written, 48 pixel channels 0 |
| `WrongProfile_WritesNothing` / `WrongPayloadType_WritesNothing` | No bytes written |

---

### `DmxServiceWorker` Loop Tests

These tests use `FakeDmxTransport`, real `DmxRenderer`, and a controllable `Func<RigFrame?>`.

| Test | Expectation |
|---|---|
| `StartAsync_SetsStateStarting_BeforeReturning` | After `StartAsync()` returns, `State` is `Starting` or later; never `Stopped` |
| `StartAsync_EventuallyReachesPreview` | Fake transport returns `DeviceNotFound` → `State` eventually becomes `Preview` |
| `StartAsync_EventuallyReachesConnected` | Fake transport returns `Success` → `State` eventually becomes `Connected` |
| `StopAsync_StateIsStopped` | `State == Stopped` after `StopAsync` completes |
| `DllMissing_StateIsPreview_NoRetry` | `TryOpen()` returns `DllMissing` → `State == Preview`; no further `TryOpen()` attempts |
| `DeviceNotFound_StateIsPreview_Retries` | `TryOpen()` returns `DeviceNotFound` → `State == Preview`; retries once the interval has elapsed (manual clock); never `Faulted` |
| `OpenFailed_BeforeAnySuccess_StateIsPreview` | `TryOpen()` returns `OpenFailed` with `_hasEverConnected == false` → `State == Preview`, not `Faulted` |
| `PreviouslyConnected_SendFails_StateIsFaulted` | Transport open and sending; `TrySend()` returns false → `State == Faulted` |
| `Faulted_BackoffElapses_TransportRetried` | After `Faulted`, a send failure is followed, once the 1-second backoff has elapsed, by another `TryOpen()` call. (The transient `Connecting` state is not asserted: with a fake that then reports `DeviceNotFound` it is left again within a tick.) |
| `ShutdownSendsAllZeroFrame` | `StopAsync()` → transport receives 512 zero bytes before `Close()` |
| `CatastrophicWorkerException_StateIsStopped` | Catastrophic exception in worker loop (the frame delegate throwing) → outer catch fires, cleanup runs, `State == Stopped`; app continues |
| `CopyUniverseSnapshot_ReflectsLatestRenderedFrame` | After a render, `CopyUniverseSnapshot` returns the rendered bytes |
| `CopyUniverseSnapshot_AfterStop_IsAllZero` | After `StopAsync`, the snapshot is all zeros |
| `StartAsync_Idempotent` | Second `StartAsync()` call is a no-op |

---

### Reconnect Tests (`ReconnectTests.cs`)

The worker takes an injectable clock; these tests advance a `ManualClock` by hand while the loop runs at real 44 Hz, so nothing waits a real second.

| Test | Expectation |
|---|---|
| `NeverConnected_FirstAttemptIsImmediate_ThenOnePerInterval` | One open attempt at start, none while the clock is still, one per elapsed 1 s interval (measured from the previous attempt); state `Preview` |
| `NeverConnected_OpenFailed_IsPreview_AndPaced` | `OpenFailed` before any success → `Preview`, retried at the interval, never `Faulted` |
| `NeverConnected_DeviceAppears_ConnectsAfterTheInterval` | `DeviceNotFound` then `Success` → `Connected` once the interval passes |
| `NeverConnected_AttemptIsReportedAsPreview_NotConnecting` | The state during the very first attempt is `Preview` |
| `DllMissing_IsTerminal_EvenWhenTheClockAdvances` | `DllMissing` → one attempt only, however far the clock moves |
| `SendFailure_NoRetryUntilTheIntervalHasElapsed` | After a send failure: no retry at 0.9 s, one at 1.1 s |
| `AfterConnection_FailedRetry_RemainsFaulted_NeverPreview` (×2) | Retry returns `DeviceNotFound` / `OpenFailed` → settles on `Faulted`, never observed `Preview`, over three consecutive retries |
| `AfterConnection_RetriesArePaced_NotPerTick` | A failed retry reschedules one interval ahead; no per-tick retries |
| `Connecting_IsReportedOnlyDuringTheRetryAttempt` | State observed inside `TryOpen` is `Connecting`; it returns to `Faulted` afterwards |
| `Recovery_ReconnectSucceeds_AndFramesFlowAgain` | A successful retry → `Connected` and new frames reach the transport |
| `SendFailure_ClosesTheTransport_BeforeAnyReconnect` | The worker calls `Close()` after a failed send; `IsOpen` is false; no second open yet |
| `Shutdown_AfterAFault_StillClosesAndStops` | `StopAsync` after a fault still closes the transport and ends `Stopped` |

---

### `DmxService` Forwarding and Disposal Tests

| Test | Expectation |
|---|---|
| `State_ForwardsWorkerState` | `DmxService.State` reflects underlying worker `DmxServiceState` at each lifecycle stage |
| `StartAsync_ForwardsToWorker` | `await dmxService.StartAsync()` → worker transitions away from `Stopped` |
| `StopAsync_ForwardsToWorker` | `await dmxService.StopAsync()` → `State == Stopped`; all-zero frame sent before close |
| `DisposeAsync_WhenRunning_CallsStopAsync` | `await using` triggers `DisposeAsync()` → `StopAsync()` called; all-zero frame sent; `State == Stopped` |
| `DisposeAsync_IsIdempotent` | `DisposeAsync()` called twice → no exception on second call; `State` remains `Stopped` |

---

### `EnttecUsbProTransport` Tests (hardware-dependent)

```csharp
[Fact(Skip = "Requires FTD2XX.dll and ENTTEC device")]
public void TryOpen_WithDevice_ReturnsSuccess() { ... }
```

| Test | Condition |
|---|---|
| `TryOpen_WithDevice_ReturnsSuccess` | ENTTEC device present → returns `Success` |
| `TryOpen_NoDll_ReturnsDllMissing` | `FTD2XX.dll` absent → returns `DllMissing` without throwing |
| `TryOpen_NoDevice_ReturnsDeviceNotFound` | DLL present, no device → returns `DeviceNotFound` |
| `TrySend_512Bytes_ReturnsTrue` | Valid 512-byte frame → returns true |
| `TrySend_WrongSize_Throws` | Non-512 input → `ArgumentException` |
| `Close_Idempotent` | `Close()` twice → no exception |

**Status:** the six tests above are `[Fact(Skip = ...)]` stubs with commented-out bodies; none executes. The 518-byte packet framing, the `Set DMX Mode` command, the open/purge sequence and the real `FT_Close` on a failed write are therefore verified only by the hardware running.

Four tests do run without hardware (they hold with or without `FTD2XX.dll` and an adapter): `TrySend_NeverOpened_ReturnsFalse_WithoutThrowing_AndStaysClosed`, `TrySend_WrongSize_ThrowsEvenWhenClosed`, `Close_IsIdempotent_InEveryState_AndDisposeAfterCloseIsSafe` and `TryOpen_RepeatedAttempts_NeverThrow_AndIsOpenMatchesTheResult`. The native handle itself sits behind static P/Invoke with no test seam, so "a failed write closes the handle" is covered only through the worker's `Close()` call (above) and by inspection.

---

### `RigToDmxPipelineTests`

Aurora.Rig renderers feeding the real Aurora.Dmx mappers (no Show, no worker). Covers wash/spot/spider/laser end to end, master dimmer independent of emitter bytes, `Wash_SafetyChannels_AlwaysZeroAfterRig`, `FullRig_AllFixtures_NoChannelOverlap`, and the `RawChannels` verbatim, independence and wrong-count-goes-dark cases for Wash, Spot and Spider (`*RawChannels_*`). These assert structure, not colour policy: they use pure primaries and "anything non-zero" checks, so a change to a Rig decomposition should not break them.

---

### Integration Tests

End-to-end from `RigFrame` to transport bytes, exercising `DmxServiceWorker` + `DmxRenderer` + real mappers + `FakeDmxTransport`.

| Test | Expectation |
|---|---|
| `WashFixture_CorrectBytesReachTransport` | `RigFrame` with wash fixture → 10 bytes at correct universe address |
| `NullFrame_TransportReceivesAllZeros` | Null frame → universe black → transport receives all zeros |
| `ShutdownAllZeros_BeforeDispose` | `StopAsync()` → transport's last received frame is all zeros |
| `NeverConnected_StateIsPreview_NotFaulted` | `DeviceNotFound` on every attempt → state remains `Preview`; never `Faulted` |
| `PreviouslyConnected_SendFails_StateIsFaulted` | Transport was open; `TrySend()` returns false → `State == Faulted` |
| `AdjacentFixtures_NoChannelCorruption` | Two adjacent fixtures in rig; render both → each fixture's mapper writes only within its own channel range; no byte from either mapper appears in the other fixture's range |

---

## Naming Convention

```
{Class}_{Condition}_{Expected}
```

Examples:
- `WashDmxMapper_SafetyChannels_AlwaysZero`
- `DmxServiceWorker_PreviouslyConnected_SendFails_StateIsFaulted`
- `DmxRenderer_NullFrame_UniverseAllZero`
- `LaserDmxMapper_DimmerIgnored_ZeroDimmer`

---

## What Is NOT Tested Here

- Stage preview rendering — Aurora.UI / Aurora.Rig territory
- `RigFrame` construction or `FixtureFrame` validity — Aurora.Rig tests
- Show director behavior, transitions, beat detection — Aurora.Show / Aurora.Audio tests
- UI layout or WinUI 3 controls — not in scope for unit tests
