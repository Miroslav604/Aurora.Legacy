using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace Aurora.UI.Controls.Common;

/// <summary>
/// One vibe tile: the phase image behind a dim tint and a bottom fade, an uppercase label along
/// the lower edge, and an accent glow that bleeds out behind the card. Used by the Live and Vibes
/// pages, which present the same choice and so must look the same making it.
/// </summary>
/// <remarks>
/// Both pages used to build their own tile, and the two drifted: Live gained the bottom fade, the
/// spaced uppercase label and the glow, while Vibes kept an earlier centred 13 pt label. Holding
/// the appearance in one place is the whole point of this class — there is no second copy left to
/// fall behind.
///
/// Hover used to fall back to a colour-blind grey (<c>Muted</c>) while only the active state used
/// the Phase accent — the one piece of "consistent behaviour with the Live effect pills" that
/// actually applied here, since those pills never had an image to begin with. Hover now reads the
/// same accent as active, just lighter, on the same alpha curve this tile already had tuned
/// against the photo underneath it.
/// </remarks>
internal sealed class VibeTile
{
    /// <summary>Cool blue-white, used for the idle label and idle border only now.</summary>
    private static readonly Color Muted = Color.FromArgb(0xFF, 0xD8, 0xDD, 0xE6);

    private readonly Rectangle _tint;
    private readonly TextBlock _label;
    private readonly Border    _glow;

    /// <summary>
    /// The element to place in the tile host. Wraps the button so the glow can render behind it.
    /// </summary>
    internal Grid Cell { get; }

    /// <summary>
    /// The clickable surface. <see cref="FrameworkElement.Tag"/> carries the vibe name, so click
    /// and pointer handlers can identify the tile without capturing it.
    /// </summary>
    internal Button Button { get; }

    /// <summary>True for a reserved, undesigned slot: shown subdued, takes no input, never activates anything.</summary>
    internal bool IsDraft { get; }

    /// <summary>
    /// Builds the tile in its inactive state. Callers follow up with
    /// <see cref="ApplyState"/> once the selected vibe is known.
    /// </summary>
    internal VibeTile(string vibeName, string displayName, string imagePath, bool draft = false)
    {
        IsDraft = draft;

        // A draft is not a Vibe: no phase image (nothing to preview), and it never takes input, so it cannot be mistaken for one or activated.
        var image = draft ? null : new Image
        {
            Source              = new BitmapImage(new Uri(imagePath)),
            Stretch             = Stretch.UniformToFill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment   = VerticalAlignment.Center,
        };

        // Black overlay — how much of the phase image is revealed.
        _tint = new Rectangle
        {
            Fill             = new SolidColorBrush(draft ? Color.FromArgb(0xFF, 0x13, 0x15, 0x1A) : Microsoft.UI.Colors.Black),
            Opacity          = draft ? 1.0 : 0.70,
            IsHitTestVisible = false,
        };

        // Darkens the lower third so the label stays legible over any part of the image.
        var bottomFade = new Rectangle
        {
            IsHitTestVisible = false,
            Fill = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0.55),
                EndPoint   = new Windows.Foundation.Point(0, 1.0),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(0,   0, 0, 0), Offset = 0.0 },
                    new GradientStop { Color = Color.FromArgb(210, 0, 0, 0), Offset = 1.0 },
                },
            },
        };

        _label = new TextBlock
        {
            Text                = displayName.ToUpperInvariant(),
            FontSize            = 11,
            FontWeight          = Microsoft.UI.Text.FontWeights.SemiBold,
            CharacterSpacing    = 60,
            VerticalAlignment   = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment       = TextAlignment.Center,
            Foreground          = new SolidColorBrush(Color.FromArgb(draft ? (byte)0x44 : (byte)0x88, Muted.R, Muted.G, Muted.B)),
            Margin              = new Thickness(0, 0, 0, 5),
        };

        var content = new Grid();
        if (image is not null) content.Children.Add(image);
        content.Children.Add(_tint);
        content.Children.Add(bottomFade);
        content.Children.Add(_label);

        // No background — the image is the background.
        Button = new Button
        {
            Content                    = content,
            Style                      = (Style)Application.Current.Resources["FixtureChipLockedStyle"],
            HorizontalAlignment        = HorizontalAlignment.Stretch,
            VerticalAlignment          = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment   = VerticalAlignment.Stretch,
            Background                 = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderBrush                = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)),
            BorderThickness            = new Thickness(1),
            CornerRadius               = new CornerRadius(8),
            Padding                    = new Thickness(0),
            Tag                        = vibeName,
            IsHitTestVisible           = !draft,
            IsTabStop                  = !draft,
        };
        if (draft) Button.BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));

        // Negative margin bleeds the glow past the card edge. Sits below the button in the cell.
        _glow = new Border
        {
            Background       = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            CornerRadius     = new CornerRadius(12),
            Margin           = new Thickness(-6),
            IsHitTestVisible = false,
        };

        Cell = new Grid();
        Cell.Children.Add(_glow);
        Cell.Children.Add(Button);
    }

    /// <summary>
    /// Repaints the tile for its selection state. Tint, label, border and glow always move
    /// together, so every state change goes through here rather than touching one of them.
    /// </summary>
    internal void ApplyState(Color accent, bool active, bool hovering)
    {
        // Active is almost clear, hover lifts slightly, inactive is heavily dimmed.
        _tint.Opacity = active ? 0.08 : hovering ? 0.45 : 0.70;

        // Hover reads the same accent as active — lighter, not a different colour. Idle is the
        // only state that falls back to the neutral Muted; it has no accent to justify one.
        _label.Foreground = new SolidColorBrush(active
            ? accent
            : hovering
                ? Color.FromArgb(0xEE, accent.R, accent.G, accent.B)
                : Color.FromArgb(0x88, Muted.R, Muted.G, Muted.B));

        Button.BorderBrush = new SolidColorBrush(active
            ? Color.FromArgb((byte)(accent.A * 0.55), accent.R, accent.G, accent.B)
            : hovering
                ? Color.FromArgb((byte)(accent.A * 0.35), accent.R, accent.G, accent.B)
                : Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));

        _glow.Background = new SolidColorBrush(active
            ? Color.FromArgb((byte)(accent.A * 0.07), accent.R, accent.G, accent.B)
            : hovering
                ? Color.FromArgb((byte)(accent.A * 0.04), accent.R, accent.G, accent.B)
                : Color.FromArgb(0x00, 0x00, 0x00, 0x00));
    }
}
