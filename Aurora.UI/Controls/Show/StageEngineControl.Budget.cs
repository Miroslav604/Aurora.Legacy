using Aurora.Rig;
using Aurora.Show;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static Aurora.UI.Controls.Show.MotionUi;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// The Room Brightness Limit card. Stage owns the budget's configuration, so it is edited here with the
/// rest of the Stage profile; <c>ShowDirector</c> evaluates it. Everyday use is the enable box and one
/// slider; the weights live in a collapsed section, with a per-fixture override that reuses the fixture
/// chips already on this tab instead of a second selection control.
/// </summary>
internal sealed partial class StageEngineControl
{
    private readonly List<Action> _budgetRefresh = [];
    private MotionRows<RoomBrightnessBudget> _budgetRows = null!;

    private CheckBox _overrideBox = null!;
    private Slider _overrideSlider = null!;
    private TextBlock _overrideLabel = null!, _weightsReadout = null!;

    private RoomBrightnessBudget Budget => _current.Budget ?? new RoomBrightnessBudget();

    private void BuildBudgetUi()
    {
        _budgetRows = new MotionRows<RoomBrightnessBudget>(() => _loading, () => Budget, EditBudget, _budgetRefresh);

        BudgetHost.Children.Add(_budgetRows.SliderRow(
            "Maximum combined brightness", 0, 100, 1,
            b => b.MaxBrightness * 100, (b, v) => b with { MaxBrightness = (float)(v / 100) },
            v => $"{(int)v}% of the whole rig at full white"));

        // Weights: provisional placeholders, collapsed so the normal Stage workflow stays uncluttered.
        var weights = new StackPanel { Spacing = 8 };
        weights.Children.Add(Caption("How much of the room's light each kind of fixture accounts for at full white. Placeholders until measured on the rig."));
        weights.Children.Add(_budgetRows.SliderRow("Wash", 0, 3, 0.1, b => b.WashWeight, (b, v) => b with { WashWeight = (float)v }, v => $"{v:0.0}"));
        weights.Children.Add(_budgetRows.SliderRow("Spot", 0, 3, 0.1, b => b.SpotWeight, (b, v) => b with { SpotWeight = (float)v }, v => $"{v:0.0}"));
        weights.Children.Add(_budgetRows.SliderRow("Spider", 0, 3, 0.1, b => b.SpiderWeight, (b, v) => b with { SpiderWeight = (float)v }, v => $"{v:0.0}"));
        weights.Children.Add(_budgetRows.SliderRow("Pixel Bar", 0, 4, 0.1, b => b.PixelBarWeight, (b, v) => b with { PixelBarWeight = (float)v }, v => $"{v:0.0}"));
        weights.Children.Add(_budgetRows.SliderRow("UV (share of a wash or the bar)", 0, 1, 0.05, b => b.UvWeight, (b, v) => b with { UvWeight = (float)v }, v => $"{(int)(v * 100)}%"));
        weights.Children.Add(_budgetRows.SliderRow("Easing back (seconds)", 0, 2, 0.05, b => b.ReleaseSeconds, (b, v) => b with { ReleaseSeconds = (float)v }, v => $"{v:0.00}s"));
        weights.Children.Add(Caption("How long the limit takes to ease off after it has acted, so a fixture switching off does not make the rest leap brighter. Reducing is always immediate."));

        // Per-fixture override for whatever is selected in the chips above.
        _overrideLabel  = Label("Selected fixtures");
        _overrideBox    = new CheckBox { Content = "Override the family weight" };
        _overrideSlider = new Slider { Minimum = 0, Maximum = 3, StepFrequency = 0.1 };
        _overrideBox.Checked      += (_, _) => OnOverrideChanged();
        _overrideBox.Unchecked    += (_, _) => OnOverrideChanged();
        _overrideSlider.ValueChanged += (_, _) => OnOverrideChanged();
        weights.Children.Add(_overrideLabel);
        weights.Children.Add(_overrideBox);
        weights.Children.Add(_overrideSlider);

        _weightsReadout = new TextBlock
        {
            FontSize = 10, TextWrapping = TextWrapping.Wrap, Opacity = 0.75,
            Foreground = Aurora.UI.Themes.AuroraTheme.GetBrush("AuroraBrush.Text"),
        };
        weights.Children.Add(_weightsReadout);

        BudgetHost.Children.Add(Section("Contribution weights (provisional)", weights, expanded: false));
    }

    private void EditBudget(Func<RoomBrightnessBudget, RoomBrightnessBudget> edit)
    {
        if (_loading) return;

        _current = _current with { Name = "", DisplayName = "", Description = "", Budget = edit(Budget) };
        ClearProfilePickerIfCustom();
        ReflectInPicker(_current);
        ProfileChanged?.Invoke(_current);
        RefreshWeightsReadout();
    }

    private void RefreshBudgetUi()
    {
        bool wasLoading = _loading;
        _loading = true;

        BudgetEnabled.IsChecked    = Budget.Enabled;
        BudgetSection.Visibility   = Budget.Enabled ? Visibility.Visible : Visibility.Collapsed;
        foreach (var refresh in _budgetRefresh) refresh();
        RefreshOverrideRow();
        RefreshWeightsReadout();

        _loading = wasLoading;
    }

    private void RefreshOverrideRowForSelection()
    {
        if (_overrideBox is null) return;

        bool wasLoading = _loading;
        _loading = true;
        RefreshOverrideRow();
        _loading = wasLoading;
    }

    private void OnBudgetEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        bool enabled = BudgetEnabled.IsChecked == true;
        BudgetSection.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        EditBudget(b => b with { Enabled = enabled });
    }

    // ── Per-fixture weight override, on the fixtures selected in the chips ───

    private void RefreshOverrideRow()
    {
        var governed = _selected.Where(RoomBrightnessModel.Governs).ToList();
        _overrideBox.IsEnabled = _overrideSlider.IsEnabled = governed.Count > 0;

        _overrideLabel.Text = governed.Count switch
        {
            0 => "Select fixtures on the Fixtures tab to give them their own weight",
            1 => $"Weight for {governed[0].Name}",
            _ => $"Weight for {governed[0].Name} (+{governed.Count - 1} more)",
        };

        if (governed.Count == 0)
        {
            _overrideBox.IsChecked = false;
            return;
        }

        bool overridden = governed.All(f => Budget.FixtureWeights.ContainsKey(f.Name));
        _overrideBox.IsChecked = overridden;
        _overrideSlider.Value  = RoomBrightnessModel.WeightOf(governed[0], Budget);
    }

    private void OnOverrideChanged()
    {
        if (_loading) return;

        var governed = _selected.Where(RoomBrightnessModel.Governs).ToList();
        if (governed.Count == 0) return;

        bool on = _overrideBox.IsChecked == true;
        float weight = (float)_overrideSlider.Value;

        EditBudget(b =>
        {
            var weights = new Dictionary<string, float>(b.FixtureWeights);
            foreach (var fixture in governed)
            {
                if (on) weights[fixture.Name] = weight;
                else    weights.Remove(fixture.Name);
            }
            return b with { FixtureWeights = weights };
        });
    }

    /// <summary>Every governed fixture's effective weight, with an asterisk where it is a per-fixture override.</summary>
    private void RefreshWeightsReadout()
    {
        if (_weightsReadout is null) return;

        _weightsReadout.Text = "Effective weights: " + string.Join(" · ", _allFixtures
            .Where(RoomBrightnessModel.Governs)
            .Select(f => $"{f.Name} {RoomBrightnessModel.WeightOf(f, Budget):0.0}{(Budget.FixtureWeights.ContainsKey(f.Name) ? "*" : "")}")) +
            (Budget.FixtureWeights.Count > 0 ? "   (* = per-fixture override)" : "");
    }

    // ── Live readout ─────────────────────────────────────────────────────────

    /// <summary>
    /// Shows what the rig is doing against the limit right now — the estimate before the budget acted, and
    /// whether it is reducing anything — which is what tuning the limit by eye and ear needs.
    /// </summary>
    internal void UpdateBudgetReadout(float estimate, float scale)
    {
        if (!Budget.Enabled) return;

        BudgetReadout.Text = scale < 0.995f
            ? $"Now {estimate:P0} of the rig — over the {Budget.MaxBrightness:P0} limit, output turned down to {scale:P0}"
            : $"Now {estimate:P0} of the rig — under the {Budget.MaxBrightness:P0} limit, nothing reduced";
    }
}
