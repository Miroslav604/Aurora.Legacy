namespace Aurora.Rig.Tests;

public class RigValidatorTests
{
    private static FixtureProfileStore Store => new();

    [Fact]
    public void DefaultRig_IsValid()
    {
        var rig    = RigDefinition.CreateDefaultRig();
        var result = new RigValidator().Validate(rig, Store);
        result.IsValid.Should().BeTrue();
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void DuplicateId_ProducesError()
    {
        var rig    = RigDefinition.CreateDefaultRig();
        var duped  = rig.Fixtures.Append(rig.Fixtures[0] with { Name = "Dup" }).ToList();
        var bad    = rig with { Fixtures = duped };
        var result = new RigValidator().Validate(bad, Store);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Message.Contains("Duplicate"));
    }

    [Fact]
    public void UnknownProfile_ProducesError()
    {
        var rig    = RigDefinition.CreateDefaultRig();
        var badFix = rig.Fixtures[0] with { ProfileId = "does.not.exist" };
        var bad    = rig with { Fixtures = [badFix, ..rig.Fixtures.Skip(1)] };
        var result = new RigValidator().Validate(bad, Store);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Message.Contains("unknown ProfileId"));
    }

    [Fact]
    public void WrongUniverse_ProducesError()
    {
        var rig    = RigDefinition.CreateDefaultRig();
        var badFix = rig.Fixtures[0] with { Universe = 2 };
        var bad    = rig with { Fixtures = [badFix, ..rig.Fixtures.Skip(1)] };
        var result = new RigValidator().Validate(bad, Store);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Message.Contains("Universe"));
    }

    [Fact]
    public void OverlappingAddresses_ProducesError()
    {
        var rig     = RigDefinition.CreateDefaultRig();
        var overlap = rig.Fixtures[0] with { Id = Guid.NewGuid(), Name = "Dup", StartAddress = rig.Fixtures[0].StartAddress };
        var bad     = rig with { Fixtures = [overlap, ..rig.Fixtures] };
        var result  = new RigValidator().Validate(bad, Store);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Message.Contains("overlapping"));
    }

    [Fact]
    public void EmptyRig_ProducesError()
    {
        var rig    = new RigDefinition { Id = "x", Name = "Empty" };
        var result = new RigValidator().Validate(rig, Store);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Message.Contains("no fixtures"));
    }
}
