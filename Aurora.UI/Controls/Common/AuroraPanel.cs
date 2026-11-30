using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace Aurora.UI.Controls.Common;

public sealed class PaletteSwatchColors(Color primary, Color secondary, Color accent)
{
    public Color Primary   { get; } = primary;
    public Color Secondary { get; } = secondary;
    public Color Accent    { get; } = accent;
}

public sealed class AuroraPanel : ContentControl
{
    // ── Dependency Properties ─────────────────────────────────────────────

    public static readonly DependencyProperty NavigationItemsProperty =
        DependencyProperty.Register(nameof(NavigationItems), typeof(IList<string>),
            typeof(AuroraPanel), new PropertyMetadata(null, (d, _) => ((AuroraPanel)d).PushNavigation()));

    public static readonly DependencyProperty SelectedNavigationIndexProperty =
        DependencyProperty.Register(nameof(SelectedNavigationIndex), typeof(int),
            typeof(AuroraPanel), new PropertyMetadata(0, OnSelectedIndexChanged));

    public static readonly DependencyProperty ShowTopBorderProperty =
        DependencyProperty.Register(nameof(ShowTopBorder), typeof(bool),
            typeof(AuroraPanel), new PropertyMetadata(false, OnShowTopBorderChanged));

    public static readonly DependencyProperty NavigationAccentsProperty =
        DependencyProperty.Register(nameof(NavigationAccents), typeof(IList<Color>),
            typeof(AuroraPanel), new PropertyMetadata(null, (d, _) => ((AuroraPanel)d).PushNavigation()));

    public static readonly DependencyProperty PaletteColorsProperty =
        DependencyProperty.Register(nameof(PaletteColors), typeof(PaletteSwatchColors),
            typeof(AuroraPanel), new PropertyMetadata(null, OnPaletteColorsChanged));

    // ── Public API ────────────────────────────────────────────────────────

    public IList<string> NavigationItems
    {
        get => (IList<string>)GetValue(NavigationItemsProperty);
        set => SetValue(NavigationItemsProperty, value);
    }

    public int SelectedNavigationIndex
    {
        get => (int)GetValue(SelectedNavigationIndexProperty);
        set => SetValue(SelectedNavigationIndexProperty, value);
    }

    public bool ShowTopBorder
    {
        get => (bool)GetValue(ShowTopBorderProperty);
        set => SetValue(ShowTopBorderProperty, value);
    }

    public IList<Color> NavigationAccents
    {
        get => (IList<Color>)GetValue(NavigationAccentsProperty);
        set => SetValue(NavigationAccentsProperty, value);
    }

    public PaletteSwatchColors? PaletteColors
    {
        get => (PaletteSwatchColors?)GetValue(PaletteColorsProperty);
        set => SetValue(PaletteColorsProperty, value);
    }

    // Convenience property for single-item panels (e.g. AudioPage).
    // Sets NavigationItems to a one-element list; no XAML change needed on callers.
    public string NavigationLabel
    {
        get => NavigationItems is { Count: > 0 } ? NavigationItems[0] : string.Empty;
        set => NavigationItems = new List<string> { value };
    }

    public event EventHandler<int>? NavigationSelectionChanged;

    // ── Template ──────────────────────────────────────────────────────────

    private NavStrip?      _navStrip;
    private Rectangle?     _topBorder;
    private Rectangle?     _swatchPrimary;
    private Rectangle?     _swatchSecondary;
    private Rectangle?     _swatchAccent;
    private UIElement?     _swatchRow;

    public AuroraPanel()
    {
        DefaultStyleKey = typeof(AuroraPanel);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        if (_navStrip is not null)
            _navStrip.SelectionChanged -= OnNavSelectionChanged;

        _navStrip        = GetTemplateChild("NavStrip")        as NavStrip;
        _topBorder       = GetTemplateChild("TopBorder")       as Rectangle;
        _swatchPrimary   = GetTemplateChild("SwatchPrimary")   as Rectangle;
        _swatchSecondary = GetTemplateChild("SwatchSecondary") as Rectangle;
        _swatchAccent    = GetTemplateChild("SwatchAccent")    as Rectangle;
        _swatchRow       = GetTemplateChild("SwatchRow")       as UIElement;

        if (_navStrip is not null)
            _navStrip.SelectionChanged += OnNavSelectionChanged;

        ApplyTopBorderVisibility();
        PushNavigation();
        ApplyPaletteColors();
    }

    // ── Navigation — the strip owns its buttons; the panel owns the selection DPs ─────────────

    private void OnNavSelectionChanged(object? sender, int index)
    {
        SelectedNavigationIndex = index;
        NavigationSelectionChanged?.Invoke(this, index);
    }

    private void PushNavigation()
    {
        if (_navStrip is null) return;

        _navStrip.Items         = NavigationItems;
        _navStrip.Accents       = NavigationAccents;
        _navStrip.SelectedIndex = SelectedNavigationIndex;
    }

    private static void OnSelectedIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (((AuroraPanel)d)._navStrip is { } strip) strip.SelectedIndex = (int)e.NewValue;
    }

    private static void OnShowTopBorderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((AuroraPanel)d).ApplyTopBorderVisibility();
    }

    private static void OnPaletteColorsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((AuroraPanel)d).ApplyPaletteColors();
    }

    private void ApplyTopBorderVisibility()
    {
        if (_topBorder is not null)
            _topBorder.Visibility = ShowTopBorder ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyPaletteColors()
    {
        var colors = PaletteColors;

        if (_swatchRow is not null)
            _swatchRow.Visibility = colors is not null ? Visibility.Visible : Visibility.Collapsed;

        if (colors is null) return;

        if (_swatchPrimary   is not null) _swatchPrimary.Fill   = new SolidColorBrush(colors.Primary);
        if (_swatchSecondary is not null) _swatchSecondary.Fill = new SolidColorBrush(colors.Secondary);
        if (_swatchAccent    is not null) _swatchAccent.Fill    = new SolidColorBrush(colors.Accent);
    }
}
