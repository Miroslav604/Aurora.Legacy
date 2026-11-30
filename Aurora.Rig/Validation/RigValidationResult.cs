namespace Aurora.Rig;

/// <summary>A single validation error from <see cref="RigValidator"/>.</summary>
public sealed record RigValidationError
{
    public string Message   { get; init; } = "";
    public Guid?  FixtureId { get; init; }  // null for rig-level errors (e.g. empty fixture list)
}

/// <summary>Aggregate result from <see cref="RigValidator.Validate"/>.</summary>
public sealed record RigValidationResult
{
    public bool                              IsValid { get; init; }
    public IReadOnlyList<RigValidationError> Errors  { get; init; } = [];
}
