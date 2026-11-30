namespace Aurora.Dmx.Mapping;

using Aurora.Rig;
using Aurora.Dmx.Model;

/// <summary>
/// Translates one fixture family's <see cref="FixtureFrame"/> into raw DMX channel
/// bytes written at <paramref name="fixture"/>.StartAddress - 1 in the universe.
/// </summary>
/// <remarks>
/// Mappers are stateless, allocation-free, and called at ~44 Hz. All creative and
/// behavioral decisions (colors, intensities, strobe timing) are already encoded in
/// the FixtureFrame delivered by Aurora.Rig. Mappers only convert floats to bytes
/// and apply hardware-specific channel layouts.
/// </remarks>
internal interface IDmxMapper
{
    /// <summary>
    /// Profile ID this mapper handles. Must match <see cref="FixtureInstance.ProfileId"/>.
    /// </summary>
    string ProfileId { get; }

    /// <summary>
    /// Writes channel bytes into <paramref name="universe"/> at the fixture's
    /// start address. If <paramref name="frame"/>.Payload is null or the wrong type,
    /// writes safe "off" values. Never throws.
    /// </summary>
    /// <param name="fixture">
    /// The fixture definition providing the DMX start address and profile ID.
    /// </param>
    /// <param name="frame">
    /// The rendered output for this fixture, including dimmer, strobe, and payload.
    /// </param>
    /// <param name="universe">
    /// The 512-byte render target to write channel bytes into.
    /// </param>
    void Map(FixtureInstance fixture, FixtureFrame frame, DmxUniverse universe);
}
