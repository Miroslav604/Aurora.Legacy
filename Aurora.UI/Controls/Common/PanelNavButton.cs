using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace Aurora.UI.Controls.Common;

/// <summary>
/// Which tier of navigation a <see cref="PanelNavButton"/> or <see cref="NavStrip"/> presents. The Crown is
/// Level 1 (<see cref="Primary"/>) and has its own button; Studio's engine tabs and the other panel strips are
/// <see cref="Secondary"/>; a capability strip inside an engine is <see cref="Tertiary"/>. The levels differ in
/// size and weight only — states and interaction are the same.
/// </summary>
public enum NavLevel { Primary = 1, Secondary = 2, Tertiary = 3 }

/// <summary>Level metrics, read from the <c>NavL*</c> theme resources the Crown's style also reads.</summary>
internal static class NavTokens
{
    internal static double Height(NavLevel level)      => Get<double>(level, "Height",      level switch { NavLevel.Primary => 64, NavLevel.Secondary => 44, _ => 32 });
    internal static double FontSize(NavLevel level)    => Get<double>(level, "FontSize",    level switch { NavLevel.Primary => 14.5, NavLevel.Secondary => 13.5, _ => 11.5 });
    internal static double LabelMargin(NavLevel level) => level == NavLevel.Primary ? 0 : Get<double>(level, "LabelMargin", level == NavLevel.Secondary ? 14 : 10);
    /// <summary>A level's default accent. Levels 2 and 3 have theme colours; a strip given per-item accents overrides them.</summary>
    internal static Color Accent(NavLevel level) => level switch
    {
        NavLevel.Tertiary => Resource("NavL3Accent", Color.FromArgb(0xFF, 0x3E, 0xE0, 0x8F)),
        _                 => Resource("NavL2Accent", Color.FromArgb(0xFF, 0x82, 0x66, 0xFF)),
    };

    internal static int    CharSpacing(NavLevel level) => Get<int>(level, "CharSpacing", level switch { NavLevel.Primary => 70, NavLevel.Secondary => 55, _ => 45 });

    internal static global::Windows.UI.Text.FontWeight Weight(NavLevel level) => level switch
    {
        NavLevel.Primary  => FontWeights.Normal,
        NavLevel.Tertiary => FontWeights.Medium,
        _                 => FontWeights.SemiBold,
    };

    private static Color Resource(string key, Color fallback)
        => Application.Current?.Resources.TryGetValue(key, out var v) == true && v is Color color ? color : fallback;

    // TryGetValue, not the indexer: the tokens live in a merged dictionary, and a missing one should fall back, not throw.
    private static T Get<T>(NavLevel level, string name, T fallback)
        => Application.Current?.Resources.TryGetValue($"NavL{(int)level}{name}", out var v) == true && v is T value ? value : fallback;
}

public sealed class PanelNavButton : NavButtonBase
{
    public static readonly DependencyProperty AccentColorProperty =
        DependencyProperty.Register(
            nameof(AccentColor),
            typeof(Color),
            typeof(PanelNavButton),
            // AuroraBrush.Focus, spelled out rather than read from the theme: this runs at type
            // initialisation, which can precede the application's resources being loaded.
            new PropertyMetadata(Color.FromArgb(0xFF, 0x82, 0x66, 0xFF), OnAccentColorChanged));

    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(
            nameof(Level),
            typeof(NavLevel),
            typeof(PanelNavButton),
            new PropertyMetadata(NavLevel.Secondary, OnLevelChanged));

    public Color AccentColor
    {
        get => (Color)GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    public NavLevel Level
    {
        get => (NavLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    private Rectangle? _contentGlow;
    private Rectangle? _hoverGlow;
    private Rectangle? _selectionIndicator;
    private Rectangle? _topGlow;

    public PanelNavButton()
    {
        DefaultStyleKey = typeof(PanelNavButton);
    }

    /// <summary>
    /// The accent in force: the one set on this button (a strip with per-item accents sets it), otherwise the
    /// level's theme colour.
    /// </summary>
    private Color EffectiveAccent =>
        ReadLocalValue(AccentColorProperty) != DependencyProperty.UnsetValue ? AccentColor : NavTokens.Accent(Level);

    protected override Brush ActiveForeground => new SolidColorBrush(EffectiveAccent);

    protected override void OnTemplateApplied()
    {
        _contentGlow        = GetTemplateChild("ContentGlow")        as Rectangle;
        _hoverGlow          = GetTemplateChild("HoverGlow")          as Rectangle;
        _selectionIndicator = GetTemplateChild("SelectionIndicator") as Rectangle;
        _topGlow            = GetTemplateChild("TopGlow")            as Rectangle;
        ApplyAccentBrushes();
        ApplyLevel();
    }

    private static void OnLevelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((PanelNavButton)d).ApplyLevel();

    private static void OnAccentColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var btn = (PanelNavButton)d;
        btn.ApplyAccentBrushes();
        btn.UpdateForeground();
    }

    /// <summary>Applies the level's height, label typography and glow height. Nothing else varies by level.</summary>
    private void ApplyLevel()
    {
        var level = Level;
        Height = NavTokens.Height(level);
        ApplyAccentBrushes();
        UpdateForeground();

        if (_contentGlow is not null) _contentGlow.Height = Height;
        if (_hoverGlow   is not null) _hoverGlow.Height   = Height;

        if (Label is { } label)
        {
            label.FontSize         = NavTokens.FontSize(level);
            label.FontWeight       = NavTokens.Weight(level);
            label.CharacterSpacing = NavTokens.CharSpacing(level);
            label.Margin           = new Thickness(NavTokens.LabelMargin(level), 0, NavTokens.LabelMargin(level), 0);
        }
    }

    private void ApplyAccentBrushes()
    {
        var c = EffectiveAccent;

        if (_contentGlow is not null)
            _contentGlow.Fill = new RadialGradientBrush
            {
                Center         = new Windows.Foundation.Point(0.5, 0.12),
                GradientOrigin = new Windows.Foundation.Point(0.5, 0.12),
                RadiusX        = 0.58,
                RadiusY        = 0.70,
                GradientStops  =
                {
                    new GradientStop { Offset = 0.00, Color = Color.FromArgb(0x55, c.R, c.G, c.B) },
                    new GradientStop { Offset = 0.25, Color = Color.FromArgb(0x33, c.R, c.G, c.B) },
                    new GradientStop { Offset = 0.55, Color = Color.FromArgb(0x12, c.R, c.G, c.B) },
                    new GradientStop { Offset = 1.00, Color = Color.FromArgb(0x00, 0x00, 0x00, 0x00) },
                },
            };

        if (_selectionIndicator is not null)
        {
            // Bell-curve gradient: accent on flanks, white hot-spot at centre
            byte mid = (byte)((c.R / 2 + c.B / 2) > 128 ? 0xB8 : 0xC8);
            _selectionIndicator.Fill = new LinearGradientBrush
            {
                StartPoint    = new Windows.Foundation.Point(0, 0),
                EndPoint      = new Windows.Foundation.Point(1, 0),
                GradientStops =
                {
                    new GradientStop { Offset = 0.00, Color = Color.FromArgb(0x00, c.R, c.G, c.B) },
                    new GradientStop { Offset = 0.15, Color = Color.FromArgb(0x33, c.R, c.G, c.B) },
                    new GradientStop { Offset = 0.42, Color = Color.FromArgb(0x88, c.R, c.G, c.B) },
                    new GradientStop { Offset = 0.47, Color = Color.FromArgb(0xEE, mid, mid, 0xFF) },
                    new GradientStop { Offset = 0.50, Color = Color.FromArgb(0xFF, 0xEE, 0xF4, 0xFF) },
                    new GradientStop { Offset = 0.53, Color = Color.FromArgb(0xEE, mid, mid, 0xFF) },
                    new GradientStop { Offset = 0.58, Color = Color.FromArgb(0x88, c.R, c.G, c.B) },
                    new GradientStop { Offset = 0.85, Color = Color.FromArgb(0x33, c.R, c.G, c.B) },
                    new GradientStop { Offset = 1.00, Color = Color.FromArgb(0x00, c.R, c.G, c.B) },
                },
            };
        }

        if (_topGlow is not null)
            _topGlow.Fill = new LinearGradientBrush
            {
                StartPoint    = new Windows.Foundation.Point(0, 0),
                EndPoint      = new Windows.Foundation.Point(1, 0),
                GradientStops =
                {
                    new GradientStop { Offset = 0.00, Color = Color.FromArgb(0x00, 0x00, 0x00, 0x00) },
                    new GradientStop { Offset = 0.50, Color = Color.FromArgb(0x20, c.R, c.G, c.B) },
                    new GradientStop { Offset = 1.00, Color = Color.FromArgb(0x00, 0x00, 0x00, 0x00) },
                },
            };
    }
}
