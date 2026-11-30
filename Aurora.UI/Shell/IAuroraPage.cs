namespace Aurora.UI.Shell;

/// <summary>
/// What the shell needs from a page: a point to start its own timers and a point to stop them.
/// </summary>
/// <remarks>
/// The five pages are concrete and known — this exists so the shell can hold them in one table rather
/// than three parallel lists. It had three (the content <c>switch</c>, the activate chain, the
/// deactivate chain) and they drifted, twice: Vibes was missing from the close path, which crashed
/// XAML on shutdown, and Audio was missing from both, which is why it drove itself from
/// <c>Loaded</c>/<c>Unloaded</c> and hit the same crash. One list cannot disagree with itself.
///
/// Implementers are <see cref="Microsoft.UI.Xaml.Controls.Page"/>s, because the shell also sets the
/// implementer as a <c>ContentControl</c>'s content.
/// </remarks>
internal interface IAuroraPage
{
    /// <summary>
    /// Called after this page becomes the shell's content. Starts whatever runs only while the page is
    /// on screen, and refreshes anything another page may have changed meanwhile.
    /// </summary>
    void OnPageActivated();

    /// <summary>
    /// Called when navigating away, and again when the window closes. Must leave nothing running that
    /// touches XAML — after close there is no XAML core left to touch.
    /// </summary>
    void OnPageDeactivated();
}
