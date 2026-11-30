using Aurora.Show;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static Aurora.UI.Controls.Show.MotionUi;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// The Pixel Bar half of Motion → Lenses: the bar's eight zones are authored like eight lenses — a Base, an
/// optional Animation over it, and the clock that drives the animation. Which fixture family is on screen is the
/// Lenses card's target selector; switching it changes only what is shown and builds no profile. The Spider editor
/// next to it is untouched, and the bar's settings sit in the same Motion profile as the Spider's, independent of
/// them. Built from the shared row helpers, like the Washes card, in pairs so the whole editor fits the panel.
/// </summary>
internal sealed partial class MotionEngineControl
{
    private const string TargetSpiders = "Spiders";
    private const string TargetPixelBar = "PixelBar";

    private string _lensTarget = TargetSpiders;
    private List<Button> _lensTargetButtons = [];

    private bool _pixelBarEnabled;
    private PixelBarSettings _pixelBar = new();

    // What "Animate" brings back when it is ticked again, so unticking and re-ticking keeps the shape and timing.
    private PixelBarAnimation _pixelBarLastAnimation = PixelBarPresets.Chase.Animation;

    private readonly List<Action> _pixelBarRefresh = [];
    private MotionRows<PixelBarSettings> _pixelBarRows = null!;

    private ComboBox _pbPreset = null!, _pbOrder = null!;
    private List<Button> _pbDirection = [];

    // Pieces whose visibility depends on the configuration (see UpdatePixelBarVisibility).
    private FrameworkElement? _pbBlend, _pbSolidColour, _pbFromTo, _pbThen, _pbSpreadDrift, _pbDriftDirection, _pbLevel, _pbBaseBody;
    private FrameworkElement? _pbAnimationBody, _pbHeads, _pbDirectionRow, _pbOpposed, _pbBeats, _pbBars, _pbSeconds;

    private static readonly (string Label, string Tag)[] PbSources =
        [("Off", nameof(PixelBarBaseSource.Off)), ("Solid", nameof(PixelBarBaseSource.Solid)), ("Gradient", nameof(PixelBarBaseSource.Gradient))];

    private static readonly (string Label, string Tag)[] PbRolesWithStage =
        [("Stage's", "Stage"), ("Primary", nameof(PaletteRole.Primary)), ("Secondary", nameof(PaletteRole.Secondary)), ("Accent", nameof(PaletteRole.Accent))];

    private static readonly (string Label, string Tag)[] PbRoles =
        [("Primary", nameof(PaletteRole.Primary)), ("Secondary", nameof(PaletteRole.Secondary)), ("Accent", nameof(PaletteRole.Accent))];

    private static readonly (string Label, string Tag)[] PbRolesOptional =
        [("None", "None"), ("Primary", nameof(PaletteRole.Primary)), ("Secondary", nameof(PaletteRole.Secondary)), ("Accent", nameof(PaletteRole.Accent))];

    private static readonly (string Label, string Tag)[] PbDirections =
        [("→", nameof(ProgressionMode.Forward)), ("←", nameof(ProgressionMode.Reverse)), ("↔", nameof(ProgressionMode.PingPong))];

    private static readonly (string Label, string Tag)[] PbOrders =
    [
        ("Sequential",       nameof(PixelBarOrder.Sequential)),
        ("Random",           nameof(PixelBarOrder.Random)),
        ("Random walk",      nameof(PixelBarOrder.RandomWalk)),
        ("Shuffle",          nameof(PixelBarOrder.Shuffle)),
        ("Alternating ends", nameof(PixelBarOrder.AlternatingEnds)),
    ];

    private PixelBarAnimation PbAnim => _pixelBar.Animation ?? _pixelBarLastAnimation;

    private void BuildPixelBarUi(bool rigHasBar)
    {
        _pixelBarRows = new MotionRows<PixelBarSettings>(() => _loading, () => _pixelBar, EditPixelBar, _pixelBarRefresh);

        _lensTargetButtons = BuildSegments(LensTargetHost, [("Spiders", TargetSpiders), ("Pixel Bar", TargetPixelBar)], OnLensTargetClick);
        SetActive(_lensTargetButtons, _lensTarget);
        LensTargetHost.Visibility = rigHasBar ? Visibility.Visible : Visibility.Collapsed;

        PixelBarSection.Children.Add(BuildPixelBarBase());
        PixelBarSection.Children.Add(BuildPixelBarAnimation());
    }

    // ── Base ─────────────────────────────────────────────────────────────────

    private StackPanel BuildPixelBarBase()
    {
        var source = SegmentRow("Source", PbSources,
            s => s.Base.Source.ToString(),
            (s, tag) => s with { Base = s.Base with { Source = Enum.Parse<PixelBarBaseSource>(tag) } });

        _pbBlend = SegmentRow("Blend", [("HSV", nameof(PixelBarBlend.Hsv)), ("RGB", nameof(PixelBarBlend.Rgb))],
            s => s.Base.Blend.ToString(),
            (s, tag) => s with { Base = s.Base with { Blend = Enum.Parse<PixelBarBlend>(tag) } });

        // A Solid base's colour and a Gradient's first anchor are the same field (RoleA); each has its own buttons.
        _pbSolidColour = SegmentRow("Colour", PbRolesWithStage,
            s => RoleTag(s.Base.RoleA),
            (s, tag) => s with { Base = s.Base with { RoleA = ParseRole(tag) } });

        var from = SegmentRow("From", PbRolesWithStage,
            s => RoleTag(s.Base.RoleA),
            (s, tag) => s with { Base = s.Base with { RoleA = ParseRole(tag) } });
        var to = SegmentRow("To", PbRoles,
            s => s.Base.RoleB.ToString(),
            (s, tag) => s with { Base = s.Base with { RoleB = Enum.Parse<PaletteRole>(tag) } });
        _pbFromTo = Pair(from, to);

        _pbThen = SegmentRow("Through", PbRolesOptional,
            s => s.Base.RoleC is { } c ? c.ToString() : "None",
            (s, tag) => s with { Base = s.Base with { RoleC = tag == "None" ? null : Enum.Parse<PaletteRole>(tag) } });

        _pbLevel = _pixelBarRows.SliderRow("Level", 0, 100, 5,
            s => s.Base.Level * 100.0, (s, v) => s with { Base = s.Base with { Level = (float)(v / 100.0) } },
            v => $"{(int)v}%", compact: true);

        var spread = _pixelBarRows.SliderRow("Spread", 0, 16, 1,
            s => s.Base.SpreadZones, (s, v) => s with { Base = s.Base with { SpreadZones = (float)v } },
            v => v < 1 ? "one colour" : $"{(int)v} zones", compact: true);
        var drift = _pixelBarRows.SliderRow("Drift", 0, 60, 1,
            s => s.Base.DriftSeconds, (s, v) => s with { Base = s.Base with { DriftSeconds = (float)v } },
            v => v < 1 ? "static" : $"{(int)v} s / cycle", compact: true);
        _pbSpreadDrift = Pair(spread, drift);

        _pbDriftDirection = SegmentRow("Drift direction", PbDirections,
            s => s.Base.DriftDirection.ToString(),
            (s, tag) => s with { Base = s.Base with { DriftDirection = Enum.Parse<ProgressionMode>(tag) } });

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(_pbSolidColour);
        body.Children.Add(_pbFromTo);
        body.Children.Add(Pair(_pbThen, _pbLevel));
        body.Children.Add(_pbSpreadDrift);
        body.Children.Add(_pbDriftDirection);
        _pbBaseBody = body;

        return Group("Base", Pair(source, _pbBlend), body);
    }

    // ── Animation ────────────────────────────────────────────────────────────
    //
    // Two switches, kept apart on purpose. The card header's Enabled decides whether Motion authors the bar at all
    // (off: Stage's normal solid colour stands). This section's Enabled decides whether an animation runs over the
    // Base (off: the Base alone). Neither touches the other's settings: turning the animation off keeps its shape and
    // timing for when it comes back, and turning the bar off keeps the Base and the animation both.

    private StackPanel BuildPixelBarAnimation()
    {
        var enabled = _pixelBarRows.Check("Enabled",
            s => s.Animation is not null,
            (s, on) => s with { Animation = on ? _pixelBarLastAnimation : null });

        // ── Pattern ──
        _pbPreset = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var preset in PixelBarPresets.All)
            _pbPreset.Items.Add(new ComboBoxItem { Content = preset.Name, Tag = preset });
        _pbPreset.Items.Add(new ComboBoxItem { Content = "Custom", Tag = null });
        _pbPreset.SelectionChanged += OnPixelBarPresetChanged;
        _pixelBarRefresh.Add(() =>
        {
            var match = PixelBarPresetMatching.Find(PbAnim);
            _pbPreset.SelectedIndex = match is null ? PixelBarPresets.All.Count : PixelBarPresets.All.ToList().IndexOf(match);
        });

        _pbHeads = AnimSlider("Heads", 1, 4, 1, a => a.Heads, (a, v) => a with { Heads = (int)v }, v => $"{(int)v}");
        var width = AnimSlider("Width", 1, 8, 1, a => a.Width, (a, v) => a with { Width = (int)v }, v => $"{(int)v} zone{((int)v == 1 ? "" : "s")}");
        var decay = AnimSlider("Decay", 0, 8, 0.5, a => a.Decay, (a, v) => a with { Decay = (float)v }, v => v <= 0 ? "none" : $"{v:0.#} steps");
        var occupancy = SegmentRow("Occupancy",
            [("Head", nameof(PixelBarOccupancy.Head)), ("Build", nameof(PixelBarOccupancy.Build)), ("Build + release", nameof(PixelBarOccupancy.BuildRelease))],
            s => PbAnim.Occupancy.ToString(),
            (s, tag) => AnimEdit(s, a => a with { Occupancy = Enum.Parse<PixelBarOccupancy>(tag) }));

        var pattern = SubGroup("Pattern",
            Row("Preset", _pbPreset),
            Pair(_pbHeads, width),
            Pair(decay, occupancy));

        // ── Traversal ──
        _pbOrder = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (label, tag) in PbOrders) _pbOrder.Items.Add(new ComboBoxItem { Content = label, Tag = tag });
        _pbOrder.SelectionChanged += OnPixelBarOrderChanged;
        _pixelBarRefresh.Add(() =>
        {
            foreach (ComboBoxItem item in _pbOrder.Items)
                if ((string)item.Tag == PbAnim.Order.ToString()) _pbOrder.SelectedItem = item;
        });

        _pbDirectionRow = SegmentRow("Direction", PbDirections,
            s => PbAnim.Direction.ToString(),
            (s, tag) => AnimEdit(s, a => a with { Direction = Enum.Parse<ProgressionMode>(tag) }),
            out _pbDirection);

        var mirror = _pixelBarRows.Check("Mirror", s => PbAnim.Mirror, (s, on) => AnimEdit(s, a => a with { Mirror = on }));
        _pbOpposed = _pixelBarRows.Check("Opposed", s => PbAnim.Opposed, (s, on) => AnimEdit(s, a => a with { Opposed = on }));
        // Order | Direction | Mirror over Opposed: one row, so the traversal costs no more height than its widest control.
        var checks = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Bottom };
        mirror.MinWidth = 0;
        _pbOpposed.MinWidth = 0;
        checks.Children.Add(mirror);
        checks.Children.Add(_pbOpposed);

        var travRow = new Grid { ColumnSpacing = 12 };
        travRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        travRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        travRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var order = Row("Order", _pbOrder);
        Grid.SetColumn(_pbDirectionRow, 1);
        Grid.SetColumn(checks, 2);
        travRow.Children.Add(order);
        travRow.Children.Add(_pbDirectionRow);
        travRow.Children.Add(checks);

        var traversal = SubGroup("Traversal", travRow);

        // ── Appearance ──
        var colour = SegmentRow("Colour",
            [("Primary", nameof(PixelBarColour.Primary)), ("Secondary", nameof(PixelBarColour.Secondary)), ("Accent", nameof(PixelBarColour.Accent)), ("Dark", nameof(PixelBarColour.Dark))],
            s => PbAnim.Colour.ToString(),
            (s, tag) => AnimEdit(s, a => a with { Colour = Enum.Parse<PixelBarColour>(tag) }));
        var strength = AnimSlider("Strength", 0, 100, 5, a => a.Strength * 100.0, (a, v) => a with { Strength = (float)(v / 100.0) }, v => $"{(int)v}%");
        var motion = SegmentRow("Motion", [("Stepped", nameof(PixelBarMotion.Stepped)), ("Smooth", nameof(PixelBarMotion.Smooth))],
            s => PbAnim.Motion.ToString(),
            (s, tag) => AnimEdit(s, a => a with { Motion = Enum.Parse<PixelBarMotion>(tag) }));

        var appearance = SubGroup("Appearance",
            Pair(colour, strength),
            motion);

        // ── Timing ──
        var timing = SegmentRow("Step is", [("Beats", nameof(MotionTimingMode.Beat)), ("Bars", nameof(MotionTimingMode.BarSync)), ("Seconds", nameof(MotionTimingMode.Timer))],
            s => PbAnim.Timing.ToString(),
            (s, tag) => AnimEdit(s, a => a with { Timing = Enum.Parse<MotionTimingMode>(tag) }));

        _pbBeats = SegmentRow("Beats per step", [("1", nameof(ChaseStepBeats.One)), ("2", nameof(ChaseStepBeats.Two)), ("4", nameof(ChaseStepBeats.Four))],
            s => PbAnim.StepBeats.ToString(),
            (s, tag) => AnimEdit(s, a => a with { StepBeats = Enum.Parse<ChaseStepBeats>(tag) }));
        _pbBars = AnimSlider("Bars per step", 1, 8, 1, a => a.StepBars, (a, v) => a with { StepBars = (int)v }, v => $"{(int)v}");
        _pbSeconds = AnimSlider("Seconds per step", 0.25, 4, 0.25, a => a.StepSeconds, (a, v) => a with { StepSeconds = (float)v }, v => $"{v:0.00}s");

        var step = new Grid();
        step.Children.Add(_pbBeats);
        step.Children.Add(_pbBars);
        step.Children.Add(_pbSeconds);

        var clock = SubGroup("Timing", Pair(timing, step));

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(pattern);
        body.Children.Add(traversal);
        body.Children.Add(appearance);
        body.Children.Add(clock);
        _pbAnimationBody = body;

        ToolTipService.SetToolTip(enabled, "A moving pattern laid over the Base. Off keeps the Base alone and remembers the pattern.");
        return GroupWith("Animation", enabled, body);
    }

    // ── Row helpers ──────────────────────────────────────────────────────────

    /// <summary>A segmented row whose active button is read from, and whose clicks are written to, the settings record.</summary>
    private StackPanel SegmentRow(
        string label, (string Label, string Tag)[] items,
        Func<PixelBarSettings, string> read, Func<PixelBarSettings, string, PixelBarSettings> write) =>
        SegmentRow(label, items, read, write, out _);

    private StackPanel SegmentRow(
        string label, (string Label, string Tag)[] items,
        Func<PixelBarSettings, string> read, Func<PixelBarSettings, string, PixelBarSettings> write,
        out List<Button> buttons)
    {
        var host = new StackPanel { Orientation = Orientation.Horizontal };
        var made = BuildSegments(host, items, (sender, _) =>
        {
            if (sender is Button { Tag: string tag }) EditPixelBar(s => write(s, tag));
        });
        _pixelBarRefresh.Add(() => SetActive(made, read(_pixelBar)));
        buttons = made;
        return Row(label, host);
    }

    private StackPanel AnimSlider(string label, double min, double max, double step,
        Func<PixelBarAnimation, double> read, Func<PixelBarAnimation, double, PixelBarAnimation> write, Func<double, string> format) =>
        _pixelBarRows.SliderRow(label, min, max, step,
            s => read(PbAnim), (s, v) => AnimEdit(s, a => write(a, v)), format, compact: true);

    /// <summary>Applies an edit to the animation, creating it from the last-used one if the base was running alone.</summary>
    private PixelBarSettings AnimEdit(PixelBarSettings s, Func<PixelBarAnimation, PixelBarAnimation> edit) =>
        s with { Animation = edit(s.Animation ?? _pixelBarLastAnimation) };

    private static string RoleTag(PaletteRole? role) => role is { } r ? r.ToString() : "Stage";
    private static PaletteRole? ParseRole(string tag) => tag == "Stage" ? null : Enum.Parse<PaletteRole>(tag);

    // ── Loading, editing ─────────────────────────────────────────────────────

    private void LoadPixelBar(PixelBarSettings? settings)
    {
        _pixelBarEnabled = settings is not null;
        PixelBarEnabled.IsChecked = _pixelBarEnabled;
        PixelBarSection.Visibility = _pixelBarEnabled ? Visibility.Visible : Visibility.Collapsed;

        _pixelBar = settings ?? new PixelBarSettings();
        if (_pixelBar.Animation is { } animation) _pixelBarLastAnimation = animation;
        RefreshPixelBarControls();
    }

    private void RefreshPixelBarControls()
    {
        bool wasLoading = _loading;
        _loading = true;

        foreach (var refresh in _pixelBarRefresh) refresh();
        UpdatePixelBarVisibility();

        _loading = wasLoading;
    }

    private void EditPixelBar(Func<PixelBarSettings, PixelBarSettings> edit)
    {
        if (_loading) return;

        _pixelBar = edit(_pixelBar);
        if (_pixelBar.Animation is { } animation) _pixelBarLastAnimation = animation;

        // Re-read every control: one edit can change others (a preset, a rule that coerces a combination).
        RefreshPixelBarControls();
        NotifyChanged();
    }

    private void OnPixelBarEnabledChanged(object sender, RoutedEventArgs e)
    {
        _pixelBarEnabled = PixelBarEnabled.IsChecked == true;
        PixelBarSection.Visibility = _pixelBarEnabled ? Visibility.Visible : Visibility.Collapsed;
        NotifyChanged();
    }

    private void OnLensTargetClick(object sender, RoutedEventArgs e)
    {
        // A view switch only: it builds no profile, raises no change and touches neither target's settings.
        if (sender is not Button { Tag: string target } || target == _lensTarget) return;

        _lensTarget = target;
        SetActive(_lensTargetButtons, target);
        SpiderLensPanel.Visibility = target == TargetSpiders ? Visibility.Visible : Visibility.Collapsed;
        PixelBarPanel.Visibility   = target == TargetPixelBar ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPixelBarPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _pbPreset.SelectedItem is not ComboBoxItem item) return;

        if (item.Tag is PixelBarPreset preset)
            EditPixelBar(s => s with { Animation = PixelBarPresetMatching.Apply(preset, s.Animation ?? _pixelBarLastAnimation) });
        else
            RefreshPixelBarControls();   // "Custom" is a state, not a choice: put the real match back
    }

    private void OnPixelBarOrderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _pbOrder.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
        var order = Enum.Parse<PixelBarOrder>(tag);
        if (!PixelBarRules.AllowsOrder(PbAnim, order)) { RefreshPixelBarControls(); return; }
        EditPixelBar(s => AnimEdit(s, a => a with { Order = order }));
    }

    /// <summary>Shows only the controls that mean something for the configuration on screen.</summary>
    private void UpdatePixelBarVisibility()
    {
        static Visibility V(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
        if (_pbBaseBody is null || _pbAnimationBody is null) return;

        var baseLayer = _pixelBar.Base;
        bool solid = baseLayer.Source == PixelBarBaseSource.Solid;
        bool gradient = baseLayer.Source == PixelBarBaseSource.Gradient;
        bool lit = solid || gradient;

        _pbBlend!.Visibility          = V(gradient);
        _pbBaseBody.Visibility        = V(lit);
        _pbSolidColour!.Visibility    = V(solid);
        _pbFromTo!.Visibility         = V(gradient);
        _pbThen!.Visibility           = V(gradient);
        _pbSpreadDrift!.Visibility    = V(gradient);
        _pbDriftDirection!.Visibility = V(gradient && baseLayer.DriftSeconds > 0f);

        bool animated = _pixelBar.Animation is not null;
        var a = PbAnim;
        _pbAnimationBody.Visibility = V(animated);

        _pbHeads!.Visibility        = V(PixelBarRules.UsesHeads(a));
        _pbOpposed!.Visibility      = V(PixelBarRules.UsesOpposed(a));
        _pbDirectionRow!.Visibility = V(PixelBarRules.UsesDirection(a));
        foreach (var seg in _pbDirection)
        {
            bool allowed = (string)seg.Tag != nameof(ProgressionMode.PingPong) || PixelBarRules.AllowsPingPong(a);
            seg.IsHitTestVisible = allowed;
            seg.Opacity = allowed ? 1.0 : 0.3;
        }
        foreach (ComboBoxItem item in _pbOrder.Items)
            item.IsEnabled = PixelBarRules.AllowsOrder(a, Enum.Parse<PixelBarOrder>((string)item.Tag));

        _pbBeats!.Visibility   = V(a.Timing == MotionTimingMode.Beat);
        _pbBars!.Visibility    = V(a.Timing == MotionTimingMode.BarSync);
        _pbSeconds!.Visibility = V(a.Timing == MotionTimingMode.Timer);
    }
}
