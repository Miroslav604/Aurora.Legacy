using Aurora.Show;
using Aurora.UI.Controls.Common;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// Studio control for editing <see cref="ColorProfile"/> parameters.
/// Changes are pushed immediately via <see cref="ProfileChanged"/>.
/// Populate on navigate-in via <see cref="LoadProfile"/>.
/// </summary>
internal sealed partial class ColorEngineControl : UserControl
{
    private bool          _loading;
    private HueStep _driftSpeed = HueStep.Medium;
    private HueProgression _progression = HueProgression.Drift;
    private PaletteGeneration _generation = PaletteGeneration.Procedural;

    // One check per catalog palette, in catalog order.
    private readonly Dictionary<string, CheckBox> _paletteChecks = [];

    // The profile's saturation, kept as the profile states it. Studio's slider offers 80–100% in steps of 5, but a
    // profile may hold any value (the catalog has 60–95%); a value outside the slider's range is shown honestly and
    // carried through every other edit untouched — it changes only when the operator moves the saturation slider.
    private float _saturation = 0.9f;

    // Brightness (HSV value) has no control: the room's light level is Stage's. The profile's own value is carried
    // through every edit untouched, so a catalog profile keeps its look.
    private float _brightness = 1f;

    // Level 3 navigation: the palette source. Selecting one changes the Color profile's Generation, so it goes
    // through the same change path as every other edit.
    internal NavStrip CapabilityStrip { get; } = NavStrip.Capabilities("Procedural", "Curated");

    // The profile picker lives in the shared header block, which Studio hosts above the workspace.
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

    internal event Action<ColorProfile>? ProfileChanged;

    internal ColorEngineControl()
    {
        _loading = true;
        InitializeComponent();
        ProfilePicker.SelectionChanged += OnProfilePickerChanged;
        ProfileHeaderControl.Flat = true;
        CapabilityStrip.SelectionChanged += (_, index) => OnGenerationSelected((PaletteGeneration)index);
        BuildPaletteList();
        SetGenerationActive(PaletteGeneration.Procedural);
        _loading = false;
    }

    internal void Initialize(IShowService showService)
    {
        PalettePreview.Initialize(showService);
        PopulateProfilePicker(showService.GetColorProfiles());
    }

    // ── Public API ───────────────────────────────────────────────────────────

    /// <summary>
    /// Populates all controls from the given profile without firing <see cref="ProfileChanged"/>.
    /// </summary>
    internal void LoadProfile(ColorProfile profile)
    {
        _loading = true;

        _saturation = profile.Saturation;
        SaturationSlider.Value = Math.Clamp(Math.Round(profile.Saturation * 100 / 5) * 5, SaturationSlider.Minimum, SaturationSlider.Maximum);
        UpdateSaturationReadout();

        _brightness = profile.Brightness;

        SetDriftSpeedActive(profile.DriftSpeed);
        SetHarmonyPicker(profile.Harmony);
        SetProgressionActive(profile.Progression);

        // An empty list enables the whole catalog, so it loads as every palette checked.
        var enabled = CuratedPalettes.Resolve(profile.Palettes).Select(p => p.Id).ToHashSet();
        foreach (var (id, check) in _paletteChecks) check.IsChecked = enabled.Contains(id);
        SetGenerationActive(profile.Generation);

        // Sync profile picker selection — clear it if no catalog profile matches.
        SyncProfilePicker(profile);

        _loading = false;
    }

    /// <summary>
    /// Updates the palette preview with the current live palette and simulated future steps.
    /// Called by StudioPage after each tick while this tab is active.
    /// </summary>
    internal void UpdatePreview(ColorPalette palette, ColorProfile profile, float seedHue)
    {
        PalettePreview.UpdatePalette(palette, profile, seedHue);
    }

    // ── Change handlers ──────────────────────────────────────────────────────

    private void OnProfilePickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ProfilePicker.SelectedItem is ComboBoxItem item &&
            item.Tag is ColorProfile profile)
        {
            LoadProfile(profile);
            ProfileChanged?.Invoke(profile);
        }
    }

    private void OnSaturationChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        _saturation = (float)(e.NewValue / 100.0);
        UpdateSaturationReadout();
        ClearProfilePickerIfCustom();
        NotifyChanged();
    }

    private void OnDriftSpeedClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<HueStep>(btn.Tag as string, out var speed))
        {
            SetDriftSpeedActive(speed);
            ClearProfilePickerIfCustom();
            NotifyChanged();
        }
    }

    private void OnProgressionClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<HueProgression>(btn.Tag as string, out var mode))
        {
            SetProgressionActive(mode);
            ClearProfilePickerIfCustom();
            NotifyChanged();
        }
    }

    private void OnGenerationSelected(PaletteGeneration mode)
    {
        SetGenerationActive(mode);
        ClearProfilePickerIfCustom();
        NotifyChanged();
    }

    private void OnPaletteCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        UpdatePalettesSummary();
        ClearProfilePickerIfCustom();
        NotifyChanged();
    }

    private void OnPalettesAllClick(object sender, RoutedEventArgs e) => SetChecked(_ => true);

    private void OnPalettesSpiderClick(object sender, RoutedEventArgs e) =>
        SetChecked(id => CuratedPalettes.Find(id)?.SpiderDistinct == true);

    private void SetChecked(Func<string, bool> enable)
    {
        _loading = true;
        foreach (var (id, check) in _paletteChecks) check.IsChecked = enable(id);
        _loading = false;

        UpdatePalettesSummary();
        ClearProfilePickerIfCustom();
        NotifyChanged();
    }

    private void OnHarmonyChanged(object sender, SelectionChangedEventArgs e)
    {
        ClearProfilePickerIfCustom();
        NotifyChanged();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private void NotifyChanged()
    {
        if (_loading) return;
        var profile = BuildProfile();
        // The picker names whichever catalog profile the controls now equal (a slider moved back onto
        // a catalog value names it again), else custom.
        _loading = true;
        SyncProfilePicker(profile);
        _loading = false;
        ProfileChanged?.Invoke(profile);
    }

    private ColorProfile BuildProfile() => new()
    {
        Name       = "",
        // ColorProfile keeps saturation and brightness normalised — ColorEngine clamps to [0,1] and feeds HSV directly.
        Saturation = _saturation,
        Brightness = _brightness,
        Progression = _progression,
        DriftSpeed  = _driftSpeed,
        Harmony     = ReadHarmony(),
        Generation  = _generation,
        Palettes    = ReadPalettes(),
    };

    /// <summary>The checked palettes, or none listed when all or none are checked — both mean the whole catalog.</summary>
    private IReadOnlyList<string> ReadPalettes()
    {
        var chosen = _paletteChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
        return chosen.Count == _paletteChecks.Count ? [] : chosen;
    }

    private void BuildPaletteList()
    {
        // Two columns, so sixteen palettes take eight short rows instead of sixteen.
        PaletteList.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        PaletteList.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int index = 0;
        foreach (var palette in CuratedPalettes.All)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var colors = palette.ToColorPalette();
            foreach (var c in new[] { colors.Primary, colors.Secondary, colors.Accent })
                row.Children.Add(new Border
                {
                    Width = 14, Height = 14, CornerRadius = new CornerRadius(3),
                    Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(HueWheelControl.RgbToWindowsColor(c)),
                });
            row.Children.Add(new TextBlock { Text = palette.Name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            // Palettes whose three colours collapse onto one emitter of a Spider are marked; the relationship is in the tooltip.
            if (!palette.SpiderDistinct)
                row.Children.Add(new TextBlock { Text = "washes", FontSize = 9, Opacity = 0.45, VerticalAlignment = VerticalAlignment.Center });

            var check = new CheckBox { Content = row, MinWidth = 0, IsChecked = true };
            ToolTipService.SetToolTip(check, $"{palette.Relationship}\n{palette.Description}");
            check.Checked   += OnPaletteCheckChanged;
            check.Unchecked += OnPaletteCheckChanged;

            _paletteChecks[palette.Id] = check;

            if (index % 2 == 0) PaletteList.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(check, index / 2);
            Grid.SetColumn(check, index % 2);
            PaletteList.Children.Add(check);
            index++;
        }
    }

    /// <summary>
    /// Shows the workspace for the chosen source. Procedural: Colour and Evolution. Curated: the palette library.
    /// Only the configuration region changes — the visualization below it is the same in both.
    /// </summary>
    private void SetGenerationActive(PaletteGeneration mode)
    {
        _generation = mode;
        CapabilityStrip.SelectedIndex = (int)mode;

        bool curated = mode == PaletteGeneration.Curated;
        ProceduralPanel.Visibility = curated ? Visibility.Collapsed : Visibility.Visible;
        CuratedPanel.Visibility    = curated ? Visibility.Visible : Visibility.Collapsed;

        PalettesCaption.Text = "a hand-picked palette used exactly, equal chance each, never the same twice running; none checked = all";

        UpdatePalettesSummary();
    }

    private void UpdatePalettesSummary()
    {
        int n = _paletteChecks.Values.Count(c => c.IsChecked == true);
        PalettesSummary.Text = n == 0 || n == _paletteChecks.Count ? "all" : $"{n} of {_paletteChecks.Count}";
    }

    private void UpdateSaturationReadout()
    {
        int percent = (int)Math.Round(_saturation * 100);
        bool outside = percent < SaturationSlider.Minimum - 0.5 || percent > SaturationSlider.Maximum + 0.5;

        SaturationValue.Text = $"{percent}%";
        SaturationNote.Text  = outside
            ? $"this profile uses {percent}%, outside Studio's 80–100% — kept until you move this slider"
            : "80–100% is the practical range for this rig";
    }

    private ColorHarmony ReadHarmony()
    {
        if (HarmonyPicker.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<ColorHarmony>(item.Tag as string, out var h))
            return h;
        return ColorHarmony.Analogous;
    }

    private void SetDriftSpeedActive(HueStep speed)
    {
        _driftSpeed = speed;
        // SessionSegmentButtonStyle renders disabled = active/selected.
        BtnDriftSlow.IsEnabled   = speed != HueStep.Slow;
        BtnDriftMedium.IsEnabled = speed != HueStep.Medium;
        BtnDriftFast.IsEnabled   = speed != HueStep.Fast;
    }

    /// <summary>
    /// Selects the progression and re-words what the Hue Step means for it: the per-palette advance for Drift,
    /// the minimum separation for Random. "Hue Step" is angular movement per generated palette, never elapsed
    /// time — when a palette is generated is Transition's decision.
    /// </summary>
    private void SetProgressionActive(HueProgression mode)
    {
        _progression = mode;
        BtnProgDrift.IsEnabled  = mode != HueProgression.Drift;
        BtnProgRandom.IsEnabled = mode != HueProgression.Random;

        (HueStepCaption.Text, ProgressionCaption.Text) = mode == HueProgression.Random
            ? ("minimum hue change per palette (degrees)",
               "each palette jumps to an unpredictable hue anywhere on the wheel, never a near-repeat")
            : ("hue advance per palette (degrees)",
               "the hue advances steadily around the whole colour wheel");
    }

    private void SetHarmonyPicker(ColorHarmony harmony)
    {
        foreach (var item in HarmonyPicker.Items.OfType<ComboBoxItem>())
        {
            if (Enum.TryParse<ColorHarmony>(item.Tag as string, out var h) && h == harmony)
            {
                HarmonyPicker.SelectedItem = item;
                return;
            }
        }
        HarmonyPicker.SelectedIndex = 0;
    }

    private void PopulateProfilePicker(IReadOnlyList<ColorProfile> profiles)
    {
        _loading = true;
        ProfilePicker.FillProfiles(profiles, p => (p.DisplayName, p.Description), maxDescriptionLines: 2);
        _loading = false;
    }

    /// <summary>
    /// Matches on parameter values rather than name, unlike the other four engine controls. Colour is
    /// the axis the operator moves one slider at a time, so sliding back onto a catalog profile's
    /// values should name it again rather than leaving the picker on "custom" forever.
    /// </summary>
    private void SyncProfilePicker(ColorProfile profile)
    {
        // Prefer the profile's own name: several catalog profiles configure the same thing (Muted variants).
        ProfilePicker.SelectProfile<ColorProfile>(p => p.Name == profile.Name && ProfilesMatch(p, profile));
        if (ProfilePicker.SelectedIndex == ProfilePickerExtensions.CustomIndex)
            ProfilePicker.SelectProfile<ColorProfile>(p => ProfilesMatch(p, profile));
    }

    private void ClearProfilePickerIfCustom()
    {
        if (_loading) return;
        ProfilePicker.MarkProfileCustom();
    }

    // What counts as "the same settings" depends on the palette source, so it lives with the profile
    // (ColorProfile.HasSameSettingsAs, unit-tested) rather than here.
    private static bool ProfilesMatch(ColorProfile a, ColorProfile b) => a.HasSameSettingsAs(b);
}
