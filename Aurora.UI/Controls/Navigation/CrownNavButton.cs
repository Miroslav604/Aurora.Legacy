using Aurora.UI.Controls.Common;
using Aurora.UI.Shell;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Aurora.UI.Controls.Navigation;

/// <summary>
/// A navigation button for <see cref="Aurora.UI.Controls.Navigation.AuroraCrown"/> — Level 1.
/// Active/hover behaviour is shared with the other levels through <see cref="NavButtonBase"/>; this adds the
/// page it stands for and the Crown's own accent. Does not navigate — it only fires the standard Button Click
/// event, which AuroraCrown handles to raise NavigationRequested.
/// </summary>
/// <remarks>
/// Stays a plain <c>Button</c> subclass (not a <c>NavStrip</c> item): the Crown's buttons sit in the title bar
/// and rely on Button-derived controls being excluded from the drag region automatically.
/// </remarks>
public sealed class CrownNavButton : NavButtonBase
{
    public static readonly DependencyProperty PageProperty =
        DependencyProperty.Register(
            nameof(Page),
            typeof(AuroraPage),
            typeof(CrownNavButton),
            new PropertyMetadata(AuroraPage.Live));

    public AuroraPage Page
    {
        get => (AuroraPage)GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    protected override Brush ActiveForeground => AuroraTheme.GetBrush("AuroraBrush.Accent");
}
