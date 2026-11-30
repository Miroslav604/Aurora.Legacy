using Aurora.Show;
using Aurora.UI.Controls.Fixtures;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// Palette visualization for ColorEngineControl.
/// Shows the current palette (swatches + hue wheel) and four samples of how it could drift.
/// Non-interactive — display only.
/// </summary>
/// <remarks>
/// The samples are not a schedule. Hue drift is random within the band <c>DriftSpeed</c> sets, so
/// they illustrate the character of the drift rather than predicting the next four looks. The
/// layout is built to say so; see the evolution grid's comment in the XAML.
/// </remarks>
internal sealed partial class PalettePreviewControl : UserControl
{
    private const int FutureCount = 4;  // +1 through +4

    private IShowService? _showService;

    // Cached future simulation — only re-run when seed hue or profile changes.
    private float          _lastSeedHue  = -1f;
    private ColorProfile?  _lastProfile;
    private IReadOnlyList<ColorPalette> _cachedFuture = Array.Empty<ColorPalette>();

    // Pre-built swatch borders for the evolution grid — created once in LoadedHandler.
    private readonly Border[,] _evolutionSwatches = new Border[3, FutureCount + 1]; // [slot, col]

    internal PalettePreviewControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    internal void Initialize(IShowService showService)
        => _showService = showService;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        BuildEvolutionGrid();
    }

    // ── Public API ───────────────────────────────────────────────────────────

    /// <summary>
    /// Updates the current palette display and simulates future evolution.
    /// Pass the current palette, the active profile, and the current engine seed hue.
    /// </summary>
    internal void UpdatePalette(ColorPalette palette, ColorProfile profile, float seedHue)
    {
        // Current swatches
        SetSwatch(PrimarySwatch,   PrimaryHex,   palette.Primary);
        SetSwatch(SecondarySwatch, SecondaryHex, palette.Secondary);
        SetSwatch(AccentSwatch,    AccentHex,    palette.Accent);

        // Hue wheel — current markers. Diagram colours: the wheel says where the palette sits,
        // and a marker dimmed to the profile's Brightness is a marker you cannot find.
        HueWheel.PrimaryHue     = palette.PrimaryHue;
        HueWheel.SecondaryHue   = palette.SecondaryHue;
        HueWheel.AccentHue      = palette.AccentHue;
        HueWheel.PrimaryColor   = HueWheelControl.ToDiagramColor(palette.Primary);
        HueWheel.SecondaryColor = HueWheelControl.ToDiagramColor(palette.Secondary);
        HueWheel.AccentColor    = HueWheelControl.ToDiagramColor(palette.Accent);
        HueWheel.Saturation     = profile.Saturation;

        DescribeForecast(profile);

        // Re-simulate only when seed hue or profile changes — prevents flickering.
        if (_showService != null &&
            (Math.Abs(seedHue - _lastSeedHue) > 0.01f || !ReferenceEquals(profile, _lastProfile)))
        {
            _cachedFuture = _showService.SimulatePalette(seedHue, profile, FutureCount);
            _lastSeedHue  = seedHue;
            _lastProfile  = profile;
            HueWheel.SetFuturePositions(_cachedFuture);
        }

        // Evolution grid — column 0 = Now, columns 1..4 = cached drift samples.
        // All swatches at full opacity; see the XAML for why they are not faded by distance.
        UpdateEvolutionColumn(0, palette);
        for (int i = 0; i < _cachedFuture.Count; i++)
            UpdateEvolutionColumn(i + 1, _cachedFuture[i]);

        // A source that yields fewer samples than columns leaves the rest empty; clear
        // whatever a previous profile drew there rather than leave it looking like this one's.
        for (int col = _cachedFuture.Count + 1; col <= FutureCount; col++)
            ClearEvolutionColumn(col);
    }

    private void ClearEvolutionColumn(int col)
    {
        if (_evolutionSwatches[0, col] is null) return;
        for (int slot = 0; slot < 3; slot++)
            _evolutionSwatches[slot, col].Background = new SolidColorBrush(Color.FromArgb(255, 30, 34, 40));
    }

    /// <summary>
    /// Says what the right-hand columns are. Every mode's future is random, so none
    /// of them is a schedule — the caption names the draw rather than leaving a row of swatches to read as a promise.
    /// </summary>
    private void DescribeForecast(ColorProfile profile)
    {
        (FutureHeader.Text, ForecastCaption.Text) = profile.Generation switch
        {
            PaletteGeneration.Curated => ("Sample picks",
                "Illustration only — each look draws one palette at random from the enabled set, never the same one twice running."),
            _ => profile.Progression switch
            {
                HueProgression.Random => ("Possible next palettes",
                    "Illustration only — each look jumps to an unpredictable hue at least a Hue Step away, so the real next looks will differ."),
                _ => ("Possible next palettes",
                    "Illustration only — each look advances the hue by a random step within the Hue Step band."),
            },
        };
    }

    // ── Grid construction ────────────────────────────────────────────────────

    private void BuildEvolutionGrid()
    {
        for (int col = 0; col <= FutureCount; col++)
        {
            _evolutionSwatches[0, col] = MakeSwatch();
            _evolutionSwatches[1, col] = MakeSwatch();
            _evolutionSwatches[2, col] = MakeSwatch();

            PrimaryEvolution.Children.Add(_evolutionSwatches[0, col]);
            Grid.SetColumn(_evolutionSwatches[0, col], GridColumnFor(col));

            SecondaryEvolution.Children.Add(_evolutionSwatches[1, col]);
            Grid.SetColumn(_evolutionSwatches[1, col], GridColumnFor(col));

            AccentEvolution.Children.Add(_evolutionSwatches[2, col]);
            Grid.SetColumn(_evolutionSwatches[2, col], GridColumnFor(col));
        }
    }

    /// <summary>
    /// Maps a palette column (0 = now, 1..N = drift samples) to its grid column. Grid column 1 is
    /// a fixed-width spacer separating what is happening from what merely could, so everything
    /// after "now" sits one place further right.
    /// </summary>
    private static int GridColumnFor(int col) => col == 0 ? 0 : col + 1;

    private static Border MakeSwatch() => new()
    {
        Height        = 14,
        CornerRadius  = new CornerRadius(3),
        Margin        = new Thickness(2, 0, 2, 0),
        Background    = new SolidColorBrush(Color.FromArgb(255, 30, 34, 40)),
        BorderBrush   = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
        BorderThickness = new Thickness(1),
    };

    private void UpdateEvolutionColumn(int col, ColorPalette palette)
    {
        if (_evolutionSwatches[0, col] is null) return;
        SetEvolutionSwatch(_evolutionSwatches[0, col], palette.Primary);
        SetEvolutionSwatch(_evolutionSwatches[1, col], palette.Secondary);
        SetEvolutionSwatch(_evolutionSwatches[2, col], palette.Accent);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// The chip shows what the fixture will look like; the label states the value being sent.
    /// </summary>
    /// <remarks>
    /// Two different readings, both wanted. The hex is data — it is the palette colour exactly
    /// as <c>ColorEngine</c> produced it, Brightness included, and it is what a console operator
    /// reads when they want the number. The chip is a picture of the room, so it goes through
    /// the same encoding the lens visuals use and therefore agrees with the fixture card beside
    /// it. They differ at low Brightness on purpose; that is the distinction between the value
    /// and the look, not a mismatch.
    /// </remarks>
    private static void SetSwatch(Border border, TextBlock hexLabel, Aurora.Rig.RgbColor color)
    {
        var exact = RgbToWindowsColor(color);
        border.Background = new SolidColorBrush(ToRoomColor(color));
        hexLabel.Text     = $"#{exact.R:X2}{exact.G:X2}{exact.B:X2}";
    }

    private static void SetEvolutionSwatch(Border border, Aurora.Rig.RgbColor color)
    {
        border.Background = new SolidColorBrush(ToRoomColor(color));
    }

    /// <summary>
    /// A palette colour as the room will look: full chroma, scaled by the shared perceptual
    /// curve. The same two steps <c>LensVisual</c> applies, so a swatch and a fixture card at
    /// the same Brightness match. Feeding the pre-dimmed colour straight to a brush instead —
    /// which is what this did — attenuates linearly and reads as roughly a third as bright.
    /// </summary>
    private static Color ToRoomColor(Aurora.Rig.RgbColor c)
    {
        float peak = Math.Max(c.R, Math.Max(c.G, c.B));
        if (peak <= 0f) return Color.FromArgb(255, 0, 0, 0);

        double level = EmitterPreview.ToDisplayLevel(peak);
        return Color.FromArgb(255,
            ToByte(c.R / peak * level),
            ToByte(c.G / peak * level),
            ToByte(c.B / peak * level));
    }

    private static byte ToByte(double v) => (byte)Math.Clamp(Math.Round(v * 255.0), 0, 255);

    private static Color RgbToWindowsColor(Aurora.Rig.RgbColor c) =>
        HueWheelControl.RgbToWindowsColor(c);
}
