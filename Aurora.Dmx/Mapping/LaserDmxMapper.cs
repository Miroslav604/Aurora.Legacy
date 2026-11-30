namespace Aurora.Dmx.Mapping;

using Aurora.Rig;
using Aurora.Dmx.Model;

/// <summary>
/// DMX mapper for the 34-channel laser fixture (profile ID <c>"laser.34ch"</c>).
/// Performs a verbatim passthrough of the 34 raw channel bytes from
/// <see cref="LaserPayload.Channels"/> to the DMX universe.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why verbatim passthrough:</b> The laser fixture uses a highly vendor-specific
/// 34-channel control surface — mode selection, pattern, color, speed, and safety
/// interlock channels are all interleaved and interdependent in ways that cannot be
/// generalised by a semantic float-to-byte conversion. Aurora.Rig's
/// <c>LaserRenderer</c> is responsible for compositing all artistic intent (bank
/// selection, pattern, color, speed) into exactly 34 raw bytes before emitting the
/// <see cref="LaserPayload"/>. By the time the payload arrives at this mapper, all
/// creative and behavioral decisions have already been encoded; the mapper's sole
/// job is to place those bytes at the correct DMX start address.
/// </para>
/// <para>
/// <b>Why <see cref="FixtureFrame.Dimmer"/> is ignored:</b> The 34-channel laser
/// personality has no dedicated master dimmer channel. Intensity and on/off state
/// are encoded in the pattern and color channels within the 34-byte payload.
/// Aurora.Rig documents this by always setting <see cref="FixtureFrame.Dimmer"/> to
/// 0f for laser fixtures. Applying a dimmer scaling here would corrupt the raw
/// channel values and produce undefined hardware behavior.
/// </para>
/// <para>
/// <b>Safety:</b> If <see cref="LaserPayload"/> is null, or if the
/// <see cref="LaserPayload.Channels"/> list does not contain exactly 34 entries,
/// all 34 channels remain at zero. This produces a safe, dark output rather than
/// leaving stale or partial data in the universe.
/// </para>
/// </remarks>
internal sealed class LaserDmxMapper : IDmxMapper
{
    /// <summary>The number of channels in the 34-channel laser profile.</summary>
    private const int LaserChannelCount = 34;

    /// <inheritdoc/>
    public string ProfileId => FixtureProfileStore.LaserProfileId;

    /// <summary>
    /// Maps a laser <see cref="FixtureFrame"/> to 34 consecutive DMX channel bytes
    /// starting at <paramref name="fixture"/>.StartAddress.
    /// </summary>
    /// <remarks>
    /// If <paramref name="frame"/>.Payload is null, or if the payload's
    /// <see cref="LaserPayload.Channels"/> list does not contain exactly 34 entries,
    /// all 34 channels are left at zero (safe dark output) and the method returns
    /// without writing. This is not an error condition — Aurora.Rig emits a null
    /// payload for inactive lasers.
    /// </remarks>
    public void Map(FixtureInstance fixture, FixtureFrame frame, DmxUniverse universe)
    {
        if (fixture.ProfileId != ProfileId) return;

        if (frame.Payload is not LaserPayload payload || payload.Channels.Count != LaserChannelCount)
        {
            // Null payload or unexpected channel count — leave channels at zero (dark).
            return;
        }

        int @base = fixture.StartAddress - 1; // convert 1-based DMX address to 0-based array index
        Span<byte> ch = universe.Channels;

        for (int i = 0; i < LaserChannelCount; i++)
            ch[@base + i] = payload.Channels[i];
    }
}
