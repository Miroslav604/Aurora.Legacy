using Aurora.Rig;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;

namespace Aurora.UI.Controls.Rig;

/// <summary>
/// Which nav section's chips the roster is offering. One section, one mutually exclusive family set —
/// which is what makes "beams, laser and haze are never co-selected" structural rather than a rule
/// checked on every click.
/// </summary>
internal enum RosterMode
{
    Beams,
    Spiders,
    /// <summary>The linear pixel bar (LW2418).</summary>
    Bars,
    Laser,
    Haze,

    /// <summary>
    /// Washes, Spot and Spiders together — Studio's Stage tab needs one roster spanning every
    /// Stage-governed fixture, unlike the Rig page's own nav sections (which stay exclusive so
    /// beams/laser/haze are never co-selected). Lasers and Haze are intentionally absent: neither
    /// is ever Stage-governed.
    /// </summary>
    Stage,

    /// <summary>The six washes only — for choreography that runs over any ordered subset of them.</summary>
    Washes,
}

/// <summary>
/// Horizontal strip of fixture chips grouped by family.
/// Selection state is bidirectionally synced with Stage via FixtureToggled / PromotePrimary events.
/// Owns its own selection truth (_selectedIds, _primaryId) — never reads visual state.
/// </summary>
/// <remarks>
/// There is no per-chip disabled state. Family exclusivity used to be enforced here, by greying the
/// laser chips whenever a beam was selected; nav sections now make it structural — each section offers
/// one family set and switching clears the selection, so there is no click left to forbid.
/// </remarks>
internal sealed partial class FixtureRoster : UserControl
{
    /// <summary>Raised after any selection change — selected list, primary ID.</summary>
    internal event Action<IReadOnlyList<FixtureInstance>, Guid>? SelectionChanged;

    private readonly Dictionary<Guid, (Button Chip, TextBlock Label, Border Dot)> _chips = new();
    private readonly HashSet<Guid>        _selectedIds      = new();
    private readonly List<FixtureInstance> _orderedSelection = new();
    private Guid                           _primaryId        = Guid.Empty;
    private List<FixtureInstance>          _allFixtures      = [];
    private RigDefinition?                 _rig;

    // Which fixtures the host considers "participating" right now — e.g. Enabled in the current
    // StageProfile. Purely a supplementary cue (a small dot); it never alters the selected/primary
    // chip coloring, so a host that never calls SetParticipation sees no behavior change at all.
    private IReadOnlySet<Guid> _participatingIds = new HashSet<Guid>();

    private static readonly (string Family, string ProfileId)[] s_beamFamilies =
    [
        ("Wash",   FixtureProfileStore.WashProfileId),
        ("Spot",   FixtureProfileStore.SpotProfileId),
    ];

    // Split out of Beams into its own section — three Spiders (Spider C joined Spider L/R on
    // 2026-10-12) is enough fixtures with their own lens-targeting and tilt controls to earn a
    // dedicated section rather than crowding the Wash/Spot roster.
    private static readonly (string Family, string ProfileId)[] s_spiderFamilies =
    [
        ("Spider", FixtureProfileStore.SpiderProfileId),
    ];

    private static readonly (string Family, string ProfileId)[] s_pixelBarFamilies =
    [
        ("Pixel Bar", FixtureProfileStore.PixelBarProfileId),
    ];

    private static readonly (string Family, string ProfileId)[] s_laserFamilies =
    [
        ("Laser",  FixtureProfileStore.LaserProfileId),
    ];

    // One family holding one fixture today, and built the same way as the other four on purpose: the
    // operator reaches the fazer by selecting a chip, exactly as for every other fixture on this page.
    // Nothing here is special-cased for the count — a second fazer would simply appear beside this one.
    // Note that a second fazer would not yet be independently controllable: ShowDirector restates one
    // held AtmosphereProfile onto every Atmosphere fixture it walks, so both would take the same level
    // until Aurora.Show grows per-fixture atmosphere (BACKLOG.md).
    private static readonly (string Family, string ProfileId)[] s_atmosphereFamilies =
    [
        ("Haze",   FixtureProfileStore.AtmosphereProfileId),
    ];

    // Studio's Stage tab — every fixture family Stage can govern, together. Order matches the
    // Rig page's own Beams-then-Spiders convention so the chip layout reads consistently across
    // both pages.
    private static readonly (string Family, string ProfileId)[] s_stageFamilies =
    [
        ("Wash",   FixtureProfileStore.WashProfileId),
        ("Spot",   FixtureProfileStore.SpotProfileId),
        ("Spider", FixtureProfileStore.SpiderProfileId),
        ("Pixel Bar", FixtureProfileStore.PixelBarProfileId),
    ];

    private static readonly (string Family, string ProfileId)[] s_washFamilies =
    [
        ("Wash", FixtureProfileStore.WashProfileId),
    ];

    private (string Family, string ProfileId)[] _activeFamilies = s_beamFamilies;

    private static readonly Dictionary<string, string> s_shortNames = new()
    {
        ["WL"]      = "WL",  ["WR"]      = "WR",
        ["L1"]      = "L1",  ["L2"]      = "L2",
        ["R1"]      = "R1",  ["R2"]      = "R2",
        ["Spider L"]= "SL",  ["Spider R"]= "SR", ["Spider C"]= "SC",
        ["Spot"]    = "SP",
        ["Laser F"] = "LF",  ["Laser B"] = "LB",
        ["Haze"]    = "HZ",
        ["Pixel Bar"] = "PB",
    };

    private static readonly Dictionary<string, string> s_iconUris = new()
    {
        [FixtureProfileStore.WashProfileId]   = "ms-appx:///Assets/Fixtures/Wash.png",
        [FixtureProfileStore.SpotProfileId]   = "ms-appx:///Assets/Fixtures/Spot.png",
        [FixtureProfileStore.SpiderProfileId] = "ms-appx:///Assets/Fixtures/Spider.png",
        [FixtureProfileStore.LaserProfileId]  = "ms-appx:///Assets/Fixtures/Laser.png",
        [FixtureProfileStore.AtmosphereProfileId] = "ms-appx:///Assets/Fixtures/Haze.png",
        [FixtureProfileStore.PixelBarProfileId] = "ms-appx:///Assets/Fixtures/PixelBar.png",
    };

    internal FixtureRoster()
    {
        InitializeComponent();

    }

    // ── Selection management ──────────────────────────────────────────

    internal void ClearSelection()
    {
        var toDeselect = _selectedIds.ToList();
        foreach (var id in toDeselect)
            ToggleFixture(id, false);
    }

    /// <summary>
    /// Replaces the selection programmatically — for a host that loads a saved selection into the
    /// chips. Raises <see cref="SelectionChanged"/> as each chip changes, exactly as clicking would,
    /// so the host should hold its own loading guard around the call.
    /// </summary>
    internal void SelectFixtures(IEnumerable<Guid> ids)
    {
        ClearSelection();
        foreach (var id in ids) ToggleFixture(id, true);
    }

    // ── Public API ────────────────────────────────────────────────────

    /// <summary>
    /// How many chips the roster is offering right now — the largest selection that is actually
    /// reachable, since each nav section shows one family set and switching sections clears the
    /// selection.
    /// </summary>
    /// <remarks>
    /// The Rig page's header compares against this rather than against the rig's fixture count. A
    /// rig-wide total cannot be reached from a sectioned roster: the full rig is 13 fixtures, but the
    /// largest selection possible is the 7 in <c>Beams</c>, so an "all selected" test against any
    /// rig-wide number never fires.
    /// </remarks>
    internal int OfferedFixtureCount => _chips.Count;

    internal void SetMode(RosterMode mode)
    {
        _activeFamilies = mode switch
        {
            RosterMode.Spiders => s_spiderFamilies,
            RosterMode.Bars    => s_pixelBarFamilies,
            RosterMode.Laser   => s_laserFamilies,
            RosterMode.Haze    => s_atmosphereFamilies,
            RosterMode.Stage   => s_stageFamilies,
            RosterMode.Washes  => s_washFamilies,
            _                  => s_beamFamilies,
        };
        RebuildChips();
    }

    /// <summary>
    /// Marks which offered fixtures are "participating" in whatever the host currently has loaded
    /// (e.g. Enabled in a StageProfile) — shown as a small dot on the chip, independent of selection.
    /// </summary>
    internal void SetParticipation(IReadOnlySet<Guid> participatingIds)
    {
        _participatingIds = participatingIds;
        foreach (var (id, (_, _, dot)) in _chips)
            dot.Opacity = _participatingIds.Contains(id) ? 1 : 0;
    }

    internal void Initialize(RigDefinition rig)
    {
        _rig         = rig;
        _allFixtures = rig.Fixtures.ToList();
        RebuildChips();
    }

    private void RebuildChips()
    {
        if (_rig is null) return;

        ChipRow.Children.Clear();
        _chips.Clear();
        _selectedIds.Clear();
        _orderedSelection.Clear();
        _primaryId = Guid.Empty;

        bool firstFamily = true;
        foreach (var (family, profileId) in _activeFamilies)
        {
            var fixtures = OrderedFixtures(_rig, profileId);
            if (fixtures.Count == 0) continue;

            if (!firstFamily) ChipRow.Children.Add(BuildSeparator());
            firstFamily = false;

            var group = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4, Margin = new Thickness(0) };

            var familyBtn = new Button
            {
                Content               = family.ToUpperInvariant(),
                FontSize              = 8,
                FontWeight            = Microsoft.UI.Text.FontWeights.SemiBold,
                CharacterSpacing      = 80,
                Padding               = new Thickness(0),
                Background            = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),
                BorderThickness       = new Thickness(0),
                Foreground            = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
                HorizontalAlignment   = HorizontalAlignment.Left,
                UseSystemFocusVisuals = false,
            };
            var captured = fixtures;
            familyBtn.Click += (_, _) => OnToggleFamily(captured);
            group.Children.Add(familyBtn);

            var chipRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
            foreach (var fixture in fixtures)
            {
                var (chip, label, dot) = BuildChip(fixture, profileId);
                _chips[fixture.Id] = (chip, label, dot);
                dot.Opacity = _participatingIds.Contains(fixture.Id) ? 1 : 0;
                chipRow.Children.Add(chip);
            }
            group.Children.Add(chipRow);
            ChipRow.Children.Add(group);
        }

    }

    // ── Chip construction ─────────────────────────────────────────────

    private (Button Chip, TextBlock Label, Border Dot) BuildChip(FixtureInstance fixture, string profileId)
    {
        var icon = BuildIcon(profileId);

        var label = new TextBlock
        {
            Text                = s_shortNames.TryGetValue(fixture.Name, out var sn) ? sn : fixture.Name,
            FontSize            = 10,
            FontWeight          = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground          = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        // 42 wide with 5 px padding (was 47 / 6): the Studio Stage roster now offers ten chips in four families, which
        // at the old width ran past the 30% panel and left the Pixel Bar half hidden behind a scrollbar.
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4, Width = 42 };
        stack.Children.Add(icon);
        stack.Children.Add(label);

        // Supplementary "participating" cue (e.g. Enabled in the current StageProfile) — separate
        // from selection, which the chip's own Background/BorderBrush already carries.
        var dot = new Border
        {
            Width                = 6,
            Height               = 6,
            CornerRadius         = new CornerRadius(3),
            Background           = AuroraTheme.GetBrush("AuroraBrush.Accent"),
            HorizontalAlignment  = HorizontalAlignment.Right,
            VerticalAlignment    = VerticalAlignment.Top,
            Margin               = new Thickness(0, 1, 1, 0),
            Opacity              = 0,
        };

        var overlay = new Grid();
        overlay.Children.Add(stack);
        overlay.Children.Add(dot);

        var chip = new Button
        {
            Content               = overlay,
            Tag                   = fixture.Id,
            Padding               = new Thickness(5, 6, 5, 11),
            CornerRadius          = new CornerRadius(6),
            Background            = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
            BorderBrush           = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderThickness       = new Thickness(1),
            UseSystemFocusVisuals = false,
        };
        chip.Click += OnChipClick;
        return (chip, label, dot);
    }

    private UIElement BuildIcon(string profileId)
    {
        var img = new Microsoft.UI.Xaml.Controls.Image
        {
            Width = 38, Height = 38, Stretch = Stretch.Uniform, Opacity = 0.70,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        if (s_iconUris.TryGetValue(profileId, out var uri))
            img.Source = new BitmapImage(new Uri(uri));
        return img;
    }

    private static Border BuildSeparator() => new()
    {
        Width = 1,
        Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
        Margin = new Thickness(8, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Stretch,
    };

    // ── Ordering ──────────────────────────────────────────────────────

    private static List<FixtureInstance> OrderedFixtures(RigDefinition rig, string profileId)
    {
        var all = rig.Fixtures.Where(f => f.ProfileId == profileId).ToList();
        if (profileId != FixtureProfileStore.WashProfileId) return all;

        var wall  = all.Where(f => f.Placement.Zone == FixtureMountZone.Backdrop)
                       .OrderBy(f => f.Placement.Side).ToList();
        var front = all.Where(f => f.Placement.Zone != FixtureMountZone.Backdrop)
                       .OrderBy(f => f.Placement.Zone).ThenBy(f => f.Placement.GroupIndex).ToList();
        return [..wall, ..front];
    }

    // ── Selection group logic ─────────────────────────────────────────

    private void ToggleFixture(Guid id, bool selected)
    {
        var fixture = _allFixtures.FirstOrDefault(f => f.Id == id);
        if (fixture is null) return;

        if (selected == _selectedIds.Contains(id)) return;

        if (selected)
        {
            _selectedIds.Add(id);
            _orderedSelection.Add(fixture);
            if (_primaryId == Guid.Empty) _primaryId = id;
        }
        else
        {
            _selectedIds.Remove(id);
            _orderedSelection.RemoveAll(f => f.Id == id);
            if (_primaryId == id)
                _primaryId = _orderedSelection.Count > 0 ? _orderedSelection[0].Id : Guid.Empty;
        }

        RaiseSelectionChanged();
    }

    private void PromoteFixture(Guid id)
    {
        if (!_selectedIds.Contains(id))
            ToggleFixture(id, true);
        if (!_selectedIds.Contains(id)) return;

        _primaryId = id;
        RaiseSelectionChanged();
    }

    private void RaiseSelectionChanged()
    {
        UpdateChipAppearances();
        SelectionChanged?.Invoke(_orderedSelection.AsReadOnly(), _primaryId);
    }

    private void UpdateChipAppearances()
    {
        foreach (var (id, (chip, label, _)) in _chips)
            ApplyChipStyle(chip, label, _selectedIds.Contains(id), id == _primaryId);
    }

    // ── Interaction ───────────────────────────────────────────────────

    private void OnChipClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not Guid id) return;

        var mods  = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control);
        bool ctrl = mods.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        if (ctrl && _selectedIds.Contains(id))
            PromoteFixture(id);
        else
            ToggleFixture(id, !_selectedIds.Contains(id));
    }

    private void OnToggleFamily(List<FixtureInstance> fixtures)
    {
        if (fixtures.Count == 0) return;

        bool allSelected = fixtures.All(f => _selectedIds.Contains(f.Id));
        foreach (var f in fixtures)
            ToggleFixture(f.Id, !allSelected);
    }

    // ── Appearance ────────────────────────────────────────────────────

    private void ApplyChipStyle(Button chip, TextBlock label, bool selected, bool primary)
    {
        if (primary)
        {
            chip.Style       = GetLockedStyle();
            chip.Background  = new SolidColorBrush(Color.FromArgb(0x28, 0x7B, 0x5E, 0xFF));
            chip.BorderBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x3A, 0x2E, 0x6E));
            label.Foreground = AuroraTheme.GetBrush("AuroraBrush.Focus");
        }
        else if (selected)
        {
            chip.Style       = GetLockedStyle();
            chip.Background  = new SolidColorBrush(AuroraTheme.GetColor("AuroraBrush.Accent", 0x22));
            chip.BorderBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x1E, 0x3A, 0x48));
            label.Foreground = AuroraTheme.GetBrush("AuroraBrush.Accent");
        }
        else
        {
            chip.Style       = null; // restore default Button template with hover
            chip.Background  = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            chip.BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
            label.Foreground = AuroraTheme.GetBrush("AuroraBrush.TextMuted");
        }
    }

    // Cached: every chip that is selected or primary asks for this style on each repaint.
    private Style? _lockedStyle;
    private Style? GetLockedStyle()
        => _lockedStyle ??= AuroraTheme.GetStyle("FixtureChipLockedStyle");
}
