using Aurora.Dmx;
using Aurora.Rig;
using Aurora.UI.Controls.Rig;
using Aurora.UI.Controls.Session;
using Aurora.UI.Services;
using Aurora.UI.Shell;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Pages;

internal sealed partial class RigPage : Page, IAuroraPage
{
    private readonly RigDefinition _rig;
    private readonly IDmxService   _dmxService;
    private RosterMode             _mode = RosterMode.Beams;

    internal RigPage(RigDefinition rig, Func<RigFrame?> getFrame, IDmxService dmxService, AuroraSessionService session)
    {
        InitializeComponent();
        _rig        = rig;
        _dmxService = dmxService;

        RigPanel.NavigationItems = ["Beams", "Spiders", "Bars", "Lasers", "Haze"];

        StageControl.Initialize(rig, getFrame);

        Roster.Initialize(rig);
        Roster.SelectionChanged += OnSelectionChanged;

        FixtureEditorControl.Initialize(rig, getFrame, session.GetIntentDelegate(), GetFixtureDmxChannels, session);
        FixtureEditorControl.IntentChanged += intents => session.SetManualOverrides(intents);

        SessionCtrl.Mode = SessionFooterMode.Fixture;
        SessionCtrl.Initialize(session);
        SessionCtrl.ResetRequested    += OnSessionReset;
        SessionCtrl.ManualModeChanged += on => FixtureEditorControl.SetManualMode(on);
    }

    // ── Mode nav ──────────────────────────────────────────────────────

    private void OnModeNavChanged(object sender, int index)
    {
        _mode = index switch
        {
            1 => RosterMode.Spiders,
            2 => RosterMode.Bars,
            3 => RosterMode.Laser,
            4 => RosterMode.Haze,
            _ => RosterMode.Beams,
        };

        Roster.ClearSelection();
        Roster.SetMode(_mode);
    }

    // ── Page activation ───────────────────────────────────────────────

    // Manual is session-wide (Specs.Reference/07-Profiles.md: overrides "are not cleared by navigation"),
    // so reflect whatever the shared session is already in rather than forcing live/monitor mode.
    // Haze is session-wide too, and Live's pill can have changed it while this page was away — so if
    // the operator left the Haze chip selected, re-seed its sliders from the engine on the way back in.
    // Session Reset is deliberately not wired to it: haze is not a Manual override, and the room takes
    // minutes to rebuild a level, so clearing overrides must not throw away the tank's work.
    public void OnPageActivated()
    {
        SessionCtrl.SyncFromSession();
        FixtureEditorControl.RefreshAtmosphere();
    }

    public void OnPageDeactivated() { }

    // ── Selection — driven entirely by roster ─────────────────────────

    private void OnSelectionChanged(IReadOnlyList<FixtureInstance> selection, Guid primaryId)
    {
        var selectedIds = selection.Select(f => f.Id).ToHashSet();

        foreach (var fixture in _rig.Fixtures)
        {
            string brushKey;
            if      (fixture.Id == primaryId)           brushKey = "AuroraBrush.Focus";
            else if (selectedIds.Contains(fixture.Id))  brushKey = "AuroraBrush.Accent";
            else                                        brushKey = "AuroraBrush.TextMuted";

            StageControl.SetFixtureNameColor(fixture.Id, brushKey);
        }

        FixtureEditorControl.SetSelection(selection, primaryId);
        UpdateHeader(selection);
    }

    private void UpdateHeader(IReadOnlyList<FixtureInstance> selection)
    {
        switch (selection.Count)
        {
            case 0:
                HeaderTitle.Text    = "Fixture Control";
                HeaderSubtitle.Text = "Select one or more fixtures to inspect, test, or adjust";
                break;

            case 1:
                var f = selection[0];
                HeaderTitle.Text    = f.Name;
                HeaderSubtitle.Text = $"{FamilyLabel(f)} · {RoleLabel(f)} · {DmxSummary(f)}";
                break;

            // Scoped to the active nav section, not to the rig. The roster offers one family set at a
            // time and clears the selection when the section changes, so the whole rig is never
            // selected and "Full rig" could not be earned — the largest reachable selection is the
            // nine chips in Beams. Comparing against a rig-wide count left this branch dead.
            default:
                bool allSelected = selection.Count == Roster.OfferedFixtureCount;
                HeaderTitle.Text    = allSelected
                    ? $"All {SectionLabel(_mode)} Selected"
                    : $"{selection.Count} Fixtures Selected";
                HeaderSubtitle.Text = allSelected
                    ? $"{selection.Count} fixtures · shared controls only"
                    : $"{string.Join(" · ", selection.Select(x => x.Name))} · shared controls only";
                break;
        }
    }

    // ── Reset ─────────────────────────────────────────────────────────

    private void OnSessionReset()
    {
        SessionCtrl.ClearManual();
        Roster.ClearSelection();
    }

    // ── Channels editor — live DMX read-back ───────────────────────────

    /// <summary>
    /// Returns <paramref name="fixture"/>'s own channel bytes from the actual rendered DMX
    /// universe — the real pipeline output <see cref="ChannelsEditor"/> inspects, not a
    /// reconstruction from <c>RigIntent</c>/Color. Preview mode still renders every tick, so this
    /// is populated even with no hardware attached.
    /// </summary>
    private byte[]? GetFixtureDmxChannels(FixtureInstance fixture)
    {
        if (!s_profileStore.TryGetProfile(fixture.ProfileId, out var profile)) return null;

        Span<byte> universe = stackalloc byte[512];
        _dmxService.CopyUniverseSnapshot(universe);
        return universe.Slice(fixture.StartAddress - 1, profile.ChannelCount).ToArray();
    }

    // ── Display helpers ───────────────────────────────────────────────

    // Names the nav section, not a FixtureFamily — the same vocabulary the nav itself uses. Haze never
    // reaches the caller (one chip, so it takes the single-fixture branch) but is named for completeness.
    private static string SectionLabel(RosterMode mode) => mode switch
    {
        RosterMode.Spiders => "Spiders",
        RosterMode.Bars    => "Bars",
        RosterMode.Laser   => "Lasers",
        RosterMode.Haze    => "Haze",
        _                  => "Beams",
    };

    private static string FamilyLabel(FixtureInstance f) => f.ProfileId switch
    {
        FixtureProfileStore.WashProfileId   => "Wash fixture",
        FixtureProfileStore.SpotProfileId   => "Spot fixture",
        FixtureProfileStore.SpiderProfileId => "Spider fixture",
        FixtureProfileStore.LaserProfileId  => "Laser fixture",
        FixtureProfileStore.AtmosphereProfileId => "Atmosphere fixture",
        FixtureProfileStore.PixelBarProfileId => "Pixel bar fixture",
        _                                   => "Fixture",
    };

    private static string RoleLabel(FixtureInstance f) => f.Placement.Zone switch
    {
        FixtureMountZone.Backdrop   => f.Placement.Side == FixtureSide.Left ? "Left wall wash" : "Right wall wash",
        FixtureMountZone.LeftTBar   => f.ProfileId == FixtureProfileStore.SpiderProfileId ? "Left spider" : "Left front wash",
        FixtureMountZone.RightTBar  => f.ProfileId == FixtureProfileStore.SpiderProfileId ? "Right spider" : "Right front wash",
        FixtureMountZone.RoomCenter => f.ProfileId == FixtureProfileStore.SpotProfileId   ? "Main spot" : "Front laser",
        FixtureMountZone.RoomAmbient => "Room fazer",
        FixtureMountZone.CurtainCenter => "Curtain spider",
        FixtureMountZone.CurtainBase => "Curtain floor bar",
        _                           => f.Placement.Zone.ToString(),
    };

    private static string DmxSummary(FixtureInstance f)
    {
        int count = s_profileStore.TryGetProfile(f.ProfileId, out var profile) ? profile.ChannelCount : 0;
        int end   = f.StartAddress + count - 1;
        return $"U{f.Universe} {f.StartAddress:D3}–{end:D3}";
    }

    private static readonly FixtureProfileStore s_profileStore = new();
}
