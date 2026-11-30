namespace Aurora.Rig;

/// <summary>Validates a <see cref="RigDefinition"/> at startup before the service renders live frames.</summary>
public interface IRigValidator
{
    RigValidationResult Validate(RigDefinition rig, IFixtureProfileStore profiles);
}

/// <summary>
/// Checks fixture names, IDs, universe constraints, DMX address ranges, and address overlaps.
/// Used at startup/config time only — not on the render hot path.
/// </summary>
public sealed class RigValidator : IRigValidator
{
    public RigValidationResult Validate(RigDefinition rig, IFixtureProfileStore profiles)
    {
        var errors = new List<RigValidationError>();

        if (rig.Fixtures.Count == 0)
        {
            errors.Add(new() { Message = "Rig contains no fixtures." });
            return new RigValidationResult { IsValid = false, Errors = errors };
        }

        var ids = new HashSet<Guid>();
        foreach (var f in rig.Fixtures)
        {
            if (string.IsNullOrWhiteSpace(f.Name))
                errors.Add(new() { FixtureId = f.Id, Message = $"Fixture {f.Id} has an empty name." });

            if (!ids.Add(f.Id))
                errors.Add(new() { FixtureId = f.Id, Message = $"Duplicate fixture Id {f.Id}." });

            if (f.Universe != 1)
                errors.Add(new() { FixtureId = f.Id, Message = $"Fixture '{f.Name}' has Universe={f.Universe}; only Universe 1 is supported." });

            if (f.StartAddress < FixtureInstance.MinAddress || f.StartAddress > FixtureInstance.MaxAddress)
                errors.Add(new() { FixtureId = f.Id, Message = $"Fixture '{f.Name}' StartAddress={f.StartAddress} is out of range [1, 512]." });

            if (!profiles.TryGetProfile(f.ProfileId, out var profile))
            {
                errors.Add(new() { FixtureId = f.Id, Message = $"Fixture '{f.Name}' references unknown ProfileId '{f.ProfileId}'." });
                continue;
            }

            int end = f.StartAddress + profile.ChannelCount - 1;
            if (end > FixtureInstance.MaxAddress)
                errors.Add(new() { FixtureId = f.Id, Message = $"Fixture '{f.Name}' channels {f.StartAddress}–{end} exceed DMX universe boundary (512)." });
        }

        // DMX address overlap check
        var sorted = rig.Fixtures
            .Where(f => profiles.TryGetProfile(f.ProfileId, out _))
            .OrderBy(f => f.StartAddress)
            .ToList();

        for (int i = 0; i < sorted.Count - 1; i++)
        {
            var a = sorted[i];
            profiles.TryGetProfile(a.ProfileId, out var pa);
            int aEnd = a.StartAddress + pa!.ChannelCount - 1;

            var b = sorted[i + 1];
            if (b.StartAddress <= aEnd)
                errors.Add(new() { FixtureId = a.Id, Message = $"Fixtures '{a.Name}' (addr {a.StartAddress}–{aEnd}) and '{b.Name}' (addr {b.StartAddress}) have overlapping DMX addresses." });
        }

        return new RigValidationResult { IsValid = errors.Count == 0, Errors = errors };
    }
}
