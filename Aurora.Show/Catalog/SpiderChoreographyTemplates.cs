namespace Aurora.Show;

/// <summary>
/// Parametric Spider choreographies: recognisable sequences expressed as ordinary
/// <see cref="SpiderChoreographySettings"/> with the ranges collapsed to single values and the pools to
/// one entry. They are not a separate mechanism — a template plays through exactly the machine a
/// generative profile does — so loading one into Studio and widening a range turns it into a generative
/// profile. Colour roles stay open (Studio's colour pools apply) unless the sequence is defined by them.
/// </summary>
public static class SpiderChoreographyTemplates
{
    public static IReadOnlyList<ChoreographyTemplate> All { get; } =
    [
        new("Arm to Arm Story",
            "One corresponding lens on each of L-A, L-B, R-A, R-B on successive beats, then all four arms step together for eight beats, then out in the same order.",
            new SpiderChoreographySettings
            {
                Families      = [ChoreographyFamily.ArmToArm],
                ColorModes    = [ChoreographyColorMode.PerArm],
                DensityMin    = 4, DensityMax = 4,
                BuildStyles   = [RevealStyle.Progressive],
                ReleaseStyles = [RevealStyle.Progressive],
                HoldStepsMax  = 0,
                MoveProbability = 1f,
                MoveStepsMin  = 8, MoveStepsMax = 8,
                LifetimeMin   = 8, LifetimeMax = 8,
                Groupings     = [ArmGrouping.AllFour],
            }),

        new("Dark Reposition",
            "Every lens dark while the arms travel to a new position as two opposing pairs; only then do the lenses come on, two at a time, and hold before going out together.",
            new SpiderChoreographySettings
            {
                Families      = [ChoreographyFamily.Interleave],
                DensityMin    = 8, DensityMax = 8,
                BuildStyles   = [RevealStyle.Grouped],
                ReleaseStyles = [RevealStyle.Instant],
                GroupSize     = 2,
                RepositionProbability = 1f,
                MoveProbability = 0f,
                HoldStepsMin  = 8, HoldStepsMax = 8,
                MoveStepsMax  = 0,
                LifetimeMin   = 8, LifetimeMax = 8,
                Groupings     = [ArmGrouping.ByArm],
                Relationships = [ArmRelationship.Opposing],
            }),

        new("Converge and Release",
            "The outer lenses come on first, four at a time, closing in on the centre; the picture holds, then goes out the same way.",
            new SpiderChoreographySettings
            {
                Families      = [ChoreographyFamily.Converge],
                ColorModes    = [ChoreographyColorMode.PerFixture],
                DensityMin    = 12, DensityMax = 12,
                BuildStyles   = [RevealStyle.Grouped],
                ReleaseStyles = [RevealStyle.Grouped],
                GroupSize     = 4,
                MoveProbability = 0f,
                HoldStepsMin  = 8, HoldStepsMax = 8,
                MoveStepsMax  = 0,
                LifetimeMin   = 8, LifetimeMax = 8,
            }),

        new("Serpentine Travel",
            "A window of lenses travels round Spider L's loop and then Spider R's, a whole revolution at a time, while the two fixtures' arms mirror one another.",
            new SpiderChoreographySettings
            {
                Families      = [ChoreographyFamily.Serpentine],
                ColorModes    = [ChoreographyColorMode.PerFixture],
                DensityMin    = 4, DensityMax = 4,
                BuildStyles   = [RevealStyle.Progressive],
                ReleaseStyles = [RevealStyle.Progressive],
                MoveProbability = 1f,
                HoldStepsMax  = 0,
                MoveStepsMin  = 16, MoveStepsMax = 16,
                LifetimeMin   = 16, LifetimeMax = 16,
                LensMotion    = true,
                Groupings     = [ArmGrouping.ByFixture],
                Relationships = [ArmRelationship.Mirrored],
            }),
    ];
}
