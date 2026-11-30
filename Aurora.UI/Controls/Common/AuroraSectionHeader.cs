using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Common;

/// <summary>
/// A label that subdivides an <see cref="AuroraPanel"/>'s content region into groups —
/// ENGINE SUMMARY, PROFILES, EFFECTS. The lower-level partner to <see cref="AuroraPanel"/>:
/// never used at the panel level, and <see cref="AuroraPanel"/> is never used as a divider.
/// </summary>
/// <remarks>
/// A control rather than a <c>Style</c> on <c>TextBlock</c> so the intent is named at the call
/// site and the six properties that make up the look cannot be half-copied. Eight identical
/// hand-rolled copies stood here before — five engine controls, Live twice, Vibes once.
/// The look itself lives in <c>AuroraTheme.xaml</c>.
/// </remarks>
public sealed class AuroraSectionHeader : Control
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string),
            typeof(AuroraSectionHeader), new PropertyMetadata(""));

    /// <summary>The section name. Written upper-case at the call site, as the label is not transformed.</summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public AuroraSectionHeader()
    {
        DefaultStyleKey = typeof(AuroraSectionHeader);
    }
}
