namespace Aurora.Show;

// Catalog V1 (experimental) — Afterglow: continued celebration to wind-down. Early Afterglow still supports
// energetic dancing (Dark Energy, Festive Dance); the settling is progressive but not a ladder of dimmer
// copies. All Black (#32) is an operational Vibe, selectable at any point in the evening, not only last.
// See Specs.Reference/Planning/Aurora-32-Vibe-Catalog-V1.md.

internal static class AfterglowVibes
{
    internal static readonly IReadOnlyList<VibeDefinition> All =
    [
        new()
        {
            Id          = new Guid("d0040001-0000-0000-0000-000000000000"),
            Name        = "DarkEnergy",
            DisplayName = "Dark Energy",
            Color       = ColorProfiles.CuratedSpiderDistinct,
            Stage       = StageProfiles.SparseStrike,
            Motion      = MotionProfiles.DarkStep,
            Transition  = TransitionProfiles.EncoreDrive,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0040002-0000-0000-0000-000000000000"),
            Name        = "FestiveDance",
            DisplayName = "Festive Dance",
            Color       = ColorProfiles.CuratedFestive,
            Stage       = StageProfiles.FestiveRoom,
            Motion      = MotionProfiles.FestiveGlide,
            Transition  = TransitionProfiles.EncoreDrive,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0040003-0000-0000-0000-000000000000"),
            Name        = "MidnightDisco",
            DisplayName = "Midnight Disco",
            Color       = ColorProfiles.SlowSplitComplementary,
            Stage       = StageProfiles.BallAndShadow,
            Motion      = MotionProfiles.BallShimmer,
            Transition  = TransitionProfiles.Settle,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0040004-0000-0000-0000-000000000000"),
            Name        = "GentleLanding",
            DisplayName = "Gentle Landing",
            Color       = ColorProfiles.SlowAnalogousRich,
            Stage       = StageProfiles.LandingWashes,
            Motion      = MotionProfiles.LandingTide,
            Transition  = TransitionProfiles.Settle,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0040005-0000-0000-0000-000000000000"),
            Name        = "FadingRhythm",
            DisplayName = "Fading Rhythm",
            Color       = ColorProfiles.MediumAnalogous,
            Stage       = StageProfiles.EchoRoom,
            Motion      = MotionProfiles.EchoBeat,
            Transition  = TransitionProfiles.Ebb,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0040006-0000-0000-0000-000000000000"),
            Name        = "AfterhoursDrift",
            DisplayName = "Afterhours Drift",
            Color       = ColorProfiles.SlowMonochromeSoft,
            Stage       = StageProfiles.DriftStage,
            Motion      = MotionProfiles.SparseDrift,
            Transition  = TransitionProfiles.Settle,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0040007-0000-0000-0000-000000000000"),
            Name        = "SoftConversation",
            DisplayName = "Soft Conversation",
            Color       = ColorProfiles.CuratedSoft,
            Stage       = StageProfiles.ConversationRoom,
            Motion      = MotionProfiles.AllOff,
            Transition  = TransitionProfiles.Stillness,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0040008-0000-0000-0000-000000000000"),
            Name        = "AllBlack",
            DisplayName = "All Black",
            Color       = ColorProfiles.CuratedBlack,
            Stage       = StageProfiles.BlackRoom,
            Motion      = MotionProfiles.AllOff,
            Transition  = TransitionProfiles.BlackFade,
            Effects     = EffectsProfiles.Standard,
        },
    ];

    internal const string Default = "FestiveDance";
}
