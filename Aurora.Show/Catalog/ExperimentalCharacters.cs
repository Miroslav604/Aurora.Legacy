namespace Aurora.Show;

/// <summary>
/// Characters that can be tried on any Vibe through <see cref="ProfileOverrides.Character"/> without occupying a Vibe slot or appearing on the
/// Live or Vibes pages. Assembled in code from existing catalogue profiles: tune a profile in Studio, export it with TUNED, name it in its
/// catalogue file, then reference it from a Character here. See Specs.Reference/Show/01-Architecture.md, "Conductor".
/// </summary>
/// <remarks>
/// Every entry is validated like any other Character when it is activated; an entry that fails validation is shown by Studio as invalid and
/// the Vibe runs as if it had none. There are no creative prototypes here yet (S5): the Conductor Demo is a diagnostic fixture and Wall Atmosphere is the first creative Character.
/// </remarks>
internal static class ExperimentalCharacters
{
    /// <summary>
    /// Exercises the Conductor in the running app with Motion profiles the catalogue already has: a path wave, a pulsation and a Pixel Bar
    /// sparkle, over whatever the Vibe's Stage lights. Not a creative design — long enough dwells to watch, short enough fades to see.
    /// </summary>
    internal static readonly Character ConductorDemo = new()
    {
        Name        = "Conductor Demo",
        Description = "Diagnostic: cycles a path wave, a pulsation and a Pixel Bar sparkle over the Vibe's own Home. Motion only.",
        Home = new Composition
        {
            Id = "home", Description = "The Vibe as it is.",
            Dwell = new DwellRange { MinSeconds = 20f, MaxSeconds = 40f }, Weight = 1f, EntrySeconds = 3f, ExitSeconds = 3f,
        },
        Compositions =
        [
            new Composition
            {
                Id = "wave", Description = "A wave across the washes and the Pixel Bar.", Motion = MotionProfiles.CurtainWaveForward,
                Dwell = new DwellRange { MinSeconds = 20f, MaxSeconds = 40f }, Weight = 1f, EntrySeconds = 3f, ExitSeconds = 3f,
            },
            new Composition
            {
                Id = "pulse", Description = "Music-breathing intensity.", Motion = MotionProfiles.Pulsation,
                Dwell = new DwellRange { MinSeconds = 20f, MaxSeconds = 40f }, Weight = 1f, EntrySeconds = 3f, ExitSeconds = 3f,
            },
            new Composition
            {
                Id = "sparkle", Description = "A sparkle on the Pixel Bar.", Motion = MotionProfiles.DiscoSparkle,
                Dwell = new DwellRange { MinSeconds = 20f, MaxSeconds = 40f }, Weight = 1f, EntrySeconds = 3f, ExitSeconds = 3f,
            },
        ],
        Preferences = new ConductorPreferences
        {
            RestMinSeconds = 2f, RestMaxSeconds = 5f, HomeWeightBoost = 0.5f, MaxAwayCompositions = 3, HistoryDepth = 3, RecencyPenalty = 0.6f,
            Alignment = MusicAlignment.None, AlignmentGraceSeconds = 10f,
        },
    };

    /// <summary>Sunset #1 — Wall Atmosphere (S5a). See <see cref="WallAtmosphere"/>.</summary>
    internal static readonly Character WallAtmosphereCharacter = WallAtmosphere.Character;

    /// <summary>Sunset #2 — Curtain Atmosphere (S5b). See <see cref="CurtainAtmosphere"/>.</summary>
    internal static readonly Character CurtainAtmosphereCharacter = CurtainAtmosphere.Character;

    internal static readonly IReadOnlyList<Character> All = [ConductorDemo, WallAtmosphereCharacter, CurtainAtmosphereCharacter];
}
