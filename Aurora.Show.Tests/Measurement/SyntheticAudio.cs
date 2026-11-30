using Aurora.Audio;

namespace Aurora.Show.Tests.Measurement;

internal enum AudioCondition { None, Silent, Steady120, LockLostRegained, VariableEnergy }

/// <summary>
/// Closed-form synthetic <see cref="AudioSnapshot"/>s for the P0 simulations. Each is a pure function of show time, so a run is exactly
/// reproducible and needs no random numbers. <b>These are not music.</b> They exercise the code paths that read audio (beat lock,
/// bar and phrase indices, energy, quiet) with plausible, regular values; they say nothing about how real music, a real tracker's
/// jitter or a real room behaves.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>None</b> — no snapshot at all (<c>null</c>), as when no audio device is running.</item>
/// <item><b>Silent</b> — snapshots that report silence/quiet and no rhythm.</item>
/// <item><b>Steady120</b> — a perfect 120 BPM lock: <c>Stable</c> reliability, beat phase, beat-in-bar 1–4, bar and phrase indices from the beat count; steady mid energy.</item>
/// <item><b>LockLostRegained</b> — Steady120 for 240 s, no rhythm for 60 s, locked again (new beat phase, bar index restarting at 0) for 240 s, and so on.</item>
/// <item><b>VariableEnergy</b> — locked, tempo drifting 118–126 BPM, with energy swelling and falling (90 s waves plus a 7 s build-and-drop every 60 s).</item>
/// </list>
/// </remarks>
internal static class SyntheticAudio
{
    internal static AudioSnapshot? At(AudioCondition condition, double t, double dt)
    {
        switch (condition)
        {
            case AudioCondition.None:
                return null;

            case AudioCondition.Silent:
                return new AudioSnapshot
                {
                    Quiet  = new QuietState { IsSilent = true, IsQuiet = true, Intensity = 1f, Duration = (float)t },
                    Energy = new EnergyState { Section = MusicEnergyState.Silent },
                };

            case AudioCondition.Steady120:
                return Locked(t, dt, 0.0, 0.0, _ => 120.0, u => u * 2.0, _ => (0.5f, 0f));

            case AudioCondition.LockLostRegained:
            {
                // 300 s cycle: locked 0–240, lost 240–300; each relock restarts the beat clock at a new phase.
                double cycle = t % 300.0, start = t - cycle;
                if (cycle >= 240.0) return Unlocked();
                int n = (int)(start / 300.0);
                return Locked(t, dt, start, 0.37 * n, _ => 120.0, u => u * 2.0, _ => (0.5f, 0f));
            }

            case AudioCondition.VariableEnergy:
                return Locked(t, dt, 0.0, 0.0,
                    u => 122.0 + 4.0 * Math.Sin(2 * Math.PI * u / 200.0),
                    u => (122.0 * u + 4.0 * (200.0 / (2 * Math.PI)) * (1.0 - Math.Cos(2 * Math.PI * u / 200.0))) / 60.0,   // closed-form integral of the tempo
                    Energy);

            default:
                return null;
        }
    }

    private static (float Overall, float Delta) Energy(double t)
    {
        double wave = 0.5 + 0.30 * Math.Sin(2 * Math.PI * t / 90.0);
        double inBuild = t % 60.0;                                   // 7 s build, then a drop
        double swell = inBuild < 7.0 ? inBuild / 7.0 * 0.25 : 0.0;
        double delta = inBuild < 7.0 ? 0.25 / 7.0 * 4.0 : (inBuild < 8.0 ? -0.6 : 0.0);
        return ((float)Math.Clamp(wave + swell, 0.0, 1.0), (float)delta);
    }

    private static AudioSnapshot Unlocked() => new()
    {
        Energy = new EnergyState { Overall = 0.4f, Section = MusicEnergyState.LowEnergy },
        Rhythm = new RhythmState { Reliability = RhythmReliability.None, Tempo = TempoState.Unlocked },
    };

    private static AudioSnapshot Locked(
        double t, double dt, double startTime, double beatOffset, Func<double, double> bpmAt, Func<double, double> beatsOf,
        Func<double, (float Overall, float Delta)> energy)
    {
        double beats     = beatsOf(Math.Max(0.0, t - startTime)) + beatOffset;
        double beatsPrev = beatsOf(Math.Max(0.0, t - dt - startTime)) + beatOffset;
        long   beat      = (long)Math.Floor(beats);
        long   bar       = beat / 4;
        var (overall, delta) = energy(t);

        return new AudioSnapshot
        {
            Energy = new EnergyState { Overall = overall, EnergyDelta = delta, Section = MusicEnergyState.Groove },
            Rhythm = new RhythmState
            {
                Reliability = RhythmReliability.Stable,
                Tempo       = TempoState.Locked,
                Bpm         = new BpmState { Bpm = (float)bpmAt(t - startTime), Confidence = 0.9f, Stability = 0.95f, IsActive = true },
                Beat        = new BeatState
                {
                    Phase         = (float)(beats - Math.Floor(beats)),
                    IsBeat        = Math.Floor(beats) != Math.Floor(beatsPrev),
                    BeatInBar     = (int)(beat % 4) + 1,
                    IsBarBoundary = beat % 4 == 0 && Math.Floor(beats) != Math.Floor(beatsPrev),
                    BarIndex      = (int)bar,
                    Phrase4Index  = (int)(bar / 4),
                    Phrase8Index  = (int)(bar / 8),
                    Phrase16Index = (int)(bar / 16),
                    BeatCount     = beat,
                    Confidence    = 0.9f,
                    Stability     = 0.95f,
                },
            },
        };
    }

}
