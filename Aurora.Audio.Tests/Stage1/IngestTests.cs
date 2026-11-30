using NAudio.Wave;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage1;

/// <summary>The analysis-thread ingest: sample-derived hop times, gap bridging, availability, epochs.</summary>
public class IngestTests
{
    private static readonly Scenario Groove = Scenarios.FourOnFloor(128, full: true, seconds: 20);

    // ── time ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(480, 0.0)]
    [InlineData(480, 4.0)]       // jittery arrivals
    [InlineData(2880, 3.0)]      // 60 ms batches
    [InlineData(1024, 8.0)]
    public void HopTimes_AreSampleDerived_NotArrivalDerived(int packetFrames, double jitterMs)
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, Groove.Samples.Length, packetFrames, jitterMs);
        h.Snaps.Count.Should().BeGreaterThan(1500);
        foreach (var s in h.Snaps.Skip(5))
        {
            double expected = h.StreamStamp((s.FrameId + 1) * 512);
            (s.AudioTime.Seconds - expected).Should().BeApproximately(0, 2e-5, $"frame {s.FrameId}");
        }
    }

    [Fact]
    public void ConsecutiveHops_AreOneHopApart_EvenWhenSeveralComeFromOneCallback()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 10, packetFrames: 2880);
        foreach (var pair in h.Snaps.Zip(h.Snaps.Skip(1)).Skip(5))
            (pair.Second.AudioTime.Seconds - pair.First.AudioTime.Seconds).Should().BeApproximately(512.0 / 48000, 2e-5);
    }

    [Fact]
    public void CapturedAt_IsAWallProjectionOfStreamTime_SoDifferencesAgree()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 6, 480, jitterMs: 3);
        foreach (var pair in h.Snaps.Zip(h.Snaps.Skip(1)))
            (pair.Second.CapturedAt - pair.First.CapturedAt).TotalSeconds
                .Should().BeApproximately(pair.Second.AudioTime.SecondsSince(pair.First.AudioTime), 1e-6);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(-100)]
    public void DeviceClockDrift_IsFollowed_SoHopTimesStayAccurate(double ppm)
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, Groove.Samples.Length, 480, ppm: ppm);
        h.Ingest.Clock.DriftPpm.Should().BeApproximately(ppm, 12);
        var last = h.Snaps[^1];
        Math.Abs(last.AudioTime.Seconds - h.StreamStamp((last.FrameId + 1) * 512, ppm)).Should().BeLessThan(2.5e-4);
    }

    [Fact]
    public void StampLead_IsReportedAsADiagnostic_AndNeverApplied()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 3, 480);
        h.Ingest.Stats.StampLeadSeconds.Should().BeApproximately(IngestHarness.Lead, 0.0005);
        // hop times sit on the device's (presentation) timeline: ≈20 ms ahead of the virtual clock at publication
        var s = h.Snaps[^1];
        (s.AudioTime.Seconds - s.ProducedAt.Seconds).Should().BeInRange(0.005, 0.040);
    }

    // ── gaps ───────────────────────────────────────────────────────────────

    [Fact]
    public void AGapInTheStamps_IsBridgedWithSyntheticSamples_AndLaterHopsStayAligned()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 4, 480);
        long resumeAt = 48000 * 4 + 4800;                 // 100 ms of source never delivered
        h.Feed(Groove.Samples, resumeAt, 48000 * 8, 480);

        var synthetic = h.Snaps.Where(s => (s.Flags & FrameFlags.Synthetic) != 0).ToList();
        synthetic.Count.Should().BeInRange(8, 11);
        h.Ingest.Stats.SyntheticSamples.Should().BeInRange(4800 - 600, 4800 + 600);

        // after the gap every hop is on the stamp line again
        foreach (var s in h.Snaps.Where(x => x.AudioTime.Seconds > h.StreamStamp(48000 * 4 + 4800 + 2000)))
            (s.AudioTime.Seconds - h.StreamStamp((s.FrameId + 1) * 512)).Should().BeApproximately(0, 5e-5);
        h.Snaps.Select(s => s.Epoch).Distinct().Should().ContainSingle("a short gap does not end the epoch");
    }

    [Fact]
    public void SyntheticHops_AreFlagged_AndNeverProducePercussionOrTransientEvents()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 6, 480);
        long headSeq = h.Journal.Head;
        h.Idle(0.6);                                              // device goes quiet; synthetic hops start
        h.Snaps.Count(s => (s.Flags & FrameFlags.Synthetic) != 0).Should().BeGreaterThan(20);

        var ev = new AudioEvent[256];
        var cur = new AudioEventCursor { Next = headSeq };
        h.Journal.Read(ref cur, ev, h.Clock.Now, TimeSpan.FromSeconds(10)).Delivered.Should().BeGreaterThan(0);
        foreach (var e in ev.Where(e => e.Sequence >= headSeq && e.Retention == AudioEventRetention.Perishable))
        {
            var snap = h.Snaps.First(s => s.AudioTime.AddSeconds(-0.5 * 512 / 48000.0).Ticks == e.EventTime.Ticks);
            (snap.Flags & FrameFlags.Synthetic).Should().Be(0, "an event was journalled for a synthetic hop");
        }
    }

    [Fact]
    public void APacketOverlappingAudioAlreadyProcessed_HasItsHeadDropped_NotDuplicated()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 3, 480);
        int before = h.Snaps.Count;
        // a duplicate of the last 20 ms re-delivered, then the stream continues
        var dup = h.Packet(Groove.Samples, 48000 * 3 - 960, 960);
        h.Clock.Set(dup.Arrival.AddSeconds(0.001));
        h.Ingest.Accept(dup);
        h.Ingest.Stats.OverlapSamplesTrimmed.Should().BeGreaterThan(900);
        h.Snaps.Count.Should().Be(before, "nothing new is added by pure duplicates");
        h.Feed(Groove.Samples, 48000 * 3, 48000 * 4, 480);
        h.Snaps.Count.Should().BeInRange(before + 90, before + 95);
    }

    // ── silence: genuine versus missing ────────────────────────────────────

    [Fact]
    public void DeviceSilentPackets_AreZeroed_FlaggedAsGenuineSilence_AndSayWhy()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 2, 480);
        for (long s = 48000 * 2; s < 48000 * 4; s += 480)
        {
            var p = h.Packet(Groove.Samples, s, 480, PacketFlags.Silent);   // the bytes are real music, but the device says silent: they must be ignored
            h.Clock.Set(p.Arrival); h.Ingest.Accept(p);
        }
        var tail = h.Snaps[^1];
        (tail.Flags & FrameFlags.DeviceSilent).Should().Be(FrameFlags.DeviceSilent);
        (tail.Flags & FrameFlags.Synthetic).Should().Be(0, "the device delivered these packets; they are genuine silence");
        tail.Energy.Overall.Should().Be(0);
        tail.Availability.Should().Be(AudioAvailability.Silent);
        h.Ingest.SilenceSource.Should().Be(SilenceSource.DeviceFlag);
    }

    [Fact]
    public void DigitalZeros_AndMissingPackets_AreDistinguished()
    {
        var zeros = new IngestHarness();
        zeros.Feed(Groove.Samples, 0, 48000 * 2, 480);
        zeros.Feed(null, 48000 * 2, 48000 * 4, 480);                       // packets of zeros
        zeros.Snaps[^1].Availability.Should().Be(AudioAvailability.Silent);
        zeros.Ingest.SilenceSource.Should().Be(SilenceSource.DigitalZeros);
        (zeros.Snaps[^1].Flags & FrameFlags.Synthetic).Should().Be(0);

        var missing = new IngestHarness();
        missing.Feed(Groove.Samples, 0, 48000 * 2, 480);
        missing.Idle(2.0);                                                 // no packets at all
        missing.Snaps[^1].Availability.Should().Be(AudioAvailability.Silent);
        missing.Ingest.SilenceSource.Should().Be(SilenceSource.NoPackets);
        (missing.Snaps[^1].Flags & FrameFlags.Synthetic).Should().Be(FrameFlags.Synthetic);
    }

    [Fact]
    public void Availability_MovesStartingLiveSilentLive_AndEachChangeIsJournalledAsRetained()
    {
        var h = new IngestHarness();
        h.Snaps.Should().BeEmpty();
        h.Feed(Groove.Samples, 0, 48000 * 3, 480);
        h.Snaps[^1].Availability.Should().Be(AudioAvailability.Live);
        h.Idle(1.5);
        h.Snaps[^1].Availability.Should().Be(AudioAvailability.Silent);
        h.Feed(Groove.Samples, 48000 * 5, 48000 * 7, 480);
        h.Snaps[^1].Availability.Should().Be(AudioAvailability.Live);

        var buf = new AudioEvent[512];
        var cur = h.Journal.CreateCursorAtOldest();
        int n = h.Journal.Read(ref cur, buf, h.Clock.Now, TimeSpan.Zero).Delivered;     // maxAge 0: only retained events can pass
        var states = buf.Take(n).Where(e => e.Kind == AudioEventKind.AvailabilityChanged).Select(e => (AudioAvailability)e.Detail).ToList();
        states.Should().ContainInOrder(AudioAvailability.Live, AudioAvailability.Silent, AudioAvailability.Live);
        buf.Take(n).Should().OnlyContain(e => e.Retention == AudioEventRetention.Retained);
    }

    [Fact]
    public void AnIdleDevice_BecomesSilentAfterTheStartingGrace_AndKeepsPublishing()
    {
        var h = new IngestHarness(options: new AudioIngestOptions { StartingGraceSeconds = 0.5 });
        h.Ingest.Pump(h.Clock.Now);
        h.Ingest.Availability.Should().Be(AudioAvailability.Starting);
        h.PumpTo(1.0);
        h.Ingest.Availability.Should().Be(AudioAvailability.Silent);
    }

    [Fact]
    public void WhileHealthy_NoSyntheticSamplesAreEverInserted()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, Groove.Samples.Length, 480, jitterMs: 3);
        h.Ingest.Stats.SyntheticSamples.Should().Be(0);
        h.Snaps.Should().OnlyContain(s => (s.Flags & FrameFlags.Synthetic) == 0);
    }

    [Fact]
    public void ACapturePausedForLongerThanTheBridge_StartsANewEpoch_OnReturn()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 4, 480);
        int epoch0 = h.Snaps[^1].Epoch;
        long beatsBefore = h.Snaps[^1].Rhythm.Beat.BeatCount;
        beatsBefore.Should().BeGreaterThan(0);

        h.Idle(2.5);                                                        // > MaxGapFill of synthetic audio
        h.Feed(Groove.Samples, 48000 * 7, 48000 * 9, 480);

        var after = h.Snaps[^1];
        after.Epoch.Should().Be(epoch0 + 1);
        after.Rhythm.Beat.BeatCount.Should().BeLessThan(beatsBefore, "the detectors restarted");
        after.FrameId.Should().BeGreaterThan(h.Snaps.Where(s => s.Epoch == epoch0).Max(s => s.FrameId), "FrameId stays monotonic across epochs");

        var buf = new AudioEvent[1024];
        var cur = h.Journal.CreateCursorAtOldest();
        int n = h.Journal.Read(ref cur, buf, h.Clock.Now, TimeSpan.Zero).Delivered;
        buf.Take(n).Where(e => e.Kind == AudioEventKind.EpochChanged).Select(e => e.Detail).Should().Equal(epoch0, epoch0 + 1);
    }

    [Fact]
    public void RestartRequest_BeginsANewEpochBeforeTheFirstNewPacket()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 2, 480);
        int e0 = h.Snaps[^1].Epoch;
        h.Ingest.RequestRestartEpoch();
        h.Feed(Groove.Samples, 48000 * 2, 48000 * 3, 480);
        h.Snaps[^1].Epoch.Should().Be(e0 + 1);
        h.Snaps[^1].Rhythm.Beat.BeatCount.Should().BeLessThan(3);
    }

    [Fact]
    public void Interrupted_ReplacesLive_AndIsMarkedSynthetic_UntilCleared()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 3, 480);
        h.Ingest.SetInterrupted(true);
        h.Idle(1.0);
        h.Snaps[^1].Availability.Should().Be(AudioAvailability.Interrupted);
        (h.Snaps[^1].Flags & FrameFlags.Synthetic).Should().Be(FrameFlags.Synthetic);

        h.Ingest.SetInterrupted(false);
        h.Feed(Groove.Samples, 48000 * 5, 48000 * 6, 480);
        h.Snaps[^1].Availability.Should().Be(AudioAvailability.Live);
    }

    [Fact]
    public void ALongStall_OfThePumpingThread_IsBoundedPerCall_AndNeverThrows()
    {
        var h = new IngestHarness(options: new AudioIngestOptions { MaxFillHopsPerPump = 50 });
        h.Feed(Groove.Samples, 0, 48000 * 3, 480);
        int before = h.Snaps.Count;
        h.Clock.SetSeconds(h.Clock.Now.Seconds - h.BaseS + 3.0 + h.BaseS);      // the analysis thread was blocked for 3 s
        h.Ingest.Pump(h.Clock.Now);
        (h.Snaps.Count - before).Should().BeLessThanOrEqualTo(51);
        h.Ingest.Pump(h.Clock.Now);                                             // catches up in further bounded steps
        (h.Snaps.Count - before).Should().BeGreaterThan(51);
    }

    [Fact]
    public void ADeviceThatNeverDeliversAPacket_StillGetsAnAdvancingSyntheticSilentTimeline()
    {
        var h = new IngestHarness(options: new AudioIngestOptions { StartingGraceSeconds = 0.5 });
        h.PumpTo(2.0);
        h.Snaps.Count.Should().BeGreaterThan(80, "after the starting grace the stream is bridged by synthetic hops");
        h.Snaps.Should().OnlyContain(s => (s.Flags & FrameFlags.Synthetic) != 0);
        h.Snaps.Select(s => s.FrameId).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
        h.Ingest.Availability.Should().Be(AudioAvailability.Silent);
        h.Ingest.SilenceSource.Should().Be(SilenceSource.NoPackets);
        h.Snaps[^1].Rhythm.Beat.IsBeat.Should().BeFalse();

        // when the device finally delivers, the long synthetic run ends its epoch and the stream is live and aligned again
        int epoch = h.Snaps[^1].Epoch;
        h.Feed(Groove.Samples, 48000 * 4, 48000 * 6, 480);
        h.Snaps[^1].Epoch.Should().Be(epoch + 1);
        h.Snaps[^1].Availability.Should().Be(AudioAvailability.Live);
    }

    [Fact]
    public void LateBurstsOfSilentPackets_AfterPlaybackStops_DoNotCorruptTheClockOrTheLeadDiagnostic()
    {
        // Measured on the reference device: after playback stops it delivers Silent packets in bursts of ~10 every ~110 ms,
        // contiguous stamps, one packet missing between bursts, arriving ~80 ms after their audio.
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 4, 480);
        long n = 48000 * 4;
        for (int burst = 0; burst < 30; burst++)
        {
            double arrive = n / 48000.0 + 0.080;
            h.PumpTo(arrive);
            for (int i = 0; i < 10; i++)
            {
                var p = h.Packet(null, n, 480, PacketFlags.Silent);
                p.Arrival = AudioTime.FromSeconds(h.BaseS + arrive);
                h.Clock.Set(p.Arrival); h.Ingest.Accept(p);
                n += 480;
            }
            n += 480;                                              // the packet the device never delivered
        }
        Math.Abs(h.Ingest.Clock.DriftPpm).Should().BeLessThan(30, "bridging late bursts must not leave sample-count error that the fit reads as drift");
        h.Ingest.Clock.ResidualRmsMicros.Should().BeLessThan(200);
        h.Ingest.Stats.StampLeadSeconds.Should().BeApproximately(IngestHarness.Lead, 0.002, "late silent bursts are not representative of the stamp lead");
        h.Ingest.Epoch.Should().Be(h.Snaps[0].Epoch, "a stopping stream is not a new epoch");
    }

    // ── formats and decoding ───────────────────────────────────────────────

    [Fact]
    public void Float32Stereo_And_Pcm16_Decode_ToTheSameMonoSignal()
    {
        var src = Scenarios.FourOnFloor(128, full: false, seconds: 6).Samples;
        var f = new IngestHarness(channels: 2);
        f.Feed(src, 0, 48000 * 2, 480);

        var h16 = new IngestHarness();
        for (long s = 0; s < 48000 * 2; s += 480)
        {
            var bytes = new byte[480 * 4];
            for (int i = 0; i < 480; i++)
            {
                short v = (short)Math.Round(src[s + i] * 32767f);
                BitConverter.TryWriteBytes(bytes.AsSpan(i * 4, 2), v); BitConverter.TryWriteBytes(bytes.AsSpan(i * 4 + 2, 2), v);
            }
            var p = h16.Packet(src, s, 480);
            p.Format = new WaveFormat(48000, 16, 2); p.Data = bytes; p.Bytes = bytes.Length;
            h16.Clock.Set(p.Arrival); h16.Ingest.Accept(p);
        }
        for (int i = 10; i < f.Snaps.Count; i++)
            h16.Snaps[i].Energy.Overall.Should().BeApproximately(f.Snaps[i].Energy.Overall, 2e-4f);
    }

    [Fact]
    public void PcmDecoder_HandlesFloat_Pcm16_Pcm24_Pcm32_AndMultipleChannels()
    {
        var mono = new float[4];
        // 24-bit, 2 channels: samples (+0.5, +0.25) and (−0.5, −0.25) → means 0.375 and −0.375
        var b24 = new List<byte>();
        foreach (int v in new[] { 4194304, 2097152, -4194304, -2097152 })
        { b24.Add((byte)(v & 0xFF)); b24.Add((byte)((v >> 8) & 0xFF)); b24.Add((byte)((v >> 16) & 0xFF)); }
        PcmDecoder.ToMono(b24.ToArray(), 2, new WaveFormat(48000, 24, 2), mono);
        mono[0].Should().BeApproximately(0.375f, 1e-5f);
        mono[1].Should().BeApproximately(-0.375f, 1e-5f);

        var b32 = new byte[8];
        BitConverter.TryWriteBytes(b32.AsSpan(0, 4), 1073741824); BitConverter.TryWriteBytes(b32.AsSpan(4, 4), -1073741824);
        PcmDecoder.ToMono(b32, 2, new WaveFormat(48000, 32, 1), mono);
        mono[0].Should().BeApproximately(0.5f, 1e-6f); mono[1].Should().BeApproximately(-0.5f, 1e-6f);

        PcmDecoder.IsSupported(WaveFormat.CreateIeeeFloatWaveFormat(48000, 6)).Should().BeTrue();
        PcmDecoder.IsSupported(new WaveFormat(48000, 8, 2)).Should().BeFalse();
        PcmDecoder.Normalise(new WaveFormatExtensible(48000, 32, 2)).BitsPerSample.Should().Be(32);
    }

    [Fact]
    public void LegacyConvertToMono_StillMatchesThePreviousBehaviour()
    {
        var wave = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var bytes = new byte[16];
        BitConverter.TryWriteBytes(bytes.AsSpan(0, 4), 0.2f); BitConverter.TryWriteBytes(bytes.AsSpan(4, 4), 0.6f);
        BitConverter.TryWriteBytes(bytes.AsSpan(8, 4), -1f); BitConverter.TryWriteBytes(bytes.AsSpan(12, 4), 1f);
        var m = AudioService.ConvertToMono(bytes, 16, wave);
        m.Should().HaveCount(2);
        m[0].Should().Be((0.2f + 0.6f) / 2);
        m[1].Should().Be(0f);
    }

    // ── cost ───────────────────────────────────────────────────────────────

    [Fact]
    public void SteadyState_AllocationPerHop_IsSmall_AndProcessingFast()
    {
        var h = new IngestHarness();
        h.Feed(Groove.Samples, 0, 48000 * 5, 480);                           // warm up (JIT, buffers)
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int hopsBefore = h.Snaps.Count;
        h.Feed(Groove.Samples, 48000 * 5, 48000 * 15, 480);
        sw.Stop();
        long alloc = GC.GetAllocatedBytesForCurrentThread() - a0;
        int hops = h.Snaps.Count - hopsBefore;
        (alloc / (double)hops).Should().BeLessThan(40_000, "per hop: bytes allocated by decode, DSP, snapshot and bookkeeping");
        (sw.Elapsed.TotalMilliseconds / hops).Should().BeLessThan(2.0, "the budget is 10.7 ms per hop; Debug builds included");
    }

    [Fact]
    public void ARestartedEpoch_BeginsFromTheFirstPacket_NotFromAnIdleAnchorAndPhantomSyntheticFill()
    {
        // Recovery: the supervisor requests a new epoch, then the analysis thread pumps before the new source's first packet.
        // The starting grace is measured from the epoch's start, so that pump must not anchor the new epoch at "now" (the first
        // packet is stamped ~20 ms later and the difference would be filled with synthetic zeros at the start of the epoch).
        var h = new IngestHarness(options: new AudioIngestOptions { StartingGraceSeconds = 0.5 });
        h.Feed(Groove.Samples, 0, 48000 * 3, 480);
        int epochBefore = h.Ingest.Epoch;
        h.Ingest.SetInterrupted(true);
        h.Idle(0.2);
        h.Ingest.RequestRestartEpoch();
        h.Ingest.SetInterrupted(false);
        h.Idle(0.1);                                                            // pumps run before the new source delivers anything
        long synthBefore = h.Ingest.Stats.SyntheticSamples;
        int snapsBefore = h.Snaps.Count;

        long start = (long)Math.Ceiling((h.Clock.Now.Seconds - h.BaseS + 0.05) * h.Fs / 480) * 480;
        h.Feed(Groove.Samples, start, start + 48000, 480);

        h.Ingest.Epoch.Should().BeGreaterThan(epochBefore);
        h.Ingest.Stats.SyntheticSamples.Should().Be(synthBefore, "a restarted epoch starts from genuine audio");
        var fresh = h.Snaps.Skip(snapsBefore).Where(s => s.Epoch > epochBefore).ToList();
        fresh.Should().NotBeEmpty();
        fresh.Should().OnlyContain(s => (s.Flags & FrameFlags.Synthetic) == 0);
    }
}
