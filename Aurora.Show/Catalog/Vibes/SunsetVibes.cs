namespace Aurora.Show;

// Catalog V1 (experimental) — Sunset: lounge to early groove. Energy rises from conversation-level glow to
// the first music-responsive lighting. A phase is a stage of the party, not a palette: no Vibe here
// implies a hue. Full design, identity matrix and provisional assumptions:
// Specs.Reference/Planning/Aurora-32-Vibe-Catalog-V1.md. The vanilla catalog this replaced (names, Ids and bindings)
// is preserved in Specs.Reference/Planning/Aurora-Legacy-32-Vibe-Catalog-Record.md, "Vanilla catalog (pre-V1)".

internal static class SunsetVibes
{
    internal static readonly IReadOnlyList<VibeDefinition> All =
    [
        new()
        {
            Id          = new Guid("d0010001-0000-0000-0000-000000000000"),
            Name        = "ImmersiveGlow",
            DisplayName = "Immersive Glow",
            Color       = ColorProfiles.SlowAnalogous,
            Stage       = StageProfiles.ImmersiveWash,
            Motion      = MotionProfiles.AllOff,
            Transition  = TransitionProfiles.Meander,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0010002-0000-0000-0000-000000000000"),
            Name        = "ColorContrast",
            DisplayName = "Color Contrast",
            Color       = ColorProfiles.CuratedContrast,
            Stage       = StageProfiles.RegionContrast,
            Motion      = MotionProfiles.AllOff,
            Transition  = TransitionProfiles.SlowField,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0010003-0000-0000-0000-000000000000"),
            Name        = "LivingGradient",
            DisplayName = "Living Gradient",
            Color       = ColorProfiles.SlowSplitComplementary,
            Stage       = StageProfiles.CurtainField,
            Motion      = MotionProfiles.GradientSpan,
            Transition  = TransitionProfiles.SlowField,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0010004-0000-0000-0000-000000000000"),
            Name        = "IslandsOfLight",
            DisplayName = "Islands of Light",
            Color       = ColorProfiles.MediumAnalogous,
            Stage       = StageProfiles.LightIslands,
            Motion      = MotionProfiles.IslandsDrift,
            Transition  = TransitionProfiles.Inhale,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0010005-0000-0000-0000-000000000000"),
            Name        = "BreathingAtmosphere",
            DisplayName = "Breathing Atmosphere",
            Color       = ColorProfiles.MediumMonochrome,
            Stage       = StageProfiles.BreathingRoom,
            Motion      = MotionProfiles.BreathingAntiphase,
            Transition  = TransitionProfiles.Inhale,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0010006-0000-0000-0000-000000000000"),
            Name        = "CurtainSerenity",
            DisplayName = "Curtain Serenity",
            Color       = ColorProfiles.CuratedSerene,
            Stage       = StageProfiles.CurtainOnly,
            Motion      = MotionProfiles.AllOff,
            Transition  = TransitionProfiles.Tide,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0010007-0000-0000-0000-000000000000"),
            Name        = "TheInvitation",
            DisplayName = "The Invitation",
            Color       = ColorProfiles.MediumAnalogous,
            Stage       = StageProfiles.DanceFloorGlow,
            Motion      = MotionProfiles.InvitationSwell,
            Transition  = TransitionProfiles.Gather,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0010008-0000-0000-0000-000000000000"),
            Name        = "MusicalUndercurrent",
            DisplayName = "Musical Undercurrent",
            Color       = ColorProfiles.SlowTriadic,
            Stage       = StageProfiles.UndercurrentRoom,
            Motion      = MotionProfiles.UndercurrentSwell,
            Transition  = TransitionProfiles.Undertow,
            Effects     = EffectsProfiles.Standard,
        },
    ];

    internal const string Default = "ImmersiveGlow";
}
