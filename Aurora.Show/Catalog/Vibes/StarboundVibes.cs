namespace Aurora.Show;

// Catalog V1 (experimental) — Starbound: peak dance floor. Eight different kinds of peak, not eight
// brightnesses. No Vibe authors baseline laser content: Laser Dimension is only the dark room, and the operator
// picks EffectsProfiles.LaserDimension from Live once the room is verified. See Specs.Reference/Planning/Aurora-32-Vibe-Catalog-V1.md.

internal static class StarboundVibes
{
    internal static readonly IReadOnlyList<VibeDefinition> All =
    [
        new()
        {
            Id          = new Guid("d0030001-0000-0000-0000-000000000000"),
            Name        = "RhythmMachine",
            DisplayName = "Rhythm Machine",
            Color       = ColorProfiles.CuratedSpiderDistinct,
            Stage       = StageProfiles.MachineRoom,
            Motion      = MotionProfiles.MachineUnison,
            Transition  = TransitionProfiles.PhraseDrive,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0030002-0000-0000-0000-000000000000"),
            Name        = "ChaseMania",
            DisplayName = "Chase Mania",
            Color       = ColorProfiles.MediumTriadic,
            Stage       = StageProfiles.ChaseRoom,
            Motion      = MotionProfiles.ChaseSweep,
            Transition  = TransitionProfiles.PhraseDrive,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0030003-0000-0000-0000-000000000000"),
            Name        = "KineticEnergy",
            DisplayName = "Kinetic Energy",
            Color       = ColorProfiles.CuratedSpiderDistinct,
            Stage       = StageProfiles.BeamHall,
            Motion      = MotionProfiles.KineticBeams,
            Transition  = TransitionProfiles.PhraseDrive,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0030004-0000-0000-0000-000000000000"),
            Name        = "ColorExplosion",
            DisplayName = "Color Explosion",
            Color       = ColorProfiles.FastRandomTriadic,
            Stage       = StageProfiles.ExplosionRoom,
            Motion      = MotionProfiles.ExplosionBar,
            Transition  = TransitionProfiles.BarFlip,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0030005-0000-0000-0000-000000000000"),
            Name        = "SpiderSymphony",
            DisplayName = "Spider Symphony",
            Color       = ColorProfiles.CuratedSpiderDistinct,
            Stage       = StageProfiles.SymphonyStage,
            Motion      = MotionProfiles.SymphonyGenerative,
            Transition  = TransitionProfiles.Composed,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0030006-0000-0000-0000-000000000000"),
            Name        = "LaserDimension",
            DisplayName = "Laser Dimension",
            Color       = ColorProfiles.CuratedSerene,
            Stage       = StageProfiles.LaserNight,
            Motion      = MotionProfiles.AllOff,
            Transition  = TransitionProfiles.Tide,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0030007-0000-0000-0000-000000000000"),
            Name        = "PixelMayhem",
            DisplayName = "Pixel Mayhem",
            Color       = ColorProfiles.CuratedContrast,
            Stage       = StageProfiles.BarStorm,
            Motion      = MotionProfiles.PixelMayhem,
            Transition  = TransitionProfiles.PhraseDrive,
            Effects     = EffectsProfiles.Standard,
        },
        new()
        {
            Id          = new Guid("d0030008-0000-0000-0000-000000000000"),
            Name        = "ShadowStrike",
            DisplayName = "Shadow Strike",
            Color       = ColorProfiles.CuratedStrike,
            Stage       = StageProfiles.DarkHits,
            Motion      = MotionProfiles.StrikePulsation,
            Transition  = TransitionProfiles.PhraseDrive,
            Effects     = EffectsProfiles.Standard,
        },
    ];

    internal const string Default = "RhythmMachine";
}
