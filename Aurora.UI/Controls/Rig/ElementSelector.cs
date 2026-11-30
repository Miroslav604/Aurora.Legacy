using Aurora.UI.Themes;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

namespace Aurora.UI.Controls.Rig;

/// <summary>
/// A row-per-group strip of colour swatches that mirrors a fixture's physical elements — the Pixel Bar's eight zones
/// in one row, a Spider's lenses in an A row and a B row. <b>All</b> always comes first: leading the row when there
/// is only one (the bar), on a line of its own above the rows otherwise (the Spider). Click selects that element
/// alone, Ctrl+click toggles it into or out of the selection (never emptying it), a row's header button selects the
/// whole row and All selects everything. Holds selection only: what the selection edits, and what colours the
/// swatches show, belong to the caller, so the same control serves both fixtures.
/// </summary>
/// <remarks>
/// The highlight says what kind of selection it is, not only which elements: All lights the All button solid,
/// a whole row lights that row's button solid, and an individual or Ctrl-built pick lights just the tiles, brighter.
/// </remarks>
internal sealed class ElementSelector : UserControl
{
    private const double TileWidth   = 44;
    private const double ButtonWidth = 56;

    private static readonly Color Violet     = Color.FromArgb(0xFF, 0x7B, 0x5E, 0xFF);
    private static readonly Color VioletDeep = Color.FromArgb(0xFF, 0x3A, 0x2E, 0x6E);

    private readonly List<Border>       _swatches   = [];
    private readonly List<Border>       _tiles      = [];
    private readonly List<int[]>        _rowIndices = [];
    private readonly List<Button?>      _rowButtons = [];
    private readonly HashSet<int>       _selected   = [];
    private readonly int                _count;
    private readonly Button             _allButton;

    /// <summary>Raised after the selection changes; read it back with <see cref="SelectedIndices"/>.</summary>
    internal event Action? SelectionChanged;

    /// <param name="rows">Each row's header (null for none) and its element labels, in physical order.</param>
    internal ElementSelector(IReadOnlyList<(string? Header, string[] Labels)> rows)
    {
        var stack = new StackPanel { Spacing = 6 };

        _allButton = MakeButton("All", bold: true);
        _allButton.Width  = ButtonWidth;
        _allButton.Click += (_, _) => Select(Enumerable.Range(0, _count).ToArray());

        // A lone row (the Pixel Bar) has no header of its own, so All takes that slot; with several rows All sits
        // above them, in the same column as their headers.
        bool allLeadsRow = rows.Count == 1;
        if (!allLeadsRow) stack.Children.Add(_allButton);

        int next = 0;
        foreach (var (header, labels) in rows)
        {
            var indices = new int[labels.Length];
            var line    = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            Button? rowButton = null;

            if (allLeadsRow)
            {
                line.Children.Add(_allButton);
            }
            else if (header is not null)
            {
                rowButton        = MakeButton(header);
                rowButton.Width  = ButtonWidth;
                int[] captured   = indices;
                rowButton.Click += (_, _) => Select(captured);
                line.Children.Add(rowButton);
            }

            for (int i = 0; i < labels.Length; i++)
            {
                int index = next++;
                indices[i] = index;
                line.Children.Add(MakeTile(index, labels[i]));
            }

            _rowIndices.Add(indices);
            _rowButtons.Add(rowButton);
            stack.Children.Add(line);
        }

        _count = next;

        Content = stack;
        Select(Enumerable.Range(0, _count).ToArray());
    }

    internal IReadOnlyList<int> SelectedIndices => _selected.OrderBy(i => i).ToList();

    /// <summary>Paints each element's swatch; <paramref name="colors"/> is indexed like the elements.</summary>
    internal void SetColors(IReadOnlyList<Color> colors)
    {
        for (int i = 0; i < _swatches.Count && i < colors.Count; i++)
            _swatches[i].Background = new SolidColorBrush(colors[i]);
    }

    private void Select(IEnumerable<int> indices)
    {
        _selected.Clear();
        foreach (int i in indices) _selected.Add(i);
        ApplyHighlight();
        SelectionChanged?.Invoke();
    }

    private void OnTileTapped(int index)
    {
        bool ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                        .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (!ctrl)
        {
            Select([index]);
            return;
        }

        // Ctrl+click toggles, but never empties the selection: an edit with no target is a dead control.
        if (!_selected.Remove(index)) _selected.Add(index);
        else if (_selected.Count == 0) _selected.Add(index);
        ApplyHighlight();
        SelectionChanged?.Invoke();
    }

    private UIElement MakeTile(int index, string label)
    {
        var swatch = new Border
        {
            Height       = 30,
            CornerRadius = new CornerRadius(3),
            Background   = new SolidColorBrush(Color.FromArgb(0xFF, 0, 0, 0)),
        };
        var text = new TextBlock
        {
            Text                = label,
            FontSize            = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground          = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
        };
        var column = new StackPanel { Spacing = 3 };
        column.Children.Add(swatch);
        column.Children.Add(text);

        var tile = new Border
        {
            Width           = TileWidth,
            Padding         = new Thickness(3),
            CornerRadius    = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Child           = column,
        };
        tile.Tapped += (_, _) => OnTileTapped(index);

        _swatches.Add(swatch);
        _tiles.Add(tile);
        return tile;
    }

    private static Button MakeButton(string text, bool bold = false) => new()
    {
        Content = new TextBlock
        {
            Text       = text,
            FontSize   = 10,
            FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        },
        Height                = 34,
        Padding               = new Thickness(6, 3, 6, 3),
        CornerRadius          = new CornerRadius(4),
        BorderThickness       = new Thickness(1),
        UseSystemFocusVisuals = false,
        VerticalAlignment     = VerticalAlignment.Top,
        HorizontalContentAlignment = HorizontalAlignment.Center,
    };

    /// <summary>
    /// A group button is "on" (solid violet) only when the selection is exactly its group; otherwise All keeps a
    /// violet outline and tint so it still reads as the group control, and a row button stays neutral.
    /// </summary>
    private static void StyleGroupButton(Button button, bool on, bool isAll)
    {
        var label = (TextBlock)button.Content;
        if (on)
        {
            button.Background  = new SolidColorBrush(Color.FromArgb(0xFF, 0x4A, 0x3A, 0xB0));
            button.BorderBrush = new SolidColorBrush(Violet);
            label.Foreground   = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
        }
        else if (isAll)
        {
            button.Background  = new SolidColorBrush(Color.FromArgb(0x1A, 0x7B, 0x5E, 0xFF));
            button.BorderBrush = new SolidColorBrush(VioletDeep);
            label.Foreground   = AuroraTheme.GetBrush("AuroraBrush.Focus");
        }
        else
        {
            button.Background  = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            button.BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
            label.Foreground   = AuroraTheme.GetBrush("AuroraBrush.TextMuted");
        }
    }

    private void ApplyHighlight()
    {
        bool all = _selected.Count == _count;

        // A row button is solid only for a whole row that is not everything (with one row, that row is All).
        int wholeRow = -1;
        if (!all)
            for (int r = 0; r < _rowIndices.Count; r++)
                if (_rowIndices[r].Length == _selected.Count && _rowIndices[r].All(_selected.Contains)) wholeRow = r;

        StyleGroupButton(_allButton, all, isAll: true);
        for (int r = 0; r < _rowButtons.Count; r++)
            if (_rowButtons[r] is { } b) StyleGroupButton(b, r == wholeRow, isAll: false);

        // Group selections (All / a row) tint their tiles softly; an individual or Ctrl-built pick is brighter.
        bool group = all || wholeRow >= 0;
        for (int i = 0; i < _tiles.Count; i++)
        {
            bool on = _selected.Contains(i);
            if (!on)
            {
                _tiles[i].Background  = new SolidColorBrush(Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF));
                _tiles[i].BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
            }
            else if (group)
            {
                _tiles[i].Background  = new SolidColorBrush(Color.FromArgb(0x1C, 0x7B, 0x5E, 0xFF));
                _tiles[i].BorderBrush = new SolidColorBrush(VioletDeep);
            }
            else
            {
                _tiles[i].Background  = new SolidColorBrush(Color.FromArgb(0x48, 0x7B, 0x5E, 0xFF));
                _tiles[i].BorderBrush = new SolidColorBrush(Violet);
            }
        }
    }
}
