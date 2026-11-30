using Aurora.Show;
using Aurora.UI.Controls.Rig;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static Aurora.UI.Controls.Show.MotionUi;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// The Wash Choreography card: a pattern over any ordered subset of the six washes. The subset and its
/// order come from the same fixture chips as the Stage tab (click order is run order) and from presets;
/// the rest of the settings are built from the shared row helpers.
/// </summary>
internal sealed partial class MotionEngineControl
{
    private bool _washEnabled;
    private WashChoreographySettings _wash = new() { Fixtures = WashPresets.TBarWashes.Fixtures };

    private readonly List<Action> _washRefresh = [];
    private MotionRows<WashChoreographySettings> _washRows = null!;

    private List<Button> _washPatternButtons = [], _washDirectionButtons = [], _washColorButtons = [];
    private List<Button> _washTimingButtons = [], _washBeatsButtons = [];
    private StackPanel? _washSizeRow, _washLevelsRow, _washBeatsRow, _washBarsRow, _washSecondsRow;

    private static readonly (string Label, string Tag)[] WashPatternsA =
    [
        ("Chase",         nameof(WashPattern.Chase)),
        ("Pair exchange", nameof(WashPattern.PairExchange)),
        ("Ripple",        nameof(WashPattern.Ripple)),
    ];

    private static readonly (string Label, string Tag)[] WashPatternsB =
    [
        ("Build & release", nameof(WashPattern.BuildRelease)),
        ("Alternating",     nameof(WashPattern.AlternatingGroups)),
        ("Intensity wave",  nameof(WashPattern.IntensityWave)),
    ];

    private void BuildWashUi(Aurora.Rig.RigDefinition rig)
    {
        _washRows = new MotionRows<WashChoreographySettings>(() => _loading, () => _wash, EditWash, _washRefresh);

        foreach (var preset in WashPresets.All)
            WashPresetPicker.Items.Add(new ComboBoxItem { Content = preset.Name, Tag = preset });

        WashRoster.Initialize(rig);
        WashRoster.SetMode(RosterMode.Washes);
        WashRoster.SelectionChanged += OnWashRosterChanged;

        _washPatternButtons =
        [
            .. BuildSegments(WashPatternHostA, WashPatternsA, OnWashPatternClick),
            .. BuildSegments(WashPatternHostB, WashPatternsB, OnWashPatternClick),
        ];

        // ── Run ──────────────────────────────────────────────────────────────
        var run = new StackPanel { Spacing = 8 };

        var directionHost = new StackPanel { Orientation = Orientation.Horizontal };
        _washDirectionButtons = BuildSegments(directionHost,
            [("→ Forward", nameof(ProgressionMode.Forward)), ("← Reverse", nameof(ProgressionMode.Reverse)), ("↔ Back and forth", nameof(ProgressionMode.PingPong))],
            OnWashDirectionClick);
        run.Children.Add(Row("Direction", directionHost));

        _washSizeRow = _washRows.SliderRow("Size", 1, 6, 1, w => w.Size, (w, v) => w with { Size = (int)v }, v => $"{(int)v}");
        run.Children.Add(_washSizeRow);
        run.Children.Add(Caption("Runner length, block size, chunk per step or wave width, depending on the pattern. Clamped to the number of washes."));

        _washLevelsRow = _washRows.SliderRow("Intensity levels", 2, 8, 1, w => w.Levels, (w, v) => w with { Levels = (int)v }, v => $"{(int)v} levels");
        run.Children.Add(_washLevelsRow);
        run.Children.Add(Caption("Each lit wash sits between Stage's Min and the level Stage gave it; full is exactly that level, never more. A wash a pattern darkens is simply off."));
        WashHost.Children.Add(Section("Run", run, expanded: true));

        // ── Colour ───────────────────────────────────────────────────────────
        var colour = new StackPanel { Spacing = 8 };
        var colourHost = new StackPanel { Orientation = Orientation.Horizontal };
        _washColorButtons = BuildSegments(colourHost,
            [("One colour", nameof(WashColorMode.Primary)), ("Lead + rest", nameof(WashColorMode.Dual)),
             ("Three colours", nameof(WashColorMode.Spread)), ("Travelling", nameof(WashColorMode.Traveling))],
            OnWashColorClick);
        colour.Children.Add(Row("Colours", colourHost));
        colour.Children.Add(Caption("Only the palette's Primary, Secondary and Accent are ever used — Motion deals them out and never blends or invents a hue. Travelling moves the three colours one place along the order every step."));
        WashHost.Children.Add(Section("Colour", colour, expanded: false));

        // ── Clock ────────────────────────────────────────────────────────────
        var clock = new StackPanel { Spacing = 8 };
        var timingHost = new StackPanel { Orientation = Orientation.Horizontal };
        _washTimingButtons = BuildSegments(timingHost,
            [("Beats", nameof(MotionTimingMode.Beat)), ("Bars", nameof(MotionTimingMode.BarSync)), ("Seconds", nameof(MotionTimingMode.Timer))],
            OnWashTimingClick);
        clock.Children.Add(Row("Step is", timingHost));

        var beatsHost = new StackPanel { Orientation = Orientation.Horizontal };
        _washBeatsButtons = BuildSegments(beatsHost,
            [("1 beat", nameof(ChaseStepBeats.One)), ("2 beats", nameof(ChaseStepBeats.Two)), ("4 beats", nameof(ChaseStepBeats.Four))],
            OnWashBeatsClick);
        _washBeatsRow = Row("Beats per step", beatsHost);
        clock.Children.Add(_washBeatsRow);

        _washBarsRow    = _washRows.SliderRow("Bars per step", 1, 8, 1, w => w.StepBars, (w, v) => w with { StepBars = (int)v }, v => $"{(int)v}");
        _washSecondsRow = _washRows.SliderRow("Seconds per step", 0.25, 4, 0.25, w => w.StepSeconds, (w, v) => w with { StepSeconds = (float)v }, v => $"{v:0.00}s");
        clock.Children.Add(_washBarsRow);
        clock.Children.Add(_washSecondsRow);
        clock.Children.Add(Caption("Beat and bar steps follow the music and keep stepping at the last tempo heard if the beat is lost."));
        WashHost.Children.Add(Section("Clock", clock, expanded: true));
    }

    // ── Loading, editing ─────────────────────────────────────────────────────

    private void LoadWashes(WashChoreographySettings? settings)
    {
        _washEnabled = settings is not null;
        WashEnabled.IsChecked = _washEnabled;
        WashSection.Visibility = _washEnabled ? Visibility.Visible : Visibility.Collapsed;

        _wash = settings ?? new WashChoreographySettings { Fixtures = WashPresets.TBarWashes.Fixtures };
        RefreshWashControls();
    }

    private void RefreshWashControls()
    {
        bool wasLoading = _loading;
        _loading = true;

        SetActive(_washPatternButtons,   _wash.Pattern.ToString());
        SetActive(_washDirectionButtons, _wash.Direction.ToString());
        SetActive(_washColorButtons,     _wash.Colors.ToString());
        SetActive(_washTimingButtons,    _wash.Timing.ToString());
        SetActive(_washBeatsButtons,     _wash.StepBeats.ToString());
        foreach (var refresh in _washRefresh) refresh();

        // The chips show the authored order: select them in that order so click order == run order.
        var byName = _allFixtures.Where(f => f.ProfileId == Aurora.Rig.FixtureProfileStore.WashProfileId).ToDictionary(f => f.Name);
        WashRoster.SelectFixtures(_wash.Fixtures.Where(byName.ContainsKey).Select(n => byName[n].Id));

        UpdateWashVisibility();
        UpdatePathOwnership();
        _loading = wasLoading;
    }

    private void UpdateWashVisibility()
    {
        static Visibility V(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
        if (_washSizeRow is null || _washLevelsRow is null || _washBeatsRow is null || _washBarsRow is null || _washSecondsRow is null) return;

        _washSizeRow.Visibility    = V(_wash.Pattern is not (WashPattern.PairExchange or WashPattern.Ripple));
        _washLevelsRow.Visibility  = V(_wash.Pattern == WashPattern.IntensityWave);
        _washBeatsRow.Visibility   = V(_wash.Timing == MotionTimingMode.Beat);
        _washBarsRow.Visibility    = V(_wash.Timing == MotionTimingMode.BarSync);
        _washSecondsRow.Visibility = V(_wash.Timing == MotionTimingMode.Timer);

        WashPatternCaption.Text = _wash.Pattern switch
        {
            WashPattern.PairExchange      => "the order is read as pairs — 1st+2nd, 3rd+4th… — and one pair is lit at a time. Order WL, WR, L1, R2, L2, R1 gives WL/WR → L1/R2 → L2/R1, the rest dark between steps",
            WashPattern.Ripple            => "a ring lights from the middle of the order outward, then starts again (Reverse closes in from the ends)",
            WashPattern.BuildRelease      => "washes come on a chunk at a time until all are lit, then go out a chunk at a time, ending in a moment of darkness",
            WashPattern.AlternatingGroups => "blocks of washes take turns: the first block, the third… then the second, the fourth…",
            WashPattern.IntensityWave     => "a bright head with a tail that steps down through the intensity levels",
            _                             => "a runner travels along the order, the other washes dark",
        };

        WashOrderCaption.Text = _wash.Fixtures.Count == 0
            ? "No washes chosen — nothing will happen."
            : "Order: " + string.Join(" → ", _wash.Fixtures);
    }

    private void EditWash(Func<WashChoreographySettings, WashChoreographySettings> edit)
    {
        if (_loading) return;
        _wash = edit(_wash);
        NotifyChanged();
    }

    private void OnWashEnabledChanged(object sender, RoutedEventArgs e)
    {
        _washEnabled = WashEnabled.IsChecked == true;
        WashSection.Visibility = _washEnabled ? Visibility.Visible : Visibility.Collapsed;
        NotifyChanged();
    }

    private void OnWashRosterChanged(IReadOnlyList<Aurora.Rig.FixtureInstance> selected, Guid primaryId)
    {
        if (_loading) return;

        var names = selected.Select(f => f.Name).ToList();       // click order is the run order
        _wash = _wash with { Fixtures = names };
        UpdateWashVisibility();
        NotifyChanged();
    }

    private void OnWashPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || WashPresetPicker.SelectedItem is not ComboBoxItem { Tag: WashPreset preset }) return;

        _wash = _wash with { Fixtures = preset.Fixtures };
        RefreshWashControls();

        // A loader, not a persistent choice: load one, then re-order or edit the chips.
        _loading = true;
        WashPresetPicker.SelectedIndex = -1;
        _loading = false;

        NotifyChanged();
    }

    private void OnWashPatternClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<WashPattern>(tag, out var pattern))
        {
            _wash = _wash with { Pattern = pattern };
            SetActive(_washPatternButtons, tag);
            UpdateWashVisibility();
            NotifyChanged();
        }
    }

    private void OnWashDirectionClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<ProgressionMode>(tag, out var direction))
        {
            _wash = _wash with { Direction = direction };
            SetActive(_washDirectionButtons, tag);
            NotifyChanged();
        }
    }

    private void OnWashColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<WashColorMode>(tag, out var mode))
        {
            _wash = _wash with { Colors = mode };
            SetActive(_washColorButtons, tag);
            NotifyChanged();
        }
    }

    private void OnWashTimingClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<MotionTimingMode>(tag, out var timing))
        {
            _wash = _wash with { Timing = timing };
            SetActive(_washTimingButtons, tag);
            UpdateWashVisibility();
            NotifyChanged();
        }
    }

    private void OnWashBeatsClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<ChaseStepBeats>(tag, out var beats))
        {
            _wash = _wash with { StepBeats = beats };
            SetActive(_washBeatsButtons, tag);
            NotifyChanged();
        }
    }
}
