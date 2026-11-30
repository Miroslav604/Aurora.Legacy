using Aurora.Audio.Bench.Signals;
namespace Aurora.Audio.Bench.Replay;

/// <summary>Frame-by-frame comparison of the legacy (arrival-stamped) ingestion with the Stage 1 ingest under ideal capture.</summary>
public static class CompatChecks
{
    public sealed record Report(int Compared, int LegacyFrames, int Stage1Frames, int Mismatches, IReadOnlyList<string> First, int BpmDiffs = 0, float MaxBpmDiff = 0, int DiscreteMismatches = 0, int ExtraNonSynthetic = 0);

    public static Report CompareIdeal(Scenario sc)
    {
        var legacy = ReplayRunner.Run(sc, PacketPlan.Ideal).Frames;
        var s1 = Stage1Replay.Run(sc, PacketPlan.Ideal).Replay.Frames;
        var byId = s1.ToDictionary(f => f.Snapshot.FrameId);
        int cmp = 0, bad = 0, bpmDiffs = 0, discrete = 0; float maxBpm = 0; var first = new List<string>();
        foreach (var l in legacy)
        {
            if (!byId.TryGetValue(l.Snapshot.FrameId, out var n)) continue;
            cmp++;
            var a = l.Snapshot; var b = n.Snapshot;
            string? diff =
                a.Rhythm.Beat.IsBeat != b.Rhythm.Beat.IsBeat ? "IsBeat" :
                a.Rhythm.Bpm.Bpm != b.Rhythm.Bpm.Bpm ? "Bpm" :
                a.Rhythm.Reliability != b.Rhythm.Reliability ? "Reliability" :
                a.Rhythm.Tempo != b.Rhythm.Tempo ? "Tempo" :
                a.Energy.Overall != b.Energy.Overall ? "Energy.Overall" :
                (a.Energy.Percussion?.IsKick ?? false) != (b.Energy.Percussion?.IsKick ?? false) ? "Kick" :
                (a.Energy.Percussion?.IsSnare ?? false) != (b.Energy.Percussion?.IsSnare ?? false) ? "Snare" :
                (a.Energy.Percussion?.IsHiHat ?? false) != (b.Energy.Percussion?.IsHiHat ?? false) ? "HiHat" :
                a.Quiet.IsSilent != b.Quiet.IsSilent ? "Quiet.IsSilent" : null;
            if (a.Rhythm.Bpm.Bpm != b.Rhythm.Bpm.Bpm) { bpmDiffs++; maxBpm = Math.Max(maxBpm, Math.Abs(a.Rhythm.Bpm.Bpm - b.Rhythm.Bpm.Bpm)); }
            if (diff != null && diff != "Bpm") discrete++;
            if (diff != null) { bad++; if (first.Count < 5) first.Add($"frame {a.FrameId}: {diff}"); }
        }
        long maxLegacy = legacy.Max(l => l.Snapshot.FrameId);
        int extra = s1.Count(f => f.Snapshot.FrameId > maxLegacy && (f.Snapshot.Flags & FrameFlags.Synthetic) == 0);
        return new Report(cmp, legacy.Count, s1.Count, bad, first, bpmDiffs, maxBpm, discrete, extra);
    }
}
