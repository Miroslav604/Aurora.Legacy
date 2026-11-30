using Aurora.Show;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using static Aurora.UI.Controls.Show.MotionUi;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// The Spider Choreography card. Its many ranges and selection pools are built in code from a handful of
/// row helpers — one slider row, one range row, one checkbox pool — so each setting is a single line that
/// names how to read it from and write it back to the profile, rather than a block of XAML and a handler.
/// Sections are <see cref="Expander"/>s, as in the Rig page's channel editor.
/// </summary>
internal sealed partial class MotionEngineControl
{
    private bool _choreoEnabled;
    private SpiderChoreographySettings _choreo = new();

    // One entry per control: pushes the current profile value back into it. Run with _loading set.
    private readonly List<Action> _choreoRefresh = [];
    private MotionRows<SpiderChoreographySettings> _rows = null!;

    private List<Button> _choreoTimingButtons = [], _choreoBeatsButtons = [];
    private ComboBox _choreoStart = null!;

    private static readonly (string Label, ChoreographyStart Value)[] ChoreoStarts =
    [
        ("Immediately", ChoreographyStart.Immediately), ("On the next phrase", ChoreographyStart.PhraseBoundary),
        ("When the path wraps", ChoreographyStart.PathWrapped), ("When the path turns round", ChoreographyStart.PathReversed),
        ("When the path starts a cycle", ChoreographyStart.PathSegmentStarted),
    ];
    private StackPanel? _choreoBeatsRow, _choreoBarsRow, _choreoSecondsRow;

    private void BuildChoreographyUi()
    {
        _rows = new MotionRows<SpiderChoreographySettings>(() => _loading, () => _choreo, EditChoreo, _choreoRefresh);

        foreach (var template in SpiderChoreographyTemplates.All)
            ChoreoTemplatePicker.Items.Add(new ComboBoxItem { Content = template.Name, Tag = template });

        // ── Clock ────────────────────────────────────────────────────────────
        var clock = new StackPanel { Spacing = 8 };
        clock.Children.Add(Caption("A step is the unit every duration below is counted in. Beat and bar steps follow the music and keep stepping at the last tempo heard if the beat is lost."));

        var timingHost = new StackPanel { Orientation = Orientation.Horizontal };
        _choreoTimingButtons = BuildSegments(timingHost,
            [("Beats", nameof(MotionTimingMode.Beat)), ("Bars", nameof(MotionTimingMode.BarSync)), ("Seconds", nameof(MotionTimingMode.Timer))],
            OnChoreoTimingClick);
        clock.Children.Add(Row("Step is", timingHost));

        var beatsHost = new StackPanel { Orientation = Orientation.Horizontal };
        _choreoBeatsButtons = BuildSegments(beatsHost,
            [("1 beat", nameof(ChaseStepBeats.One)), ("2 beats", nameof(ChaseStepBeats.Two)), ("4 beats", nameof(ChaseStepBeats.Four))],
            OnChoreoBeatsClick);
        _choreoBeatsRow = Row("Beats per step", beatsHost);
        clock.Children.Add(_choreoBeatsRow);

        _choreoBarsRow    = _rows.SliderRow("Bars per step", 1, 8, 1, s => s.StepBars, (s, v) => s with { StepBars = (int)v }, v => $"{(int)v}");
        _choreoSecondsRow = _rows.SliderRow("Seconds per step", 0.25, 4, 0.25, s => s.StepSeconds, (s, v) => s with { StepSeconds = (float)v }, v => $"{v:0.00}s");
        clock.Children.Add(_choreoBarsRow);
        clock.Children.Add(_choreoSecondsRow);

        // Coordination: an execution that is planned but not begun may wait for the music or the Spatial Path.
        _choreoStart = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (label, value) in ChoreoStarts) _choreoStart.Items.Add(new ComboBoxItem { Content = label, Tag = value });
        _choreoStart.SelectionChanged += (_, _) =>
        {
            if (_loading || _choreoStart.SelectedItem is not ComboBoxItem { Tag: ChoreographyStart start }) return;
            EditChoreo(s => s with { StartOn = start });
        };
        _choreoRefresh.Add(() =>
        {
            foreach (ComboBoxItem item in _choreoStart.Items)
                if (item.Tag is ChoreographyStart start && start == _choreo.StartOn) _choreoStart.SelectedItem = item;
        });
        clock.Children.Add(Row("Start an execution", _choreoStart));
        clock.Children.Add(Caption("Immediately plays executions back to back. Any other choice keeps the Spiders dark and still after each execution until that event: the next four-bar phrase, or the Spatial Path wrapping, turning round or starting a cycle (Immediately if no path is playing). Arms only move while an execution plays."));
        ChoreoHost.Children.Add(Section("Clock", clock, expanded: true));

        // ── Lenses ───────────────────────────────────────────────────────────
        var lenses = new StackPanel { Spacing = 8 };
        lenses.Children.Add(_rows.Pool("Pattern families", "all enabled by default, equally likely",
            [("Arm to arm", ChoreographyFamily.ArmToArm), ("Arm by arm", ChoreographyFamily.ArmByArm), ("Serpentine", ChoreographyFamily.Serpentine),
             ("Interleave", ChoreographyFamily.Interleave), ("Converge", ChoreographyFamily.Converge), ("Ripple", ChoreographyFamily.Ripple),
             ("Scatter", ChoreographyFamily.Scatter)],
            s => s.Families, (s, v) => s with { Families = v }));
        lenses.Children.Add(_rows.RangeRow("Lens density", 0, 16, 1, s => s.DensityMin, s => s.DensityMax,
            (s, lo, hi) => s with { DensityMin = (int)lo, DensityMax = (int)hi }, v => $"{(int)v}"));
        lenses.Children.Add(_rows.Pool("Colour roles", "palette roles an execution may use",
            [("Primary", LensRole.Primary), ("Secondary", LensRole.Secondary), ("Accent", LensRole.Accent)],
            s => s.Colors, (s, v) => s with { Colors = v }));
        lenses.Children.Add(_rows.Pool("Colour dealing", "how roles are shared among the lenses",
            [("One colour", ChoreographyColorMode.Uniform), ("Per fixture", ChoreographyColorMode.PerFixture),
             ("Per arm", ChoreographyColorMode.PerArm), ("Per lens", ChoreographyColorMode.PerLens)],
            s => s.ColorModes, (s, v) => s with { ColorModes = v }));
        ChoreoHost.Children.Add(Section("Lenses", lenses, expanded: true));

        // ── Build & Release ──────────────────────────────────────────────────
        var reveal = new StackPanel { Spacing = 8 };
        reveal.Children.Add(_rows.Pool("Build", "how lenses come on",
            [("One at a time", RevealStyle.Progressive), ("In groups", RevealStyle.Grouped), ("All at once", RevealStyle.Instant)],
            s => s.BuildStyles, (s, v) => s with { BuildStyles = v }));
        reveal.Children.Add(_rows.Pool("Release", "how lenses go out",
            [("One at a time", RevealStyle.Progressive), ("In groups", RevealStyle.Grouped), ("All at once", RevealStyle.Instant)],
            s => s.ReleaseStyles, (s, v) => s with { ReleaseStyles = v }));
        reveal.Children.Add(_rows.SliderRow("Group size", 1, 8, 1, s => s.GroupSize, (s, v) => s with { GroupSize = (int)v }, v => $"{(int)v} lenses"));
        ChoreoHost.Children.Add(Section("Build & Release", reveal, expanded: false));

        // ── Stages ───────────────────────────────────────────────────────────
        var stages = new StackPanel { Spacing = 8 };
        stages.Children.Add(_rows.SliderRow("Dark repositioning", 0, 100, 5, s => s.RepositionProbability * 100, (s, v) => s with { RepositionProbability = (float)(v / 100) }, v => $"{(int)v}% of executions"));
        stages.Children.Add(Caption("Every lens off while the arms travel to a new position; lenses come on only once they have arrived."));
        stages.Children.Add(_rows.SliderRow("Move vs Hold", 0, 100, 5, s => s.MoveProbability * 100, (s, v) => s with { MoveProbability = (float)(v / 100) }, v => $"{(int)v}% of segments move"));
        stages.Children.Add(_rows.RangeRow("Hold length (steps)", 0, 32, 1, s => s.HoldStepsMin, s => s.HoldStepsMax,
            (s, lo, hi) => s with { HoldStepsMin = (int)lo, HoldStepsMax = (int)hi }, v => $"{(int)v}"));
        stages.Children.Add(_rows.RangeRow("Move length (steps)", 0, 32, 1, s => s.MoveStepsMin, s => s.MoveStepsMax,
            (s, lo, hi) => s with { MoveStepsMin = (int)lo, MoveStepsMax = (int)hi }, v => $"{(int)v}"));
        stages.Children.Add(Caption("A length of 0 switches that kind of segment off."));
        stages.Children.Add(_rows.RangeRow("Pattern lifetime (steps)", 0, 64, 1, s => s.LifetimeMin, s => s.LifetimeMax,
            (s, lo, hi) => s with { LifetimeMin = (int)lo, LifetimeMax = (int)hi }, v => $"{(int)v}"));
        stages.Children.Add(Caption("A target, not a limit: the segment in progress always finishes, and a pattern is never cut short. 0 skips Hold and Move altogether."));
        stages.Children.Add(_rows.Check("Slide the lit window during Move", s => s.LensMotion, (s, v) => s with { LensMotion = v }));
        stages.Children.Add(Caption("A sliding Move always completes a whole revolution of 16 steps."));
        ChoreoHost.Children.Add(Section("Hold, Move & Lifetime", stages, expanded: true));

        // ── Arms ─────────────────────────────────────────────────────────────
        var arms = new StackPanel { Spacing = 8 };
        arms.Children.Add(_rows.Pool("Arm grouping", "how the four arms divide",
            [("All four", ArmGrouping.AllFour), ("By fixture", ArmGrouping.ByFixture), ("By arm", ArmGrouping.ByArm), ("Crossed", ArmGrouping.Crossed)],
            s => s.Groupings, (s, v) => s with { Groupings = v }));
        arms.Children.Add(_rows.Pool("Second pair follows", "relative to the first (ignored for all four)",
            [("Identical", ArmRelationship.Identical), ("Mirrored", ArmRelationship.Mirrored), ("Opposing", ArmRelationship.Opposing)],
            s => s.Relationships, (s, v) => s with { Relationships = v }));
        arms.Children.Add(_rows.SliderRow("Independent pairs", 0, 100, 5, s => s.IndependentProbability * 100, (s, v) => s with { IndependentProbability = (float)(v / 100) }, v => $"{(int)v}% of 2+2 executions"));
        arms.Children.Add(Caption("When chosen, the second pair walks on its own instead of following the first. Uncommon by design."));
        arms.Children.Add(_rows.SliderRow("Step size", 0, 22.5, 0.5, s => s.StepSize * 45, (s, v) => s with { StepSize = (float)(v / 45) }, v => $"{v:0.#}°"));
        arms.Children.Add(_rows.RangeRow("Band (degrees from neutral)", -45, 45, 1, s => s.StepMin * 45, s => s.StepMax * 45,
            (s, lo, hi) => s with { StepMin = (float)(lo / 45), StepMax = (float)(hi / 45) }, v => $"{v:0}°"));
        arms.Children.Add(Caption("±45° is the hardware's limit. Spider C's arms never move."));
        ChoreoHost.Children.Add(Section("Arms", arms, expanded: false));
    }

    // ── Loading, editing ─────────────────────────────────────────────────────

    private void LoadChoreography(SpiderChoreographySettings? settings)
    {
        _choreoEnabled = settings is not null;
        ChoreoEnabled.IsChecked = _choreoEnabled;
        ChoreoSection.Visibility = _choreoEnabled ? Visibility.Visible : Visibility.Collapsed;

        _choreo = settings ?? new SpiderChoreographySettings();
        RefreshChoreoControls();
    }

    private void RefreshChoreoControls()
    {
        bool wasLoading = _loading;
        _loading = true;

        SetActive(_choreoTimingButtons, _choreo.Timing.ToString());
        SetActive(_choreoBeatsButtons, _choreo.StepBeats.ToString());
        foreach (var refresh in _choreoRefresh) refresh();
        UpdateChoreoVisibility();

        _loading = wasLoading;
    }

    private void UpdateChoreoVisibility()
    {
        if (_choreoBeatsRow is null || _choreoBarsRow is null || _choreoSecondsRow is null) return;

        _choreoBeatsRow.Visibility   = _choreo.Timing == MotionTimingMode.Beat     ? Visibility.Visible : Visibility.Collapsed;
        _choreoBarsRow.Visibility    = _choreo.Timing == MotionTimingMode.BarSync  ? Visibility.Visible : Visibility.Collapsed;
        _choreoSecondsRow.Visibility = _choreo.Timing == MotionTimingMode.Timer    ? Visibility.Visible : Visibility.Collapsed;
    }

    private void EditChoreo(Func<SpiderChoreographySettings, SpiderChoreographySettings> edit)
    {
        if (_loading) return;
        _choreo = edit(_choreo);
        NotifyChanged();
    }

    private void OnChoreoEnabledChanged(object sender, RoutedEventArgs e)
    {
        _choreoEnabled = ChoreoEnabled.IsChecked == true;
        ChoreoSection.Visibility = _choreoEnabled ? Visibility.Visible : Visibility.Collapsed;
        NotifyChanged();
    }

    private void OnChoreoTemplateChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ChoreoTemplatePicker.SelectedItem is not ComboBoxItem { Tag: ChoreographyTemplate template }) return;

        _choreo = template.Settings;
        RefreshChoreoControls();

        // A loader, not a persistent choice: loading a template and then widening a range is the point.
        _loading = true;
        ChoreoTemplatePicker.SelectedIndex = -1;
        ChoreoTemplateCaption.Text = $"{template.Name}: {template.Description}";
        _loading = false;

        NotifyChanged();
    }

    private void OnChoreoTimingClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<MotionTimingMode>(tag, out var timing))
        {
            _choreo = _choreo with { Timing = timing };
            SetActive(_choreoTimingButtons, tag);
            UpdateChoreoVisibility();
            NotifyChanged();
        }
    }

    private void OnChoreoBeatsClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<ChaseStepBeats>(tag, out var beats))
        {
            _choreo = _choreo with { StepBeats = beats };
            SetActive(_choreoBeatsButtons, tag);
            NotifyChanged();
        }
    }

}
