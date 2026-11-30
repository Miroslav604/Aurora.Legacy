using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace Aurora.UI.Controls.Common;

/// <summary>
/// A horizontal, single-selection strip of <see cref="PanelNavButton"/>s — Levels 2 and 3 of the navigation.
/// The one place the strip's behaviour lives: <see cref="AuroraPanel"/> hosts one for its tabs, and an engine
/// control hosts one for its capabilities.
/// </summary>
/// <remarks>
/// Selection is just an index and an event. The strip never touches a profile, an override or output, and it
/// keeps its own <see cref="SelectedIndex"/> for as long as it lives, so an owner that outlives a page switch
/// remembers the selection for free. Labels are upper-cased here. Items never wrap; a strip wider than its
/// space scrolls sideways rather than clipping.
/// </remarks>
public sealed class NavStrip : UserControl
{
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(
            nameof(Level),
            typeof(NavLevel),
            typeof(NavStrip),
            new PropertyMetadata(NavLevel.Secondary, (d, _) => ((NavStrip)d).Rebuild()));

    public NavLevel Level
    {
        get => (NavLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    private readonly StackPanel _items = new() { Orientation = Orientation.Horizontal };
    private readonly Microsoft.UI.Xaml.Shapes.Rectangle _baseline = new()
    {
        Height = 1, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
    };
    private IList<string>? _labels;
    private IList<Color>?  _accents;
    private int            _selectedIndex;

    /// <summary>Raised when the operator picks an item — not when the index is set from code.</summary>
    public event EventHandler<int>? SelectionChanged;

    /// <summary>A Level 3 strip over the given labels: tertiary size, with the shared baseline.</summary>
    public static NavStrip Capabilities(params string[] labels)
        => new() { Level = NavLevel.Tertiary, ShowBaseline = true, Items = labels };

    public NavStrip()
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        // The Crown's horizon-line colour (#252D38), strongest in the middle and fading out towards both ends.
        // Stops are offsets, so the fade is the same proportion of the line whatever width it is given.
        _baseline.Fill = new Microsoft.UI.Xaml.Media.LinearGradientBrush
        {
            StartPoint    = new Windows.Foundation.Point(0, 0),
            EndPoint      = new Windows.Foundation.Point(1, 0),
            GradientStops =
            {
                new Microsoft.UI.Xaml.Media.GradientStop { Offset = 0.00, Color = Color.FromArgb(0x00, 0x25, 0x2D, 0x38) },
                new Microsoft.UI.Xaml.Media.GradientStop { Offset = 0.20, Color = Color.FromArgb(0x70, 0x25, 0x2D, 0x38) },
                new Microsoft.UI.Xaml.Media.GradientStop { Offset = 0.35, Color = Color.FromArgb(0xA0, 0x25, 0x2D, 0x38) },
                new Microsoft.UI.Xaml.Media.GradientStop { Offset = 0.65, Color = Color.FromArgb(0xA0, 0x25, 0x2D, 0x38) },
                new Microsoft.UI.Xaml.Media.GradientStop { Offset = 0.80, Color = Color.FromArgb(0x70, 0x25, 0x2D, 0x38) },
                new Microsoft.UI.Xaml.Media.GradientStop { Offset = 1.00, Color = Color.FromArgb(0x00, 0x25, 0x2D, 0x38) },
            },
        };

        var scroller = new ScrollViewer
        {
            // Sideways only, and only when needed: a strip that does not fit scrolls, never wraps or clips.
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode          = ScrollMode.Auto,
            VerticalScrollBarVisibility   = ScrollBarVisibility.Disabled,
            VerticalScrollMode            = ScrollMode.Disabled,
            Content                       = _items,
        };
        var layers = new Grid();
        layers.Children.Add(_baseline);
        layers.Children.Add(scroller);
        Content = layers;
    }

    public IList<string>? Items
    {
        get => _labels;
        set { _labels = value; Rebuild(); }
    }

    /// <summary>Optional per-item accent colours (the phase navigation uses them); items past the list keep the default.</summary>
    public IList<Color>? Accents
    {
        get => _accents;
        set { _accents = value; ApplyStates(); }
    }

    /// <summary>
    /// Draws one faint line across the strip's full width at its top edge, which is also where each active
    /// tab's indicator sits — so the line is the strip's upper boundary and the selected tab lights a segment of
    /// it, with its glow falling below. A strip with the baseline stretches to the width it is given.
    /// </summary>
    public bool ShowBaseline
    {
        get => _baseline.Visibility == Visibility.Visible;
        set
        {
            _baseline.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            HorizontalAlignment  = value ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
            Margin               = value ? new Thickness(0, 10, 0, 12) : new Thickness(0);   // room above (profile) and below (first card)
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set { _selectedIndex = value; ApplyStates(); }
    }

    private void Rebuild()
    {
        foreach (var child in _items.Children.OfType<PanelNavButton>())
            child.Click -= OnItemClick;
        _items.Children.Clear();

        // Side margins keep the first and last button's glow from being clipped by the scroll viewport.
        // Tertiary: 40 is the button glow's 40 px sideways bleed, so the first tab's glow fades out before the
        // panel's left edge instead of being cut off against it (its label sits 12 px right of Level 2's).
        double side = Level == NavLevel.Tertiary ? 40 : 24;
        _items.Margin = new Thickness(side, 0, side, 0);

        if (_labels is null) return;

        for (int i = 0; i < _labels.Count; i++)
        {
            var button = new PanelNavButton
            {
                Level   = Level,
                Content = _labels[i].ToUpperInvariant(),
                Tag     = i,
            };
            button.Click += OnItemClick;
            _items.Children.Add(button);
        }

        ApplyStates();
    }

    private void ApplyStates()
    {
        for (int i = 0; i < _items.Children.Count; i++)
        {
            if (_items.Children[i] is not PanelNavButton button) continue;

            button.IsActive = i == _selectedIndex;
            if (_accents is { Count: > 0 } accents && i < accents.Count)
                button.AccentColor = accents[i];
        }
    }

    private void OnItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is not PanelNavButton { Tag: int index }) return;

        SelectedIndex = index;
        SelectionChanged?.Invoke(this, index);
    }
}
