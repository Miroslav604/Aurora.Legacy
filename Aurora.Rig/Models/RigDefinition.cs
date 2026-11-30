namespace Aurora.Rig;

/// <summary>
/// The complete fixture inventory and group structure for one venue rig. Immutable after
/// construction. <see cref="CreateDefaultRig"/> produces the canonical 13-fixture Aurora rig.
/// </summary>
public sealed record RigDefinition
{
    /// <summary>Stable rig identity string.</summary>
    public string Id { get; init; } = "";
    /// <summary>e.g. "Aurora Home Rig".</summary>
    public string Name { get; init; } = "";
    public int Version { get; init; } = 1;
    public IReadOnlyList<FixtureInstance> Fixtures { get; init; } = [];
    public IReadOnlyList<FixtureGroup> Groups { get; init; } = [];

    /// <summary>
    /// Canonical 13-fixture Aurora rig with real hardware DMX patch addresses.
    /// </summary>
    /// <remarks>
    /// The patch is grouped by family, so a channel number tells you what kind of fixture
    /// you are looking at: washes 10–69, spot 70–74, spiders 100–185, lasers 200–283, pixel bar 300–349.
    /// Highest light channel is 349; 1–9 are deliberately unused.
    ///
    /// <c>Haze</c> breaks both strides on purpose and is not part of the light block. It is parked
    /// at the top of the universe — 510–511, DIP switches 2–9 up and switch 1 down — so that
    /// nothing lands on it by accident and the whole tail from 284 stays contiguous for light
    /// fixtures added later. A high address costs nothing because Aurora always transmits all 512
    /// channels; an optimisation that shortened the frame to the highest active channel would
    /// silence this fixture. With the Pixel Bar and Haze patched, 284–299, 350–509 and 512 remain free.
    ///
    /// Two strides, by fixture size. The seven small fixtures take one decade each, so a
    /// ten-channel wash owns exactly one — WL is the 10s, WR the 20s — and the five-channel
    /// spot owns half of the 70s. The four large fixtures take a 50-channel slot each: 100,
    /// 150, 200, 250, leaving 14 spare channels behind each 36-channel spider and 16 behind
    /// each 34-channel laser. Every start address is therefore a round number that can be
    /// dialled from memory rather than read off carefully, and packing tighter would trade
    /// that away for channels the rig does not need.
    ///
    /// These numbers must match what is set on the physical fixtures. A disagreement is
    /// not a graceful failure: a wash reading spider data goes berserk rather than dark.
    /// <c>RigValidator</c> checks range and overlap, which is all it can check from here.
    ///
    /// <c>Pixel Bar</c> (the Betopper LW2418, 50-channel mode) takes 300–349, the first slot of the tail the
    /// plan above reserved for fixtures added after the fact, and does not continue the 50-channel stride
    /// (that would be 200, already Laser F's).
    ///
    /// <c>Spider C</c> — a third LM80 on a floor stand behind the curtain, at 300–335 — has been retired
    /// from the active rig and its patch released to the Pixel Bar. The support for that hardware is kept:
    /// the Spider profile, <see cref="FixtureGroup.Curtain"/> and the Curtain-scope Motion settings all still
    /// work for any fixture placed in that group, so reinstating it is a fixture entry here (name `Spider C`,
    /// <c>SpiderProfileId</c>, zone <see cref="FixtureMountZone.CurtainCenter"/>, group Curtain, GUID
    /// <c>a100000d-…</c>) at an address clear of the Pixel Bar — see git history for the original.
    /// </remarks>
    public static RigDefinition CreateDefaultRig()
    {
        // Stable GUIDs — never regenerated; used as fixture identity across sessions.
        var idWL      = new Guid("a1000001-0000-0000-0000-000000000000");
        var idWR      = new Guid("a1000002-0000-0000-0000-000000000000");
        var idSpot    = new Guid("a1000003-0000-0000-0000-000000000000");
        var idL1      = new Guid("a1000004-0000-0000-0000-000000000000");
        var idL2      = new Guid("a1000005-0000-0000-0000-000000000000");
        var idR1      = new Guid("a1000006-0000-0000-0000-000000000000");
        var idR2      = new Guid("a1000007-0000-0000-0000-000000000000");
        var idSpiderL = new Guid("a1000008-0000-0000-0000-000000000000");
        var idSpiderR = new Guid("a1000009-0000-0000-0000-000000000000");
        var idLaserF  = new Guid("a100000a-0000-0000-0000-000000000000");
        var idLaserB  = new Guid("a100000b-0000-0000-0000-000000000000");
        var idHaze    = new Guid("a100000c-0000-0000-0000-000000000000");
        var idPixelBar = new Guid("a100000e-0000-0000-0000-000000000000");

        var fixtures = new List<FixtureInstance>
        {
            new() { Id = idWL,      Name = "WL",       ProfileId = FixtureProfileStore.WashProfileId,
                    Universe = 1, StartAddress = 10,
                    Placement = new() { Zone = FixtureMountZone.Backdrop,  Side = FixtureSide.Left,   MountType = FixtureMountType.TBarClamp, GroupIndex = 0 },
                    GroupIds = [FixtureGroup.BackdropWashes, FixtureGroup.AllWashes] },

            new() { Id = idWR,      Name = "WR",       ProfileId = FixtureProfileStore.WashProfileId,
                    Universe = 1, StartAddress = 20,
                    Placement = new() { Zone = FixtureMountZone.Backdrop,  Side = FixtureSide.Right,  MountType = FixtureMountType.TBarClamp, GroupIndex = 1 },
                    GroupIds = [FixtureGroup.BackdropWashes, FixtureGroup.AllWashes] },

            new() { Id = idSpot,    Name = "Spot",     ProfileId = FixtureProfileStore.SpotProfileId,
                    Universe = 1, StartAddress = 70,
                    Placement = new() { Zone = FixtureMountZone.RoomCenter, Side = FixtureSide.Center, MountType = FixtureMountType.TBarClamp, GroupIndex = 0 },
                    GroupIds = [FixtureGroup.SpotCenter] },

            new() { Id = idL1,      Name = "L1",       ProfileId = FixtureProfileStore.WashProfileId,
                    Universe = 1, StartAddress = 30,
                    Placement = new() { Zone = FixtureMountZone.LeftTBar,  Side = FixtureSide.Left,   MountType = FixtureMountType.TBarClamp, GroupIndex = 0 },
                    GroupIds = [FixtureGroup.TBarLeft, FixtureGroup.TBarOutsidePair, FixtureGroup.AllWashes] },

            new() { Id = idL2,      Name = "L2",       ProfileId = FixtureProfileStore.WashProfileId,
                    Universe = 1, StartAddress = 40,
                    Placement = new() { Zone = FixtureMountZone.LeftTBar,  Side = FixtureSide.Left,   MountType = FixtureMountType.TBarClamp, GroupIndex = 1 },
                    GroupIds = [FixtureGroup.TBarLeft, FixtureGroup.TBarInsidePair, FixtureGroup.AllWashes] },

            new() { Id = idR1,      Name = "R1",       ProfileId = FixtureProfileStore.WashProfileId,
                    Universe = 1, StartAddress = 50,
                    Placement = new() { Zone = FixtureMountZone.RightTBar, Side = FixtureSide.Right,  MountType = FixtureMountType.TBarClamp, GroupIndex = 0 },
                    GroupIds = [FixtureGroup.TBarRight, FixtureGroup.TBarInsidePair, FixtureGroup.AllWashes] },

            new() { Id = idR2,      Name = "R2",       ProfileId = FixtureProfileStore.WashProfileId,
                    Universe = 1, StartAddress = 60,
                    Placement = new() { Zone = FixtureMountZone.RightTBar, Side = FixtureSide.Right,  MountType = FixtureMountType.TBarClamp, GroupIndex = 1 },
                    GroupIds = [FixtureGroup.TBarRight, FixtureGroup.TBarOutsidePair, FixtureGroup.AllWashes] },

            new() { Id = idSpiderL, Name = "Spider L", ProfileId = FixtureProfileStore.SpiderProfileId,
                    Universe = 1, StartAddress = 100,
                    Placement = new() { Zone = FixtureMountZone.LeftTBar,  Side = FixtureSide.Left,   MountType = FixtureMountType.TBarClamp, GroupIndex = 0 },
                    GroupIds = [FixtureGroup.TBarLeft, FixtureGroup.Spiders] },

            new() { Id = idSpiderR, Name = "Spider R", ProfileId = FixtureProfileStore.SpiderProfileId,
                    Universe = 1, StartAddress = 150,
                    Placement = new() { Zone = FixtureMountZone.RightTBar, Side = FixtureSide.Right,  MountType = FixtureMountType.TBarClamp, GroupIndex = 0 },
                    GroupIds = [FixtureGroup.TBarRight, FixtureGroup.Spiders] },

            new() { Id = idLaserF,  Name = "Laser F",  ProfileId = FixtureProfileStore.LaserProfileId,
                    Universe = 1, StartAddress = 200,
                    Placement = new() { Zone = FixtureMountZone.RoomCenter, Side = FixtureSide.Center, MountType = FixtureMountType.TBarClamp, GroupIndex = 0 },
                    GroupIds = [FixtureGroup.Lasers] },

            new() { Id = idLaserB,  Name = "Laser B",  ProfileId = FixtureProfileStore.LaserProfileId,
                    Universe = 1, StartAddress = 250,
                    Placement = new() { Zone = FixtureMountZone.Backdrop,  Side = FixtureSide.Center, MountType = FixtureMountType.TBarClamp, GroupIndex = 0 },
                    GroupIds = [FixtureGroup.Lasers] },

            // The one fixture that emits no light, and the only one on a floor stand rather than a
            // clamp. Side carries no rendering meaning here — it shapes the whole room rather than
            // pointing anywhere, which is what RoomAmbient records. It belongs to no group: no
            // group operation has anything to say to a pump. Physical position is not yet fixed.
            new() { Id = idHaze,    Name = "Haze",     ProfileId = FixtureProfileStore.AtmosphereProfileId,
                    Universe = 1, StartAddress = 510,
                    Placement = new() { Zone = FixtureMountZone.RoomAmbient, Side = FixtureSide.Center, MountType = FixtureMountType.FloorStand, GroupIndex = 0 },
                    GroupIds = [] },

            // Horizontal pixel bar behind the curtains at centre stage, on the floor, lighting them upward (the
            // position Spider C used to hold).
            // Eight logical pixels (three LEDs each), left to right. Belongs to no group yet: Show
            // does not address it, and a group is added when something needs one. Physical siting is
            // provisional — the manual asks for 50 cm clearance from adjacent surfaces.
            new() { Id = idPixelBar, Name = "Pixel Bar", ProfileId = FixtureProfileStore.PixelBarProfileId,
                    Universe = 1, StartAddress = 300,
                    Placement = new() { Zone = FixtureMountZone.CurtainBase, Side = FixtureSide.Center, MountType = FixtureMountType.FloorStand, GroupIndex = 0, NormalizedX = 0.5f },
                    GroupIds = [] },
        };

        var groups = new List<FixtureGroup>
        {
            new() { GroupId = FixtureGroup.BackdropWashes, DisplayName = "Backdrop Washes",
                    FixtureIds = [idWL, idWR], CapabilityTags = ["wash"] },
            new() { GroupId = FixtureGroup.TBarLeft,       DisplayName = "Left T-Bar",
                    FixtureIds = [idL1, idL2, idSpiderL], CapabilityTags = ["wash", "motion"] },
            new() { GroupId = FixtureGroup.TBarRight,      DisplayName = "Right T-Bar",
                    FixtureIds = [idR1, idR2, idSpiderR], CapabilityTags = ["wash", "motion"] },
            new() { GroupId = FixtureGroup.SpotCenter,     DisplayName = "Center Spot",
                    FixtureIds = [idSpot], CapabilityTags = ["spot"] },
            new() { GroupId = FixtureGroup.Lasers,         DisplayName = "Lasers",
                    FixtureIds = [idLaserF, idLaserB], CapabilityTags = ["laser"] },
            new() { GroupId = FixtureGroup.Spiders,        DisplayName = "Spiders",
                    FixtureIds = [idSpiderL, idSpiderR], CapabilityTags = ["motion"] },
            new() { GroupId = FixtureGroup.TBarOutsidePair, DisplayName = "T-Bar Outside Pair",
                    FixtureIds = [idL1, idR2], CapabilityTags = ["wash"] },
            new() { GroupId = FixtureGroup.TBarInsidePair, DisplayName = "T-Bar Inside Pair",
                    FixtureIds = [idL2, idR1], CapabilityTags = ["wash"] },
            new() { GroupId = FixtureGroup.AllWashes,      DisplayName = "All Washes",
                    FixtureIds = [idWL, idWR, idL1, idL2, idR1, idR2], CapabilityTags = ["wash"] },
        };

        return new RigDefinition
        {
            Id       = "AuroraHomeRigV1",
            Name     = "Aurora Home Rig",
            Version  = 1,
            Fixtures = fixtures,
            Groups   = groups,
        };
    }
}
