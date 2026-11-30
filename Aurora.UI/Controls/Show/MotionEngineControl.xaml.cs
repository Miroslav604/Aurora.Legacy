using Aurora.Rig;
using Aurora.Show;
using Aurora.UI.Controls.Common;
using Aurora.UI.Controls.Rig;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Aurora.UI.Controls.Show;

internal sealed partial class MotionEngineControl : UserControl
{
    private bool _loading;

    // Sweep state
    private bool       _sweepEnabled;
    private MotionSpeed _sweepSpeed = MotionSpeed.Medium;

    // Lens animation state
    private bool                      _lensAnimEnabled;
    private string                    _lensAnimScope  = FixtureGroup.Curtain; // Spider C's scope; Initialize falls back to Spiders when the rig has none
    private MotionPatternKind         _lensPattern    = MotionPatternKind.Chase;
    private ProgressionMode           _lensProgression = ProgressionMode.Forward;
    private int                       _lensRunnerSize = 1;
    private SpiderLensColorSource     _lensForeground = SpiderLensColorSource.FromRole(PaletteRole.Primary);
    private SpiderLensColorSource     _lensBackground = SpiderLensColorSource.Off;
    private SpiderLensIntensityMode   _lensIntensity  = SpiderLensIntensityMode.OnOff;
    private int                       _lensTrailLength = 3;
    private MotionTimingMode          _lensTiming     = MotionTimingMode.Beat;
    private float                     _lensStepSeconds = 4f;
    private ChaseStepBeats            _lensStepBeats  = ChaseStepBeats.One;
    private int                       _lensStepBars   = 1;

    // Spider movement mode + beat-stepped state (Spiders scope)
    private SpiderMovementMode _moveMode         = SpiderMovementMode.Sweep;
    private ChaseStepBeats     _stepBeats        = ChaseStepBeats.One;
    private ArmGrouping        _stepGrouping     = ArmGrouping.AllFour;
    private ArmRelationship    _stepRelationship = ArmRelationship.Identical;
    private List<Button> _moveModeButtons = [], _stepBeatsButtons = [], _stepGroupingButtons = [], _stepRelationshipButtons = [];

    // Spider L/R lens topology (Spiders scope): relationship-based or global
    private bool             _pairGlobal;
    private LensRelationship _activationRel = LensRelationship.Identical;
    private LensRelationship _colorRel      = LensRelationship.Identical;
    private float            _relationshipOffset = 0.5f;
    private int              _colorOffsetSteps = 1;
    private MotionPatternKind _independentPattern = MotionPatternKind.Chase;
    private SpiderLensColorSource? _armBForeground, _independentForeground;
    private List<int>      _globalOrder = [];
    private List<LensRole> _globalRoles = [];
    private List<Button> _pairModeButtons = [], _activationRelButtons = [], _colorRelButtons = [], _colorOffsetButtons = [];

    // Intensity-modulation state — the rules list is the profile's, edited one rule at a time.
    private List<IntensityModulation> _modRules = [];
    private int                       _modIndex = -1;
    private List<FixtureInstance>     _allFixtures = [];
    private List<Button> _modKindButtons = [], _modSourceButtons = [], _modTimingButtons = [], _modBeatsButtons = [];

    // The profile last loaded or built. The controls show one scope of Spider movement and one of lens
    // animation; every setting they do not show (the other scope's) is carried from here, so an edit
    // changes only what it edits.
    private MotionProfile _profile = new();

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

    // Level 3 navigation: one capability editor on screen at a time. Studio hosts the strip in its persistent
    // header region. Selecting a capability only changes which card is visible — it builds no profile, raises
    // no ProfileChanged and touches no override, so it cannot change what the rig is doing. The control (and
    // so the selection) lives as long as the Studio page does.
    internal NavStrip CapabilityStrip { get; } = NavStrip.Capabilities("Intensity", "Washes", "Movement", "Lenses", "Choreography");

    internal event Action<MotionProfile>? ProfileChanged;

    internal MotionEngineControl()
    {
        _loading = true;
        InitializeComponent();
        ProfilePicker.SelectionChanged += OnProfilePickerChanged;
        ProfileHeaderControl.Flat = true;   // visual prototype: no card; the capability strip below supplies the boundary
        BuildCapabilityStrip();
        _loading = false;
    }

    private void BuildCapabilityStrip()
    {
        // Order: what shapes every fixture's level first, then the wash and Spider families.
        CapabilityStrip.SelectionChanged += (_, index) => ShowCapability(index);
        ShowCapability(CapabilityStrip.SelectedIndex);
    }

    private void ShowCapability(int index)
    {
        static Visibility V(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

        CardIntensity.Visibility    = V(index == 0);
        CardWashes.Visibility       = V(index == 1);
        CardMovement.Visibility     = V(index == 2);
        CardLenses.Visibility       = V(index == 3);
        CardChoreography.Visibility = V(index == 4);
    }

    internal void Initialize(RigDefinition rig, IShowService showService)
    {
        _allFixtures = rig.Fixtures
            .Where(f => f.ProfileId is FixtureProfileStore.WashProfileId
                                     or FixtureProfileStore.SpotProfileId
                                     or FixtureProfileStore.SpiderProfileId
                                     or FixtureProfileStore.PixelBarProfileId)
            .ToList();

        // Spider C is retired from the active rig: with no fixture in the Curtain group there is nothing for the
        // Curtain scope to drive, so the editor offers Spiders only. Profiles keep any Curtain-scope settings they
        // already carry (ProfileValues.WithEntry leaves a scope the editor does not show untouched), and the
        // scope returns here the moment the rig has a Curtain fixture again.
        bool hasCurtain = rig.Fixtures.Any(f => f.GroupIds.Contains(FixtureGroup.Curtain));
        BtnLensCurtain.Visibility = hasCurtain ? Visibility.Visible : Visibility.Collapsed;
        if (!hasCurtain) _lensAnimScope = FixtureGroup.Spiders;

        ModRoster.Initialize(rig);
        ModRoster.SetMode(RosterMode.Stage);
        ModRoster.SelectionChanged += OnModRosterChanged;

        BuildModulationSegments();
        BuildSpiderSegments();
        BuildChoreographyUi();
        BuildWashUi(rig);
        BuildPixelBarUi(rig.Fixtures.Any(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId));
        BuildPathUi();
        PopulateProfilePicker(showService.GetMotionProfiles());
        PopulateColorPickers();
        PopulatePairPickers();
        RefreshModulationUi();
    }

    internal void LoadProfile(MotionProfile profile)
    {
        _loading = true;

        _profile = profile;
        SyncProfilePicker(profile);
        LoadWashes(profile.WashChoreography);
        LoadSweep(profile.SpiderMovement != null &&
                  profile.SpiderMovement.TryGetValue(FixtureGroup.Spiders, out var sweep) ? sweep : null);
        LoadLensAnim(profile.SpiderLensAnimation != null &&
                     profile.SpiderLensAnimation.TryGetValue(_lensAnimScope, out var anim) ? anim : null);
        LoadChoreography(profile.SpiderChoreography);
        LoadPixelBar(profile.PixelBar);
        LoadPath(profile.PathChoreography);
        LoadModulation(profile.Modulation);

        _loading = false;
    }

    // Edits the "Spiders" scope (SL/SR) only — Spider C's own movement, if ever authored, is a
    // separate scope entry this panel does not expose yet (Specs.Reference/Show/03-Engines.md, "MotionEngine").
    private void LoadSweep(SpiderMovementSettings? sweep)
    {
        _sweepEnabled = sweep is not null;
        SweepEnabled.IsChecked = _sweepEnabled;
        SweepSection.Visibility = _sweepEnabled ? Visibility.Visible : Visibility.Collapsed;

        var s = sweep ?? new SpiderMovementSettings { Mode = SpiderMovementMode.Sweep };
        _sweepSpeed = s.Speed;

        SetSweepSpeed(s.Speed);
        SweepBaseAngle.Value    = s.BaseAngle;
        SweepBaseAngleVal.Text  = s.BaseAngle.ToString("0.00");
        SweepRange.Value        = s.SweepRange;
        SweepRangeVal.Text      = s.SweepRange.ToString("0.00");
        SweepMirror.IsChecked   = s.Mirror;

        // All three modes load as themselves: a Fixed profile shows (and is saved back) as Fixed.
        _moveMode         = s.Mode;
        _stepBeats        = s.StepBeats;
        _stepGrouping     = s.Grouping;
        _stepRelationship = s.Relationship;

        // Tilt is stored in [-1..1] where 1 is 45°; the controls speak degrees.
        FixedTiltA.Value   = s.FixedTiltA * 45f;
        FixedTiltB.Value   = s.FixedTiltB * 45f;
        StepSize.Value     = s.StepSize * 45f;
        StepBandLow.Value  = s.StepMin * 45f;
        StepBandHigh.Value = s.StepMax * 45f;

        SetActive(_moveModeButtons,         _moveMode.ToString());
        SetActive(_stepBeatsButtons,        _stepBeats.ToString());
        SetActive(_stepGroupingButtons,     _stepGrouping.ToString());
        SetActive(_stepRelationshipButtons, _stepRelationship.ToString());
        UpdateSteppedLabels();
        UpdateMovementVisibility();
    }

    private void LoadLensAnim(SpiderLensAnimationSettings? anim)
    {
        _lensAnimEnabled = anim is not null;
        LensAnimEnabled.IsChecked = _lensAnimEnabled;
        LensAnimSection.Visibility = _lensAnimEnabled ? Visibility.Visible : Visibility.Collapsed;

        var a = anim ?? new SpiderLensAnimationSettings();
        _lensPattern       = a.Pattern;
        _lensProgression   = a.Progression;
        _lensRunnerSize    = Math.Clamp(a.RunnerSize, 1, 16);
        _lensForeground    = a.Foreground;
        _lensBackground    = a.Background;
        _lensIntensity     = a.Intensity;
        _lensTrailLength   = Math.Clamp(a.TrailLength, 1, 8);
        _lensTiming        = a.Timing;
        _lensStepSeconds   = a.StepSeconds;
        _lensStepBeats     = a.StepBeats;
        _lensStepBars      = a.StepBars;

        SetLensAnimScope(_lensAnimScope);
        SetLensAnimPattern(_lensPattern);
        SetLensAnimProgression(_lensProgression);
        LensRunnerSize.Value = _lensRunnerSize;
        SelectColorInPicker(ForegroundColor, _lensForeground);
        SelectColorInPicker(BackgroundColor, _lensBackground);
        SetLensAnimIntensity(_lensIntensity);
        LensTrailLength.Value = _lensTrailLength;
        SetLensAnimTiming(_lensTiming);
        LensStepSeconds.Value = _lensStepSeconds;
        LensStepSecondsVal.Text = _lensStepSeconds.ToString("0.0") + "s";
        SetLensAnimStepBeats(_lensStepBeats);
        LensStepBars.Value = _lensStepBars;
        LensStepBarsVal.Text = _lensStepBars.ToString();

        _pairGlobal           = a.Global is not null;
        _activationRel        = a.ActivationRelationship;
        _colorRel             = a.ColorRelationship;
        _relationshipOffset   = a.RelationshipOffset;
        _colorOffsetSteps     = a.ColorOffsetSteps;
        _independentPattern   = a.IndependentPattern;
        _armBForeground       = a.ArmBForeground;
        _independentForeground = a.IndependentForeground;
        _globalOrder          = a.Global?.Order.ToList() ?? [];
        _globalRoles          = a.Global?.Roles?.ToList() ?? [];
        LoadPairControls();
        UpdateLensAnimTimingSections();
        UpdateTrailLengthVisibility();
    }

    // ── Change handlers — Sweep ──────────────────────────────────────────────

    private void OnSweepEnabledChanged(object sender, RoutedEventArgs e)
    {
        _sweepEnabled = SweepEnabled.IsChecked == true;
        SweepSection.Visibility = _sweepEnabled ? Visibility.Visible : Visibility.Collapsed;
        NotifyChanged();
    }

    private void OnSweepSpeedClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<MotionSpeed>(btn.Tag as string, out var speed))
        {
            _sweepSpeed = speed;
            SetSweepSpeed(speed);
            NotifyChanged();
        }
    }

    private void OnSweepParamsChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        SweepBaseAngleVal.Text = SweepBaseAngle.Value.ToString("0.00");
        SweepRangeVal.Text     = SweepRange.Value.ToString("0.00");
        NotifyChanged();
    }

    private void OnSweepMirrorChanged(object sender, RoutedEventArgs e)
        => NotifyChanged();

    // ── Change handlers — Lens Animation ─────────────────────────────────────

    private void OnLensAnimEnabledChanged(object sender, RoutedEventArgs e)
    {
        _lensAnimEnabled = LensAnimEnabled.IsChecked == true;
        LensAnimSection.Visibility = _lensAnimEnabled ? Visibility.Visible : Visibility.Collapsed;
        NotifyChanged();
    }

    private void OnLensAnimScopeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string scope)
        {
            if (_loading || scope == _lensAnimScope) return;

            // Fold the scope being left into the profile first, so its settings are kept and the new
            // scope starts from its own — not from a copy of what was just on screen.
            _profile = BuildProfile();
            _lensAnimScope = scope;
            SetLensAnimScope(scope);

            _loading = true;
            LoadLensAnim(_profile.SpiderLensAnimation?.TryGetValue(scope, out var anim) == true ? anim : null);
            _loading = false;
            NotifyChanged();
        }
    }

    private void OnLensAnimPatternClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<MotionPatternKind>(btn.Tag as string, out var pattern))
        {
            _lensPattern = pattern;
            SetLensAnimPattern(pattern);
            NotifyChanged();
        }
    }

    private void OnLensAnimProgressionClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<ProgressionMode>(btn.Tag as string, out var mode))
        {
            _lensProgression = mode;
            SetLensAnimProgression(mode);
            NotifyChanged();
        }
    }

    private void OnLensAnimIntensityClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<SpiderLensIntensityMode>(btn.Tag as string, out var mode))
        {
            _lensIntensity = mode;
            SetLensAnimIntensity(mode);
            UpdateTrailLengthVisibility();
            NotifyChanged();
        }
    }

    private void OnLensAnimTimingClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<MotionTimingMode>(btn.Tag as string, out var mode))
        {
            _lensTiming = mode;
            SetLensAnimTiming(mode);
            UpdateLensAnimTimingSections();
            NotifyChanged();
        }
    }

    private void OnLensAnimStepBeatsClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<ChaseStepBeats>(btn.Tag as string, out var step))
        {
            _lensStepBeats = step;
            SetLensAnimStepBeats(step);
            NotifyChanged();
        }
    }

    private void OnLensAnimParamsChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        _lensRunnerSize = (int)LensRunnerSize.Value;
        _lensTrailLength = (int)LensTrailLength.Value;
        _lensStepSeconds = (float)LensStepSeconds.Value;
        _lensStepBars = (int)LensStepBars.Value;
        _relationshipOffset = (float)(RelationshipOffset.Value / 100.0);
        RelationshipOffsetVal.Text = $"{(int)RelationshipOffset.Value}% of a cycle";
        LensStepSecondsVal.Text = _lensStepSeconds.ToString("0.0") + "s";
        LensStepBarsVal.Text = _lensStepBars.ToString();
        NotifyChanged();
    }

    private void OnLensAnimColorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ReferenceEquals(sender, ForegroundColor) && ForegroundColor.SelectedItem is ComboBoxItem item)
            _lensForeground = (SpiderLensColorSource)item.Tag;
        if (ReferenceEquals(sender, BackgroundColor) && BackgroundColor.SelectedItem is ComboBoxItem item2)
            _lensBackground = (SpiderLensColorSource)item2.Tag;
        NotifyChanged();
    }

    private void OnProfilePickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ProfilePicker.SelectedItem is ComboBoxItem item &&
            item.Tag is MotionProfile profile)
        {
            LoadProfile(profile);
            ProfileChanged?.Invoke(profile);
        }
    }

    // ── Active-state helpers ─────────────────────────────────────────────────

    private void SetSweepSpeed(MotionSpeed speed)
    {
        BtnSweepSlow.IsEnabled = speed != MotionSpeed.Slow;
        BtnSweepMed.IsEnabled  = speed != MotionSpeed.Medium;
        BtnSweepFast.IsEnabled = speed != MotionSpeed.Fast;
    }

    // ── Lens animation helper methods ────────────────────────────────────────

    private void SetLensAnimScope(string scope)
    {
        BtnLensSpiders.IsEnabled = scope != FixtureGroup.Spiders;
        BtnLensCurtain.IsEnabled = scope != FixtureGroup.Curtain;
        PairSection.Visibility   = scope == FixtureGroup.Spiders ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetLensAnimPattern(MotionPatternKind pattern)
    {
        BtnPatternChase.IsEnabled = pattern != MotionPatternKind.Chase;
        BtnPatternAlternating.IsEnabled = pattern != MotionPatternKind.Alternating;
        BtnPatternMirror.IsEnabled = pattern != MotionPatternKind.Mirror;
        BtnPatternCenterOut.IsEnabled = pattern != MotionPatternKind.CenterOut;
        BtnPatternConverging.IsEnabled = pattern != MotionPatternKind.Converging;
    }

    private void SetLensAnimProgression(ProgressionMode mode)
    {
        BtnProgForward.IsEnabled = mode != ProgressionMode.Forward;
        BtnProgReverse.IsEnabled = mode != ProgressionMode.Reverse;
        BtnProgPingPong.IsEnabled = mode != ProgressionMode.PingPong;
    }

    private void SetLensAnimIntensity(SpiderLensIntensityMode mode)
    {
        BtnIntensityOnOff.IsEnabled = mode != SpiderLensIntensityMode.OnOff;
        BtnIntensityFade.IsEnabled = mode != SpiderLensIntensityMode.Fade;
        BtnIntensityTrail.IsEnabled = mode != SpiderLensIntensityMode.Trail;
        BtnIntensityBreathing.IsEnabled = mode != SpiderLensIntensityMode.Breathing;
    }

    private void SetLensAnimTiming(MotionTimingMode mode)
    {
        BtnTimingTimer.IsEnabled = mode != MotionTimingMode.Timer;
        BtnTimingBeat.IsEnabled = mode != MotionTimingMode.Beat;
        BtnTimingBarSync.IsEnabled = mode != MotionTimingMode.BarSync;
    }

    private void SetLensAnimStepBeats(ChaseStepBeats step)
    {
        BtnLensStep1.IsEnabled = step != ChaseStepBeats.One;
        BtnLensStep2.IsEnabled = step != ChaseStepBeats.Two;
        BtnLensStep4.IsEnabled = step != ChaseStepBeats.Four;
    }

    private void UpdateLensAnimTimingSections()
    {
        TimingTimerSection.Visibility = _lensTiming == MotionTimingMode.Timer
            ? Visibility.Visible : Visibility.Collapsed;
        TimingBeatSection.Visibility = _lensTiming == MotionTimingMode.Beat
            ? Visibility.Visible : Visibility.Collapsed;
        TimingBarSyncSection.Visibility = _lensTiming == MotionTimingMode.BarSync
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateTrailLengthVisibility()
    {
        TrailLengthSection.Visibility = _lensIntensity == SpiderLensIntensityMode.Trail
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private static (string Name, SpiderLensColorSource Source)[] ColorChoices() =>
    [
        ("Primary", SpiderLensColorSource.FromRole(PaletteRole.Primary)),
        ("Secondary", SpiderLensColorSource.FromRole(PaletteRole.Secondary)),
        ("Accent", SpiderLensColorSource.FromRole(PaletteRole.Accent)),
        ("Red", SpiderLensColorSource.FromColor(new RgbColor(1, 0, 0))),
        ("Green", SpiderLensColorSource.FromColor(new RgbColor(0, 1, 0))),
        ("Blue", SpiderLensColorSource.FromColor(new RgbColor(0, 0, 1))),
        ("White", SpiderLensColorSource.FromColor(new RgbColor(1, 1, 1))),
        ("Off", SpiderLensColorSource.Off),
    ];

    private void PopulateColorPickers()
    {
        foreach (var (name, source) in ColorChoices())
        {
            ForegroundColor.Items.Add(new ComboBoxItem { Content = name, Tag = source });
            BackgroundColor.Items.Add(new ComboBoxItem { Content = name, Tag = source });
        }
    }

    private void SelectColorInPicker(ComboBox picker, SpiderLensColorSource source)
    {
        for (int i = 0; i < picker.Items.Count; i++)
        {
            if (picker.Items[i] is ComboBoxItem item && item.Tag is SpiderLensColorSource s &&
                s.Kind == source.Kind && s.Role == source.Role &&
                s.Color.R == source.Color.R && s.Color.G == source.Color.G && s.Color.B == source.Color.B)
            {
                picker.SelectedIndex = i;
                return;
            }
        }
        picker.SelectedIndex = 0; // fallback
    }

    // ── Build profile from control state ────────────────────────────────────

    private void NotifyChanged()
    {
        if (_loading) return;
        ClearProfilePickerIfCustom();
        _profile = BuildProfile();
        ReflectInPicker(_profile);
        ProfileChanged?.Invoke(_profile);
    }

    private MotionProfile BuildProfile() => _profile with
    {
        Name               = "",
        DisplayName        = "",
        Description        = "",
        WashChoreography   = _washEnabled ? _wash : null,
        SpiderMovement     = ProfileValues.WithEntry(_profile.SpiderMovement, FixtureGroup.Spiders, _sweepEnabled ? BuildSweep() : null),
        SpiderLensAnimation = ProfileValues.WithEntry(_profile.SpiderLensAnimation, _lensAnimScope, _lensAnimEnabled ? BuildLensAnim() : null),
        SpiderChoreography = _choreoEnabled ? _choreo : null,
        PixelBar           = _pixelBarEnabled ? _pixelBar : null,
        PathChoreography   = _pathEnabled ? _path : null,
        Modulation         = _modRules.Count > 0 ? _modRules.ToList() : null,
    };

    // From the scope's loaded entry, so the Fixed-mode tilt targets this panel does not show survive an edit.
    private SpiderMovementSettings BuildSweep() => (_profile.SpiderMovement?.GetValueOrDefault(FixtureGroup.Spiders) ?? new SpiderMovementSettings()) with
    {
        Mode       = _moveMode,
        FixedTiltA = (float)(FixedTiltA.Value / 45.0),
        FixedTiltB = (float)(FixedTiltB.Value / 45.0),
        Speed      = _sweepSpeed,
        BaseAngle  = (float)SweepBaseAngle.Value,
        SweepRange = (float)SweepRange.Value,
        Mirror     = SweepMirror.IsChecked == true,

        StepBeats    = _stepBeats,
        StepSize     = (float)(StepSize.Value / 45.0),
        StepMin      = (float)(StepBandLow.Value / 45.0),
        StepMax      = (float)(StepBandHigh.Value / 45.0),
        Grouping     = _stepGrouping,
        Relationship = _stepRelationship,
    };

    private SpiderLensAnimationSettings BuildLensAnim() => new()
    {
        Pattern      = _lensPattern,
        Progression  = _lensProgression,
        RunnerSize   = _lensRunnerSize,
        Foreground   = _lensForeground,
        Background   = _lensBackground,
        Intensity    = _lensIntensity,
        TrailLength  = _lensTrailLength,
        Timing       = _lensTiming,
        StepSeconds  = _lensStepSeconds,
        StepBeats    = _lensStepBeats,
        StepBars     = _lensStepBars,

        ActivationRelationship = _activationRel,
        ColorRelationship      = _colorRel,
        RelationshipOffset     = _relationshipOffset,
        ColorOffsetSteps       = _colorOffsetSteps,
        IndependentPattern     = _independentPattern,
        ArmBForeground         = _armBForeground,
        IndependentForeground  = _independentForeground,
        Global                 = _pairGlobal
            ? new GlobalLensPattern { Order = _globalOrder.ToList(), Roles = _globalRoles.Count > 0 ? _globalRoles.ToList() : null }
            : null,
    };

    // ── Spider movement + L/R topology ───────────────────────────────────────

    private static readonly (string Label, string Tag)[] RelationshipItems =
    [
        ("Identical",   nameof(LensRelationship.Identical)),
        ("Mirrored",    nameof(LensRelationship.Mirrored)),
        ("Complement",  nameof(LensRelationship.Complementary)),
        ("Offset",      nameof(LensRelationship.Offset)),
        ("Independent", nameof(LensRelationship.Independent)),
    ];

    private static readonly (string Name, int[] Order)[] GlobalPresets =
    [
        ("Arm to arm: L-A1 → L-B1 → R-A1 → R-B1", [0, 4, 8, 12]),
        ("All sixteen, in order",                  [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15]),
        ("Left then right, each as a loop",        [0, 1, 2, 3, 7, 6, 5, 4, 8, 9, 10, 11, 15, 14, 13, 12]),
        ("Alternate left / right",                 [0, 8, 1, 9, 2, 10, 3, 11, 4, 12, 5, 13, 6, 14, 7, 15]),
    ];

    private void BuildSpiderSegments()
    {
        _moveModeButtons = BuildSegments(MoveModeHost,
            [("Fixed", nameof(SpiderMovementMode.Fixed)), ("Sweep", nameof(SpiderMovementMode.Sweep)), ("Beat-stepped", nameof(SpiderMovementMode.BeatStepped))],
            OnMoveModeClick);
        _stepBeatsButtons = BuildSegments(StepBeatsHost,
            [("1 beat", nameof(ChaseStepBeats.One)), ("2 beats", nameof(ChaseStepBeats.Two)), ("4 beats", nameof(ChaseStepBeats.Four))],
            OnStepBeatsClick);
        _stepGroupingButtons = BuildSegments(StepGroupingHost,
            [("All four", nameof(ArmGrouping.AllFour)), ("By fixture", nameof(ArmGrouping.ByFixture)),
             ("By arm", nameof(ArmGrouping.ByArm)), ("Crossed", nameof(ArmGrouping.Crossed))],
            OnStepGroupingClick);
        _stepRelationshipButtons = BuildSegments(StepRelationshipHost,
            [("Identical", nameof(ArmRelationship.Identical)), ("Mirrored", nameof(ArmRelationship.Mirrored)), ("Opposing", nameof(ArmRelationship.Opposing))],
            OnStepRelationshipClick);

        _pairModeButtons = BuildSegments(PairModeHost,
            [("Relationship", "Relationship"), ("Global", "Global")], OnPairModeClick);
        _activationRelButtons = BuildSegments(ActivationRelHost, RelationshipItems, OnActivationRelClick);
        _colorRelButtons      = BuildSegments(ColorRelHost, RelationshipItems, OnColorRelClick);
        _colorOffsetButtons   = BuildSegments(ColorOffsetHost, [("+1", "1"), ("+2", "2")], OnColorOffsetClick);

        GlobalPresetPicker.Items.Clear();
        foreach (var (name, order) in GlobalPresets)
            GlobalPresetPicker.Items.Add(new ComboBoxItem { Content = name, Tag = order });
    }

    private void PopulatePairPickers()
    {
        foreach (var kind in Enum.GetValues<MotionPatternKind>())
            IndependentPatternPicker.Items.Add(new ComboBoxItem { Content = kind.ToString(), Tag = kind });

        ArmBColor.Items.Add(new ComboBoxItem { Content = "Same as Arm A", Tag = null });
        IndependentColor.Items.Add(new ComboBoxItem { Content = "Same as Spider L", Tag = null });
        foreach (var (name, source) in ColorChoices())
        {
            ArmBColor.Items.Add(new ComboBoxItem { Content = name, Tag = source });
            IndependentColor.Items.Add(new ComboBoxItem { Content = name, Tag = source });
        }
    }

    private void LoadPairControls()
    {
        SetActive(_pairModeButtons,      _pairGlobal ? "Global" : "Relationship");
        SetActive(_activationRelButtons, _activationRel.ToString());
        SetActive(_colorRelButtons,      _colorRel.ToString());
        SetActive(_colorOffsetButtons,   _colorOffsetSteps.ToString());

        RelationshipOffset.Value   = Math.Round(_relationshipOffset * 100);
        RelationshipOffsetVal.Text = $"{(int)RelationshipOffset.Value}% of a cycle";

        foreach (var item in IndependentPatternPicker.Items.OfType<ComboBoxItem>())
            if (item.Tag is MotionPatternKind k && k == _independentPattern) IndependentPatternPicker.SelectedItem = item;

        SelectOptionalColor(ArmBColor, _armBForeground);
        SelectOptionalColor(IndependentColor, _independentForeground);

        GlobalOrderBox.Text = string.Join(' ', _globalOrder.Select(SpiderTopology.Label));
        GlobalRolesBox.Text = string.Join(' ', _globalRoles.Select(RoleLetter));
        UpdateGlobalCaption(ignored: 0);
        UpdatePairVisibility();
    }

    private void SelectOptionalColor(ComboBox picker, SpiderLensColorSource? source)
    {
        if (source is null) { picker.SelectedIndex = 0; return; }
        SelectColorInPicker(picker, source);
    }

    private void UpdatePairVisibility()
    {
        static Visibility V(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

        RelationshipPanel.Visibility = V(!_pairGlobal);
        GlobalPanel.Visibility       = V(_pairGlobal);

        ActivationOffsetSection.Visibility    = V(_activationRel == LensRelationship.Offset);
        IndependentPatternSection.Visibility  = V(_activationRel == LensRelationship.Independent);
        ColorOffsetSection.Visibility         = V(_colorRel == LensRelationship.Offset);
        IndependentColorSection.Visibility    = V(_colorRel == LensRelationship.Independent);

        PairModeCaption.Text = _pairGlobal
            ? "one explicit order over all 16 lenses of both fixtures, stepping on the shared clock"
            : "one pattern on Spider L; Spider R is derived from it — activation and colour each have their own relationship";
    }

    private void UpdateSteppedLabels()
    {
        FixedTiltAVal.Text   = $"{FixedTiltA.Value:0.#}°";
        FixedTiltBVal.Text   = $"{FixedTiltB.Value:0.#}°";
        StepSizeVal.Text     = $"{StepSize.Value:0.#}°";
        StepBandLowVal.Text  = $"{StepBandLow.Value:0}°";
        StepBandHighVal.Text = $"{StepBandHigh.Value:0}°";
    }

    private void UpdateMovementVisibility()
    {
        static Visibility V(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

        FixedSection.Visibility           = V(_moveMode == SpiderMovementMode.Fixed);
        SweepShapeSection.Visibility      = V(_moveMode == SpiderMovementMode.Sweep);
        SteppedSection.Visibility         = V(_moveMode == SpiderMovementMode.BeatStepped);
        StepRelationshipSection.Visibility = V(_stepGrouping != ArmGrouping.AllFour);

        MoveModeCaption.Text = _moveMode switch
        {
            SpiderMovementMode.BeatStepped => "discrete steps on the beat (Spider L/R only — Spider C's arms stay where they are commissioned)",
            SpiderMovementMode.Fixed       => "the arms hold these tilts and do not move",
            _                              => "continuous oscillation",
        };

        StepGroupingCaption.Text = _stepGrouping switch
        {
            ArmGrouping.ByFixture => "2+2: Spider L's two arms against Spider R's",
            ArmGrouping.ByArm     => "2+2: both Arm A against both Arm B",
            ArmGrouping.Crossed   => "2+2: L-A with R-B against L-B with R-A",
            _                     => "all four arms move together",
        };
    }

    // ── Spider movement handlers ─────────────────────────────────────────────

    private void OnMoveModeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<SpiderMovementMode>(tag, out var mode))
        {
            _moveMode = mode;
            SetActive(_moveModeButtons, tag);
            UpdateMovementVisibility();
            NotifyChanged();
        }
    }

    private void OnStepBeatsClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<ChaseStepBeats>(tag, out var beats))
        {
            _stepBeats = beats;
            SetActive(_stepBeatsButtons, tag);
            NotifyChanged();
        }
    }

    private void OnStepGroupingClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<ArmGrouping>(tag, out var grouping))
        {
            _stepGrouping = grouping;
            SetActive(_stepGroupingButtons, tag);
            UpdateMovementVisibility();
            NotifyChanged();
        }
    }

    private void OnStepRelationshipClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<ArmRelationship>(tag, out var relationship))
        {
            _stepRelationship = relationship;
            SetActive(_stepRelationshipButtons, tag);
            NotifyChanged();
        }
    }

    private void OnFixedTiltChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        UpdateSteppedLabels();
        NotifyChanged();
    }

    private void OnSteppedParamsChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        UpdateSteppedLabels();
        NotifyChanged();
    }

    // ── Spider L/R topology handlers ─────────────────────────────────────────

    private void OnPairModeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
        {
            _pairGlobal = tag == "Global";
            SetActive(_pairModeButtons, tag);
            UpdatePairVisibility();
            NotifyChanged();
        }
    }

    private void OnActivationRelClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<LensRelationship>(tag, out var rel))
        {
            _activationRel = rel;
            SetActive(_activationRelButtons, tag);
            UpdatePairVisibility();
            NotifyChanged();
        }
    }

    private void OnColorRelClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<LensRelationship>(tag, out var rel))
        {
            _colorRel = rel;
            SetActive(_colorRelButtons, tag);
            UpdatePairVisibility();
            NotifyChanged();
        }
    }

    private void OnColorOffsetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out int steps))
        {
            _colorOffsetSteps = steps;
            SetActive(_colorOffsetButtons, tag);
            NotifyChanged();
        }
    }

    private void OnPairPickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;

        if (IndependentPatternPicker.SelectedItem is ComboBoxItem { Tag: MotionPatternKind kind })
            _independentPattern = kind;
        _armBForeground        = (ArmBColor.SelectedItem as ComboBoxItem)?.Tag as SpiderLensColorSource;
        _independentForeground = (IndependentColor.SelectedItem as ComboBoxItem)?.Tag as SpiderLensColorSource;
        NotifyChanged();
    }

    private void OnGlobalPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || GlobalPresetPicker.SelectedItem is not ComboBoxItem { Tag: int[] order }) return;

        _globalOrder = order.ToList();
        _globalRoles = [];

        _loading = true;
        GlobalOrderBox.Text = string.Join(' ', _globalOrder.Select(SpiderTopology.Label));
        GlobalRolesBox.Text = "";
        GlobalPresetPicker.SelectedIndex = -1;          // it is a loader, not a persistent choice
        UpdateGlobalCaption(ignored: 0);
        _loading = false;

        NotifyChanged();
    }

    private void OnGlobalTextCommitted(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        var cells = new List<int>();
        int ignored = 0;
        foreach (var token in GlobalOrderBox.Text.Split([' ', ',', ';', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (SpiderTopology.TryParseLabel(token, out int cell)) cells.Add(cell);
            else ignored++;
        }

        var roles = new List<LensRole>();
        foreach (var token in GlobalRolesBox.Text.Split([' ', ',', ';', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (TryParseRole(token, out var role)) roles.Add(role);
            else ignored++;
        }

        _globalOrder = cells;
        _globalRoles = roles;
        UpdateGlobalCaption(ignored);
        NotifyChanged();
    }

    private void UpdateGlobalCaption(int ignored) =>
        GlobalOrderCaption.Text =
            $"{_globalOrder.Count} lens(es) in the order. Cells: L-A1…L-A4, L-B1…L-B4, R-A1…R-A4, R-B1…R-B4 (logical order — not yet confirmed against the rig's physical layout)."
          + (ignored > 0 ? $" {ignored} entr{(ignored == 1 ? "y" : "ies")} not recognised and ignored." : "");

    private static string RoleLetter(LensRole role) => role switch
    {
        LensRole.Secondary => "S",
        LensRole.Accent    => "A",
        LensRole.Off       => "-",
        _                  => "P",
    };

    private static bool TryParseRole(string token, out LensRole role)
    {
        switch (token.ToUpperInvariant())
        {
            case "P": case "PRIMARY":   role = LensRole.Primary;   return true;
            case "S": case "SECONDARY": role = LensRole.Secondary; return true;
            case "A": case "ACCENT":    role = LensRole.Accent;    return true;
            case "-": case "0": case "O": case "OFF": role = LensRole.Off; return true;
            default: role = LensRole.Off; return false;
        }
    }

    // ── Intensity modulation ─────────────────────────────────────────────────

    private static readonly (string Label, string Tag)[] ModKinds =
    [
        ("Pulse",     nameof(ModulationKind.Pulsation)),
        ("Oscillate", nameof(ModulationKind.Oscillate)),
        ("Rise/Hold", nameof(ModulationKind.RiseAndHold)),
        ("Reactive",  nameof(ModulationKind.MusicReactive)),
        ("Suppress",  nameof(ModulationKind.Suppression)),
    ];

    private static string KindLabel(ModulationKind kind) =>
        ModKinds.First(k => k.Tag == kind.ToString()).Label;

    private IntensityModulation? CurrentRule =>
        _modIndex >= 0 && _modIndex < _modRules.Count ? _modRules[_modIndex] : null;

    private void BuildModulationSegments()
    {
        _modKindButtons   = BuildSegments(ModKindHost, ModKinds, OnModKindClick);
        _modSourceButtons = BuildSegments(ModSourceHost,
            [("Loudness", nameof(MusicReactiveSource.Overall)), ("Energy rises", nameof(MusicReactiveSource.Delta)), ("Each beat", nameof(MusicReactiveSource.Beat))],
            OnModSourceClick);
        _modTimingButtons = BuildSegments(ModTimingHost,
            [("Beat", nameof(MotionTimingMode.Beat)), ("Bar", nameof(MotionTimingMode.BarSync)), ("Timer", nameof(MotionTimingMode.Timer))],
            OnModTimingClick);
        _modBeatsButtons  = BuildSegments(ModBeatsHost,
            [("1 beat", nameof(ChaseStepBeats.One)), ("2 beats", nameof(ChaseStepBeats.Two)), ("4 beats", nameof(ChaseStepBeats.Four))],
            OnModBeatsClick);
    }

    // Same segmented-button idiom as the rest of this tab (SessionSegmentButtonStyle; the disabled
    // button is the active one), built from a list because five of these rows would otherwise be
    // twenty near-identical XAML buttons.
    private static List<Button> BuildSegments(StackPanel host, (string Label, string Tag)[] items, RoutedEventHandler click)
    {
        var style   = AuroraTheme.GetStyle("SessionSegmentButtonStyle");
        var buttons = new List<Button>();
        for (int i = 0; i < items.Length; i++)
        {
            bool first = i == 0, last = i == items.Length - 1;
            var button = new Button
            {
                Content      = items[i].Label,
                Tag          = items[i].Tag,
                Style        = style,
                CornerRadius = new CornerRadius(first ? 4 : 0, last ? 4 : 0, last ? 4 : 0, first ? 4 : 0),
            };
            button.Click += click;
            host.Children.Add(button);
            buttons.Add(button);
        }
        return buttons;
    }

    private static void SetActive(List<Button> buttons, string activeTag)
    {
        foreach (var b in buttons) b.IsEnabled = (string)b.Tag != activeTag;
    }

    private void LoadModulation(IReadOnlyList<IntensityModulation>? rules)
    {
        _modRules = rules?.ToList() ?? [];
        _modIndex = _modRules.Count > 0 ? 0 : -1;
        RefreshModulationUi();
    }

    /// <summary>Rebuilds the rule picker and loads the selected rule into the editor, without raising a change.</summary>
    private void RefreshModulationUi()
    {
        bool wasLoading = _loading;
        _loading = true;

        ModRulePicker.Items.Clear();
        for (int i = 0; i < _modRules.Count; i++)
            ModRulePicker.Items.Add(new ComboBoxItem { Content = RuleLabel(i, _modRules[i]) });
        ModRulePicker.SelectedIndex = _modIndex;
        BtnModRemove.IsEnabled      = _modIndex >= 0;

        LoadRuleIntoEditor();

        _loading = wasLoading;
    }

    private string RuleLabel(int index, IntensityModulation rule)
    {
        string who = rule.FixtureNames.Count switch
        {
            0    => "all lit",
            <= 3 => string.Join(", ", rule.FixtureNames),
            _    => $"{rule.FixtureNames.Count} fixtures",
        };
        return $"{index + 1} · {KindLabel(rule.Kind)} · {who}";
    }

    private void LoadRuleIntoEditor()
    {
        var rule = CurrentRule;
        ModEditor.Visibility = rule is null ? Visibility.Collapsed : Visibility.Visible;
        if (rule is null) return;

        SetActive(_modKindButtons,   rule.Kind.ToString());
        SetActive(_modSourceButtons, rule.Source.ToString());
        SetActive(_modTimingButtons, rule.Timing.ToString());
        SetActive(_modBeatsButtons,  rule.StepBeats.ToString());

        ModDepth.Value       = Math.Round(rule.Depth * 100);
        ModBars.Value        = rule.StepBars;
        ModCycle.Value       = rule.CycleSeconds;
        ModFallbackBpm.Value = rule.FallbackBpm;
        ModRise.Value        = Math.Round(rule.RiseFraction * 100);
        ModHold.Value        = Math.Round(rule.HoldFraction * 100);
        ModDark.Value        = Math.Round(rule.DarkFraction * 100);
        UpdateModValueLabels();

        ModRoster.SelectFixtures(_allFixtures.Where(f => rule.FixtureNames.Contains(f.Name)).Select(f => f.Id));

        UpdateModVisibility(rule);
    }

    private void UpdateModValueLabels()
    {
        ModDepthVal.Text       = $"{(int)ModDepth.Value}%";
        ModBarsVal.Text        = ((int)ModBars.Value).ToString();
        ModCycleVal.Text       = $"{ModCycle.Value:0.0}s";
        ModFallbackBpmVal.Text = $"{(int)ModFallbackBpm.Value} BPM";
        ModRiseVal.Text        = $"{(int)ModRise.Value}%";
        ModHoldVal.Text        = $"{(int)ModHold.Value}%";
        ModDarkVal.Text        = $"{(int)ModDark.Value}%";
        ModReleaseCaption.Text = $"Release: {Math.Max(1, 100 - (int)ModRise.Value - (int)ModHold.Value)}% of the cycle";
    }

    /// <summary>Shows only the controls the selected behavior and timing actually read.</summary>
    private void UpdateModVisibility(IntensityModulation rule)
    {
        static Visibility V(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

        bool suppression = rule.Kind == ModulationKind.Suppression;
        bool reactive    = rule.Kind == ModulationKind.MusicReactive;

        ModDepthSection.Visibility  = V(!suppression);
        ModSourceSection.Visibility = V(reactive);
        ModTimingSection.Visibility = V(!reactive);
        ModRiseSection.Visibility   = V(rule.Kind == ModulationKind.RiseAndHold);
        ModDarkSection.Visibility   = V(suppression);

        ModBeatsSection.Visibility    = V(rule.Timing == MotionTimingMode.Beat);
        ModBarsSection.Visibility     = V(rule.Timing == MotionTimingMode.BarSync);
        ModTimerSection.Visibility    = V(rule.Timing == MotionTimingMode.Timer);
        ModFallbackSection.Visibility = V(rule.Timing != MotionTimingMode.Timer);

        ModKindCaption.Text = rule.Kind switch
        {
            ModulationKind.Pulsation     => "A rhythmic kick at the start of each cycle that decays away. Modulation: stays inside Stage's band.",
            ModulationKind.Oscillate     => "A smooth swing above and below Stage's baseline. Modulation: stays inside Stage's band.",
            ModulationKind.RiseAndHold   => "Rises, holds at the top, then releases, once per cycle. Modulation: stays inside Stage's band.",
            ModulationKind.MusicReactive => "Follows the music itself rather than a cycle. Modulation: stays inside Stage's band.",
            _                            => "Switches the fixtures fully off for part of each cycle. Suppression, not modulation: Stage's Min does not apply.",
        };

        ModSourceCaption.Text = rule.Source switch
        {
            MusicReactiveSource.Delta => "lifts above the baseline when energy builds; otherwise rests on it",
            MusicReactiveSource.Beat  => "lifts on each detected beat and decays over one beat; rests on the baseline without a beat lock",
            _                         => "swings above and below the baseline with overall loudness",
        };

        ModFixturesCaption.Text = rule.FixtureNames.Count == 0
            ? "none selected — governs every fixture Stage lights. A fixture named by several rules follows the first only."
            : $"{rule.FixtureNames.Count} selected. A fixture named by several rules follows the first only.";
    }

    /// <summary>Applies one edit to the selected rule, then refreshes what depends on it and pushes the profile.</summary>
    private void EditRule(Func<IntensityModulation, IntensityModulation> edit)
    {
        if (_loading || CurrentRule is null) return;

        _modRules[_modIndex] = edit(_modRules[_modIndex]);

        bool wasLoading = _loading;
        _loading = true;
        ((ComboBoxItem)ModRulePicker.Items[_modIndex]).Content = RuleLabel(_modIndex, _modRules[_modIndex]);
        UpdateModVisibility(_modRules[_modIndex]);
        _loading = wasLoading;

        NotifyChanged();
    }

    private void OnModRuleSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _modIndex = ModRulePicker.SelectedIndex;
        bool wasLoading = _loading;
        _loading = true;
        BtnModRemove.IsEnabled = _modIndex >= 0;
        LoadRuleIntoEditor();
        _loading = wasLoading;
    }

    private void OnModAddClick(object sender, RoutedEventArgs e)
    {
        _modRules.Add(new IntensityModulation { Kind = ModulationKind.Oscillate });
        _modIndex = _modRules.Count - 1;
        RefreshModulationUi();
        NotifyChanged();
    }

    private void OnModRemoveClick(object sender, RoutedEventArgs e)
    {
        if (CurrentRule is null) return;
        _modRules.RemoveAt(_modIndex);
        _modIndex = Math.Min(_modIndex, _modRules.Count - 1);
        RefreshModulationUi();
        NotifyChanged();
    }

    private void OnModKindClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<ModulationKind>(tag, out var kind))
        {
            SetActive(_modKindButtons, tag);
            EditRule(r => r with { Kind = kind });
        }
    }

    private void OnModSourceClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<MusicReactiveSource>(tag, out var source))
        {
            SetActive(_modSourceButtons, tag);
            EditRule(r => r with { Source = source });
        }
    }

    private void OnModTimingClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<MotionTimingMode>(tag, out var timing))
        {
            SetActive(_modTimingButtons, tag);
            EditRule(r => r with { Timing = timing });
        }
    }

    private void OnModBeatsClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<ChaseStepBeats>(tag, out var beats))
        {
            SetActive(_modBeatsButtons, tag);
            EditRule(r => r with { StepBeats = beats });
        }
    }

    private void OnModSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        UpdateModValueLabels();

        EditRule(r => r with
        {
            Depth        = (float)(ModDepth.Value / 100.0),
            StepBars     = (int)ModBars.Value,
            CycleSeconds = (float)ModCycle.Value,
            FallbackBpm  = (float)ModFallbackBpm.Value,
            RiseFraction = (float)(ModRise.Value / 100.0),
            HoldFraction = (float)(ModHold.Value / 100.0),
            DarkFraction = (float)(ModDark.Value / 100.0),
        });
    }

    private void OnModRosterChanged(IReadOnlyList<FixtureInstance> selected, Guid primaryId)
    {
        if (_loading) return;

        // Rig order, not click order, so the same selection always reads and emits the same way.
        var ids   = selected.Select(f => f.Id).ToHashSet();
        var names = _allFixtures.Where(f => ids.Contains(f.Id)).Select(f => f.Name).ToList();
        EditRule(r => r with { FixtureNames = names });
    }

    // ── Profile picker helpers ────────────────────────────────────────────────

    private void PopulateProfilePicker(IReadOnlyList<MotionProfile> profiles)
    {
        _loading = true;
        ProfilePicker.FillProfiles(profiles, p => (p.DisplayName, p.Description), maxDescriptionLines: 2);
        _loading = false;
    }

    private void SyncProfilePicker(MotionProfile profile)
        => ProfilePicker.SelectProfile(profile, p => p.Name);

    // After an edit the picker names whichever catalog profile the controls now equal, else custom.
    private void ReflectInPicker(MotionProfile profile)
    {
        bool was = _loading;
        _loading = true;
        SyncProfilePicker(profile);
        _loading = was;
    }

    private void ClearProfilePickerIfCustom()
    {
        if (_loading) return;
        ProfilePicker.MarkProfileCustom();
    }
}
