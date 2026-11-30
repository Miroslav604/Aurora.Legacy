using Aurora.Rig;
using Aurora.UI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Rig;

/// <summary>
/// Outer fixture editor container. Switches between BeamEditor (Color) and ChannelsEditor
/// (raw channels, Wash/Spot/Spider as of Batch 2B — see <see cref="ChannelsEditor.IsProfileSupported"/>)
/// for Wash/Spot/Spider selections, or LaserEditor for Laser-only selections. In Live mode
/// controls are read-only and track RigIntent/DMX values. In Manual
/// mode, BeamEditor pushes FixtureIntent changes via IntentChanged; ChannelsEditor pushes
/// directly to its own session slot (<see cref="AuroraSessionService.SetChannelsOverrides"/>),
/// same as LaserEditor does via <see cref="AuroraSessionService.SetLaserPlayback"/> — each editor
/// that writes overrides needs its own slot, never a shared one. See the override fields on
/// <see cref="AuroraSessionService"/> for why.
/// </summary>
internal sealed partial class FixtureEditor : UserControl
{
    /// <summary>Raised when the operator changes a value in Color mode.</summary>
    internal event Action<IReadOnlyDictionary<Guid, FixtureIntent>>? IntentChanged;

    private IReadOnlyList<FixtureInstance> _selection = [];
    private Guid                           _primaryId = Guid.Empty;
    private AuroraSessionService?          _session;
    private FixtureEditorMode              _mode = FixtureEditorMode.Color;

    internal FixtureEditor()
    {
        InitializeComponent();

        BeamEditorControl.IntentChanged += intents => IntentChanged?.Invoke(intents);
        ModeSelectorControl.ModeChanged += OnModeChanged;
    }

    // ── Public API ────────────────────────────────────────────────────

    internal void Initialize(
        RigDefinition rig,
        Func<RigFrame?> getFrame,
        Func<RigIntent?> getIntent,
        Func<FixtureInstance, byte[]?> getDmxBytes,
        AuroraSessionService session)
    {
        _session   = session;
        BeamEditorControl.Initialize(rig, getFrame, getIntent);
        ChannelsEditorControl.Initialize(getFrame, getDmxBytes);
        ChannelsEditorControl.SetSession(session);
        LaserEditorControl.Initialize(getIntent);
        LaserEditorControl.SetSession(session);
        AtmosphereEditorControl.Initialize(session);
    }

    /// <summary>
    /// Re-seeds the Atmosphere sliders from the engine, for page activation — Live's Fog / Haze pill
    /// can have moved the held selection while the Rig page was away. No-op unless that editor is the
    /// visible one.
    /// </summary>
    internal void RefreshAtmosphere()
    {
        if (AtmosphereEditorControl.Visibility == Visibility.Visible)
            AtmosphereEditorControl.SyncFromShow();
    }

    internal void SetSelection(IReadOnlyList<FixtureInstance> selection, Guid primaryId)
    {
        _selection = selection;
        _primaryId = primaryId;
        UpdateVisibleEditor();
    }

    /// <remarks>
    /// AtmosphereEditor is deliberately absent: haze is not a Manual override. No Vibe or Party Phase
    /// authors a haze level, so there is no Aurora-decided value for Manual to switch away from, and a
    /// transient override would contradict a density the room integrates over minutes. See that
    /// control's remarks.
    /// </remarks>
    internal void SetManualMode(bool manual)
    {
        BeamEditorControl.SetManualMode(manual);
        ChannelsEditorControl.SetManualMode(manual);
        LaserEditorControl.SetManualMode(manual);
    }

    // ── Mode switching (Color | Channels) ──────────────────────────────

    /// <summary>
    /// Switches which Beams editor is visible. Deliberately does not touch DMX output —
    /// <see cref="UpdateVisibleEditor"/> below still decides between BeamEditor and
    /// ChannelsEditor the same way it decides between Beam/Laser/Atmosphere: by releasing the one
    /// not shown and handing the selection to the one that is.
    /// </summary>
    private void OnModeChanged(FixtureEditorMode mode)
    {
        _mode = mode;
        UpdateVisibleEditor();
    }

    // ── Editor switching ──────────────────────────────────────────────

    // Each nav section offers one mutually exclusive family set, so a selection is all-Atmosphere,
    // all-Laser, or beams — never mixed. The all-Atmosphere test is still written as All rather than
    // Any so a second fazer selected alongside the first lands here too.
    //
    // Every branch releases the editors it is not showing. Visibility alone is not enough: each editor
    // holds its own _selection, and a hidden one that still holds fixtures keeps acting on them — the
    // footer's Manual arm reaches all of them at once, so a stale beam selection became a live override
    // on a fixture with no visible control. ReleaseSelection is idempotent, so the repeat calls on
    // every selection change inside one section cost nothing.
    private void UpdateVisibleEditor()
    {
        if (_selection.Count == 0)
        {
            BeamEditorControl.ReleaseSelection();
            ChannelsEditorControl.ReleaseSelection();
            LaserEditorControl.ReleaseSelection();
            ModeSelectorControl.Visibility = Visibility.Collapsed;
            ShowOnly(null);
            return;
        }

        if (_selection.All(f => f.ProfileId == FixtureProfileStore.AtmosphereProfileId))
        {
            BeamEditorControl.ReleaseSelection();
            ChannelsEditorControl.ReleaseSelection();
            LaserEditorControl.ReleaseSelection();
            ModeSelectorControl.Visibility = Visibility.Collapsed;
            ShowOnly(AtmosphereEditorControl);
            // Seed from the engine's held selection each time the chip is picked, so the sliders show
            // what the room is doing rather than what this control was last left on.
            AtmosphereEditorControl.SyncFromShow();
        }
        else if (_selection.All(f => f.ProfileId == FixtureProfileStore.LaserProfileId))
        {
            // Order is no longer load-bearing. Releasing the beams publishes an empty override set,
            // which used to wipe the laser intent written on the next line; the session now keeps a
            // slot per editor and each replaces only its own.
            BeamEditorControl.ReleaseSelection();
            ChannelsEditorControl.ReleaseSelection();
            ModeSelectorControl.Visibility = Visibility.Collapsed;
            ShowOnly(LaserEditorControl);
            LaserEditorControl.SetSelection(_selection, _primaryId);
            // Re-sync UI from session state on every selection change.
            if (_session is not null) LaserEditorControl.SetSession(_session);
        }
        else
        {
            // Beams: Wash / Spot / Spider — Channels now covers all three (Batch 2B added
            // Spider). A mixed-family selection falls back to Color regardless of the toggle's
            // last position, same as every other "not reachable right now" case on this page.
            LaserEditorControl.ReleaseSelection();

            // "Compatible" means every selected fixture shares one profile and Channels covers
            // it — Wash+Spot(+Spider) mixed, or multiple distinct profiles generally, must not
            // receive a raw override meant for only one of them.
            var distinctProfileIds = _selection.Select(f => f.ProfileId).Distinct().ToList();
            bool channelsCompatible = distinctProfileIds.Count == 1
                                    && ChannelsEditor.IsProfileSupported(distinctProfileIds[0]);

            ModeSelectorControl.Visibility      = Visibility.Visible;
            ModeSelectorControl.ChannelsEnabled = channelsCompatible;

            if (_mode == FixtureEditorMode.Channels && channelsCompatible)
            {
                BeamEditorControl.ReleaseSelection();
                ShowOnly(ChannelsEditorControl);
                ChannelsEditorControl.SetSelection(_selection, _primaryId);
            }
            else
            {
                ChannelsEditorControl.ReleaseSelection();
                ShowOnly(BeamEditorControl);
                BeamEditorControl.SetSelection(_selection, _primaryId);
            }
        }
    }

    private void ShowOnly(UIElement? editor)
    {
        BeamEditorControl.Visibility       = ReferenceEquals(editor, BeamEditorControl)       ? Visibility.Visible : Visibility.Collapsed;
        ChannelsEditorControl.Visibility   = ReferenceEquals(editor, ChannelsEditorControl)   ? Visibility.Visible : Visibility.Collapsed;
        LaserEditorControl.Visibility      = ReferenceEquals(editor, LaserEditorControl)      ? Visibility.Visible : Visibility.Collapsed;
        AtmosphereEditorControl.Visibility = ReferenceEquals(editor, AtmosphereEditorControl) ? Visibility.Visible : Visibility.Collapsed;
        EmptyState.Visibility              = editor is null ? Visibility.Visible : Visibility.Collapsed;
    }
}
