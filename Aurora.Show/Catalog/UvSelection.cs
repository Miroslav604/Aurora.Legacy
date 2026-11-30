namespace Aurora.Show;

/// <summary>
/// How Studio's UV tab maps its two controls — one checkbox per fixture and a single global <b>UV Only</b> — onto a
/// <see cref="UvProfile"/>, and back. The profile itself stays per-fixture (<see cref="UvProfile.UvOnlyNames"/>, which
/// the engine reads by name); the tab never exposes it per fixture. Kept here, not in the control, so the mapping is
/// tested and a profile loaded into the tab always reads back as what was loaded.
/// </summary>
public static class UvSelection
{
    /// <summary>
    /// True when the profile selects at least one fixture and every selected fixture is UV-only — what the global
    /// checkbox shows when a profile loads. A profile with no fixtures says nothing, so it reads as off.
    /// </summary>
    public static bool IsUvOnly(UvProfile profile) =>
        profile.FixtureNames.Count > 0 && profile.FixtureNames.All(profile.UvOnlyNames.Contains);

    /// <summary>
    /// The <see cref="UvProfile.UvOnlyNames"/> for the tab's current state: every selected fixture when UV Only is on,
    /// none when it is off. Changing the checkbox therefore never changes which fixtures are selected.
    /// </summary>
    public static IReadOnlyList<string> UvOnlyNamesFor(IReadOnlyList<string> selected, bool uvOnly) =>
        uvOnly ? [.. selected] : [];
}
