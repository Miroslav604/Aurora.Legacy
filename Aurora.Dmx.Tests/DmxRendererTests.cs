namespace Aurora.Dmx.Tests;

/// <summary>
/// Unit tests for <see cref="DmxRenderer"/>: null-frame handling, fixture dispatch,
/// mapper exception isolation, per-fixture error logging, and profile/address resolution.
/// </summary>
public sealed class DmxRendererTests
{
    // -------------------------------------------------------------------------
    // Test infrastructure
    // -------------------------------------------------------------------------

    /// <summary>
    /// A mapper that always throws, used to test exception isolation.
    /// </summary>
    private sealed class ThrowingMapper(string profileId) : IDmxMapper
    {
        public string ProfileId => profileId;
        public void Map(FixtureInstance f, FixtureFrame ff, DmxUniverse u)
            => throw new InvalidOperationException("test fault");
    }

    /// <summary>
    /// A mapper that records how many times Map was called, for dispatch verification.
    /// </summary>
    private sealed class SpyMapper(string profileId) : IDmxMapper
    {
        public string ProfileId => profileId;
        public int MapCallCount { get; private set; }
        public void Map(FixtureInstance f, FixtureFrame ff, DmxUniverse u)
        {
            MapCallCount++;
            // Write a sentinel byte at start address so we can detect it was called.
            u.Channels[f.StartAddress - 1] = 0xFF;
        }
    }

    /// <summary>Creates a single-wash rig at address 1.</summary>
    private static RigDefinition SingleWashRig(Guid? id = null)
    {
        var fixtureId = id ?? Guid.NewGuid();
        return new RigDefinition
        {
            Id       = "TestRig",
            Name     = "Test Rig",
            Fixtures = [new FixtureInstance { Id = fixtureId, Name = "WL", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 1 }],
            Groups   = [],
        };
    }

    /// <summary>Creates a mapper library with all four production mappers.</summary>
    private static DmxMapperLibrary AllMappers() =>
        new DmxMapperLibrary([new WashDmxMapper(), new SpotDmxMapper(), new SpiderDmxMapper(), new LaserDmxMapper()]);

    // -------------------------------------------------------------------------
    // NullFrame_UniverseAllZero
    // -------------------------------------------------------------------------

    [Fact]
    public void NullFrame_UniverseAllZero()
    {
        // When frame is null, the renderer should Clear the universe and return without writing anything.
        var rig      = SingleWashRig();
        var renderer = new DmxRenderer(rig, AllMappers());
        var universe = new DmxUniverse();

        // Pre-fill to ensure Clear was called.
        universe.SetChannel(1, 0xFF);
        renderer.Render(universe, null);

        UniverseAssert.AssertAllZero(universe);
    }

    // -------------------------------------------------------------------------
    // FixtureInFrame_MapperCalled
    // -------------------------------------------------------------------------

    [Fact]
    public void FixtureInFrame_MapperCalled()
    {
        // A wash fixture with full red should produce non-zero bytes at its start address.
        var fixtureId = Guid.NewGuid();
        var rig       = SingleWashRig(fixtureId);
        var renderer  = new DmxRenderer(rig, AllMappers());
        var universe  = new DmxUniverse();

        var frame = new RigFrameBuilder()
            .AddWash(fixtureId, new WashPayload { R = 1f }, dimmer: 1f)
            .Build();

        renderer.Render(universe, frame);

        // CH1 = master dimmer = 255 for full dimmer; CH2 = red = 255
        universe.GetChannel(1).Should().Be(255, "master dimmer channel should be 255 at full dimmer");
        universe.GetChannel(2).Should().Be(255, "red channel should be 255 at full red");
    }

    // -------------------------------------------------------------------------
    // UnknownProfile_FixtureDark
    // -------------------------------------------------------------------------

    [Fact]
    public void UnknownProfile_FixtureDark()
    {
        // A fixture with a profile not in the mapper library stays dark (no bytes written).
        var fixtureId = Guid.NewGuid();
        var rig = new RigDefinition
        {
            Id       = "TestRig",
            Name     = "Test Rig",
            Fixtures = [new FixtureInstance { Id = fixtureId, Name = "Unknown", ProfileId = "unknown.profile", Universe = 1, StartAddress = 1 }],
            Groups   = [],
        };
        var renderer = new DmxRenderer(rig, AllMappers());
        var universe = new DmxUniverse();

        var frame = new RigFrameBuilder()
            .AddFrame(new FixtureFrame { FixtureId = fixtureId, Dimmer = 1f, Strobe = 0f, Payload = new WashPayload { R = 1f } })
            .Build();

        renderer.Render(universe, frame);

        UniverseAssert.AssertAllZero(universe);
    }

    // -------------------------------------------------------------------------
    // ClearBeforeMappers_NoStaleValues
    // -------------------------------------------------------------------------

    [Fact]
    public void ClearBeforeMappers_NoStaleValues()
    {
        // Pre-fill universe with 0xFF, then render null frame — universe must be all zero.
        var rig      = SingleWashRig();
        var renderer = new DmxRenderer(rig, AllMappers());
        var universe = new DmxUniverse();

        // Simulate a "previous tick" with non-zero values.
        for (int i = 1; i <= 512; i++)
            universe.SetChannel(i, 0xFF);

        renderer.Render(universe, null);

        UniverseAssert.AssertAllZero(universe);
    }

    // -------------------------------------------------------------------------
    // MultipleFixtures_AllDispatched
    // -------------------------------------------------------------------------

    [Fact]
    public void MultipleFixtures_AllDispatched()
    {
        // Rig with 2 wash fixtures at non-overlapping addresses; both should be rendered.
        var idA = Guid.NewGuid();
        var idB = Guid.NewGuid();

        var rig = new RigDefinition
        {
            Id       = "TestRig",
            Name     = "Test Rig",
            Fixtures =
            [
                new FixtureInstance { Id = idA, Name = "A", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 1 },
                new FixtureInstance { Id = idB, Name = "B", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 11 },
            ],
            Groups = [],
        };

        var renderer = new DmxRenderer(rig, AllMappers());
        var universe = new DmxUniverse();

        var frame = new RigFrameBuilder()
            .AddWash(idA, new WashPayload { R = 1f }, dimmer: 1f)
            .AddWash(idB, new WashPayload { G = 1f }, dimmer: 1f)
            .Build();

        renderer.Render(universe, frame);

        // Fixture A: CH1 = dimmer=255, CH2 = R=255
        universe.GetChannel(1).Should().Be(255, "Fixture A dimmer at CH1");
        universe.GetChannel(2).Should().Be(255, "Fixture A red at CH2");
        // Fixture B: CH11 = dimmer=255, CH12 = R=0 (no red), CH13 = G=255
        universe.GetChannel(11).Should().Be(255, "Fixture B dimmer at CH11");
        universe.GetChannel(13).Should().Be(255, "Fixture B green at CH13");
    }

    // -------------------------------------------------------------------------
    // FrameCountMismatch_ShorterCountUsed
    // -------------------------------------------------------------------------

    [Fact]
    public void FrameCountMismatch_ShorterCountUsed()
    {
        // Frame has fewer FixtureFrames than rig.Fixtures → shorter count is used, no exception.
        var idA = Guid.NewGuid();
        var idB = Guid.NewGuid();

        var rig = new RigDefinition
        {
            Id       = "TestRig",
            Name     = "Test Rig",
            Fixtures =
            [
                new FixtureInstance { Id = idA, Name = "A", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 1 },
                new FixtureInstance { Id = idB, Name = "B", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 11 },
            ],
            Groups = [],
        };

        var renderer = new DmxRenderer(rig, AllMappers());
        var universe = new DmxUniverse();

        // Only one frame for two fixtures.
        var frame = new RigFrameBuilder()
            .AddWash(idA, new WashPayload { R = 1f }, dimmer: 1f)
            .Build();

        // Must not throw.
        var act = () => renderer.Render(universe, frame);
        act.Should().NotThrow("shorter frame count uses min(frame, rig) safely");

        // Fixture A (index 0) was rendered — CH1 should be non-zero.
        universe.GetChannel(1).Should().Be(255, "fixture A was rendered despite frame count mismatch");
        // Fixture B (index 1) has no frame — channels 11–20 must stay zero.
        for (int ch = 11; ch <= 20; ch++)
            universe.GetChannel(ch).Should().Be(0, $"fixture B CH{ch} has no frame and must be dark");
    }

    // -------------------------------------------------------------------------
    // MapperException_FixtureStaysDark_OthersUnaffected
    // -------------------------------------------------------------------------

    [Fact]
    public void MapperException_FixtureStaysDark_OthersUnaffected()
    {
        // A throwing mapper for fixture A must not affect fixture B, and Render must not throw.
        const string throwingProfile = "throw.profile";
        var idA = Guid.NewGuid();
        var idB = Guid.NewGuid();

        var throwingMapper = new ThrowingMapper(throwingProfile);
        var realMapper     = new WashDmxMapper();
        var lib            = new DmxMapperLibrary([throwingMapper, realMapper]);

        var rig = new RigDefinition
        {
            Id       = "TestRig",
            Name     = "Test Rig",
            Fixtures =
            [
                new FixtureInstance { Id = idA, Name = "A", ProfileId = throwingProfile, Universe = 1, StartAddress = 1 },
                new FixtureInstance { Id = idB, Name = "B", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = 11 },
            ],
            Groups = [],
        };

        var renderer = new DmxRenderer(rig, lib);
        var universe = new DmxUniverse();

        var frame = new RigFrameBuilder()
            .AddFrame(new FixtureFrame { FixtureId = idA, Dimmer = 1f, Strobe = 0f, Payload = new WashPayload { R = 1f } })
            .AddWash(idB, new WashPayload { G = 1f }, dimmer: 1f)
            .Build();

        var act = () => renderer.Render(universe, frame);
        act.Should().NotThrow("mapper exceptions are caught; Render returns normally");

        // Fixture A channels must be all zero (mapper threw; universe was cleared first).
        for (int ch = 1; ch <= 10; ch++)
            universe.GetChannel(ch).Should().Be(0, $"fixture A CH{ch} stays dark after mapper exception");

        // Fixture B must be rendered normally: CH11=dimmer=255, CH13=G=255
        universe.GetChannel(11).Should().Be(255, "fixture B dimmer written correctly");
        universe.GetChannel(13).Should().Be(255, "fixture B green written correctly");
    }

    // -------------------------------------------------------------------------
    // MapperException_ErrorCallbackInvokedOnce
    // -------------------------------------------------------------------------

    [Fact]
    public void MapperException_ErrorCallbackInvokedOnce()
    {
        // A mapper that throws on every call → error callback invoked exactly once (first fault only).
        const string throwingProfile = "throw.profile";
        var fixtureId = Guid.NewGuid();

        var throwingMapper = new ThrowingMapper(throwingProfile);
        var lib            = new DmxMapperLibrary([throwingMapper]);

        var rig = new RigDefinition
        {
            Id       = "TestRig",
            Name     = "Test Rig",
            Fixtures = [new FixtureInstance { Id = fixtureId, Name = "T", ProfileId = throwingProfile, Universe = 1, StartAddress = 1 }],
            Groups   = [],
        };

        int errorCount = 0;
        var renderer   = new DmxRenderer(rig, lib, error: _ => errorCount++);
        var universe   = new DmxUniverse();

        var frame = new RigFrameBuilder()
            .AddFrame(new FixtureFrame { FixtureId = fixtureId, Dimmer = 1f, Strobe = 0f, Payload = null })
            .Build();

        renderer.Render(universe, frame);
        renderer.Render(universe, frame);
        renderer.Render(universe, frame);

        errorCount.Should().Be(1, "error callback is invoked once per fixture per session, never at 44 Hz");
    }

    // -------------------------------------------------------------------------
    // MapperException_DifferentFixtures_EachLoggedOnce
    // -------------------------------------------------------------------------

    [Fact]
    public void MapperException_DifferentFixtures_EachLoggedOnce()
    {
        // Two fixtures with throwing mappers → 2 total error callback invocations (one per fixture).
        const string profileA = "throw.profile.a";
        const string profileB = "throw.profile.b";
        var idA = Guid.NewGuid();
        var idB = Guid.NewGuid();

        var lib = new DmxMapperLibrary([new ThrowingMapper(profileA), new ThrowingMapper(profileB)]);

        var rig = new RigDefinition
        {
            Id       = "TestRig",
            Name     = "Test Rig",
            Fixtures =
            [
                new FixtureInstance { Id = idA, Name = "A", ProfileId = profileA, Universe = 1, StartAddress = 1 },
                new FixtureInstance { Id = idB, Name = "B", ProfileId = profileB, Universe = 1, StartAddress = 11 },
            ],
            Groups = [],
        };

        int errorCount = 0;
        var renderer   = new DmxRenderer(rig, lib, error: _ => errorCount++);
        var universe   = new DmxUniverse();

        var frame = new RigFrameBuilder()
            .AddFrame(new FixtureFrame { FixtureId = idA, Dimmer = 0f, Strobe = 0f, Payload = null })
            .AddFrame(new FixtureFrame { FixtureId = idB, Dimmer = 0f, Strobe = 0f, Payload = null })
            .Build();

        // Three render ticks — each fixture should log exactly once (2 total across both fixtures).
        renderer.Render(universe, frame);
        renderer.Render(universe, frame);
        renderer.Render(universe, frame);

        errorCount.Should().Be(2, "each distinct throwing fixture logs exactly one error");
    }

    // -------------------------------------------------------------------------
    // ProfileFromFixture_NotFromFrame
    // -------------------------------------------------------------------------

    [Fact]
    public void ProfileFromFixture_NotFromFrame()
    {
        // The mapper is resolved using the profile ID from the RigDefinition fixture, not from the frame.
        // We use a spy mapper registered for the fixture's profile to verify it was called.
        const string spyProfile = "spy.profile";
        var fixtureId = Guid.NewGuid();

        var spyMapper = new SpyMapper(spyProfile);
        var lib       = new DmxMapperLibrary([spyMapper]);

        var rig = new RigDefinition
        {
            Id       = "TestRig",
            Name     = "Test Rig",
            Fixtures = [new FixtureInstance { Id = fixtureId, Name = "S", ProfileId = spyProfile, Universe = 1, StartAddress = 1 }],
            Groups   = [],
        };

        var renderer = new DmxRenderer(rig, lib);
        var universe = new DmxUniverse();

        // FixtureFrame carries no ProfileId — the rig fixture's ProfileId governs dispatch.
        var frame = new RigFrameBuilder()
            .AddFrame(new FixtureFrame { FixtureId = fixtureId, Dimmer = 1f, Strobe = 0f, Payload = null })
            .Build();

        renderer.Render(universe, frame);

        spyMapper.MapCallCount.Should().Be(1, "mapper was resolved from rig.Fixtures[i].ProfileId");
    }

    // -------------------------------------------------------------------------
    // StartAddressFromFixture_NotFromFrame
    // -------------------------------------------------------------------------

    [Fact]
    public void StartAddressFromFixture_NotFromFrame()
    {
        // The mapper writes bytes at the address from RigDefinition, not anything in the frame.
        var fixtureId   = Guid.NewGuid();
        const int start = 60; // real R2 address

        var rig = new RigDefinition
        {
            Id       = "TestRig",
            Name     = "Test Rig",
            Fixtures = [new FixtureInstance { Id = fixtureId, Name = "R2", ProfileId = FixtureProfileStore.WashProfileId, Universe = 1, StartAddress = start }],
            Groups   = [],
        };

        var renderer = new DmxRenderer(rig, AllMappers());
        var universe = new DmxUniverse();

        var frame = new RigFrameBuilder()
            .AddWash(fixtureId, new WashPayload { R = 1f }, dimmer: 1f)
            .Build();

        renderer.Render(universe, frame);

        // Bytes must appear at start address 60, not at address 1.
        universe.GetChannel(start).Should().Be(255, "dimmer written at fixture.StartAddress = 60");
        universe.GetChannel(start + 1).Should().Be(255, "red written at fixture.StartAddress + 1 = 61");

        // Channels 1–59 must be zero.
        for (int ch = 1; ch < start; ch++)
            universe.GetChannel(ch).Should().Be(0, $"CH{ch} before fixture start address must be 0");
    }
}
