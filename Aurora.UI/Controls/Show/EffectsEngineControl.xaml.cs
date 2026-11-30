using Aurora.Rig;
using Aurora.Show;
using Aurora.UI.Controls.Common;
using Aurora.UI.Infrastructure;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

using static Aurora.UI.Infrastructure.AtmosphereDmxScale;

namespace Aurora.UI.Controls.Show;

internal sealed partial class EffectsEngineControl : UserControl
{
    private enum EffectChip { Uv, Strobe, Laser, Haze }

    // Which shared dropdown a chip belongs to — only Laser is left on the shared EffectsProfile
    // list now; Uv, Strobe and Haze each grew their own catalog. RepopulateProfilePicker only
    // reloads the dropdown when this changes, not on every chip click.
    private enum PickerFamily { Uv, Strobe, Atmosphere, Effects }

    private static PickerFamily FamilyOf(EffectChip chip) => chip switch
    {
        EffectChip.Uv     => PickerFamily.Uv,
        EffectChip.Strobe => PickerFamily.Strobe,
        EffectChip.Haze   => PickerFamily.Atmosphere,
        _                 => PickerFamily.Effects,
    };

    /// <summary>
    /// The real "off" state for UV — prepended ahead of the catalog in the shared dropdown and
    /// selected by default. UV is a genuine binary trigger (see <see cref="OnUvPreviewClick"/>),
    /// so a real off entry belongs in the list rather than defaulting to whichever catalog profile
    /// happens to be first.
    /// </summary>
    private static readonly UvProfile NoEffectsUv = new()
    {
        Name         = "__no_uv__",
        DisplayName  = "No Effects",
        Description  = "UV off — no fixtures selected.",
        FixtureNames = [],
        Intensity    = 0f,
    };

    private bool _loading;

    private IShowService? _showService;
    private EffectChip     _activeChip = EffectChip.Uv;

    // Level 3 navigation, in the order of Live's effect cards. Each effect keeps its own catalog in the shared
    // dropdown (RepopulateProfilePicker) exactly as the old chips did.
    internal NavStrip CapabilityStrip { get; } = NavStrip.Capabilities("UV", "Haze", "Laser", "Strobe");
    private static readonly EffectChip[] ChipOrder = [EffectChip.Uv, EffectChip.Haze, EffectChip.Laser, EffectChip.Strobe];

    private IReadOnlyList<UvProfile>         _uvProfiles         = [];
    private IReadOnlyList<EffectsProfile>    _effectsProfiles    = [];
    private IReadOnlyList<AtmosphereProfile> _atmosphereProfiles = [];
    private IReadOnlyList<StrobeProfile>     _strobeProfiles     = [];

    // The catalog profile last explicitly loaded into each family — used to restore the shared
    // dropdown's selection when a chip switch repopulates it back to that family. Editing a field
    // by hand (MarkProfileCustom) does not update these, so a switch away and back after a manual
    // edit shows the last catalog profile rather than "— custom —"; the drafted values themselves
    // are unaffected, only which picker item is highlighted.
    private UvProfile      _uvSelection = NoEffectsUv;
    private EffectsProfile? _effectsSelection;

    // Unlike NoEffectsUv, Off needs no synthetic sentinel — it is already a real, named catalog
    // entry, so the Haze dropdown lists _atmosphereProfiles directly with nothing prepended.
    // A bare fallback here rather than OffProfile below: _atmosphereProfiles is still empty at
    // field-initializer time (Initialize() has not run yet), so the lookup would just miss anyway.
    private AtmosphereProfile _hazeSelection = new() { Id = AtmosphereProfile.OffId, Fan = AtmosphereProfile.FanFloor };

    // Strobe has no "off" state to represent either — a burst either fires or it does not, there is
    // nothing persistent to leave selected-as-off — so like Haze's, this defaults to a bare
    // fallback rather than a synthetic sentinel; the real default is _strobeProfiles[0] once
    // Initialize() has run.
    private StrobeProfile _strobeSelection = new() { Name = "__pending__" };

    // Pointer-driven, like LivePage's _effectHover — nothing polls this, PointerEntered/Exited set
    // it directly, and SyncUvPreviewState reads it on every repaint.
    private bool _uvPreviewHovering;
    private bool _hazePreviewHovering;
    private bool _strobePreviewHovering;

    // The profile picker lives in the shared header block, which Studio hosts above the scrolling workspace.
    private ComboBox ProfilePicker => ProfileHeaderControl.Picker;
    /// <summary>
    /// Hands the profile header to Studio's persistent region: it is taken out of this control's own layout (which
    /// then starts at the workspace) and returned, still wired to this control's picker logic.
    /// </summary>
    internal ProfileHeader TakeHeader()
    {
        (Content as Panel)?.Children.Remove(ProfileHeaderControl);
        return ProfileHeaderControl;
    }

    internal event Action<EffectsProfile>? ProfileChanged;

    /// <summary>
    /// The UV profile as currently drafted from the washes/intensity fields. Not pushed anywhere
    /// automatically — <see cref="UvProfile"/> is never part of <c>ProfileOverrides</c> (it is a
    /// live-trigger parameter, not a per-vibe axis; see <c>Aurora.Show.Models.Profiles</c>), so
    /// there is nothing for this to override. Read by <see cref="EmitTunedSource"/> and by
    /// <see cref="OnUvPreviewClick"/> for the live toggle.
    /// </summary>
    internal UvProfile CurrentUvProfile => BuildUvProfile();

    internal EffectsEngineControl()
    {
        _loading = true;
        InitializeComponent();
        ProfilePicker.SelectionChanged += OnProfilePickerChanged;
        ProfileHeaderControl.Flat = true;
        CapabilityStrip.SelectionChanged += (_, index) => OnCapabilitySelected(ChipOrder[index]);
        _loading = false;

        ApplySectionChipState(EffectChip.Uv);

        UvPreviewButton.PointerEntered += (_, _) => { _uvPreviewHovering = true;  SyncUvPreviewState(); };
        UvPreviewButton.PointerExited  += (_, _) => { _uvPreviewHovering = false; SyncUvPreviewState(); };

        HazePreviewButton.PointerEntered += (_, _) => { _hazePreviewHovering = true;  SyncHazePreviewState(); };
        HazePreviewButton.PointerExited  += (_, _) => { _hazePreviewHovering = false; SyncHazePreviewState(); };

        StrobePreviewButton.PointerEntered += (_, _) => { _strobePreviewHovering = true;  SyncStrobePreviewState(); };
        StrobePreviewButton.PointerExited  += (_, _) => { _strobePreviewHovering = false; SyncStrobePreviewState(); };
    }

    // ── Section selector ─────────────────────────────────────────────────────

    private void OnCapabilitySelected(EffectChip chip)
    {
        if (chip == _activeChip) return;

        // Strobe and Laser are both fields on one EffectsProfile, so they share the dropdown's
        // list and selection — only a switch across families needs to reload it.
        bool familyChanged = FamilyOf(chip) != FamilyOf(_activeChip);
        _activeChip = chip;
        ApplySectionChipState(chip);

        if (familyChanged) RepopulateProfilePicker();
    }

    private void ApplySectionChipState(EffectChip chip)
    {
        UvSection.Visibility     = chip == EffectChip.Uv     ? Visibility.Visible : Visibility.Collapsed;
        StrobeSection.Visibility = chip == EffectChip.Strobe ? Visibility.Visible : Visibility.Collapsed;
        LaserSection.Visibility  = chip == EffectChip.Laser  ? Visibility.Visible : Visibility.Collapsed;
        HazeSection.Visibility   = chip == EffectChip.Haze   ? Visibility.Visible : Visibility.Collapsed;

        CapabilityStrip.SelectedIndex = Array.IndexOf(ChipOrder, chip);
    }


    internal void Initialize(IShowService showService)
    {
        _showService = showService;

        PopulateClipPicker();
        PopulateColorPicker();
        PopulateShapePool();
        PopulateColorPool();

        _uvProfiles         = showService.GetUvProfiles();
        _effectsProfiles    = showService.GetEffectsProfiles();
        _atmosphereProfiles = showService.GetAtmosphereProfiles();
        _strobeProfiles     = showService.GetStrobeProfiles();

        FillUvProfilePicker();
        LoadUvProfile(NoEffectsUv);

        // Haze's and Strobe's own sliders get a sane default now, same as UV's above — but not the
        // shared dropdown's list, which stays empty until each chip is actually clicked
        // (RepopulateProfilePicker), matching how Laser's list is never filled here either.
        LoadHazeProfile(OffProfile);
        if (_strobeProfiles.Count > 0) LoadStrobeProfile(_strobeProfiles[0]);
    }

    internal void LoadProfile(EffectsProfile profile)
    {
        _loading = true;

        _effectsSelection = profile;
        // Only Laser still shares this dropdown — Uv, Strobe and Haze each browse their own catalog
        // there now, so syncing it to an EffectsProfile while one of those is on screen would
        // highlight nothing (or the wrong thing) in a list that isn't even showing EffectsProfiles.
        if (FamilyOf(_activeChip) == PickerFamily.Effects) SyncProfilePicker(profile);

        // Both slots are held either way. But if the profile only authors one of the two, that is the
        // one worth showing — staying on whichever slot the operator last looked at would leave the
        // Fixture dropdown pointed at the unauthored slot, Content silently falling back to "None", and
        // the profile's actual laser content never appearing on screen at all.
        _frontLaser = profile.FrontLaser;
        _backLaser  = profile.BackLaser;
        if (profile.FrontLaser is not null && profile.BackLaser is null) _laserSlot = LaserSlot.Front;
        else if (profile.BackLaser is not null && profile.FrontLaser is null) _laserSlot = LaserSlot.Back;

        LaserSlotPicker.SelectedIndex = (int)_laserSlot;
        LoadLaserBehavior(_laserSlot == LaserSlot.Back ? _backLaser : _frontLaser);

        _loading = false;
    }

    // The two authored behaviours. The one whose slot is selected is the one the controls below show;
    // the other is held here untouched so that switching slots is not a way to lose work.
    private LaserBehavior? _frontLaser;
    private LaserBehavior? _backLaser;
    private LaserSlot      _laserSlot = LaserSlot.Front;

    private void OnLaserSlotChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;

        // Fold the visible controls into the slot being left before reading the one being entered,
        // or every switch would discard whatever was just edited.
        CaptureLaserSlot();
        _laserSlot = (LaserSlot)Math.Max(0, LaserSlotPicker.SelectedIndex);

        _loading = true;
        LoadLaserBehavior(_laserSlot == LaserSlot.Back ? _backLaser : _frontLaser);
        _loading = false;

        // Deliberately no NotifyChanged: choosing which fixture to look at is not an edit, and firing
        // here would mark a pristine built-in profile as customised just for being inspected.
    }

    private void CaptureLaserSlot()
    {
        if (_laserSlot == LaserSlot.Back) _backLaser  = BuildLaserBehavior();
        else                              _frontLaser = BuildLaserBehavior();
    }

    private void LoadLaserBehavior(LaserBehavior? behavior)
    {
        // No authored behaviour still populates the editors with the record defaults, so switching
        // the mode picker produces something projectable without touching every control first.
        // Only bank A is editable here: the primary bank is what a baseline is, and the second bank
        // this surface can author is the clip's own support layer, nothing freely composed.
        var b = behavior?.BankA ?? new LaserBankBehavior();

        LaserMode.SelectedIndex = behavior is null ? 0 : ModeIndex(b.Mode);

        SelectClip(b.ClipName);
        LaserPlayback.SelectedIndex  = (int)b.Playback;
        LaserFps.Value               = b.FramesPerSecond;
        LaserFpsVal.Text             = b.FramesPerSecond.ToString("0");

        LaserHold.Value              = b.ShapeHoldSeconds;
        LaserHoldVal.Text            = b.ShapeHoldSeconds.ToString("0.0") + " s";
        LaserRotation.SelectedIndex  = (int)b.Rotation;
        LaserZoom.SelectedIndex      = (int)b.Zoom;
        LaserDrift.SelectedIndex     = (int)b.Drift;
        LaserStaticZoom.Value        = b.StaticZoom;
        LaserStaticZoomVal.Text      = "DMX " + b.StaticZoom;
        UpdateStaticZoomEnabled();

        SelectColor(b.Color);

        // Same reasoning as `b` above: a mode that was never authored still loads its record defaults,
        // so switching the picker to a shuffle produces something projectable rather than a dark bank
        // waiting on five more controls. The colour pool is the one field both shuffles share, so the
        // authored one wins and an unauthored mode inherits whatever the other left ticked.
        var clips  = b.ClipShuffle      ?? new LaserClipShuffle();
        var shapes = b.GeometryShuffle  ?? new LaserGeometryShuffle();

        LaserPoolPicker.SelectedIndex = (int)clips.Pool;
        LaserMinLoops.Value           = clips.MinLoops;
        LaserMaxLoops.Value           = clips.MaxLoops;
        LaserMinFps.Value             = clips.MinFps;
        LaserMaxFps.Value             = clips.MaxFps;

        CheckShapes(LaserShapePool, shapes.Shapes);
        LaserMinHold.Value = shapes.MinHoldSeconds;
        LaserMaxHold.Value = shapes.MaxHoldSeconds;

        CheckColors(LaserColorPool,
            b.Mode == LaserContentMode.GeometryShuffle ? shapes.Colors : clips.Colors);

        UpdateShuffleReadouts();
        UpdateLaserModeVisibility();
    }

    // The picker's order, which is fixed-then-shuffled rather than the enum's declaration order.
    private static int ModeIndex(LaserContentMode mode) => mode switch
    {
        LaserContentMode.Clip            => 1,
        LaserContentMode.Geometry        => 2,
        LaserContentMode.ClipShuffle     => 3,
        LaserContentMode.GeometryShuffle => 4,
        _                                => 0,
    };

    private static LaserContentMode ModeAt(int index) => index switch
    {
        1 => LaserContentMode.Clip,
        2 => LaserContentMode.Geometry,
        3 => LaserContentMode.ClipShuffle,
        _ => LaserContentMode.GeometryShuffle,
    };

    // ── UV ───────────────────────────────────────────────────────────────────

    private void LoadUvProfile(UvProfile profile)
    {
        _loading = true;

        _uvSelection = profile;

        UvWL.IsChecked = profile.FixtureNames.Contains("WL");
        UvWR.IsChecked = profile.FixtureNames.Contains("WR");
        UvL1.IsChecked = profile.FixtureNames.Contains("L1");
        UvL2.IsChecked = profile.FixtureNames.Contains("L2");
        UvR1.IsChecked = profile.FixtureNames.Contains("R1");
        UvR2.IsChecked = profile.FixtureNames.Contains("R2");
        UvOnly.IsChecked = UvSelection.IsUvOnly(profile);
        UvPixelBar.IsChecked     = profile.FixtureNames.Contains("Pixel Bar");

        UvIntensity.Value    = profile.Intensity * 100.0;
        UvIntensityVal.Text  = $"{(int)Math.Round(profile.Intensity * 100.0)}%";

        if (_activeChip == EffectChip.Uv) SyncUvProfilePicker(profile);

        _loading = false;

        // Picking a different catalog entry while lit must reach the room the same way dragging a
        // checkbox or the intensity slider already does (OnUvFixtureChanged/OnUvIntensityChanged) —
        // both are "the operator changed what UV is doing," and the loading guard above that keeps
        // this from double-firing as a slider edit also means nothing push-es live on its own.
        if (IsUvActive()) _showService?.SetUvProfile(BuildUvProfile());
    }

    private UvProfile BuildUvProfile()
    {
        var fixtures = new List<string>();
        if (UvWL.IsChecked == true) fixtures.Add("WL");
        if (UvWR.IsChecked == true) fixtures.Add("WR");
        if (UvL1.IsChecked == true) fixtures.Add("L1");
        if (UvL2.IsChecked == true) fixtures.Add("L2");
        if (UvR1.IsChecked == true) fixtures.Add("R1");
        if (UvR2.IsChecked == true) fixtures.Add("R2");
        if (UvPixelBar.IsChecked == true) fixtures.Add("Pixel Bar");

        return new UvProfile
        {
            Name                 = "",
            FixtureNames         = fixtures,
            Intensity            = (float)(UvIntensity.Value / 100.0),
            // Carried from the last-loaded catalog profile, not exposed as its own control here —
            // nudging the washes/intensity while "Full Room" is selected must not silently turn
            // Spot and Spiders back on.
            DarkenSpotAndSpiders = _uvSelection.DarkenSpotAndSpiders,
            UvOnlyNames          = UvSelection.UvOnlyNamesFor(fixtures, UvOnly.IsChecked == true),
        };
    }

    private void OnUvFixtureChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        ProfilePicker.MarkProfileCustom();
        if (IsUvActive()) _showService?.SetUvProfile(BuildUvProfile());
    }

    private void OnUvIntensityChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        UvIntensityVal.Text = $"{(int)Math.Round(UvIntensity.Value)}%";
        if (_loading) return;
        ProfilePicker.MarkProfileCustom();
        if (IsUvActive()) _showService?.SetUvProfile(BuildUvProfile());
    }

    private bool IsUvActive() => _showService?.Status.UvProfileName is not null;

    /// <remarks>
    /// UvProfile is never part of ProfileOverrides, so there is no session state to push here —
    /// this really does just flip the same real, session-wide UV target Live's toggle drives, via
    /// <see cref="IShowService.SetUvProfile"/> rather than the <c>TriggerEffect</c> queue UV left
    /// 2026-10-01. A second click while already lit turns it off. Exact mirror of
    /// <see cref="OnHazePreviewClick"/> now that both targets fade/restate continuously instead of
    /// being sampled once on a press.
    /// </remarks>
    private void OnUvPreviewClick(object sender, RoutedEventArgs e)
        => _showService?.SetUvProfile(IsUvActive() ? null : BuildUvProfile());

    /// <summary>
    /// Called from StudioPage's Reset. UV was silently exempt from "Reset returns things to
    /// default state" — it is never part of ProfileOverrides, so SessionControl's Reset had
    /// nothing here to clear. This turns off an active preview and reloads the draft back to
    /// "No Effects", so Reset means the same thing for UV as it does for the other four.
    /// </summary>
    internal void ResetUvPreview()
    {
        if (_showService is null) return;

        if (IsUvActive()) _showService.SetUvProfile(null);

        LoadUvProfile(NoEffectsUv);
    }

    /// <summary>
    /// Paints Preview from the engine's actual reported state, never a locally-held guess — same
    /// rule Live's effect pills follow. Called by StudioPage's preview timer while this tab is
    /// active, since nothing here polls on its own. Harmless to run while the UV chip is not the
    /// one on screen — it only touches the (then-hidden) UV controls.
    /// </summary>
    /// <remarks>
    /// No longer locks the fixture checkboxes or intensity slider while active — closed 2026-10-02.
    /// They used to, because the engine only ever sampled UvProfile once, on the press that turned
    /// UV on; an edit made while lit could not reach the room without toggling off and back on, so
    /// locking said so rather than letting the operator believe a drag had just relit the washes.
    /// That limitation is gone (<c>EffectsEngine.SetUvTarget</c> fades toward whatever is set, the
    /// same as Atmosphere always has), so this is now <see cref="OnHazeSliderChanged"/>'s exact
    /// shape: drag while lit, and the room follows over UV's fixed ~1 s fade, no re-arming required.
    /// </remarks>
    internal void SyncUvPreviewState()
    {
        bool active = IsUvActive();
        var accent  = AuroraTheme.GetColor("AuroraBrush.Warning");

        UvPreviewTrack.Background  = new SolidColorBrush(AccentPill.Background(accent, active, _uvPreviewHovering));
        UvPreviewTrack.BorderBrush = new SolidColorBrush(AccentPill.Border(accent, active, _uvPreviewHovering));
        AnimateThumb(UvPreviewThumb, active);
    }

    /// <summary>
    /// Re-seeds UV's and Haze's panels — checkboxes, intensity, Pump/Fan — from whatever is actually
    /// running, not just the preview pill. Closes the gap Color/Stage/Motion/Transition never had:
    /// those four are re-read from <c>AppliedProfiles()</c> on every <c>StudioPage.OnPageActivated</c>
    /// via <c>PopulateControls</c>, but that method never touched UV's or Haze's own sub-panels, so
    /// opening Studio after Live changed either one showed a correct `ON`/`OFF` pill over stale
    /// values underneath. Called from the same place, for the same reason.
    /// </summary>
    /// <remarks>
    /// Catalog entries only, matching <c>AtmosphereEditor.SyncFromShow</c> on the Rig page: an
    /// uncatalogued draft — Studio's own tuned checkboxes/sliders, which <see cref="BuildUvProfile"/>
    /// and <see cref="BuildAtmosphereProfile"/> both emit with no catalog name — matches nothing here
    /// and is left alone rather than reset, since <c>ShowStatus</c> carries only an id/name, not the
    /// draft's actual values, so there is nothing to recover it from. UV's "off" has no catalog entry
    /// the way Atmosphere's does, so it is the one explicit branch below; Atmosphere's Off is already
    /// a real, named profile and falls out of the same lookup with no special case.
    /// </remarks>
    internal void SyncUvAndHazeFromShow()
    {
        if (_showService is null) return;
        var status = _showService.Status;

        if (status.UvProfileName is null)
            LoadUvProfile(NoEffectsUv);
        else if (_uvProfiles.FirstOrDefault(p => p.Name == status.UvProfileName) is { } uv)
            LoadUvProfile(uv);
        // else: an uncatalogued draft is running (Studio's own BuildUvProfile has no catalog name) —
        // leave whatever Studio already has alone, since there is nothing on ShowStatus to recover it from.

        if (_atmosphereProfiles.FirstOrDefault(p => p.Id == status.AtmosphereProfileId) is { } haze)
            LoadHazeProfile(haze);
    }

    // ── Haze ─────────────────────────────────────────────────────────────────

    // AtmosphereProfiles (the catalog class) is internal to Aurora.Show, a different assembly, so
    // this looks Off up from the public list Initialize() already fetched rather than referencing
    // the catalog directly — the same reason NoEffectsUv above cannot borrow from UvProfiles either.
    private AtmosphereProfile OffProfile =>
        _atmosphereProfiles.FirstOrDefault(p => p.Id == AtmosphereProfile.OffId)
        ?? new AtmosphereProfile { Id = AtmosphereProfile.OffId, Fan = AtmosphereProfile.FanFloor };

    private void LoadHazeProfile(AtmosphereProfile profile)
    {
        _loading = true;

        _hazeSelection = profile;

        HazePump.Value    = FractionToPumpByte(profile.Pump);
        HazePumpVal.Text  = $"DMX {FractionToPumpByte(profile.Pump)}";
        HazeFan.Value     = FractionToFanByte(profile.Fan);
        HazeFanVal.Text   = $"DMX {FractionToFanByte(profile.Fan)}";

        if (_activeChip == EffectChip.Haze) SyncHazeProfilePicker(profile);

        _loading = false;

        // Same gap closed in LoadUvProfile, for the identical reason: picking a different catalog
        // rung while lit must reach the room the same way dragging Pump/Fan already does
        // (OnHazeSliderChanged), and the loading guard above that stops this from double-firing as
        // a slider edit also means nothing push-es live on its own otherwise.
        if (IsHazeActive()) _showService?.PreviewAtmosphereProfile(BuildAtmosphereProfile());
    }

    /// <summary>
    /// DisplayName/Description carry over from the last-loaded catalog entry, not exposed as their
    /// own controls here — dragging Pump/Fan while "Medium" is loaded is meant to read as tuning
    /// Medium, the same way UV's BuildUvProfile carries DarkenSpotAndSpiders through. Id does not:
    /// see below.
    /// </summary>
    /// <remarks>
    /// Id must track the drafted values, not just echo _hazeSelection.Id, or dragging Pump up while
    /// "Off" is still loaded would push a profile that still literally reads Id == OffId —
    /// IsHazeActive()'s Status.AtmosphereProfileId != OffId check (the same test Live's card uses)
    /// would then report inactive forever, no matter what the sliders say, because nothing ever
    /// picked a different catalog entry to change _hazeSelection. Off is defined by its values
    /// (Pump 0, Fan at the floor — Specs.Reference/05-Rig.md), so the id here is derived from the same test
    /// rather than carried through, and a draft that starts from a real entry but is dragged away
    /// from it is tagged <see cref="AtmosphereDmxScale.CustomDraftId"/> — see that const for why it is
    /// a real word rather than <see cref="AtmosphereProfile.OffId"/>.
    /// </remarks>
    private AtmosphereProfile BuildAtmosphereProfile()
    {
        float pump = PumpByteToFraction((byte)Math.Round(HazePump.Value));
        float fan  = FanByteToFraction((byte)Math.Round(HazeFan.Value));
        bool  isOff = pump <= 0f && fan <= AtmosphereProfile.FanFloor;

        return new AtmosphereProfile
        {
            Id          = isOff                                        ? AtmosphereProfile.OffId
                        : _hazeSelection.Id == AtmosphereProfile.OffId ? AtmosphereDmxScale.CustomDraftId
                        : _hazeSelection.Id,
            DisplayName = _hazeSelection.DisplayName,
            Description = _hazeSelection.Description,
            Pump        = pump,
            Fan         = fan,
        };
    }

    // The Pump/Fan byte↔fraction conversions used above and below live in AtmosphereDmxScale
    // (`using static` at the top of this file), shared with the Rig page's own Pump/Fan pair. That
    // class carries the operator ruling behind byte-native haze sliders and the warning to keep them
    // in step with Aurora.Dmx's AtmosphereDmxMapper.

    /// <summary>
    /// Updates the label immediately; pushes live only while the preview is already on — mirroring
    /// LivePage's OnHazePresetChanged ("applies a new pick immediately when haze is already running,
    /// and does nothing when it is off"). Off stays off; a slider nudge takes effect once the
    /// preview toggle is switched on.
    /// </summary>
    /// <remarks>
    /// Both sliders share Minimum="0" now, so neither forces an eager clamp-driven ValueChanged
    /// during InitializeComponent the way HazeFan's old Minimum="20" once did. The null guards below
    /// stay anyway as defense in depth against that class of WinUI construction-order hazard — do
    /// not collapse this back into two unconditional lines.
    /// </remarks>
    private void OnHazeSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (HazePump is not null && HazePumpVal is not null)
            HazePumpVal.Text = $"DMX {(byte)Math.Round(HazePump.Value)}";
        if (HazeFan is not null && HazeFanVal is not null)
            HazeFanVal.Text = $"DMX {(byte)Math.Round(HazeFan.Value)}";
        if (_loading) return;

        ProfilePicker?.MarkProfileCustom();
        if (IsHazeActive()) _showService?.PreviewAtmosphereProfile(BuildAtmosphereProfile());
    }

    private bool IsHazeActive() =>
        _showService is not null && _showService.Status.AtmosphereProfileId != AtmosphereProfile.OffId;

    /// <remarks>
    /// Same shortcut-to-Off shape as Live's Fog/Haze pill (LivePage.OnHazeToggleClick): turning on
    /// pushes the current draft — which may not match any catalog entry — through
    /// <see cref="IShowService.PreviewAtmosphereProfile"/>; turning off goes through the catalog-only
    /// <see cref="IShowService.SetAtmosphereProfile"/> with <see cref="AtmosphereProfile.OffId"/>,
    /// since Off is always a real entry and there is nothing uncatalogued to preview there.
    /// </remarks>
    private void OnHazePreviewClick(object sender, RoutedEventArgs e)
    {
        if (IsHazeActive())
            _showService?.SetAtmosphereProfile(AtmosphereProfile.OffId);
        else
            _showService?.PreviewAtmosphereProfile(BuildAtmosphereProfile());

        SyncHazePreviewState();
    }

    /// <summary>
    /// Called from StudioPage's Reset, mirroring <see cref="ResetUvPreview"/> — Haze is likewise
    /// never part of <c>ProfileOverrides</c>, so SessionControl's Reset had nothing here to clear.
    /// </summary>
    internal void ResetHazePreview()
    {
        if (_showService is null) return;

        if (IsHazeActive())
            _showService.SetAtmosphereProfile(AtmosphereProfile.OffId);

        LoadHazeProfile(OffProfile);
    }

    /// <summary>
    /// Paints Preview from the engine's actual reported state, mirroring <see cref="SyncUvPreviewState"/>.
    /// Unlike UV's, this never locks the picker or sliders — Haze accepts a live update while
    /// running (LivePage's picker does too), which is the entire point of a tuning surface: watch
    /// the room while dragging, no toggle-off-and-on required to see an edit.
    /// </summary>
    internal void SyncHazePreviewState()
    {
        bool active = IsHazeActive();
        var accent  = AuroraTheme.GetColor("AuroraBrush.Warning");

        HazePreviewTrack.Background  = new SolidColorBrush(AccentPill.Background(accent, active, _hazePreviewHovering));
        HazePreviewTrack.BorderBrush = new SolidColorBrush(AccentPill.Border(accent, active, _hazePreviewHovering));
        AnimateThumb(HazePreviewThumb, active);
    }

    // ── Strobe ───────────────────────────────────────────────────────────────

    private void LoadStrobeProfile(StrobeProfile profile)
    {
        _loading = true;

        _strobeSelection = profile;

        StrobeSpeed.Value    = FractionToStrobeByte(profile.Speed);
        StrobeSpeedVal.Text  = $"DMX {FractionToStrobeByte(profile.Speed)}";
        StrobeDuration.Value = profile.Duration;
        StrobeDurationVal.Text = profile.Duration.ToString("0.0") + " s";
        StrobeColorPicker.SelectedIndex = profile.Color == StrobeColorTreatment.White ? 1 : 0;

        if (_activeChip == EffectChip.Strobe) SyncStrobeProfilePicker(profile);

        _loading = false;
    }

    /// <summary>
    /// Name/DisplayName/Description carry over from the last-loaded catalog entry, the same
    /// convention <see cref="BuildUvProfile"/> and <see cref="BuildAtmosphereProfile"/> use.
    /// </summary>
    private StrobeProfile BuildStrobeProfile() => new()
    {
        Name        = _strobeSelection.Name,
        DisplayName = _strobeSelection.DisplayName,
        Description = _strobeSelection.Description,
        Speed       = StrobeByteToFraction((byte)Math.Round(StrobeSpeed.Value)),
        Duration    = (float)StrobeDuration.Value,
        Color       = StrobeColorPicker.SelectedIndex == 1 ? StrobeColorTreatment.White : StrobeColorTreatment.CurrentColor,
    };

    // The Wash LPC1218's CH8 is a single continuous "stroboscopic, slow to fast" range with no
    // deadband (Specs.Reference/Fixtures/Betopper-LPC1218-Extraction.md §4) — unlike Haze's channels, this is
    // the same plain linear formula every other channel on that fixture already uses
    // (DmxMapperLibrary.FloatToByte), so no mapper-specific rescale needs duplicating here.
    private static byte FractionToStrobeByte(float speedFraction) =>
        (byte)Math.Round(Math.Clamp(speedFraction, 0f, 1f) * 255f);

    private static float StrobeByteToFraction(byte b) => b / 255f;

    private void OnStrobeSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (StrobeSpeed is not null && StrobeSpeedVal is not null)
            StrobeSpeedVal.Text = $"DMX {(byte)Math.Round(StrobeSpeed.Value)}";
        if (StrobeDuration is not null && StrobeDurationVal is not null)
            StrobeDurationVal.Text = StrobeDuration.Value.ToString("0.0") + " s";
        if (_loading) return;

        ProfilePicker?.MarkProfileCustom();
    }

    private void OnStrobeColorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        ProfilePicker?.MarkProfileCustom();
    }

    /// <remarks>
    /// Strobe fires once per click, unlike UV/Haze's on-off toggle — there is no "turn it off"
    /// branch, because there is no persistent state to turn off. A click while the previous burst is
    /// still running is honoured rather than swallowed: EffectsEngine restarts the burst from the
    /// newly built profile, so dragging a slider and clicking again shows the new value immediately.
    /// </remarks>
    private void OnStrobePreviewClick(object sender, RoutedEventArgs e)
        => _showService?.TriggerEffect(new LiveEffectRequest { Effect = LiveEffectType.Strobe, StrobeProfile = BuildStrobeProfile() });

    /// <summary>
    /// Called from StudioPage's Reset, mirroring <see cref="ResetUvPreview"/>. There is nothing to
    /// turn off — Strobe self-expires — so this only reloads the draft back to a starting profile.
    /// </summary>
    internal void ResetStrobePreview()
    {
        if (_strobeProfiles.Count > 0) LoadStrobeProfile(_strobeProfiles[0]);
    }

    /// <summary>
    /// Paints Preview from the engine's actual reported state, mirroring <see cref="SyncUvPreviewState"/>.
    /// Locks the picker and sliders while a burst is running, the same reason UV's does: the engine
    /// samples StrobeProfile once per trigger (EffectsEngine.ProcessRequests), so an edit made
    /// mid-burst would not retroactively change what is currently flashing.
    /// </summary>
    internal void SyncStrobePreviewState()
    {
        bool active = _showService?.Status.ActiveEffects.Contains(LiveEffectType.Strobe) ?? false;
        var accent  = AuroraTheme.GetColor("AuroraBrush.Warning");

        StrobePreviewTrack.Background  = new SolidColorBrush(AccentPill.Background(accent, active, _strobePreviewHovering));
        StrobePreviewTrack.BorderBrush = new SolidColorBrush(AccentPill.Border(accent, active, _strobePreviewHovering));
        AnimateThumb(StrobePreviewThumb, active);

        StrobeSpeed.IsEnabled       = !active;
        StrobeDuration.IsEnabled    = !active;
        StrobeColorPicker.IsEnabled = !active;
        if (_activeChip == EffectChip.Strobe) ProfilePicker.IsEnabled = !active;
    }

    // Track width 44 minus thumb 16 minus the 3px inset margin on each side — same geometry as
    // Live's UV/Strobe/Laser toggles (LivePage.xaml.cs), which this is a deliberate exact match to.
    private const double ThumbTravel = 22;

    // HorizontalAlignment is a layout property — WinUI cannot animate a layout pass, only a render
    // transform or a composition property. The thumb sits at its Left-aligned resting spot always;
    // a TranslateTransform.X slides it the rest of the way for "on" instead.
    private static void AnimateThumb(Ellipse thumb, bool active)
    {
        if (thumb.RenderTransform is not TranslateTransform transform) return;

        double to = active ? ThumbTravel : 0;
        if (transform.X == to) return;

        var animation = new DoubleAnimation
        {
            To             = to,
            Duration       = new Duration(TimeSpan.FromMilliseconds(180)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(animation, transform);
        Storyboard.SetTargetProperty(animation, "X");

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Begin();
    }

    // ── Shared profile picker ────────────────────────────────────────────────

    /// <summary>
    /// Reloads the shared dropdown's contents for whichever family is now on screen, and restores
    /// its selection to that family's last-loaded catalog profile. Only called on a cross-family
    /// switch (see <see cref="OnSectionChipClick"/>) — Laser is the only chip left sharing
    /// EffectsProfile with another, and there is no other chip in that family to switch from.
    /// </summary>
    private void RepopulateProfilePicker()
    {
        _loading = true;

        switch (FamilyOf(_activeChip))
        {
            case PickerFamily.Uv:
                FillUvProfilePicker();
                SyncUvProfilePicker(_uvSelection);
                break;
            case PickerFamily.Strobe:
                FillStrobeProfilePicker();
                SyncStrobeProfilePicker(_strobeSelection);
                break;
            case PickerFamily.Atmosphere:
                FillHazeProfilePicker();
                SyncHazeProfilePicker(_hazeSelection);
                break;
            default:
                FillEffectsProfilePicker();
                if (_effectsSelection is not null) SyncProfilePicker(_effectsSelection);
                break;
        }

        _loading = false;
    }

    private void FillUvProfilePicker()
    {
        var items = new List<UvProfile> { NoEffectsUv };
        items.AddRange(_uvProfiles);
        ProfilePicker.FillProfiles(items, p => (p.DisplayName, p.Description), maxDescriptionLines: 2);
    }

    private void FillEffectsProfilePicker()
        => ProfilePicker.FillProfiles(_effectsProfiles, p => (p.DisplayName, p.Description), maxDescriptionLines: 2);

    // Unlike FillUvProfilePicker, nothing is prepended: AtmosphereProfiles.Off is already a real,
    // named catalog entry, so the ladder lists directly.
    private void FillHazeProfilePicker()
        => ProfilePicker.FillProfiles(_atmosphereProfiles, p => (p.DisplayName, p.Description), maxDescriptionLines: 2);

    // Strobe has no "off" entry to prepend either — a burst either fires or it does not, so there
    // is nothing to represent as a resting selection beyond the catalog's own entries.
    private void FillStrobeProfilePicker()
        => ProfilePicker.FillProfiles(_strobeProfiles, p => (p.DisplayName, p.Description), maxDescriptionLines: 2);

    private void SyncUvProfilePicker(UvProfile profile)
        => ProfilePicker.SelectProfile<UvProfile>(p => p.Name == profile.Name);

    private void SyncProfilePicker(EffectsProfile profile)
        => ProfilePicker.SelectProfile(profile, p => p.Name);

    private void SyncHazeProfilePicker(AtmosphereProfile profile)
        => ProfilePicker.SelectProfile<AtmosphereProfile>(p => p.Id == profile.Id);

    private void SyncStrobeProfilePicker(StrobeProfile profile)
        => ProfilePicker.SelectProfile<StrobeProfile>(p => p.Name == profile.Name);

    /// <summary>
    /// One handler for the one dropdown: which family's loader runs is decided by the selected
    /// item's own tag type, not by which chip is active — the picker only ever lists one family's
    /// items at a time, so the tag type is unambiguous.
    /// </summary>
    private void OnProfilePickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ProfilePicker.SelectedItem is not ComboBoxItem { Tag: { } tag }) return;

        switch (tag)
        {
            case UvProfile uv:
                LoadUvProfile(uv);
                break;
            case AtmosphereProfile haze:
                LoadHazeProfile(haze);
                break;
            case StrobeProfile strobe:
                LoadStrobeProfile(strobe);
                break;
            case EffectsProfile effects:
                LoadProfile(effects);
                ProfileChanged?.Invoke(effects);
                break;
        }
    }

    /// <summary>
    /// The record actually being authored right now, for the TUNED export — UvProfile when the UV
    /// chip is active, the drafted AtmosphereProfile when Haze is, the drafted StrobeProfile when
    /// Strobe is, and this control's drafted EffectsProfile when Laser is.
    /// </summary>
    internal string EmitTunedSource() => _activeChip switch
    {
        EffectChip.Uv     => ProfileSource.Emit(CurrentUvProfile),
        EffectChip.Haze   => ProfileSource.Emit(BuildAtmosphereProfile()),
        EffectChip.Strobe => ProfileSource.Emit(BuildStrobeProfile()),
        _                 => ProfileSource.Emit(BuildProfile()),
    };

    // ── Change handlers ──────────────────────────────────────────────────────

    private void OnLaserModeChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateLaserModeVisibility();
        NotifyChanged();
    }

    private void OnLaserClipChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateCompanionNote();
        NotifyChanged();
    }

    private void OnLaserBehaviorChanged(object sender, RoutedEventArgs e)
        => NotifyChanged();

    private void OnLaserBehaviorChanged(object sender, SelectionChangedEventArgs e)
        => NotifyChanged();

    /// <summary>
    /// Zoom's own picker gets a dedicated handler, unlike Rotation/Drift, because it also decides
    /// whether <c>LaserStaticZoom</c> is live — CH5 cannot be an autonomous speed and a pinned size at
    /// the same time.
    /// </summary>
    private void OnLaserZoomChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateStaticZoomEnabled();
        NotifyChanged();
    }

    /// <summary>
    /// Geometry's autonomous zoom *speed* (the Zoom picker in the Motion row) competes with static size
    /// for CH5's one byte, so static size is gated to Zoom-is-Off there. A clip has no such picker — see
    /// <see cref="LaserStaticSizePanel"/>'s remark in the XAML — so it stays enabled unconditionally for
    /// the two clip modes.
    /// </summary>
    private void UpdateStaticZoomEnabled()
    {
        bool geometryMode = LaserMode.SelectedIndex is 2 or 4;
        LaserStaticZoom.IsEnabled = !geometryMode || LaserZoom.SelectedIndex <= 0;
    }

    private void OnLaserSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        LaserFpsVal.Text        = ((int)LaserFps.Value).ToString();
        LaserHoldVal.Text       = LaserHold.Value.ToString("0.0") + " s";
        LaserStaticZoomVal.Text = "DMX " + (int)LaserStaticZoom.Value;
        NotifyChanged();
    }

    // The three min/max pairs all push the other slider rather than letting the range invert, matching
    // TransitionEngineControl's timer pair. An inverted range is not a state the engine can honour, so
    // it is better not to be able to author one than to have it quietly clamped later.
    private void OnLaserLoopsChanged(object sender, RangeBaseValueChangedEventArgs e)
        => PairChanged(sender, LaserMinLoops, LaserMaxLoops);

    private void OnLaserFpsRangeChanged(object sender, RangeBaseValueChangedEventArgs e)
        => PairChanged(sender, LaserMinFps, LaserMaxFps);

    private void OnLaserHoldRangeChanged(object sender, RangeBaseValueChangedEventArgs e)
        => PairChanged(sender, LaserMinHold, LaserMaxHold);

    private void PairChanged(object sender, Slider min, Slider max)
    {
        if (_loading) return;

        if (min.Value > max.Value)
        {
            if (ReferenceEquals(sender, min)) max.Value = min.Value;
            else                              min.Value = max.Value;
        }

        UpdateShuffleReadouts();
        NotifyChanged();
    }

    private void OnLaserPoolChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        UpdateShuffleReadouts();
        NotifyChanged();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private void NotifyChanged()
    {
        if (_loading) return;
        ClearProfilePickerIfCustom();
        var profile = BuildProfile();
        // Only the Laser chip shares the picker with EffectsProfiles; name the catalog profile the controls now equal.
        if (FamilyOf(_activeChip) == PickerFamily.Effects)
        {
            _loading = true;
            SyncProfilePicker(profile);
            _loading = false;
        }
        ProfileChanged?.Invoke(profile);
    }

    private EffectsProfile BuildProfile()
    {
        // The visible controls only describe one of the two lasers, so they are folded into their own
        // slot first and the other slot is carried through from whatever was last authored for it.
        CaptureLaserSlot();

        return new EffectsProfile
        {
            Name           = "",
            FrontLaser     = _frontLaser,
            BackLaser      = _backLaser,
        };
    }

    private LaserBehavior? BuildLaserBehavior()
    {
        if (LaserMode.SelectedIndex <= 0) return null;

        var mode = ModeAt(LaserMode.SelectedIndex);

        var bankA = new LaserBankBehavior
        {
            Mode             = mode,
            ClipName         = (LaserClipPicker.SelectedItem as ComboBoxItem)?.Tag as string ?? "",
            Playback         = (LaserClipPlayback)Math.Max(0, LaserPlayback.SelectedIndex),
            FramesPerSecond  = (float)LaserFps.Value,
            ShapeHoldSeconds = (float)LaserHold.Value,
            Rotation         = (LaserMotion)Math.Max(0, LaserRotation.SelectedIndex),
            Zoom             = (LaserMotion)Math.Max(0, LaserZoom.SelectedIndex),
            Drift            = (LaserMotion)Math.Max(0, LaserDrift.SelectedIndex),
            StaticZoom       = (byte)LaserStaticZoom.Value,
            Color            = (LaserColorTreatment?)(LaserColor.SelectedItem as ComboBoxItem)?.Tag
                               ?? LaserColorTreatment.Native,

            // Only the authored mode's settings record is attached. Emitting both would put a shuffle
            // the operator never chose into the catalog source, where the next reader cannot tell it
            // from one that was tuned on purpose.
            ClipShuffle     = mode == LaserContentMode.ClipShuffle     ? BuildClipShuffle()     : null,
            GeometryShuffle = mode == LaserContentMode.GeometryShuffle ? BuildGeometryShuffle() : null,
        };

        return new LaserBehavior { BankA = bankA, BankB = BuildSupportBank(bankA) };
    }

    private LaserClipShuffle BuildClipShuffle() => new()
    {
        Pool     = (LaserClipPool)Math.Max(0, LaserPoolPicker.SelectedIndex),
        MinLoops = (int)LaserMinLoops.Value,
        MaxLoops = (int)LaserMaxLoops.Value,
        MinFps   = (float)LaserMinFps.Value,
        MaxFps   = (float)LaserMaxFps.Value,
        Colors   = CheckedTags<LaserColorTreatment>(LaserColorPool),
    };

    private LaserGeometryShuffle BuildGeometryShuffle() => new()
    {
        Shapes         = CheckedTags<string>(LaserShapePool),
        MinHoldSeconds = (float)LaserMinHold.Value,
        MaxHoldSeconds = (float)LaserMaxHold.Value,
        Colors         = CheckedTags<LaserColorTreatment>(LaserColorPool),
    };

    /// <summary>
    /// The second bank, or null for a dark one. The only one this surface authors is the support clip
    /// a clip names in <see cref="LaserClip.ComposesWith"/> — the running ostrich's ground lines.
    /// </summary>
    /// <remarks>
    /// No longer gated on a checkbox. The pairing is a property of how the content was drawn, which this
    /// file's own comment already said of the old checkbox — so the only thing it could author was the
    /// ostrich running over nothing. A clip that names no companion still leaves the bank dark.
    /// </remarks>
    private LaserBankBehavior? BuildSupportBank(LaserBankBehavior bankA)
    {
        if (bankA.Mode != LaserContentMode.Clip)                 return null;
        if (SelectedClip()?.ComposesWith is not { } support)      return null;

        // A static single-frame layer: the same colour treatment and static size as bank A, and no
        // motion of its own — ground lines that rotate stop being ground, and ground lines at native
        // size under a subject bank A scaled down to fit a curtain would pull the composition apart.
        return new LaserBankBehavior
        {
            Mode       = LaserContentMode.Clip,
            ClipName   = support,
            Playback   = LaserClipPlayback.OnceAndHold,
            Color      = bankA.Color,
            StaticZoom = bankA.StaticZoom,
        };
    }

    private void UpdateLaserModeVisibility()
    {
        int mode = LaserMode.SelectedIndex;

        LaserClipPanel.Visibility             = Shown(mode is 1);
        LaserGeometryPanel.Visibility         = Shown(mode is 2);
        LaserClipShufflePanel.Visibility      = Shown(mode is 3);
        LaserGeometryShufflePanel.Visibility  = Shown(mode is 4);

        // Motion belongs to both geometry modes; a single colour to the two fixed modes and a pool to
        // the two shuffles. None of them to "None".
        LaserMotionPanel.Visibility    = Shown(mode is 2 or 4);
        LaserColorPanel.Visibility     = Shown(mode is 1 or 2);
        LaserColorPoolPanel.Visibility = Shown(mode is 3 or 4);

        // Static size belongs to all four — a clip wants its fixed scale set once as much as a shape
        // does — but only geometry's autonomous zoom speed competes with it for the byte.
        LaserStaticSizePanel.Visibility = Shown(mode is 1 or 2 or 3 or 4);
        LaserStaticZoomLabel.Text = mode is 2 or 4 ? "Static Size (while Zoom is Off)" : "Static Size";
        UpdateStaticZoomEnabled();

        UpdateCompanionNote();
        UpdateShuffleReadouts();
    }

    private static Visibility Shown(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    // Which clip a clip composes with is a property of how it was drawn, not an authoring choice, so this
    // reports what the second bank is doing rather than describing a control.
    private void UpdateCompanionNote()
    {
        var clip = SelectedClip();
        LaserCompanionNote.Text = clip?.ComposesWith is not { } support
            ? "this clip composes with nothing — the second bank stays dark"
            : $"{support} goes on the second bank — {clip.Name} was drawn to run on them";
    }

    /// <summary>
    /// The six shuffle value labels, and the three notes under the pools.
    /// </summary>
    /// <remarks>
    /// The notes report consequences rather than restate controls, because the two that matter are both
    /// invisible otherwise: an empty shape pool is a dark bank, and a pool of one is a held shape rather
    /// than a shuffle. Both are reachable in two clicks and neither looks like an error on screen.
    /// </remarks>
    private void UpdateShuffleReadouts()
    {
        LaserMinLoopsVal.Text = ((int)LaserMinLoops.Value).ToString();
        LaserMaxLoopsVal.Text = ((int)LaserMaxLoops.Value).ToString();
        LaserMinFpsVal.Text   = ((int)LaserMinFps.Value).ToString();
        LaserMaxFpsVal.Text   = ((int)LaserMaxFps.Value).ToString();
        LaserMinHoldVal.Text  = LaserMinHold.Value.ToString("0.0") + " s";
        LaserMaxHoldVal.Text  = LaserMaxHold.Value.ToString("0.0") + " s";

        int clips = LaserPoolPicker.SelectedIndex == (int)LaserClipPool.Everything
            ? LaserContentCatalog.SelectableClips.Count
            : LaserContentCatalog.AnimatedClips.Count;

        LaserClipPoolNote.Text =
            $"{clips} clips, each at its own authored playback style — the pool never overrides it";

        int shapes = CheckedTags<string>(LaserShapePool).Count;
        LaserShapePoolNote.Text = shapes switch
        {
            0 => "nothing ticked — the bank stays dark",
            1 => "one shape ticked, so it holds rather than shuffles",
            _ => $"{shapes} shapes, one at a time",
        };

        int colors = CheckedTags<LaserColorTreatment>(LaserColorPool).Count;
        LaserColorPoolNote.Text = colors switch
        {
            0 => "nothing ticked — each clip plays in its own native palette",
            1 => "one colour ticked, so every selection arrives in it",
            _ => $"{colors} colours, re-rolled with the content",
        };
    }

    private LaserClip? SelectedClip()
        => (LaserClipPicker.SelectedItem as ComboBoxItem)?.Tag is string name
            ? LaserContentCatalog.FindClip(name)
            : null;

    private void PopulateClipPicker()
    {
        _loading = true;
        LaserClipPicker.Items.Clear();
        // SelectableClips, not Clips: a support layer is not a look on its own, so Ground Lines is not
        // offered here either. It stays resolvable by name for the composition that asks for it.
        foreach (var clip in LaserContentCatalog.SelectableClips)
        {
            LaserClipPicker.Items.Add(new ComboBoxItem
            {
                Content = clip.FrameCount > 1 ? $"{clip.Name}  ({clip.FrameCount} frames)" : clip.Name,
                Tag     = clip.Name,
            });
        }
        LaserClipPicker.SelectedIndex = 0;
        _loading = false;
    }

    // Driven off the enum rather than authored in XAML: the fixture's colour vocabulary is fixed by
    // its diodes, and this list must never offer a colour the catalog cannot resolve.
    private void PopulateColorPicker()
    {
        _loading = true;
        LaserColor.Items.Clear();
        foreach (var treatment in Enum.GetValues<LaserColorTreatment>())
            LaserColor.Items.Add(new ComboBoxItem { Content = ColorLabel(treatment), Tag = treatment });
        LaserColor.SelectedIndex = 0;
        _loading = false;
    }

    /// <summary>
    /// One checkbox per curated geometry pattern, in the catalog's own selector order.
    /// </summary>
    /// <remarks>
    /// Built here rather than written into XAML because the catalog is the authority on what shapes
    /// exist: 25 hand-typed checkboxes would drift from it the first time a pattern is renamed, and a
    /// box whose name no longer resolves would silently contribute nothing to the pool.
    /// </remarks>
    private void PopulateShapePool()
    {
        LaserShapePool.Children.Clear();
        foreach (var pattern in LaserContentCatalog.GeometryPatterns)
        {
            var box = new CheckBox
            {
                Content  = pattern.Name,
                Tag      = pattern.Name,
                MinWidth = 0,
                FontSize = 12,
            };
            box.Checked   += OnLaserPoolChanged;
            box.Unchecked += OnLaserPoolChanged;
            LaserShapePool.Children.Add(box);
        }
    }

    /// <summary>
    /// One checkbox per colour treatment, same source and same reason as <see cref="PopulateColorPicker"/>.
    /// </summary>
    private void PopulateColorPool()
    {
        LaserColorPool.Children.Clear();
        foreach (var treatment in Enum.GetValues<LaserColorTreatment>())
        {
            var box = new CheckBox
            {
                Content  = ColorLabel(treatment),
                Tag      = treatment,
                MinWidth = 0,
                FontSize = 12,
            };
            box.Checked   += OnLaserPoolChanged;
            box.Unchecked += OnLaserPoolChanged;
            LaserColorPool.Children.Add(box);
        }
    }

    private static IEnumerable<CheckBox> Boxes(Panel panel) => panel.Children.OfType<CheckBox>();

    /// <summary>The checked boxes' tags, in the order the panel lists them — the catalog's order.</summary>
    private static IReadOnlyList<T> CheckedTags<T>(Panel panel)
        => [.. Boxes(panel).Where(b => b.IsChecked == true).Select(b => b.Tag).OfType<T>()];

    private static void CheckColors(Panel panel, IReadOnlyList<LaserColorTreatment> selected)
    {
        foreach (var box in Boxes(panel))
            box.IsChecked = box.Tag is LaserColorTreatment tag && selected.Contains(tag);
    }

    // Case-insensitively, matching how the engine resolves an authored shape name against the catalog —
    // otherwise a profile whose source says "spiral" would show an unticked Spiral and then lose it on
    // the next edit.
    private static void CheckShapes(Panel panel, IReadOnlyList<string> selected)
    {
        foreach (var box in Boxes(panel))
        {
            box.IsChecked = box.Tag is string name
                         && selected.Any(s => string.Equals(s, name, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static string ColorLabel(LaserColorTreatment treatment) => treatment switch
    {
        LaserColorTreatment.Native      => "Native palette",
        LaserColorTreatment.Cycle       => "RGB cycle",
        LaserColorTreatment.PastelCycle => "Pastel cycle",
        _                               => treatment.ToString(),
    };

    private void SelectColor(LaserColorTreatment treatment)
    {
        foreach (var item in LaserColor.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is LaserColorTreatment t && t == treatment)
            {
                LaserColor.SelectedItem = item;
                return;
            }
        }
        if (LaserColor.Items.Count > 0) LaserColor.SelectedIndex = 0;
    }

    private void SelectClip(string name)
    {
        foreach (var item in LaserClipPicker.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is string clipName &&
                string.Equals(clipName, name, StringComparison.OrdinalIgnoreCase))
            {
                LaserClipPicker.SelectedItem = item;
                return;
            }
        }
        if (LaserClipPicker.Items.Count > 0) LaserClipPicker.SelectedIndex = 0;
    }

    private void ClearProfilePickerIfCustom()
    {
        if (_loading) return;
        if (_activeChip == EffectChip.Uv) return;
        ProfilePicker.MarkProfileCustom();
    }
}
