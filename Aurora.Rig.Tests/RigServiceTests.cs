namespace Aurora.Rig.Tests;

public class RigServiceTests
{
    private static RigService CreateService() => RigService.CreateDefault();

    private static RigIntent AllActiveIntent(RigDefinition rig, float dimmer = 0.8f)
    {
        var fixtures = rig.Fixtures.ToDictionary(
            f => f.Id,
            f => new FixtureIntent { IsActive = true, Dimmer = dimmer, Color = new RgbColor(0.5f, 0.3f, 0.8f) });
        return new RigIntent
        {
            Sequence    = 1,
            ProducedAt  = DateTimeOffset.UtcNow,
            Fixtures    = fixtures,
        };
    }

    [Fact]
    public void Render_ProducesOneFramePerFixture()
    {
        var service = CreateService();
        var intent  = AllActiveIntent(service.CurrentRig);
        var frame   = service.Render(intent);
        frame.FixtureFrames.Should().HaveCount(service.CurrentRig.Fixtures.Count);
    }

    [Fact]
    public void Render_FixtureFrameOrder_MatchesRigOrder()
    {
        var service = CreateService();
        var intent  = AllActiveIntent(service.CurrentRig);
        var frame   = service.Render(intent);
        for (int i = 0; i < service.CurrentRig.Fixtures.Count; i++)
            frame.FixtureFrames[i].FixtureId.Should().Be(service.CurrentRig.Fixtures[i].Id);
    }

    [Fact]
    public void Render_EmptyIntent_AllFixturesDark()
    {
        var service = CreateService();
        var intent  = new RigIntent { Sequence = 1, ProducedAt = DateTimeOffset.UtcNow };
        var frame   = service.Render(intent);
        frame.FixtureFrames.Should().AllSatisfy(f =>
        {
            f.Dimmer.Should().Be(0f);
            f.Payload.Should().BeNull();
        });
    }

    [Fact]
    public void Render_InactiveIntent_FixtureDark()
    {
        var service = CreateService();
        var rig     = service.CurrentRig;
        var fixtures = rig.Fixtures.ToDictionary(
            f => f.Id,
            _ => new FixtureIntent { IsActive = false });
        var intent = new RigIntent { Sequence = 1, ProducedAt = DateTimeOffset.UtcNow, Fixtures = fixtures };
        var frame  = service.Render(intent);
        frame.FixtureFrames.Should().AllSatisfy(f => f.Payload.Should().BeNull());
    }

    [Fact]
    public void Render_DarkFrameInvariant_DimmerZeroWhenPayloadNull()
    {
        var service = CreateService();
        // Only set half the fixtures active
        var rig = service.CurrentRig;
        var half = rig.Fixtures.Take(rig.Fixtures.Count / 2)
            .ToDictionary(f => f.Id, _ => new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White });
        var intent = new RigIntent { Sequence = 1, ProducedAt = DateTimeOffset.UtcNow, Fixtures = half };
        var frame  = service.Render(intent);
        foreach (var f in frame.FixtureFrames)
        {
            if (f.Payload == null)
                f.Dimmer.Should().Be(0f, "Payload=null requires Dimmer=0");
        }
    }

    [Fact]
    public void Render_WashFixture_HasWashPayload()
    {
        var service = CreateService();
        var wash    = service.CurrentRig.Fixtures.First(f => f.Name == "WL");
        var intent  = new RigIntent
        {
            Sequence   = 1,
            ProducedAt = DateTimeOffset.UtcNow,
            Fixtures   = new Dictionary<Guid, FixtureIntent>
            {
                [wash.Id] = new() { IsActive = true, Dimmer = 1f, Color = RgbColor.White },
            },
        };
        var frame  = service.Render(intent);
        var ff     = frame.FixtureFrames.First(f => f.FixtureId == wash.Id);
        ff.Payload.Should().BeOfType<WashPayload>();
    }

    [Fact]
    public void Render_SpiderFixture_HasSpiderPayload()
    {
        var service = CreateService();
        var spider  = service.CurrentRig.Fixtures.First(f => f.Name == "Spider L");
        var intent  = new RigIntent
        {
            Sequence   = 1,
            ProducedAt = DateTimeOffset.UtcNow,
            Fixtures   = new Dictionary<Guid, FixtureIntent>
            {
                [spider.Id] = new() { IsActive = true, Dimmer = 1f, Color = RgbColor.White },
            },
        };
        var frame = service.Render(intent);
        var ff    = frame.FixtureFrames.First(f => f.FixtureId == spider.Id);
        ff.Payload.Should().BeOfType<SpiderPayload>();
    }

    [Fact]
    public void Render_LaserWithSemanticIntent_HasLaserPayload()
    {
        var service = CreateService();
        var laser   = service.CurrentRig.Fixtures.First(f => f.Name == "Laser F");
        var intent  = new RigIntent
        {
            Sequence   = 1,
            ProducedAt = DateTimeOffset.UtcNow,
            Fixtures   = new Dictionary<Guid, FixtureIntent>
            {
                [laser.Id] = new()
                {
                    IsActive = true,
                    Laser    = new LaserIntent { BankA = new LaserProjectionBankIntent { Enabled = true } },
                },
            },
        };
        var frame = service.Render(intent);
        var ff    = frame.FixtureFrames.First(f => f.FixtureId == laser.Id);
        ff.Payload.Should().BeOfType<LaserPayload>();
    }

    [Fact]
    public void Render_LaserWithNullIntent_Dark()
    {
        var service = CreateService();
        var laser   = service.CurrentRig.Fixtures.First(f => f.Name == "Laser F");
        var intent  = new RigIntent
        {
            Sequence   = 1,
            ProducedAt = DateTimeOffset.UtcNow,
            Fixtures   = new Dictionary<Guid, FixtureIntent>
            {
                [laser.Id] = new() { IsActive = true, Laser = null },
            },
        };
        var frame = service.Render(intent);
        var ff    = frame.FixtureFrames.First(f => f.FixtureId == laser.Id);
        ff.Payload.Should().BeNull();
        ff.Dimmer.Should().Be(0f);
    }

    [Fact]
    public void Render_Sequence_EchosIntentSequence()
    {
        var service = CreateService();
        var intent  = AllActiveIntent(service.CurrentRig) with { Sequence = 42 };
        var frame   = service.Render(intent);
        frame.Sequence.Should().Be(42);
    }

    [Fact]
    public void Render_NoWarnings_WhenAllProfilesKnown()
    {
        var service = CreateService();
        service.Render(AllActiveIntent(service.CurrentRig));
        service.LastRenderWarnings.Should().BeEmpty();
    }

    [Fact]
    public void Render_MissingFixtureIntent_ProducesWarning()
    {
        var service = CreateService();
        var full    = AllActiveIntent(service.CurrentRig);
        var dropped = service.CurrentRig.Fixtures[0];
        var partial = full with
        {
            Fixtures = full.Fixtures.Where(kv => kv.Key != dropped.Id)
                                    .ToDictionary(kv => kv.Key, kv => kv.Value),
        };

        var frame = service.Render(partial);

        frame.FixtureFrames.Single(f => f.FixtureId == dropped.Id).Dimmer.Should().Be(0f);
        service.LastRenderWarnings.Should().ContainSingle()
            .Which.FixtureId.Should().Be(dropped.Id);
    }

    [Fact]
    public void Render_LaserActive_DimmerIsZero()
    {
        var service = CreateService();
        var laser   = service.CurrentRig.Fixtures.First(f => f.Name == "Laser F");
        var intent  = new RigIntent
        {
            Sequence   = 1,
            ProducedAt = DateTimeOffset.UtcNow,
            Fixtures   = new Dictionary<Guid, FixtureIntent>
            {
                [laser.Id] = new() { IsActive = true, Laser = new LaserIntent { BankA = new LaserProjectionBankIntent { Enabled = true } } },
            },
        };
        var frame = service.Render(intent);
        var ff    = frame.FixtureFrames.First(f => f.FixtureId == laser.Id);
        ff.Dimmer.Should().Be(0f, "laser has no dimmer channel");
        ff.Payload.Should().NotBeNull();
    }

    [Fact]
    public void Render_ProducedAt_EchosIntentProducedAt()
    {
        var service    = CreateService();
        var producedAt = new DateTimeOffset(2026, 5, 25, 12, 0, 0, TimeSpan.Zero);
        var intent     = AllActiveIntent(service.CurrentRig) with { ProducedAt = producedAt };
        var frame      = service.Render(intent);
        frame.ProducedAt.Should().Be(producedAt);
    }
}
