using Aurora.Show;
using Aurora.UI.Infrastructure;
using Aurora.UI.Services;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

using static Aurora.UI.Infrastructure.AtmosphereDmxScale;

namespace Aurora.UI.Controls.Rig;

/// <summary>
/// Editor for the `Haze` chip — Pump and Fan for the one fixture in the rig that emits no light.
/// Third sibling of <see cref="BeamEditor"/> and <see cref="LaserEditor"/> inside
/// <see cref="FixtureEditor"/>, reached by selecting the chip like any other fixture.
/// </summary>
/// <remarks>
/// Two sliders and nothing else. No Off/On and no Manual gate — Pump at DMX 0 already <em>is</em> the
/// off state, so a separate control for it would be one control under two names, and Live's own
/// Fog / Haze pill opens the pump in a single click with no arming step either.
/// <para>
/// It is also outside the page's Manual/Live distinction, which is why Manual does not reach it. No
/// Vibe and no Party Phase authors a haze level (<c>Specs.Reference/03-Show.md</c>, "Atmosphere"), so there is
/// no Aurora-decided value for a Manual override to sit in front of — the operator's selection
/// <em>is</em> the live value. This control therefore drives the same held <see cref="AtmosphereProfile"/>
/// that Live's pill and Studio's tuning panel drive, straight through <see cref="IShowService"/>.
/// Two consequences worth keeping: deselecting the chip does not stop the pump the way deselecting a
/// wash releases its override — a sustained target must survive losing focus — and nothing here can
/// be clobbered by <c>BeamEditor</c>'s override writes.
/// </para>
/// <para>
/// It exists alongside Studio's panel rather than replacing it because the two answer different
/// questions. Studio tunes a named catalog entry. This is where the operator stands in the room with
/// the fazer running and finds the numbers that <em>become</em> those entries — so it offers no
/// preset picker, only the two channels.
/// </para>
/// </remarks>
internal sealed partial class AtmosphereEditor : UserControl
{
    private IShowService?                     _showService;
    private IReadOnlyList<AtmosphereProfile>  _catalog = [];

    /// <summary>
    /// The entry the sliders were last loaded from. Carries <c>DisplayName</c> / <c>Description</c>
    /// through an edit, so tuning a loaded "Medium" still reads as Medium — the same convention
    /// <c>EffectsEngineControl.BuildAtmosphereProfile</c> follows. <c>Id</c> is not carried through;
    /// see <see cref="BuildProfile"/>.
    /// </summary>
    private AtmosphereProfile _draft = new() { Id = AtmosphereProfile.OffId, Fan = AtmosphereProfile.FanFloor };

    private bool _loading;

    internal AtmosphereEditor() => InitializeComponent();

    // ── Public API ────────────────────────────────────────────────────

    internal void Initialize(AuroraSessionService session)
    {
        _showService = session.ShowService;
        _catalog     = _showService.GetAtmosphereProfiles();

        LoadProfile(OffProfile);
    }

    /// <summary>
    /// Re-seeds the sliders from the engine's held selection — called whenever the chip is picked and
    /// on page activation, so the panel reflects the room rather than what it was last left showing.
    /// </summary>
    /// <remarks>
    /// <see cref="ShowStatus"/> carries the held profile as an id only, so an uncatalogued draft
    /// (<see cref="AtmosphereDmxScale.CustomDraftId"/>, pushed from Studio or from here) cannot be
    /// recovered from it. Adopting a catalog entry is therefore limited to the case where haze is
    /// actually running: that covers Live's picker, which only ever sets catalog entries, and it never
    /// leaves the sliders reading 0 while the pump is open. While haze is off there is nothing to
    /// reflect and the operator's in-progress draft is left alone — resetting it to Off's zeros on
    /// every visit would throw away the tuning this control exists for.
    /// </remarks>
    internal void SyncFromShow()
    {
        if (_showService is null) return;

        string id = _showService.Status.AtmosphereProfileId;
        if (id != AtmosphereProfile.OffId && _catalog.FirstOrDefault(p => p.Id == id) is { } entry)
            LoadProfile(entry);
    }

    // ── Draft state ───────────────────────────────────────────────────

    // AtmosphereProfiles (the catalog class) is internal to Aurora.Show, a different assembly, so Off
    // is looked up from the public list Initialize() fetched rather than referenced directly.
    private AtmosphereProfile OffProfile =>
        _catalog.FirstOrDefault(p => p.Id == AtmosphereProfile.OffId)
        ?? new AtmosphereProfile { Id = AtmosphereProfile.OffId, Fan = AtmosphereProfile.FanFloor };

    private void LoadProfile(AtmosphereProfile profile)
    {
        _loading = true;

        _draft = profile;

        PumpSlider.Value = FractionToPumpByte(profile.Pump);
        FanSlider.Value  = FractionToFanByte(profile.Fan);
        UpdateValueLabels();

        _loading = false;
    }

    /// <summary>
    /// <c>Id</c> tracks the drafted values rather than echoing <c>_draft.Id</c>: dragging Pump up
    /// while Off is loaded would otherwise push a profile still literally reading <c>OffId</c>, and
    /// every surface that tests the status id — Live's pill, Studio's toggle — would report inactive
    /// forever. Off is defined by its values (pump closed, fan at the floor), so the id is derived
    /// from the same test. Dragging Pump back to 0 therefore turns haze off through the ordinary
    /// path, with no separate control for it.
    /// </summary>
    private AtmosphereProfile BuildProfile()
    {
        float pump  = PumpByteToFraction((byte)Math.Round(PumpSlider.Value));
        float fan   = FanByteToFraction((byte)Math.Round(FanSlider.Value));
        bool  isOff = pump <= 0f && fan <= AtmosphereProfile.FanFloor;

        return new AtmosphereProfile
        {
            Id          = isOff                                 ? AtmosphereProfile.OffId
                        : _draft.Id == AtmosphereProfile.OffId   ? CustomDraftId
                        : _draft.Id,
            DisplayName = _draft.DisplayName,
            Description = _draft.Description,
            Pump        = pump,
            Fan         = fan,
        };
    }

    // ── Handlers ──────────────────────────────────────────────────────

    /// <remarks>
    /// Every drag reaches the room — watching it while dragging is the whole point of a commissioning
    /// surface, and there is no gate in front of this. The null guards are the WinUI
    /// construction-order hazard <c>EffectsEngineControl.OnHazeSliderChanged</c> documents: a slider
    /// can raise this before its sibling labels have been assigned to their fields. Do not collapse
    /// them away.
    /// </remarks>
    private void OnSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        UpdateValueLabels();
        if (_loading) return;

        _showService?.PreviewAtmosphereProfile(BuildProfile());
    }

    private void UpdateValueLabels()
    {
        if (PumpSlider is not null && PumpValueLabel is not null)
            PumpValueLabel.Text = $"DMX {(byte)Math.Round(PumpSlider.Value)}";
        if (FanSlider is not null && FanValueLabel is not null)
            FanValueLabel.Text = $"DMX {(byte)Math.Round(FanSlider.Value)}";
    }
}
