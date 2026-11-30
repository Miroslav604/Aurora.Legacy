using Aurora.Show;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static Aurora.UI.Controls.Show.MotionUi;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// The Spatial Path half of Motion → Choreography: light moving over a route of fixtures — a Pixel Bar run, with or without
/// the side-wall washes at either end. Which choreography is on screen (Spiders or Spatial Path) is the card's target selector;
/// switching it changes only what is shown and builds no profile, so neither editor can clear or alter the other's settings.
/// Built from the shared row helpers, like the Pixel Bar editor, with a live strip that draws the engine's own output
/// (<see cref="PathStrip"/>) rather than a simulation. Gesture-specific controls are shown only for the gesture selected.
/// </summary>
internal sealed partial class MotionEngineControl
{
    private const string ChoreoTargetSpiders = "Spiders";
    private const string ChoreoTargetPath    = "Path";

    private string _choreoTarget = ChoreoTargetSpiders;
    private List<Button> _choreoTargetButtons = [];

    private bool _pathEnabled;
    private PathChoreographySettings _path = PathPresets.CurtainForward.Settings;

    private readonly List<Action> _pathRefresh = [];
    private MotionRows<PathChoreographySettings> _pathRows = null!;

    private CheckBox _pathEnabledBox = null!;
    private StackPanel _pathBody = null!;
    private ComboBox _pathWavePreset = null!, _pathGeometry = null!;
    private CheckBox _pathFlip = null!, _pathWrap = null!, _pathBackAndForth = null!, _pathAligned = null!;
    private TextBlock _pathRoute = null!, _pathOwnedNote = null!;
    private PathStrip _pathStrip = null!;
    private List<Button> _pathGestureButtons = [];
    private Slider? _pathWidthSlider, _pathTailSlider;
    private FrameworkElement? _pathWavePanel, _pathSymmetricPanel, _pathCallPanel, _pathColourGroup;
    private FrameworkElement? _pathBeats, _pathBars, _pathSeconds, _pathFixedColour, _pathGradient, _pathThrough, _pathRate;

    // Notices in the neighbouring editors, shown while the path owns what they edit.
    private TextBlock? _washOwnedNotice, _pbOwnedNotice;
    private FrameworkElement? _pbAnimationGroup;

    private static readonly (string Label, string Tag)[] PathRoles =
        [("Primary", nameof(PaletteRole.Primary)), ("Secondary", nameof(PaletteRole.Secondary)), ("Accent", nameof(PaletteRole.Accent))];

    private static readonly (string Label, string Tag)[] PathRolesOptional =
        [("None", "None"), ("Primary", nameof(PaletteRole.Primary)), ("Secondary", nameof(PaletteRole.Secondary)), ("Accent", nameof(PaletteRole.Accent))];

    private static readonly (string Label, string Tag)[] PathGestures =
    [
        ("Wave", nameof(PathGesture.Wave)), ("Converge", nameof(PathGesture.Converge)),
        ("Diverge", nameof(PathGesture.Diverge)), ("Call & Response", nameof(PathGesture.CallResponse)),
    ];

    private void BuildPathUi()
    {
        _pathRows = new MotionRows<PathChoreographySettings>(() => _loading, () => _path, EditPath, _pathRefresh);

        // ── Target: which choreography is on screen. A view switch only. ──
        _choreoTargetButtons = BuildSegments(ChoreoTargetHost, [("Spiders", ChoreoTargetSpiders), ("Spatial Path", ChoreoTargetPath)], OnChoreoTargetClick);
        SetActive(_choreoTargetButtons, _choreoTarget);

        // ── Header ──
        _pathEnabledBox = new CheckBox { Content = "Enabled", MinWidth = 0 };
        _pathEnabledBox.Checked   += OnPathEnabledChanged;
        _pathEnabledBox.Unchecked += OnPathEnabledChanged;
        var header = GroupWith("Spatial Path", _pathEnabledBox);

        _pathOwnedNote = Caption("");

        // ── Live strip ──
        _pathStrip = new PathStrip();

        // ── Preset and route ──
        _pathWavePreset = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var p in PathPresets.Waves) _pathWavePreset.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p });
        _pathWavePreset.Items.Add(new ComboBoxItem { Content = "Custom", Tag = null });
        _pathWavePreset.SelectionChanged += OnPathWavePresetChanged;
        _pathRefresh.Add(() =>
        {
            var match = PathPresets.MatchingWave(_path);
            _pathWavePreset.SelectedIndex = match is null ? PathPresets.Waves.Count : PathPresets.Waves.ToList().IndexOf(match);
        });

        _pathGeometry = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var g in PathPresets.All) _pathGeometry.Items.Add(new ComboBoxItem { Content = g.Label, Tag = g });
        _pathGeometry.Items.Add(new ComboBoxItem { Content = "Custom", Tag = null });
        _pathGeometry.SelectionChanged += OnPathGeometryChanged;

        _pathFlip = new CheckBox { Content = "Bar flipped", MinWidth = 0 };
        _pathFlip.Checked   += OnPathFlipChanged;
        _pathFlip.Unchecked += OnPathFlipChanged;
        ToolTipService.SetToolTip(_pathFlip, "Reads the Pixel Bar's zones the other way round inside the route. For a bar whose zone 1 turns out to be the end nearer the other wall.");

        _pathRoute = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        _pathRoute.Foreground = Aurora.UI.Themes.AuroraTheme.GetBrush("AuroraBrush.Text");
        _pathRoute.Opacity = 0.85;

        _pathRefresh.Add(() =>
        {
            var id = PathPresets.Identify(_path.Path);
            _pathGeometry.SelectedIndex = id is null ? PathPresets.All.Count : PathPresets.All.ToList().IndexOf(id.Value.Preset);
            _pathFlip.IsChecked = id?.Flipped ?? false;
            _pathFlip.IsEnabled = id is { Preset.HasBar: true };   // a custom route or one with no bar has nothing to flip
            _pathRoute.Text = RouteText(_path.Path);
        });

        var routeRow = new Grid { ColumnSpacing = 12 };
        routeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        routeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_pathFlip, 1);
        routeRow.Children.Add(_pathRoute);
        routeRow.Children.Add(_pathFlip);

        var presetGroup = new StackPanel { Spacing = 8 };
        presetGroup.Children.Add(Pair(Row("Preset", _pathWavePreset), Row("Path", _pathGeometry)));
        presetGroup.Children.Add(routeRow);

        // ── Gesture ──
        var gesture = PathSegments("Gesture", PathGestures, s => s.Gesture.ToString(),
            (s, tag) => s with { Gesture = Enum.Parse<PathGesture>(tag) }, out _pathGestureButtons);

        // Wave: a direction, and whether it wraps. (Wrap is disabled and shown off for a ping-pong: it turns instead.)
        var direction = PathSegments("Direction", PbDirections, s => s.Direction.ToString(),
            (s, tag) => s with { Direction = Enum.Parse<ProgressionMode>(tag) }, out _);
        _pathWrap = _pathRows.Check("Wrap", s => s.Wrap && s.Direction != ProgressionMode.PingPong, (s, on) => s with { Wrap = on });
        _pathWrap.MinWidth = 0;
        _pathRefresh.Add(() => _pathWrap.IsEnabled = _path.Direction != ProgressionMode.PingPong);
        var wrapHost = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        wrapHost.Children.Add(_pathWrap);
        var dirRow = new Grid { ColumnSpacing = 12 };
        dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(wrapHost, 1);
        dirRow.Children.Add(direction);
        dirRow.Children.Add(wrapHost);
        _pathWavePanel = dirRow;

        // Converge / Diverge: the only choice is whether it turns round at the end and goes back.
        _pathBackAndForth = _pathRows.Check("Back and forth", s => s.Direction == ProgressionMode.PingPong,
            (s, on) => s with { Direction = on ? ProgressionMode.PingPong : ProgressionMode.Forward });
        _pathSymmetricPanel = _pathBackAndForth;

        // Call & Response: who calls, how the answer comes, the silence between, and the two voices.
        var caller = PathSegments("Calls from", [("Start", nameof(ProgressionMode.Forward)), ("End", nameof(ProgressionMode.Reverse))],
            s => s.Direction == ProgressionMode.Reverse ? nameof(ProgressionMode.Reverse) : nameof(ProgressionMode.Forward),
            (s, tag) => s with { Direction = Enum.Parse<ProgressionMode>(tag) }, out _);
        var order = PathSegments("Answer", [("Sequential", nameof(CallResponseOrder.Sequential)), ("Alternating", nameof(CallResponseOrder.Alternating))],
            s => s.ResponseOrder.ToString(), (s, tag) => s with { ResponseOrder = Enum.Parse<CallResponseOrder>(tag) }, out _);
        ToolTipService.SetToolTip(order, "Sequential: the answering half sweeps in after the call has swept. Alternating: each half lights as one block, taking turns.");
        var delay = _pathRows.SliderRow("Silence between", 0, 8, 1, s => s.ResponseDelay, (s, v) => s with { ResponseDelay = (int)v },
            v => v < 1 ? "none" : $"{(int)v} step{((int)v == 1 ? "" : "s")}", compact: true);
        var level = _pathRows.SliderRow("Answer level", 0, 100, 5, s => s.ResponseLevel * 100.0, (s, v) => s with { ResponseLevel = (float)(v / 100.0) },
            v => $"{(int)v}%", compact: true);
        var callRole = PathSegments("Call", PathRoles, s => s.CallRole.ToString(), (s, tag) => s with { CallRole = Enum.Parse<PaletteRole>(tag) }, out _);
        var answerRole = PathSegments("Reply", PathRoles, s => s.ResponseRole.ToString(), (s, tag) => s with { ResponseRole = Enum.Parse<PaletteRole>(tag) }, out _);
        _pathCallPanel = new StackPanel { Spacing = 8, Children = { Pair(caller, order), Pair(delay, level), Pair(callRole, answerRole) } };

        // Shared by every gesture.
        var width = _pathRows.SliderRow("Width", 1, 10, 1, s => s.Width, (s, v) => s with { Width = (int)v },
            v => $"{(int)v} {Unit(v)}", compact: true);
        var tail = _pathRows.SliderRow("Tail", 0, 10, 1, s => s.Tail, (s, v) => s with { Tail = (int)v },
            v => v < 1 ? "none" : $"{(int)v} {Unit(v)}", compact: true);
        _pathWidthSlider = FindSlider(width);
        _pathTailSlider  = FindSlider(tail);
        _pathRefresh.Add(() =>
        {
            // Never offer more than the route has: the engine clamps to it, so a longer value would only be a lie on screen.
            double max = Math.Max(1, _path.Path.Nodes.Count);
            if (_pathWidthSlider is not null) _pathWidthSlider.Maximum = max;
            if (_pathTailSlider is not null)  _pathTailSlider.Maximum  = max;
        });

        var motion = PathSegments("Motion", [("Smooth", nameof(PixelBarMotion.Smooth)), ("Stepped", nameof(PixelBarMotion.Stepped))],
            s => s.Motion.ToString(), (s, tag) => s with { Motion = Enum.Parse<PixelBarMotion>(tag) }, out _);
        var background = PathSegments("Between", [("Floor", nameof(PathBackground.Floor)), ("Dark", nameof(PathBackground.Dark))],
            s => s.Background.ToString(), (s, tag) => s with { Background = Enum.Parse<PathBackground>(tag) }, out _);
        ToolTipService.SetToolTip(background,
            "Floor: an unlit wash rests at Stage's Min and a bar zone on its Base. Dark: an unlit wash goes off and a bar zone goes black — use it when Stage's band is flat.");

        var gestureGroup = Group("Gesture", gesture, _pathWavePanel, _pathSymmetricPanel, _pathCallPanel, Pair(width, tail), Pair(motion, background));

        // ── Timing ──
        var timing = PathSegments("Step is", [("Beats", nameof(MotionTimingMode.Beat)), ("Bars", nameof(MotionTimingMode.BarSync)), ("Seconds", nameof(MotionTimingMode.Timer))],
            s => s.Timing.ToString(), (s, tag) => s with { Timing = Enum.Parse<MotionTimingMode>(tag) }, out _);
        _pathBeats = PathSegments("Beats per step", [("1", nameof(ChaseStepBeats.One)), ("2", nameof(ChaseStepBeats.Two)), ("4", nameof(ChaseStepBeats.Four))],
            s => s.StepBeats.ToString(), (s, tag) => s with { StepBeats = Enum.Parse<ChaseStepBeats>(tag) }, out _);
        _pathBars = _pathRows.SliderRow("Bars per step", 1, 8, 1, s => s.StepBars, (s, v) => s with { StepBars = (int)v }, v => $"{(int)v}", compact: true);
        _pathSeconds = _pathRows.SliderRow("Seconds per step", 0.25, 4, 0.25, s => s.StepSeconds, (s, v) => s with { StepSeconds = (float)v }, v => $"{v:0.00}s", compact: true);
        var step = new Grid();
        step.Children.Add(_pathBeats);
        step.Children.Add(_pathBars);
        step.Children.Add(_pathSeconds);

        _pathAligned = _pathRows.Check("On the bar line", s => s.BarAligned, (s, on) => s with { BarAligned = on });
        _pathAligned.MinWidth = 0;
        ToolTipService.SetToolTip(_pathAligned, "Steps land on beat 1 of the bar, and every Beats-per-step beats from there, instead of counting from wherever the wave started. Without a beat lock it keeps time at the last tempo heard.");
        var clock = Group("Timing", Pair(timing, step), _pathAligned);

        // ── Colour (not for call and response: its two voices take a role each) ──
        var mode = PathSegments("Colour", [("One colour", nameof(PathColourMode.Fixed)), ("Gradient", nameof(PathColourMode.Gradient))],
            s => s.ColourMode.ToString(), (s, tag) => s with { ColourMode = Enum.Parse<PathColourMode>(tag) }, out _);
        _pathFixedColour = PathSegments("Role", PathRoles, s => s.ColourA.ToString(),
            (s, tag) => s with { ColourA = Enum.Parse<PaletteRole>(tag) }, out _);
        var from = PathSegments("From", PathRoles, s => s.ColourA.ToString(),
            (s, tag) => s with { ColourA = Enum.Parse<PaletteRole>(tag) }, out _);
        var to = PathSegments("To", PathRoles, s => s.ColourB.ToString(),
            (s, tag) => s with { ColourB = Enum.Parse<PaletteRole>(tag) }, out _);
        _pathThrough = PathSegments("Through", PathRolesOptional, s => s.ColourC is { } c ? c.ToString() : "None",
            (s, tag) => s with { ColourC = tag == "None" ? null : Enum.Parse<PaletteRole>(tag) }, out _);
        var blend = PathSegments("Blend", [("HSV", nameof(PixelBarBlend.Hsv)), ("RGB", nameof(PixelBarBlend.Rgb))],
            s => s.ColourBlend.ToString(), (s, tag) => s with { ColourBlend = Enum.Parse<PixelBarBlend>(tag) }, out _);
        _pathRate = _pathRows.SliderRow("Travel", -2, 2, 0.25, s => s.ColourRate, (s, v) => s with { ColourRate = (float)v },
            v => v == 0 ? "stays put" : v == 1 ? "with the light" : v < 0 ? $"against ×{-v:0.##}" : $"×{v:0.##} of the light", compact: true);
        ToolTipService.SetToolTip(_pathRate, "How fast the colours follow the moving light. Stays put: a fixed gradient the light moves across. With the light: the colours ride it.");

        _pathGradient = new StackPanel { Spacing = 8, Children = { Pair(from, to), Pair(_pathThrough, blend), _pathRate } };
        _pathColourGroup = Group("Colour", mode, _pathFixedColour, _pathGradient);

        _pathBody = new StackPanel { Spacing = 10 };
        _pathBody.Children.Add(presetGroup);
        _pathBody.Children.Add(gestureGroup);
        _pathBody.Children.Add(clock);
        _pathBody.Children.Add(_pathColourGroup);

        PathPanel.Children.Add(header);
        PathPanel.Children.Add(_pathOwnedNote);
        PathPanel.Children.Add(_pathStrip);
        PathPanel.Children.Add(_pathBody);

        // Notices in the editors the path takes over from. Hidden unless the path owns what they edit.
        _washOwnedNotice = Caption("");
        _washOwnedNotice.Visibility = Visibility.Collapsed;
        WashHost.Children.Insert(0, _washOwnedNotice);

        _pbOwnedNotice = Caption("");
        _pbOwnedNotice.Visibility = Visibility.Collapsed;
        if (PixelBarSection.Children.Count > 0) PixelBarSection.Children.Insert(0, _pbOwnedNotice);
        _pbAnimationGroup = PixelBarSection.Children.OfType<FrameworkElement>().LastOrDefault();
    }

    // ── Row helpers ──────────────────────────────────────────────────────────

    /// <summary>A segmented row whose active button is read from, and whose clicks are written to, the path settings.</summary>
    private StackPanel PathSegments(
        string label, (string Label, string Tag)[] items,
        Func<PathChoreographySettings, string> read, Func<PathChoreographySettings, string, PathChoreographySettings> write,
        out List<Button> buttons)
    {
        var host = new StackPanel { Orientation = Orientation.Horizontal };
        var made = BuildSegments(host, items, (sender, _) =>
        {
            if (sender is Button { Tag: string tag }) EditPath(s => write(s, tag));
        });
        _pathRefresh.Add(() => SetActive(made, read(_path)));
        buttons = made;
        return Row(label, host);
    }

    /// <summary>The slider inside a <see cref="MotionRows{T}.SliderRow"/>, wherever the row nests it.</summary>
    private static Slider? FindSlider(DependencyObject root)
    {
        if (root is Slider s) return s;
        int n = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        if (n > 0)
            for (int i = 0; i < n; i++)
                if (FindSlider(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        if (root is Panel panel)
            foreach (var child in panel.Children)
                if (FindSlider(child) is { } found) return found;
        return null;
    }

    /// <summary>What a unit of width or tail is for the gesture on screen.</summary>
    private string Unit(double value) => (_path.Gesture, (int)value == 1) switch
    {
        (PathGesture.Converge or PathGesture.Diverge, true)  => "ring",
        (PathGesture.Converge or PathGesture.Diverge, false) => "rings",
        (PathGesture.CallResponse, true)                     => "step",
        (PathGesture.CallResponse, false)                    => "steps",
        (_, true)                                            => "node",
        _                                                    => "nodes",
    };

    /// <summary>"WL → PB1 → … → PB8 → WR": the route as the engine will walk it.</summary>
    private static string RouteText(PathGeometry g) =>
        string.Join(" → ", g.Nodes.Select(n => n.Zone is { } z ? $"PB{z + 1}" : n.Fixture));

    // ── Loading, editing ─────────────────────────────────────────────────────

    private void LoadPath(PathChoreographySettings? settings)
    {
        _pathEnabled = settings is not null;
        _pathEnabledBox.IsChecked = _pathEnabled;

        // Unticking Enabled keeps the editor's settings (no load happens); loading a profile that has no path starts from the default wave,
        // so nothing edited under a previous profile leaks into this one.
        _path = settings ?? PathPresets.CurtainForward.Settings;
        RefreshPathControls();
    }

    private void RefreshPathControls()
    {
        bool wasLoading = _loading;
        _loading = true;

        _pathEnabledBox.IsChecked = _pathEnabled;
        foreach (var refresh in _pathRefresh) refresh();
        UpdatePathVisibility();
        UpdatePathOwnership();

        _loading = wasLoading;
    }

    private void EditPath(Func<PathChoreographySettings, PathChoreographySettings> edit)
    {
        if (_loading) return;

        // Settings are immutable records: an edit builds a new one, so no catalog profile instance is ever touched.
        _path = edit(_path);

        RefreshPathControls();   // one edit can change others (a preset, a combination the engine normalises)
        NotifyChanged();
    }

    private void OnPathEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _pathEnabled = _pathEnabledBox.IsChecked == true;
        RefreshPathControls();
        NotifyChanged();
    }

    private void OnChoreoTargetClick(object sender, RoutedEventArgs e)
    {
        // A view switch only: it builds no profile, raises no change and touches neither target's settings.
        if (sender is not Button { Tag: string target } || target == _choreoTarget) return;

        _choreoTarget = target;
        SetActive(_choreoTargetButtons, target);
        SpiderChoreoPanel.Visibility = target == ChoreoTargetSpiders ? Visibility.Visible : Visibility.Collapsed;
        PathPanel.Visibility         = target == ChoreoTargetPath ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPathWavePresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _pathWavePreset.SelectedItem is not ComboBoxItem item) return;

        // A preset is the gesture's behaviour; the route already chosen stays. Nothing else in the Motion profile is read or written.
        if (item.Tag is PathWavePreset preset) EditPath(s => preset.Settings with { Path = s.Path });
        else RefreshPathControls();   // "Custom" is a state, not a choice: put the real match back
    }

    private void OnPathGeometryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _pathGeometry.SelectedItem is not ComboBoxItem item) return;

        // A new route keeps the bar's orientation the operator had chosen.
        if (item.Tag is PathGeometry geometry)
        {
            bool flipped = PathPresets.Identify(_path.Path) is { Flipped: true };
            EditPath(s => s with { Path = flipped && geometry.HasBar ? geometry.BarFlipped() : geometry });
        }
        else RefreshPathControls();
    }

    private void OnPathFlipChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || PathPresets.Identify(_path.Path) is not { } id) return;
        bool flip = _pathFlip.IsChecked == true;
        EditPath(s => s with { Path = flip ? id.Preset.BarFlipped() : id.Preset });
    }

    /// <summary>Shows only the controls that mean something for the configuration on screen.</summary>
    private void UpdatePathVisibility()
    {
        static Visibility V(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
        if (_pathBody is null) return;

        _pathBody.Opacity = _pathEnabled ? 1.0 : 0.45;
        _pathBody.IsHitTestVisible = _pathEnabled;

        var g = _path.Gesture;
        _pathWavePanel!.Visibility      = V(g == PathGesture.Wave);
        _pathSymmetricPanel!.Visibility = V(g is PathGesture.Converge or PathGesture.Diverge);
        _pathCallPanel!.Visibility      = V(g == PathGesture.CallResponse);
        _pathColourGroup!.Visibility    = V(g != PathGesture.CallResponse);

        _pathBeats!.Visibility   = V(_path.Timing == MotionTimingMode.Beat);
        _pathBars!.Visibility    = V(_path.Timing == MotionTimingMode.BarSync);
        _pathSeconds!.Visibility = V(_path.Timing == MotionTimingMode.Timer);
        _pathAligned.Visibility  = V(_path.Timing == MotionTimingMode.Beat);

        bool gradient = _path.ColourMode == PathColourMode.Gradient;
        _pathFixedColour!.Visibility = V(!gradient);
        _pathGradient!.Visibility    = V(gradient);
    }

    /// <summary>
    /// Says, in the editors the path takes over from, that it has. The Washes and Pixel Bar settings are kept untouched and come
    /// back the moment the path is switched off; they simply do nothing for the fixtures the path names.
    /// </summary>
    private void UpdatePathOwnership()
    {
        static Visibility V(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
        if (_pathOwnedNote is null) return;

        var washes = _path.Path.Nodes.Where(n => n.Zone is null).Select(n => n.Fixture).ToList();
        bool bar   = _path.Path.HasBar;

        string owns = washes.Count > 0 && bar ? $"{string.Join(", ", washes)} and the Pixel Bar's zones"
                    : washes.Count > 0        ? string.Join(", ", washes)
                    : "the Pixel Bar's zones";
        _pathOwnedNote.Text = _pathEnabled
            ? $"While on, this owns {owns}. {(washes.Count > 0 ? "The wash choreography skips those washes. " : "")}{(bar ? "The bar's Animation does not run; its Base still draws. " : "")}Stage still decides what is lit and how bright."
            : "Off: Motion does not author this. The settings below are kept.";

        bool washOverlap = _pathEnabled && _washEnabled && _wash.Fixtures.Any(washes.Contains);
        if (_washOwnedNotice is not null)
        {
            _washOwnedNotice.Visibility = V(washOverlap);
            _washOwnedNotice.Text = $"Spatial Path owns {string.Join(", ", _wash.Fixtures.Where(washes.Contains))} while it is on — this choreography skips them. Its settings are kept.";
        }

        bool barOwned = _pathEnabled && bar;
        if (_pbOwnedNotice is not null)
        {
            _pbOwnedNotice.Visibility = V(barOwned);
            _pbOwnedNotice.Text = "Spatial Path owns the bar's zones while it is on — the Animation below is not running. The Base still draws under the light. Its settings are kept.";
        }
        if (_pbAnimationGroup is not null)
        {
            _pbAnimationGroup.IsHitTestVisible = !barOwned;
            _pbAnimationGroup.Opacity          = barOwned ? 0.35 : 1.0;
        }
    }

    /// <summary>
    /// Draws the engine's latest path output into the strip. Called from Studio's preview tick with
    /// <see cref="ShowStatus.Path"/>; does nothing while the Spatial Path editor is not on screen.
    /// </summary>
    internal void UpdatePathPreview(PathDiagnostics? diagnostics)
    {
        if (_pathStrip is null || _choreoTarget != ChoreoTargetPath || CardChoreography.Visibility != Visibility.Visible) return;
        _pathStrip.Update(diagnostics);
    }
}
