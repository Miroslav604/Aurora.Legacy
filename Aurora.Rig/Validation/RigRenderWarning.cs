namespace Aurora.Rig;

/// <summary>A non-fatal diagnostic produced during <see cref="IRigService.Render"/>.</summary>
public sealed record RigRenderWarning(Guid FixtureId, string ProfileId, string Message);
