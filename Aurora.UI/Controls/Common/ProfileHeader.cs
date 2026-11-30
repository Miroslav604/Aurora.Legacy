using Aurora.UI.Themes;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Common;

/// <summary>
/// The profile selector every Studio engine shows, in one fixed-height block: the engine's profile picker at full
/// width, with a Catalog / Tuned indication. Studio hosts the active engine's header in its persistent region
/// above the scrolling workspace, so it sits at the same position on every tab and never scrolls away.
/// </summary>
/// <remarks>
/// A profile belongs to the engine, not to any capability inside it: choosing one replaces every setting of the
/// engine, and moving between capabilities never touches it. The engine control keeps all picker behaviour —
/// it fills <see cref="Picker"/>, handles its selection, and keeps it truthful; this control only presents it.
/// The indication follows the picker: on a catalog entry it reads CATALOG, on "— custom —" (an edit, or settings
/// that match no catalog profile) it reads TUNED, the same word as the footer's TUNED button.
/// <para>
/// Two presentations: the card (default) and <see cref="Flat"/> — no card, no caption, the explanation moved to the
/// indicator's tooltip — for an engine whose capability navigation sits directly beneath it.
/// </para>
/// </remarks>
public sealed class ProfileHeader : UserControl
{
    /// <summary>Fixed height of the card presentation, so the header never moves between engines or profiles.</summary>
    public const double HeaderHeight = 132;

    /// <summary>Fixed height of the flat presentation: title row plus a two-description-line picker, nothing else.</summary>
    public const double FlatHeight = 92;

    public ComboBox Picker { get; } = new()
    {
        HorizontalAlignment        = HorizontalAlignment.Stretch,
        VerticalAlignment          = VerticalAlignment.Center,
        MinHeight                  = 64,
    };

    private readonly TextBlock _badge   = new() { FontSize = 9, FontWeight = FontWeights.SemiBold, CharacterSpacing = 120 };
    private readonly TextBlock _caption = new() { FontSize = 9, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = 0.5 };
    private readonly Border    _frame   = new();
    private readonly TextBlock _title   = new();
    private bool               _flat;

    public ProfileHeader()
    {
        var title = _title;
        title.Text              = "Profile";
        title.FontSize          = 12;
        title.FontWeight        = FontWeights.Medium;
        title.Opacity           = 0.8;
        title.Foreground        = AuroraTheme.GetBrush("AuroraBrush.Text");
        title.VerticalAlignment = VerticalAlignment.Center;
        _badge.HorizontalAlignment = HorizontalAlignment.Right;
        _badge.VerticalAlignment   = VerticalAlignment.Center;
        _caption.Foreground        = AuroraTheme.GetBrush("AuroraBrush.TextMuted");

        var top = new Grid();
        top.Children.Add(title);
        top.Children.Add(_badge);

        var body = new Grid { RowSpacing = 6 };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(top, 0);
        Grid.SetRow(Picker, 1);
        Grid.SetRow(_caption, 2);
        body.Children.Add(top);
        body.Children.Add(Picker);
        body.Children.Add(_caption);

        _frame.Child = body;
        Content = _frame;

        Picker.SelectionChanged += (_, _) => Refresh();
        ApplyPresentation();
        Refresh();
    }

    /// <summary>
    /// Flat presentation: no card (background, border, corners, padding), no caption beneath the picker and no
    /// CATALOG / TUNED indicator (the Crown's TUNED already reports it). The explanation moves to the title's tooltip.
    /// </summary>
    public bool Flat
    {
        get => _flat;
        set { _flat = value; ApplyPresentation(); Refresh(); }
    }

    private void ApplyPresentation()
    {
        if (_flat)
        {
            _frame.Height          = FlatHeight;
            _frame.Padding         = new Thickness(0);
            _frame.Background      = null;
            _frame.BorderBrush     = null;
            _frame.BorderThickness = new Thickness(0);
            _frame.CornerRadius    = new CornerRadius(0);
            _caption.Visibility    = Visibility.Collapsed;
            _badge.Visibility      = Visibility.Collapsed;   // the Crown's TUNED already says it
        }
        else
        {
            _frame.Height          = HeaderHeight;
            _frame.Padding         = new Thickness(12);
            _frame.Background      = AuroraTheme.GetBrush("AuroraBrush.Surface");
            _frame.BorderBrush     = AuroraTheme.GetBrush("AuroraBrush.Border");
            _frame.BorderThickness = new Thickness(1);
            _frame.CornerRadius    = new CornerRadius(6);
            _caption.Visibility    = Visibility.Visible;
            _badge.Visibility      = Visibility.Visible;
        }
    }

    private void Refresh()
    {
        bool custom = Picker.SelectedItem is not ComboBoxItem { Tag: not null };

        string explanation = custom
            ? "Tuned — settings differ from every catalog profile. Choose one to start again."
            : "Catalog profile — choosing another replaces every setting of this engine.";

        _badge.Text       = custom ? "TUNED" : "CATALOG";
        _badge.Foreground = AuroraTheme.GetBrush(custom ? "AuroraBrush.Warning" : "AuroraBrush.TextMuted");
        _badge.Opacity    = custom ? 1.0 : 0.6;
        _caption.Text     = explanation;
        ToolTipService.SetToolTip(_title, _flat ? explanation : null);
    }
}
