namespace Aurora.Show.Tests;

/// <summary>
/// Rigs the tests build that differ from <see cref="RigDefinition.CreateDefaultRig"/>.
/// </summary>
internal static class TestRigs
{
    /// <summary>
    /// The default rig plus <c>Spider C</c> — the third LM80 that stood behind the curtain until it was
    /// retired from the active rig. Its support was kept on purpose (the Curtain group, the Curtain-scope
    /// Motion settings, per-lens Stage roles), and these tests are what keeps it working, so they run on a
    /// rig that still has the fixture.
    /// </summary>
    /// <remarks>
    /// Spider C goes back where it stood in the fixture list (straight after Spider R) because order is
    /// part of what the golden regression hashes. It is patched at 400, clear of the Pixel Bar that took
    /// its 300–335 — the address is irrelevant to Show but <c>RigValidator</c> must still pass.
    /// </remarks>
    internal static RigDefinition WithRetiredSpiderC()
    {
        var rig = RigDefinition.CreateDefaultRig();
        var spiderC = new FixtureInstance
        {
            Id           = new Guid("a100000d-0000-0000-0000-000000000000"),
            Name         = "Spider C",
            ProfileId    = FixtureProfileStore.SpiderProfileId,
            Universe     = 1,
            StartAddress = 400,
            Placement    = new() { Zone = FixtureMountZone.CurtainCenter, Side = FixtureSide.Center, MountType = FixtureMountType.FloorStand, GroupIndex = 0, NormalizedX = 0.5f },
            GroupIds     = [FixtureGroup.Curtain],
        };

        var fixtures = rig.Fixtures.ToList();
        fixtures.Insert(fixtures.FindIndex(f => f.Name == "Spider R") + 1, spiderC);

        return rig with
        {
            Fixtures = fixtures,
            Groups   = [.. rig.Groups, new FixtureGroup { GroupId = FixtureGroup.Curtain, DisplayName = "Curtain", FixtureIds = [spiderC.Id], CapabilityTags = ["motion"] }],
        };
    }
}
