namespace Aurora.Dmx.Mapping;

/// <summary>
/// Registry of <see cref="IDmxMapper"/> implementations keyed by profile ID.
/// </summary>
/// <remarks>
/// <para>
/// The library is built once at service startup from a fixed list of mappers and
/// is immutable thereafter. Lookup uses ordinal string comparison for speed and
/// to avoid locale-sensitive mismatches on profile IDs such as
/// <c>"spider.rgbw.36ch"</c>.
/// </para>
/// <para>
/// If a fixture's profile ID has no registered mapper, <see cref="TryGet"/> returns
/// null and <see cref="Aurora.Dmx.Services.DmxRenderer"/> leaves that fixture's
/// channels at zero (dark). This is graceful degradation — unrecognised fixtures
/// go dark rather than preventing other fixtures from rendering.
/// </para>
/// </remarks>
internal sealed class DmxMapperLibrary
{
    private readonly Dictionary<string, IDmxMapper> _mappers;

    /// <summary>
    /// Builds the library from the supplied mapper list.
    /// </summary>
    /// <param name="mappers">
    /// One mapper per supported profile ID. Duplicate profile IDs are not permitted —
    /// the second mapper would silently win; callers should ensure uniqueness.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// Thrown if <paramref name="mappers"/> is null.
    /// </exception>
    internal DmxMapperLibrary(IReadOnlyList<IDmxMapper> mappers)
    {
        ArgumentNullException.ThrowIfNull(mappers);

        _mappers = new Dictionary<string, IDmxMapper>(
            mappers.Count,
            StringComparer.Ordinal);

        foreach (var mapper in mappers)
            _mappers[mapper.ProfileId] = mapper;
    }

    /// <summary>
    /// Returns the mapper registered for <paramref name="profileId"/>, or null if
    /// no mapper is registered for that profile.
    /// </summary>
    internal IDmxMapper? TryGet(string profileId)
    {
        _mappers.TryGetValue(profileId, out var mapper);
        return mapper;
    }

    /// <summary>
    /// Converts a normalised float in [0, 1] to a DMX byte in [0, 255].
    /// Values outside [0, 1] are clamped. Used by all mappers on the hot path.
    /// </summary>
    internal static byte FloatToByte(float v) =>
        (byte)MathF.Round(MathF.Min(1f, MathF.Max(0f, v)) * 255f);
}
