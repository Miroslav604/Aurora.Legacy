namespace Aurora.Show;

// Catalog V1 (experimental) — Moonlight: groove to active dancing. The dance-floor atmosphere builds without
// jumping to peak. See Specs.Reference/Planning/Aurora-32-Vibe-Catalog-V1.md; legacy record in
// Specs.Reference/Planning/Aurora-Legacy-32-Vibe-Catalog-Record.md.

internal static class MoonlightVibes
{
    internal static readonly IReadOnlyList<VibeDefinition> All =
    [
        new()
        {
            Id          = new Guid("d0020001-0000-0000-0000-000000000000"),
            Name        = "DiscoSpark",
            DisplayName = "Disco Spark",
            Color       = ColorProfiles.CuratedDisco,
            Stage       = StageProfiles.MirrorBallRoom,
            Motion      = MotionProfiles.DiscoSparkle,
            Transition  = TransitionProfiles.SparkTimer,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0020002-0000-0000-0000-000000000000"),
            Name        = "DeepGroove",
            DisplayName = "Deep Groove",
            Color       = ColorProfiles.MediumSplitComplementary,
            Stage       = StageProfiles.GrooveSway,
            Motion      = MotionProfiles.GrooveWave,
            Transition  = TransitionProfiles.GroovePhrase,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0020003-0000-0000-0000-000000000000"),
            Name        = "RhythmExchange",
            DisplayName = "Rhythm Exchange",
            Color       = ColorProfiles.MediumComplementary,
            Stage       = StageProfiles.SideBySide,
            Motion      = MotionProfiles.SideExchange,
            Transition  = TransitionProfiles.GroovePhrase,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0020004-0000-0000-0000-000000000000"),
            Name        = "LiquidMotion",
            DisplayName = "Liquid Motion",
            Color       = ColorProfiles.MediumTriadic,
            Stage       = StageProfiles.CurtainFlow,
            Motion      = MotionProfiles.LiquidCurrent,
            Transition  = TransitionProfiles.Current,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0020005-0000-0000-0000-000000000000"),
            Name        = "FindingTheGroove",
            DisplayName = "Finding the Groove",
            Color       = ColorProfiles.MediumAnalogous,
            Stage       = StageProfiles.UnisonRoom,
            Motion      = MotionProfiles.GroovePulse,
            Transition  = TransitionProfiles.GroovePhrase,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0020006-0000-0000-0000-000000000000"),
            Name        = "FloatingBeams",
            DisplayName = "Floating Beams",
            Color       = ColorProfiles.CuratedSpiderDistinct,
            Stage       = StageProfiles.BeamRoom,
            Motion      = MotionProfiles.FloatingSweep,
            Transition  = TransitionProfiles.FloatTimer,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0020007-0000-0000-0000-000000000000"),
            Name        = "DiscoCelebration",
            DisplayName = "Disco Celebration",
            Color       = ColorProfiles.CuratedFestive,
            Stage       = StageProfiles.DiscoFullRoom,
            Motion      = MotionProfiles.FestiveSpin,
            Transition  = TransitionProfiles.GroovePhrase,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0020008-0000-0000-0000-000000000000"),
            Name        = "ImmersiveClub",
            DisplayName = "Immersive Club",
            Color       = ColorProfiles.MediumSplitComplementary,
            Stage       = StageProfiles.ClubLayers,
            Motion      = MotionProfiles.ClubLayers,
            Transition  = TransitionProfiles.GroovePhrase,
            Effects     = EffectsProfiles.Standard,
        },
    ];

    internal const string Default = "DiscoSpark";
}
