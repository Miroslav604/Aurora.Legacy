using Aurora.Show;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Common;

/// <summary>
/// The phase-and-vibe chooser: a panel's phase navigation strip plus the grid of <see cref="VibeTile"/>
/// under it, kept in agreement with the show. Live and Vibes both host one.
/// </summary>
/// <remarks>
/// Every state change goes through <see cref="SyncFromShow"/>, and the show is the only source of
/// truth: a click pushes to <see cref="IShowService"/> and then reads back what actually took. That
/// removes two failure modes the pages had while each kept its own copy of this logic. Vibes never
/// re-read the show at all, so picking a vibe on Live left Vibes showing a stale phase — and then
/// clicking a tile there called <c>SetVibe</c> with a name the show's phase does not contain, which
/// returns silently while the tile lights up anyway. Reading back instead of assuming means a
/// rejected name simply leaves the selection where it was.
/// </remarks>
internal sealed class PhaseVibeSelector
{
    private const double TileRowHeight = 68;

    private readonly IShowService _show;
    private readonly AuroraPanel  _panel;
    private readonly Grid         _tileHost;

    private readonly Dictionary<string, VibeTile> _tiles = new();

    /// <summary>The phase the show is in, as of the last <see cref="SyncFromShow"/>.</summary>
    internal PartyPhase ActivePhase { get; private set; } = PartyPhase.Sunset;

    /// <summary>
    /// The phase the operator is currently browsing. May differ from <see cref="ActivePhase"/> when
    /// the operator uses phase navigation to preview other phases without activating them. Clicking
    /// a vibe tile from a browsed phase will activate that vibe and switch to its phase atomically.
    /// </summary>
    internal PartyPhase BrowsedPhase { get; private set; } = PartyPhase.Sunset;

    /// <summary>
    /// The active vibe's stable <see cref="VibeDefinition.Name"/>, matching
    /// <see cref="ShowStatus.ActiveVibeName"/>. Empty before the first sync.
    /// </summary>
    internal string ActiveVibeName { get; private set; } = "";

    /// <summary>The active vibe itself, or null if the show's vibe is not in the browsed phase.</summary>
    internal VibeDefinition? ActiveVibe { get; private set; }

    /// <summary>Name of the tile the pointer is over; empty when it is over none.</summary>
    internal string HoveredVibeName { get; private set; } = "";

    /// <summary>
    /// Raised when the phase or vibe actually changed, carrying the now-active vibe. Not raised by a
    /// sync that found nothing new, so a host may call <see cref="SyncFromShow"/> from a poll timer.
    /// </summary>
    internal event Action<VibeDefinition?>? SelectionChanged;

    /// <summary>
    /// Raised with the vibe the pointer entered, and with null when it leaves. Hosts use this to
    /// preview; what "clear the preview" means differs per page, so null is all this reports.
    /// </summary>
    internal event Action<VibeDefinition?>? HoverChanged;

    /// <param name="tileHost">
    /// Grid the tiles are placed in. Its <see cref="Grid.ColumnDefinitions"/> set the tile-per-row
    /// count, so a page changes its layout in XAML rather than here.
    /// </param>
    internal PhaseVibeSelector(IShowService show, AuroraPanel panel, Grid tileHost)
    {
        _show     = show;
        _panel    = panel;
        _tileHost = tileHost;

        _panel.NavigationItems    = PhaseVisuals.Names();
        _panel.NavigationAccents  = PhaseVisuals.Accents();
        _panel.NavigationSelectionChanged += OnPhaseNavChanged;

        ReserveTileRows();
        SyncFromShow();
    }

    /// <summary>
    /// Holds the tile grid at the height of whichever phase needs the most rows, so whatever a page
    /// puts below the tiles does not shift when the phase changes.
    /// </summary>
    /// <remarks>
    /// Derived rather than written into each page's XAML as a pixel count. The literal is a function
    /// of the row height, the row spacing, the column count and the largest vibe list — five things
    /// that can each move on their own, and a hand-computed copy per page would have to be
    /// recalculated by hand every time one of them did.
    /// </remarks>
    private void ReserveTileRows()
    {
        int rows = PhaseVisuals.All.Max(p => RowsFor(_show.GetSlotsForPhase(p.Phase).Count));
        _tileHost.MinHeight = rows * TileRowHeight + (rows - 1) * _tileHost.RowSpacing;
    }

    /// <summary>
    /// Pulls phase and vibe out of the show and repaints if either moved. Call it after anything
    /// that could have changed them — a click here, and on page activation, since the other page
    /// may have changed the show while this one was not being shown.
    /// </summary>
    internal void SyncFromShow()
    {
        var status = _show.Status;

        // First call has no tiles yet, so it counts as a phase change even though the field matches.
        bool activePhaseChanged = status.ActivePhase != ActivePhase || _tiles.Count == 0;
        bool vibeChanged        = status.ActiveVibeName != ActiveVibeName;
        if (!activePhaseChanged && !vibeChanged) return;

        ActivePhase    = status.ActivePhase;
        ActiveVibeName = status.ActiveVibeName;

        // When the active phase changes (from SetVibeFromAnyPhase), sync the browsed phase so the
        // UI shows the now-active phase by default. The operator can then browse other phases freely.
        if (activePhaseChanged)
        {
            BrowsedPhase = ActivePhase;
            _panel.SelectedNavigationIndex = PhaseVisuals.IndexOf(BrowsedPhase);
            BuildTiles();
        }

        // ActiveVibe is the vibe playing in the show (may be in a different phase than browsed).
        ActiveVibe = _show.GetVibesForPhase(ActivePhase).FirstOrDefault(v => v.Name == ActiveVibeName);

        PaintTiles();
        SelectionChanged?.Invoke(ActiveVibe);
    }

    private void OnPhaseNavChanged(object? sender, int index)
    {
        // Browsing a phase does not activate it. Update the browsed phase and rebuild tiles to show
        // that phase's vibes, but leave the currently active vibe playing uninterrupted. When the
        // operator clicks a vibe tile, OnVibeClick calls SetVibeFromAnyPhase which atomically switches
        // both phase and vibe if needed.
        BrowsedPhase = PhaseVisuals.All[index].Phase;
        BuildTiles();
        PaintTiles();
    }

    private void OnVibeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string vibeName) return;
        // SetVibeFromAnyPhase searches all phases and switches both phase and vibe atomically if
        // the clicked vibe belongs to a different phase than the currently active one.
        _show.SetVibeFromAnyPhase(vibeName);
        SyncFromShow();
    }

    private void BuildTiles()
    {
        _tileHost.Children.Clear();
        _tileHost.RowDefinitions.Clear();
        _tiles.Clear();

        var slots      = _show.GetSlotsForPhase(BrowsedPhase);
        var phaseImage = PhaseVisuals.For(BrowsedPhase).TileImagePath;
        int columns    = Columns;

        for (int r = 0; r < RowsFor(slots.Count); r++)
            _tileHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TileRowHeight) });

        for (int i = 0; i < slots.Count; i++)
        {
            // A reserved, undesigned slot is drawn as an inert, subdued tile in its place in the grid. It is not a Vibe: no click, no hover, no
            // entry in _tiles (so nothing repaints it as selected), and nothing here could pass it to the show.
            if (slots[i].Draft is not null)
            {
                var draftTile = new VibeTile("", "Draft", phaseImage, draft: true);
                Grid.SetRow(draftTile.Cell, i / columns);
                Grid.SetColumn(draftTile.Cell, i % columns);
                _tileHost.Children.Add(draftTile.Cell);
                continue;
            }

            var vibe = slots[i].Vibe!;
            var tile = new VibeTile(vibe.Name, vibe.DisplayName, phaseImage);

            Grid.SetRow(tile.Cell, i / columns);
            Grid.SetColumn(tile.Cell, i % columns);

            tile.Button.Click          += OnVibeClick;
            tile.Button.PointerEntered += (_, _) => SetHover(vibe, vibe.Name);
            tile.Button.PointerExited  += (_, _) => SetHover(null, "");

            _tiles[vibe.Name] = tile;
            _tileHost.Children.Add(tile.Cell);
        }
    }

    /// <summary>Tiles per row, taken from the host grid so a page sets its layout in XAML.</summary>
    private int Columns => Math.Max(1, _tileHost.ColumnDefinitions.Count);

    private int RowsFor(int vibeCount) => (vibeCount + Columns - 1) / Columns;

    private void SetHover(VibeDefinition? vibe, string vibeName)
    {
        HoveredVibeName = vibeName;
        PaintTiles();
        HoverChanged?.Invoke(vibe);
    }

    /// <summary>
    /// Repaints every tile from <see cref="ActiveVibeName"/> and <see cref="HoveredVibeName"/>.
    /// One place decides how a tile looks, so selection and hover cannot disagree about it.
    /// </summary>
    private void PaintTiles()
    {
        var accent = PhaseVisuals.For(BrowsedPhase).Accent;

        foreach (var (name, tile) in _tiles)
        {
            bool active = name == ActiveVibeName;
            tile.ApplyState(accent, active, hovering: name == HoveredVibeName && !active);
        }
    }
}
