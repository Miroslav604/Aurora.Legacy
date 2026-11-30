using Aurora.Rig;
using Aurora.Show;
using Aurora.UI.Themes;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// Studio's path strip: one cell per path node, filled with the colour the wave gave it at the brightness it gave it,
/// the head marked with its direction of travel, absent nodes crossed out. It draws <see cref="PathDiagnostics"/> — what the
/// engine's own last tick produced — and owns no clock and no animation: if nothing updates it, nothing moves. The Stage
/// preview remains the authoritative picture of the composed light; this shows the wave's intent per node.
/// </summary>
internal sealed class PathStrip : Grid
{
    private static readonly Color Rest = Color.FromArgb(0xFF, 0x1E, 0x1E, 0x26);

    private readonly List<(Border Cell, TextBlock Marker, TextBlock Label, TextBlock Cross)> _cells = [];

    internal PathStrip()
    {
        ColumnSpacing = 3;
        RowSpacing    = 2;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Opacity = 0.35;
    }

    /// <summary>Draws the latest wave output. Null (no path playing) dims the strip and clears the markers.</summary>
    internal void Update(PathDiagnostics? d)
    {
        if (d is null)
        {
            Opacity = 0.35;
            foreach (var c in _cells)
            {
                c.Cell.Background = new SolidColorBrush(Rest);
                c.Cell.BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
                c.Cell.BorderThickness = new Thickness(1);
                c.Marker.Text = "";
                c.Cross.Text  = "";
            }
            return;
        }

        if (_cells.Count != d.Nodes.Count) Rebuild(d.Nodes);
        Opacity = 1;

        for (int i = 0; i < _cells.Count; i++)
        {
            var (cell, marker, _, cross) = _cells[i];
            bool present = d.Present[i];
            int  mark    = i < d.Marker.Count ? d.Marker[i] : 0;
            bool head    = mark != 0 || (d.Marker.Count == 0 && i == d.HeadNode);   // a lead of the gesture: one head for a wave, two for the symmetric gestures

            cell.Opacity    = present ? 1.0 : 0.3;
            cross.Text      = present ? "" : "×";
            cell.Background = new SolidColorBrush(present ? Lerp(Rest, ToColor(d.Colour[i]), d.Heat[i]) : Rest);
            cell.BorderBrush = new SolidColorBrush(head && present
                ? Color.FromArgb(0xEE, 0xFF, 0xFF, 0xFF)
                : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            cell.BorderThickness = new Thickness(head && present ? 2 : 1);
            marker.Text = head && present ? ((mark != 0 ? mark : d.Travel) >= 0 ? "▶" : "◀") : "";
        }
    }

    private void Rebuild(IReadOnlyList<PathNode> nodes)
    {
        Children.Clear();
        ColumnDefinitions.Clear();
        _cells.Clear();

        for (int i = 0; i < nodes.Count; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var marker = new TextBlock { FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center, Foreground = AuroraTheme.GetBrush("AuroraBrush.Text"), Opacity = 0.8 };
            var cross  = new TextBlock { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = AuroraTheme.GetBrush("AuroraBrush.TextMuted") };
            var cell   = new Border { CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), Child = cross };
            var label  = new TextBlock
            {
                Text = nodes[i].Zone is { } z ? $"{z + 1}" : nodes[i].Fixture,
                FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = AuroraTheme.GetBrush("AuroraBrush.TextMuted"), Opacity = 0.7,
            };

            SetRow(marker, 0); SetColumn(marker, i);
            SetRow(cell, 1);   SetColumn(cell, i);
            SetRow(label, 2);  SetColumn(label, i);
            Children.Add(marker); Children.Add(cell); Children.Add(label);
            _cells.Add((cell, marker, label, cross));
        }
    }

    private static Color ToColor(RgbColor c) => Color.FromArgb(0xFF, Byte(c.R), Byte(c.G), Byte(c.B));
    private static byte Byte(float v) => (byte)Math.Round(Math.Clamp(v, 0f, 1f) * 255f);

    private static Color Lerp(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        byte L(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
        return Color.FromArgb(0xFF, L(a.R, b.R), L(a.G, b.G), L(a.B, b.B));
    }
}
