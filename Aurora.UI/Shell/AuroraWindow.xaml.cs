using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Windows.Foundation;
using Windows.Graphics;
using Windows.UI;
using Aurora.Dmx;
using Aurora.Rig;
using Aurora.Show;
using Aurora.UI.Pages;
using Aurora.UI.Services;

namespace Aurora.UI.Shell;

internal sealed partial class AuroraWindow : Window
{
    private readonly AudioUiSampler _audioSampler;

    /// <summary>
    /// Every page the crown can reach, built once. The only list of them — see
    /// <see cref="IAuroraPage"/> for what the three it replaced managed to disagree about.
    /// </summary>
    private readonly Dictionary<AuroraPage, IAuroraPage> _pages;

    private AuroraPage? _currentPage;

    internal AuroraWindow(
        AudioUiSampler audioSampler,
        IDmxService dmxService,
        RigDefinition rig,
        AuroraSessionService sessionService)
    {
        _audioSampler = audioSampler;

        Func<RigFrame?> getFrame    = sessionService.GetFrameDelegate();
        IShowService    showService = sessionService.ShowService;

        _pages = new Dictionary<AuroraPage, IAuroraPage>
        {
            [AuroraPage.Live]   = new LivePage(rig, getFrame, sessionService, audioSampler),
            [AuroraPage.Vibes]  = new VibesPage(rig, getFrame, sessionService),
            [AuroraPage.Studio] = new StudioPage(rig, getFrame, showService, sessionService),
            [AuroraPage.Rig]    = new RigPage(rig, getFrame, dmxService, sessionService),
            [AuroraPage.Audio]  = new AudioPage(audioSampler, sessionService),
        };

        InitializeComponent();

        _audioSampler.Start(DispatcherQueue);
        // Closed fires twice: App cancels the first one to run service cleanup, then closes for
        // real. Everything below is idempotent, but running it once keeps the teardown honest.
        bool torndown = false;
        Closed += (_, _) =>
        {
            if (torndown) return;
            torndown = true;

            DeactivateCurrentPage();
            TitleBar.Shutdown();
            _audioSampler.Stop();
        };

        ConfigureTitleBar();
        ApplyDefaultSize();

        TitleBar.NavigationRequested += (_, page) => NavigateToPage(page);
        TitleBar.Initialize(_audioSampler, dmxService, sessionService);

        NavigateToPage(AuroraPage.Live);
    }

    /// <summary>
    /// Sizes the window to 95% of the display work area and centres it on the display it opened on.
    /// </summary>
    /// <remarks>
    /// The Stage and its fixture cards are laid out in fixed pixels — they clip rather than
    /// reflow — so the default needs to be generous. 95% is sized for the 70/30 Stage/panel layout
    /// on a 2560×1440 display at 100% scaling: the Stage then gets about 1690 px, enough for the
    /// centre column to hold its widest card (formerly Spider C, now the Pixel Bar) whole (it clipped below roughly 88% there). Deriving the size
    /// from the display work area rather than hardcoding one keeps it proportionate across monitors:
    /// <c>WorkArea</c> is in the same physical pixels <c>MoveAndResize</c> takes, so no DPI conversion
    /// is involved. Smaller or more heavily scaled displays leave the Stage less room and can still clip.
    ///
    /// Only affects a windowed launch. Maximising, or restoring a window the user has already
    /// resized, is unaffected — nothing here persists across runs.
    /// </remarks>
    private void ApplyDefaultSize()
    {
        var appWindow = AppWindow;
        var work = DisplayArea
            .GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary)
            .WorkArea;

        int width  = (int)(work.Width  * 0.95);
        int height = (int)(work.Height * 0.95);

        appWindow.MoveAndResize(new RectInt32(
            work.X + (work.Width  - width)  / 2,
            work.Y + (work.Height - height) / 2,
            width,
            height));

        // Floor for a manual drag-resize. Below roughly this the fixture cards start colliding,
        // and there is no point letting the window reach a size the Stage cannot render into.
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth  = 1280;
            presenter.PreferredMinimumHeight = 800;
        }
    }

    private void ConfigureTitleBar()
    {
        AppWindow.Title = "Aurora";
        AppWindow.SetIcon(@"Assets\AppIcon\Aurora.ico");
        ExtendsContentIntoTitleBar = true;
        // Deliberately not calling SetTitleBar: that's the "simple" declarative title-bar model,
        // and mixing it with the manual SetDragRectangles/InputNonClientPointerSource calls below
        // (the "advanced" model) is unsupported — SetTitleBar silently wins, so the DMX passthrough
        // rect never took effect. The Changed handler below fully replaces what SetTitleBar did.

        var appWindow = AppWindow;
        var tb = appWindow.TitleBar;

        tb.ButtonBackgroundColor         = Colors.Transparent;
        tb.ButtonInactiveBackgroundColor = Colors.Transparent;
        tb.ButtonHoverBackgroundColor    = Color.FromArgb(0xFF, 0x0A, 0x10, 0x18);
        tb.ButtonPressedBackgroundColor  = Color.FromArgb(0xFF, 0x08, 0x0D, 0x14);

        tb.ButtonForegroundColor         = Color.FromArgb(0xFF, 0x38, 0x42, 0x50);
        tb.ButtonHoverForegroundColor    = Color.FromArgb(0xFF, 0xD8, 0xDD, 0xE6);
        tb.ButtonPressedForegroundColor  = Color.FromArgb(0xFF, 0xD8, 0xDD, 0xE6);
        tb.ButtonInactiveForegroundColor = Color.FromArgb(0xFF, 0x22, 0x28, 0x30);

        appWindow.Changed += (_, args) =>
        {
            if (args.DidPresenterChange) return;
            TitleBar.SetCaptionButtonsWidth(appWindow.TitleBar.RightInset);

            // AppWindow.TitleBar and InputNonClientPointerSource both take physical pixels, while
            // XAML layout (ActualWidth, TransformToVisual) is in DIPs. On any monitor scaled above
            // 100% the two disagree, and rects computed straight from layout land in the wrong
            // place — most visibly for the small DMX passthrough rect below.
            double scale = TitleBar.XamlRoot?.RasterizationScale ?? 1.0;

            var dragBounds = TitleBar.GetDragSurfaceBoundsInWindow();
            if (!dragBounds.IsEmpty)
                appWindow.TitleBar.SetDragRectangles([ToPhysicalRect(dragBounds, scale)]);

            // The drag surface spans the whole crown width, including the strip of status
            // indicators laid over it. CrownNavButton (a Button) is auto-excluded from the drag
            // region by WinUI; the DMX LED (a Grid + Ellipse) is not, so it needs an explicit
            // passthrough rect or it never sees PointerEntered and its tooltip never opens.
            var dmxBounds = TitleBar.GetDmxIndicatorBoundsInWindow();
            if (!dmxBounds.IsEmpty)
                InputNonClientPointerSource.GetForWindowId(appWindow.Id)
                    .SetRegionRects(NonClientRegionKind.Passthrough, [ToPhysicalRect(dmxBounds, scale)]);
        };
    }

    private static RectInt32 ToPhysicalRect(Rect dips, double scale) => new(
        (int)(dips.X * scale), (int)(dips.Y * scale),
        (int)(dips.Width * scale), (int)(dips.Height * scale));

    /// <summary>
    /// Stops the current page's timers. Called when navigating away, and again on close.
    /// </summary>
    /// <remarks>
    /// Close has to go through the same path navigation does. When it kept its own list of pages to
    /// deactivate, Vibes was missing from it: closing while on Vibes left a 100 ms timer running,
    /// and its next tick set a dependency property after the XAML core had gone — a
    /// <c>COMException</c> 0x8000FFFF out of <c>AuroraPanel.PaletteColors</c>. Deactivating only the
    /// current page is enough, because navigating away already stopped the outgoing page's timer.
    /// </remarks>
    private void DeactivateCurrentPage()
    {
        if (_currentPage is { } current) _pages[current].OnPageDeactivated();
    }

    private void NavigateToPage(AuroraPage page)
    {
        if (page == _currentPage) return;

        DeactivateCurrentPage();

        if (!_pages.TryGetValue(page, out var target))
        {
            // Every AuroraPage is registered above, so this can only be an enum member added without
            // a page. Fall back to Live, and record Live — not the page asked for, or the next
            // deactivate would look up something that is not there.
            page   = AuroraPage.Live;
            target = _pages[page];
        }

        // Content is typed object and every page is a Page, so the shell never needs a page as
        // anything but IAuroraPage.
        MainContent.Content = target;

        _currentPage = page;
        TitleBar.SetCurrentPage(page);

        target.OnPageActivated();
    }
}
