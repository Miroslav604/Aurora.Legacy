namespace Aurora.Dmx.Mapping;

using Aurora.Rig;
using Aurora.Dmx.Model;

/// <summary>
/// DMX mapper for the Antari Z-350 fazer in its 2-channel mode
/// (profile ID <c>"atmosphere.fazer.2ch"</c>).
/// </summary>
/// <remarks>
/// <para><b>Channel layout (2 channels):</b></para>
/// <list type="table">
///   <listheader><term>Offset</term><description>Function</description></listheader>
///   <item><term>0 (CH1)</term><description>Pump / density — <see cref="AtmospherePayload.Pump"/></description></item>
///   <item><term>1 (CH2)</term><description>Fan / dispersal — <see cref="AtmospherePayload.Fan"/></description></item>
/// </list>
/// <para>
/// <b>Pump is CH1, fan is CH2.</b> Aurora's own specs had these reversed until 2026-09-26.
/// Reversing them commands dispersal with the density value and vice versa.
/// </para>
/// <para>
/// <b>The only non-linear byte conversion in Aurora.</b> Both channels ignore 000–004, so
/// <c>005</c> is the first live value — and it does not mean "just above zero": on CH1 it means
/// 1% pump, on CH2 it means 21% fan. <see cref="DmxMapperLibrary.FloatToByte"/> is therefore
/// wrong for both channels and is deliberately not used here.
/// </para>
/// <para>
/// <b>No dimmer, no strobe.</b> <see cref="FixtureFrame.Dimmer"/> and
/// <see cref="FixtureFrame.Strobe"/> are ignored — the fixture has neither channel. Dimmer must
/// never be routed to CH1: the pump drives fluid against a heat exchanger and is not a dimmer.
/// </para>
/// <para>
/// <b>No safety channel to force.</b> Unlike the Wash (CH9/CH10 macro gate) and the Laser
/// (CH1/CH18 bank enables), the Z-350 has no function-selection channel, no macro ranges and no
/// internal programs, so there is nothing to hold at a fixed value. Both channels are always safe
/// to write, and a cleared universe is a safe state: pump shut, fan at its hardware floor.
/// </para>
/// <para>
/// See <c>Specs.Reference/Dmx/05-Mappers.md</c> and <c>Specs.Reference/Fixtures/Antari-Z-350-Extraction.md</c> §1,
/// the latter being authoritative for the hardware.
/// </para>
/// </remarks>
internal sealed class AtmosphereDmxMapper : IDmxMapper
{
    /// <summary>
    /// Lowest value either channel accepts. 000–004 is a hardware deadband on both channels:
    /// anything in it produces no response at all.
    /// </summary>
    private const byte FirstLiveValue = 5;

    /// <inheritdoc/>
    public string ProfileId => FixtureProfileStore.AtmosphereProfileId;

    /// <summary>
    /// Maps an atmosphere <see cref="FixtureFrame"/> to 2 consecutive DMX channel bytes
    /// starting at <paramref name="fixture"/>.StartAddress.
    /// </summary>
    /// <remarks>
    /// If <paramref name="frame"/>.Payload is null or the wrong type, no bytes are written and
    /// both channels remain at their current value (zero after <see cref="DmxUniverse.Clear"/>) —
    /// which is pump closed, fan at its 20% hardware floor.
    /// </remarks>
    public void Map(FixtureInstance fixture, FixtureFrame frame, DmxUniverse universe)
    {
        if (fixture.ProfileId != ProfileId) return;
        if (frame.Payload is not AtmospherePayload payload) return;

        int b = fixture.StartAddress - 1; // convert 1-based DMX address to 0-based array index
        Span<byte> ch = universe.Channels;

        ch[b + 0] = MapPump(payload.Pump);
        ch[b + 1] = MapFan(payload.Fan);
    }

    /// <summary>
    /// CH1 — pump. Has a real off. 0 → 0 (closed); 1%–100% → 5–255.
    /// </summary>
    /// <remarks>
    /// Any non-zero pump target commands at least <see cref="FirstLiveValue"/>. Without that floor
    /// a target below 1% would round into the 000–004 deadband and silently produce nothing, which
    /// is the one outcome worse than either extreme: Aurora would report a running pump while the
    /// machine did nothing.
    /// </remarks>
    private static byte MapPump(float v)
    {
        v = Math.Clamp(v, 0f, 1f);
        if (v <= 0f) return 0; // pump closed

        int raw = FirstLiveValue + (int)MathF.Round((v * 100f - 1f) * 250f / 99f);
        return (byte)Math.Clamp(raw, FirstLiveValue, 255);
    }

    /// <summary>
    /// CH2 — fan. Has no off; 0 and 0.20 are the same physical state. 21%–100% → 5–255.
    /// </summary>
    /// <remarks>
    /// The floor is the hardware's, not Aurora's choice: the Z-350's fan cannot run below 20%.
    /// Aurora must not pretend otherwise anywhere — operator-facing fan displays start at 20%.
    /// </remarks>
    private static byte MapFan(float v)
    {
        v = Math.Clamp(v, 0f, 1f);
        if (v <= 0.20f) return 0; // hardware floor, fan at 20%

        int raw = FirstLiveValue + (int)MathF.Round((v * 100f - 21f) * 250f / 79f);
        return (byte)Math.Clamp(raw, FirstLiveValue, 255);
    }
}
