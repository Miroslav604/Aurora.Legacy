using Aurora.Rig;
using Aurora.Show;
using Aurora.UI.Controls.Common;
using Aurora.UI.Controls.Rig;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// Stage tab — rebuilt on the per-fixture model (M2), refined for multi-fixture editing (M2.1).
/// Reuses the Rig page's own <see cref="FixtureRoster"/> for selection (Decision 6): purple primary
/// / teal secondary / gray unselected, multi-select as an editing convenience. Every edit mutates
/// only the one field the control represents, read from and written back onto each selected
/// fixture's OWN existing <see cref="StageFixtureRules"/> (see <see cref="ApplyPerFixture"/>) — so a
/// mixed selection never gets silently normalized onto one shared snapshot, and LensRoles survives
/// edits to unrelated fields.
/// </summary>
internal sealed partial class StageEngineControl : UserControl
{
    private bool _loading;
    private StageProfile _current = new();
    private IReadOnlyList<FixtureInstance> _selected = [];
    private Guid _primaryId = Guid.Empty;
    private List<FixtureInstance> _allFixtures = [];

    // Level 3 navigation: Fixtures (who takes part, and how) or Brightness (the room limit). Only changes which
    // editor is visible — the fixture selection, the profile and the budget are untouched.
    internal NavStrip CapabilityStrip { get; } = NavStrip.Capabilities("Fixtures", "Brightness");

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

    internal event Action<StageProfile>? ProfileChanged;

    /// <summary>
    /// What a fixture with no entry in <see cref="StageProfile.Fixtures"/> reads as in this editor,
    /// and what a first "Enabled" toggle from this control writes for it. Deliberately more
    /// conservative than <see cref="StageFixtureRules"/>'s own Min=1/Max=1 record default — that
    /// default exists for profiles authored directly in code, where every field is spelled out on
    /// purpose. A fixture enabled from the Studio UI with no further input should not jump to full
    /// output unannounced.
    /// </summary>
    private static readonly StageFixtureRules DefaultNewFixtureRules = new()
    {
        MinIntensity = 0f,
        MaxIntensity = 0.5f,
    };

    internal StageEngineControl()
    {
        _loading = true;
        InitializeComponent();
        ProfilePicker.SelectionChanged += OnProfilePickerChanged;
        ProfileHeaderControl.Flat = true;
        CapabilityStrip.SelectionChanged += (_, index) => ShowCapability(index);
        ShowCapability(0);
        _loading = false;
    }

    internal void Initialize(RigDefinition rig, IShowService showService)
    {
        _allFixtures = rig.Fixtures
            .Where(f => f.ProfileId is FixtureProfileStore.WashProfileId
                                     or FixtureProfileStore.SpotProfileId
                                     or FixtureProfileStore.SpiderProfileId
                                     or FixtureProfileStore.PixelBarProfileId)
            .ToList();

        Roster.Initialize(rig);
        Roster.SetMode(RosterMode.Stage);
        Roster.SelectionChanged += OnSelectionChanged;
        BuildBudgetUi();

        PopulateProfilePicker(showService.GetStageProfiles());
        RefreshEditor();
        RefreshBudgetUi();
    }

    internal void LoadProfile(StageProfile profile)
    {
        _loading = true;
        _current = profile;
        SyncProfilePicker(profile);
        RefreshEditor();
        RefreshBudgetUi();
        _loading = false;
    }

    private void ShowCapability(int index)
    {
        CardRoster.Visibility = CardEditor.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        CardBudget.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ── Selection ──────────────────────────────────────────────────────────

    private void OnSelectionChanged(IReadOnlyList<FixtureInstance> selected, Guid primaryId)
    {
        _selected  = selected;
        _primaryId = primaryId;
        RefreshEditor();
        RefreshOverrideRowForSelection();
    }

    private FixtureInstance? Primary =>
        _allFixtures.FirstOrDefault(f => f.Id == _primaryId);

    private StageFixtureRules RulesOf(FixtureInstance fixture) =>
        _current.Fixtures.TryGetValue(fixture.Name, out var r) ? r : DefaultNewFixtureRules;

    private List<StageFixtureRules> SelectedRules => _selected.Select(RulesOf).ToList();

    /// <summary>True unless at least two selected fixtures disagree on <paramref name="select"/>.</summary>
    private bool AllAgree<T>(Func<StageFixtureRules, T> select)
    {
        var rules = SelectedRules;
        if (rules.Count <= 1) return true;
        var first = select(rules[0]);
        return rules.All(r => EqualityComparer<T>.Default.Equals(select(r), first));
    }

    // ── Load ───────────────────────────────────────────────────────────────

    private void RefreshEditor()
    {
        _loading = true;

        // Participation depends on the loaded profile, not on the selection, so it must be refreshed
        // before the no-selection early return below — otherwise the chips show no enabled cue on first open.
        RefreshParticipation();

        var primary = Primary;
        if (primary is null || _selected.Count == 0)
        {
            SelectionLabel.Text = "No fixture selected";
            EditorPanel.Opacity = 0.35;
            EditorPanel.IsHitTestVisible = false;
            _loading = false;
            return;
        }

        EditorPanel.Opacity = 1.0;
        EditorPanel.IsHitTestVisible = true;
        SelectionLabel.Text = _selected.Count > 1
            ? $"{primary.Name} (+{_selected.Count - 1} more)"
            : primary.Name;

        var rules = RulesOf(primary);

        bool enabledMixed = !AllAgree(r => r.Enabled);
        FixtureEnabled.IsChecked = enabledMixed ? null : rules.Enabled;
        FixtureDetailPanel.Opacity = !enabledMixed && !rules.Enabled ? 0.45 : 1.0;

        SetSlider(MinSlider,     MinVal,     rules.MinIntensity, !AllAgree(r => r.MinIntensity));
        SetSlider(MaxSlider,     MaxVal,     rules.MaxIntensity, !AllAgree(r => r.MaxIntensity));
        SetSlider(CeilingSlider, CeilingVal, rules.Ceiling,      !AllAgree(r => r.Ceiling));

        SelectComboTag(BehaviorPicker, rules.Behavior.ToString(), !AllAgree(r => r.Behavior));

        bool baselineMixed = !AllAgree(r => r.Baseline);
        if (rules.Baseline is { } baseline)
        {
            BaselineSlider.Value = Math.Round(baseline * 100);
            BaselineVal.Text     = baselineMixed ? "(mixed)" : ((int)BaselineSlider.Value) + "%";
        }
        else
        {
            BaselineSlider.Value = Math.Round((rules.MinIntensity + rules.MaxIntensity) / 2f * 100);
            BaselineVal.Text     = baselineMixed ? "(mixed)" : "midpoint (" + ((int)BaselineSlider.Value) + "%)";
        }

        bool coordinationMixed = !AllAgree(r => r.Coordination);
        SelectComboTag(CoordinationPicker, rules.Coordination.ToString(), coordinationMixed);
        PopulateCoordinatesWithPicker(primary.Name);
        SelectComboValue(CoordinatesWithPicker, rules.CoordinatesWith ?? "", !AllAgree(r => r.CoordinatesWith));
        CoordinatesWithPicker.Visibility = !coordinationMixed && rules.Coordination != StageCoordination.Independent
            ? Visibility.Visible
            : Visibility.Collapsed;

        var cw = rules.ColorWeights;
        SetSlider(ColorPrimary,   ColorPrimaryVal,   cw.Primary,   !AllAgree(r => r.ColorWeights.Primary));
        SetSlider(ColorSecondary, ColorSecondaryVal, cw.Secondary, !AllAgree(r => r.ColorWeights.Secondary));
        SetSlider(ColorAccent,    ColorAccentVal,    cw.Accent,    !AllAgree(r => r.ColorWeights.Accent));

        bool isSpider = primary.ProfileId == FixtureProfileStore.SpiderProfileId;
        LensRolesSection.Visibility = isSpider ? Visibility.Visible : Visibility.Collapsed;
        if (isSpider)
        {
            var spiderRules = _selected
                .Where(f => f.ProfileId == FixtureProfileStore.SpiderProfileId)
                .Select(RulesOf)
                .ToList();

            bool hasLensRoles = rules.LensRoles is { Count: 8 };
            bool lensRolesSetMixed = spiderRules.Select(r => r.LensRoles is { Count: 8 }).Distinct().Count() > 1;

            LensRolesEnabled.IsChecked = lensRolesSetMixed ? null : hasLensRoles;
            LensArmAPicker.IsEnabled   = hasLensRoles && !lensRolesSetMixed;
            LensArmBPicker.IsEnabled   = hasLensRoles && !lensRolesSetMixed;

            if (hasLensRoles)
            {
                var withRoles = spiderRules.Where(r => r.LensRoles is { Count: 8 }).ToList();
                bool armAMixed = withRoles.Select(r => r.LensRoles![0]).Distinct().Count() > 1;
                bool armBMixed = withRoles.Select(r => r.LensRoles![4]).Distinct().Count() > 1;
                SelectComboTag(LensArmAPicker, rules.LensRoles![0].ToString(), armAMixed);
                SelectComboTag(LensArmBPicker, rules.LensRoles![4].ToString(), armBMixed);
            }
        }

        _loading = false;
    }

    /// <summary>Supplementary chip cue — which offered fixtures are Enabled in the loaded profile right now.</summary>
    private void RefreshParticipation()
    {
        var enabledIds = _allFixtures.Where(f => RulesOf(f).Enabled).Select(f => f.Id).ToHashSet();
        Roster.SetParticipation(enabledIds);
    }

    private static void SetSlider(Slider slider, TextBlock label, float value, bool mixed)
    {
        slider.Value = Math.Round(value * 100);
        label.Text   = mixed ? "(mixed)" : ((int)slider.Value) + "%";
    }

    private static void SetSlider(Slider slider, Microsoft.UI.Xaml.Documents.Run label, float value, bool mixed)
    {
        slider.Value = Math.Round(value * 100);
        label.Text   = mixed ? "(mixed)" : ((int)slider.Value) + "%";
    }

    private void PopulateCoordinatesWithPicker(string excludingName)
    {
        CoordinatesWithPicker.Items.Clear();
        CoordinatesWithPicker.Items.Add(new ComboBoxItem { Content = "(none)", Tag = "" });
        foreach (var fixture in _allFixtures.Where(f => f.Name != excludingName))
            CoordinatesWithPicker.Items.Add(new ComboBoxItem { Content = fixture.Name, Tag = fixture.Name });
    }

    private static void SelectComboTag(ComboBox box, string tag, bool mixed = false)
    {
        if (mixed) { box.SelectedItem = null; return; }
        foreach (var obj in box.Items)
            if (obj is ComboBoxItem { Tag: string t } item && t == tag) { box.SelectedItem = item; return; }
        if (box.Items.Count > 0) box.SelectedIndex = 0;
    }

    private static void SelectComboValue(ComboBox box, string tag, bool mixed = false) => SelectComboTag(box, tag, mixed);

    // ── Edit → apply one field, per selected fixture's own existing rules ──────────────────────

    private void OnEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        // IsThreeState cycles Checked → Unchecked → Indeterminate on repeated clicks so a mixed
        // selection can display "mixed" — but Enabled itself is a plain bool, so a click that lands
        // on Indeterminate is snapped back to a concrete choice rather than written as null.
        bool value = FixtureEnabled.IsChecked ?? true;
        if (FixtureEnabled.IsChecked is null) FixtureEnabled.IsChecked = value;

        FixtureDetailPanel.Opacity = value ? 1.0 : 0.45;
        ApplyPerFixture(r => r with { Enabled = value });
    }

    private void OnMinChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        MinVal.Text = ((int)MinSlider.Value) + "%";
        float min = (float)(MinSlider.Value / 100.0);
        ApplyPerFixture(r => r with { MinIntensity = min });
        if (MinSlider.Value > MaxSlider.Value)
            MaxSlider.Value = MinSlider.Value; // cascades into OnMaxChanged, applying Max too
    }

    private void OnMaxChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        MaxVal.Text = ((int)MaxSlider.Value) + "%";
        float max = (float)(MaxSlider.Value / 100.0);
        ApplyPerFixture(r => r with { MaxIntensity = max });
        if (MaxSlider.Value < MinSlider.Value)
            MinSlider.Value = MaxSlider.Value; // cascades into OnMinChanged, applying Min too
    }

    private void OnCeilingChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        CeilingVal.Text = ((int)CeilingSlider.Value) + "%";
        float ceiling = (float)(CeilingSlider.Value / 100.0);
        ApplyPerFixture(r => r with { Ceiling = ceiling });
    }

    private void OnBaselineChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        BaselineVal.Text = ((int)BaselineSlider.Value) + "%";
        float baseline = (float)(BaselineSlider.Value / 100.0);
        ApplyPerFixture(r => r with { Baseline = baseline });
    }

    private void OnBehaviorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var behavior = Enum.Parse<StageIntensityBehavior>(ComboTag(BehaviorPicker) is { Length: > 0 } b ? b : "Fixed");
        ApplyPerFixture(r => r with { Behavior = behavior });
    }

    private void OnCoordinationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var coordination = Enum.Parse<StageCoordination>(ComboTag(CoordinationPicker) is { Length: > 0 } c ? c : "Independent");
        CoordinatesWithPicker.Visibility = coordination != StageCoordination.Independent
            ? Visibility.Visible
            : Visibility.Collapsed;

        ApplyPerFixture(r => r with
        {
            Coordination    = coordination,
            CoordinatesWith = coordination == StageCoordination.Independent ? null : r.CoordinatesWith,
        });
    }

    private void OnCoordinatesWithChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var partner = ComboTag(CoordinatesWithPicker);
        ApplyPerFixture(r => r with { CoordinatesWith = partner.Length == 0 ? null : partner });
    }

    private void OnColorPrimaryChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        ColorPrimaryVal.Text = ((int)ColorPrimary.Value) + "%";
        float v = (float)(ColorPrimary.Value / 100.0);
        ApplyPerFixture(r => r with { ColorWeights = r.ColorWeights with { Primary = v } });
    }

    private void OnColorSecondaryChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        ColorSecondaryVal.Text = ((int)ColorSecondary.Value) + "%";
        float v = (float)(ColorSecondary.Value / 100.0);
        ApplyPerFixture(r => r with { ColorWeights = r.ColorWeights with { Secondary = v } });
    }

    private void OnColorAccentChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        ColorAccentVal.Text = ((int)ColorAccent.Value) + "%";
        float v = (float)(ColorAccent.Value / 100.0);
        ApplyPerFixture(r => r with { ColorWeights = r.ColorWeights with { Accent = v } });
    }

    private void OnLensRolesToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        bool enabled = LensRolesEnabled.IsChecked ?? true;
        if (LensRolesEnabled.IsChecked is null) LensRolesEnabled.IsChecked = enabled;
        LensArmAPicker.IsEnabled = enabled;
        LensArmBPicker.IsEnabled = enabled;

        IReadOnlyList<PaletteRole>? lensRoles = enabled
            ? LensRoles.ForArms(ParseRole(ComboTag(LensArmAPicker)), ParseRole(ComboTag(LensArmBPicker)))
            : null;

        // Scoped to Spider fixtures within the selection — a Wash or Spot caught in a mixed
        // selection must never receive a LensRoles value.
        ApplyPerFixture(r => r with { LensRoles = lensRoles }, f => f.ProfileId == FixtureProfileStore.SpiderProfileId);
    }

    private void OnLensRoleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (LensRolesEnabled.IsChecked != true) return;

        var lensRoles = LensRoles.ForArms(ParseRole(ComboTag(LensArmAPicker)), ParseRole(ComboTag(LensArmBPicker)));
        ApplyPerFixture(r => r with { LensRoles = lensRoles }, f => f.ProfileId == FixtureProfileStore.SpiderProfileId);
    }

    private static string ComboTag(ComboBox box) =>
        (box.SelectedItem as ComboBoxItem)?.Tag as string ?? "";

    /// <summary>
    /// Applies one mutation to every selected fixture's OWN existing rules — defaulting to
    /// <see cref="DefaultNewFixtureRules"/> only for a fixture that has no entry yet — never a
    /// shared snapshot built from the whole panel. This is what makes "change one property,
    /// preserve the rest" hold even across a mixed-configuration multi-selection: every field the
    /// mutation does not touch, LensRoles included, is carried over unchanged from that fixture's
    /// own prior rules.
    /// </summary>
    private void ApplyPerFixture(Func<StageFixtureRules, StageFixtureRules> mutate, Predicate<FixtureInstance>? filter = null)
    {
        if (_loading || _selected.Count == 0) return;

        var targets = filter is null ? _selected : _selected.Where(f => filter(f)).ToList();
        if (targets.Count == 0) return;

        var updated = new Dictionary<string, StageFixtureRules>(_current.Fixtures);
        foreach (var fixture in targets)
            updated[fixture.Name] = mutate(RulesOf(fixture));

        _current = _current with { Name = "", DisplayName = "", Description = "", Fixtures = updated };
        ClearProfilePickerIfCustom();
        ReflectInPicker(_current);
        ProfileChanged?.Invoke(_current);

        RefreshParticipation();
    }

    private static PaletteRole ParseRole(string s) => Enum.TryParse<PaletteRole>(s, out var role) ? role : PaletteRole.Primary;

    // ── Profile picker ───────────────────────────────────────────────────────

    private void OnProfilePickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ProfilePicker.SelectedItem is ComboBoxItem item && item.Tag is StageProfile profile)
        {
            LoadProfile(profile);
            ProfileChanged?.Invoke(profile);
        }
    }

    private void PopulateProfilePicker(IReadOnlyList<StageProfile> profiles)
    {
        _loading = true;
        ProfilePicker.FillProfiles(profiles, p => (p.DisplayName, p.Description), maxDescriptionLines: 2);
        _loading = false;
    }

    private void SyncProfilePicker(StageProfile profile)
        => ProfilePicker.SelectProfile(profile, p => p.Name);

    // After an edit the picker names whichever catalog profile the controls now equal, else custom.
    private void ReflectInPicker(StageProfile profile)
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
