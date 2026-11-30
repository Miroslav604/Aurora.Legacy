using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Aurora.UI.Controls.Common;

/// <summary>
/// What every navigation button shares across the three navigation levels: an <see cref="IsActive"/> flag that
/// drives the template's <c>Active</c>/<c>Inactive</c> visual state, and a label whose colour follows
/// active / hover / idle. A subclass supplies only the colour an active label takes.
/// </summary>
/// <remarks>
/// The label colour is set imperatively rather than by the template's visual states so that
/// <c>CommonStates</c> transitions cannot overwrite the active colour. The Crown's button and the panel's
/// button used to carry separate copies of this logic. Navigation buttons only raise <c>Click</c>; they never
/// navigate, so selection can never change a profile, an override or live output by itself.
/// </remarks>
public abstract class NavButtonBase : Button
{
    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.Register(
            nameof(IsActive),
            typeof(bool),
            typeof(NavButtonBase),
            new PropertyMetadata(false, OnIsActiveChanged));

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>The template's <c>Label</c> part, once the template has been applied.</summary>
    protected TextBlock? Label { get; private set; }

    private bool _isPointerOver;

    /// <summary>Foreground of the label while active.</summary>
    protected abstract Brush ActiveForeground { get; }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        Label = GetTemplateChild("Label") as TextBlock;
        OnTemplateApplied();
        ApplyActiveState(useTransitions: false);
    }

    /// <summary>Called after <see cref="Label"/> is resolved, for subclasses with further template parts.</summary>
    protected virtual void OnTemplateApplied() { }

    private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((NavButtonBase)d).ApplyActiveState(useTransitions: true);

    private void ApplyActiveState(bool useTransitions)
    {
        VisualStateManager.GoToState(this, IsActive ? "Active" : "Inactive", useTransitions);
        UpdateForeground();
    }

    protected override void OnPointerEntered(PointerRoutedEventArgs e)
    {
        base.OnPointerEntered(e);
        _isPointerOver = true;
        UpdateForeground();
    }

    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        base.OnPointerExited(e);
        _isPointerOver = false;
        UpdateForeground();
    }

    protected void UpdateForeground()
    {
        if (Label is null) return;

        Label.Foreground = IsActive       ? ActiveForeground :
                           _isPointerOver ? AuroraTheme.GetBrush("AuroraBrush.Text") :
                                            AuroraTheme.GetBrush("AuroraBrush.TextMuted");
    }
}
