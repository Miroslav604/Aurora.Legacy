namespace Aurora.Rig;

/// <summary>
/// Resolves fixture profiles by ID. Populated at startup from a static catalog.
/// No I/O during <see cref="IRigService.Render"/>.
/// </summary>
public interface IFixtureProfileStore
{
    /// <summary>
    /// Returns the profile for the given ID. Throws <see cref="InvalidOperationException"/>
    /// if not found. Use at startup / validation only.
    /// </summary>
    FixtureProfile GetProfile(string profileId);

    /// <summary>Returns false if not found. Use on the runtime render path to avoid exceptions.</summary>
    bool TryGetProfile(string profileId, out FixtureProfile profile);

    IReadOnlyList<FixtureProfile> AllProfiles { get; }
}
