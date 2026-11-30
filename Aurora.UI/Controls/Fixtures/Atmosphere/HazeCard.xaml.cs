using Aurora.Rig;
using Aurora.Show;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Fixtures;

/// <summary>
/// Stage card for the <c>Haze</c> fixture — the one family that emits no light.
/// </summary>
/// <remarks>
/// <para>
/// An explicit exception to the shape the other four cards share, not a forced fit: no dark lens
/// cap, no <see cref="LensVisual"/> and no colour anywhere on it, because an Atmosphere fixture has
/// no output colour to render. Two numeric readouts sit where the lens would be instead.
/// </para>
/// <para>
/// <b>Both numbers, not one.</b> A preset authors pump and fan as a pair — the same pump with the
/// fan up reads as an even medium across the room, with the fan down as a plume near the unit — so
/// showing pump alone would hide half of the setting being commissioned.
/// </para>
/// </remarks>
internal sealed partial class HazeCard : FixtureCardBase
{
    // Pump closed. Dim, but not invisible: the card still has to say which fixture it is.
    private const double OffIconOpacity = 0.28;
    private const double OffTextOpacity = 0.38;

    // The fan's floor when the pump is shut. Never zero — the Z-350's fan has no off position, so a
    // fully dark fan icon would claim a state the hardware cannot be in.
    private const double FanFloorIconOpacity = 0.55;

    protected override TextBlock FixtureNameElement => FixtureNameText;

    internal HazeCard()
    {
        InitializeComponent();
    }

    protected override void OnFixtureSet(FixtureInstance fixture)
    {
        FixtureNameText.Text = fixture.Name;
    }

    /// <remarks>
    /// A null or wrong-typed payload is read as a closed pump rather than as missing data, matching
    /// what the hardware does with it: <c>AtmosphereRenderer</c> emits a null payload for an
    /// inactive intent, and <c>AtmosphereDmxMapper</c> writes that as pump zero. Blackout arrives
    /// here by exactly that route.
    /// </remarks>
    public override void UpdateFrame(FixtureFrame frame)
    {
        var payload = frame.Payload as AtmospherePayload;

        float pump = payload?.Pump ?? 0f;

        // Displayed at the hardware floor, never below it. Pump has a real zero; fan does not, and
        // showing "0%" for a fan that is physically turning would be a lie about the machine.
        float fan = Math.Max(payload?.Fan ?? 0f, AtmosphereProfile.FanFloor);

        PumpText.Text = $"{pump * 100f:0}%";
        FanText.Text  = $"{fan * 100f:0}%";

        bool producing = pump > 0f;

        PumpIcon.Opacity = producing ? 1.0 : OffIconOpacity;
        PumpText.Opacity = producing ? 0.9 : OffTextOpacity;
        FanIcon.Opacity  = producing ? 1.0 : FanFloorIconOpacity;
        FanText.Opacity  = producing ? 0.9 : OffTextOpacity;
    }
}
