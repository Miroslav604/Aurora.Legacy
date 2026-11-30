using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Aurora.UI.Controls.Show;

/// <summary>Plain building blocks for the Motion tab's code-built cards.</summary>
internal static class MotionUi
{
    internal static TextBlock Caption(string text) => new()
    {
        Text         = text,
        FontSize     = 9,
        TextWrapping = TextWrapping.Wrap,
        Foreground   = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
        Opacity      = 0.4,
    };

    internal static TextBlock Label(string text) => new()
    {
        Text       = text,
        FontSize   = 11,
        Foreground = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
        Opacity    = 0.6,
    };

    internal static TextBlock Value() => new()
    {
        FontSize   = 12,
        FontWeight = Microsoft.UI.Text.FontWeights.Medium,
        Foreground = AuroraTheme.GetBrush("AuroraBrush.Text"),
        Opacity    = 0.75,
    };

    internal static StackPanel Row(string label, UIElement content)
    {
        var row = new StackPanel { Spacing = 4 };
        row.Children.Add(Label(label));
        row.Children.Add(content);
        return row;
    }


    /// <summary>
    /// A flat, headed group of rows: a title over a hairline, no card and no border. Used where a card holds
    /// several logical sections and nesting a second card inside it would only add chrome. An optional
    /// <paramref name="trailing"/> control (a section's own enable box) sits at the right of the title line.
    /// </summary>
    internal static StackPanel GroupWith(string title, UIElement? trailing, params UIElement[] rows)
    {
        var group = new StackPanel { Spacing = 8 };

        var head = new Grid { MinHeight = 28 };
        head.Children.Add(new TextBlock
        {
            Text              = title,
            FontSize          = 12,
            FontWeight        = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground        = AuroraTheme.GetBrush("AuroraBrush.Text"),
            Opacity           = 0.9,
            VerticalAlignment = VerticalAlignment.Center,
        });
        if (trailing is FrameworkElement t)
        {
            t.HorizontalAlignment = HorizontalAlignment.Right;
            t.VerticalAlignment   = VerticalAlignment.Center;
            head.Children.Add(t);
        }
        group.Children.Add(head);
        group.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)) });
        foreach (var row in rows) group.Children.Add(row);
        return group;
    }

    internal static StackPanel Group(string title, params UIElement[] rows) => GroupWith(title, null, rows);

    /// <summary>A small caps heading over a few rows, for visual grouping inside a <see cref="Group(string, UIElement[])"/> — not a card, not a tab.</summary>
    internal static StackPanel SubGroup(string title, params UIElement[] rows)
    {
        var group = new StackPanel { Spacing = 6 };
        group.Children.Add(new TextBlock
        {
            Text             = title.ToUpperInvariant(),
            FontSize         = 10,
            CharacterSpacing = 80,
            Foreground       = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
            Opacity          = 0.6,
            Margin           = new Thickness(0, 4, 0, 0),
        });
        foreach (var row in rows) group.Children.Add(row);
        return group;
    }

    /// <summary>Two rows side by side in equal columns.</summary>
    internal static Grid Pair(FrameworkElement left, FrameworkElement right)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }
    /// <summary>A collapsible group, styled as the Rig page's channel editor styles its Expanders.</summary>
    internal static Expander Section(string title, UIElement content, bool expanded) => new()
    {
        Header                     = new TextBlock { Text = title, FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = AuroraTheme.GetBrush("AuroraBrush.Text") },
        Content                    = content,
        IsExpanded                 = expanded,
        HorizontalAlignment        = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        Background                 = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
        BorderBrush                = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
        BorderThickness            = new Thickness(1),
        CornerRadius               = new CornerRadius(6),
        Padding                    = new Thickness(8),
    };
}

/// <summary>
/// Editing rows over one immutable settings record <typeparamref name="T"/>: each row names how to read its
/// value from the record and how to write it back, and the rows push the current record into their
/// controls on demand. One slider row, one range row, one checkbox, one selection pool — so a card with
/// dozens of settings is a list of one-liners rather than a block of XAML and a handler per control.
/// </summary>
internal sealed class MotionRows<T>
{
    private readonly Func<bool> _loading;
    private readonly Func<T> _current;
    private readonly Action<Func<T, T>> _edit;
    private readonly List<Action> _refresh;

    /// <param name="loading">True while the card is being loaded or refreshed, when edits must be ignored.</param>
    /// <param name="current">The record as it stands.</param>
    /// <param name="edit">Applies a change to the record and pushes the profile.</param>
    /// <param name="refresh">Receives one callback per row that re-reads the record into its controls.</param>
    internal MotionRows(Func<bool> loading, Func<T> current, Action<Func<T, T>> edit, List<Action> refresh)
    {
        _loading = loading;
        _current = current;
        _edit    = edit;
        _refresh = refresh;
    }

    /// <param name="compact">Puts the value on the label's line, to the right, instead of under the slider.</param>
    internal StackPanel SliderRow(
        string label, double min, double max, double step,
        Func<T, double> read, Func<T, double, T> write, Func<double, string> format, bool compact = false)
    {
        var slider = new Slider { Minimum = min, Maximum = max, StepFrequency = step };
        var value  = MotionUi.Value();

        slider.ValueChanged += (_, e) =>
        {
            if (_loading()) return;
            value.Text = format(e.NewValue);
            _edit(s => write(s, e.NewValue));
        };
        _refresh.Add(() => { slider.Value = read(_current()); value.Text = format(slider.Value); });

        if (compact)
        {
            var head = new Grid();
            head.Children.Add(MotionUi.Label(label));
            value.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(value);
            var tight = new StackPanel { Spacing = 0 };
            tight.Children.Add(head);
            tight.Children.Add(slider);
            return tight;
        }

        var row = MotionUi.Row(label, slider);
        row.Children.Add(value);
        return row;
    }

    /// <summary>A low and a high slider that cannot cross: moving one past the other carries it along.</summary>
    internal StackPanel RangeRow(
        string label, double min, double max, double step,
        Func<T, double> readLo, Func<T, double> readHi,
        Func<T, double, double, T> write, Func<double, string> format)
    {
        var lo = new Slider { Minimum = min, Maximum = max, StepFrequency = step };
        var hi = new Slider { Minimum = min, Maximum = max, StepFrequency = step };
        var text = MotionUi.Value();
        bool adjusting = false;

        void Show() => text.Text = $"{format(lo.Value)} – {format(hi.Value)}";

        lo.ValueChanged += (_, e) =>
        {
            if (_loading() || adjusting) return;
            double high = Math.Max(hi.Value, e.NewValue);
            adjusting = true; hi.Value = high; adjusting = false;
            Show();
            _edit(s => write(s, e.NewValue, high));
        };
        hi.ValueChanged += (_, e) =>
        {
            if (_loading() || adjusting) return;
            double low = Math.Min(lo.Value, e.NewValue);
            adjusting = true; lo.Value = low; adjusting = false;
            Show();
            _edit(s => write(s, low, e.NewValue));
        };
        _refresh.Add(() =>
        {
            var s = _current();
            lo.Value = Math.Min(readLo(s), readHi(s));
            hi.Value = Math.Max(readLo(s), readHi(s));
            Show();
        });

        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(hi, 1);
        grid.Children.Add(lo);
        grid.Children.Add(hi);

        var row = MotionUi.Row(label, grid);
        row.Children.Add(text);
        return row;
    }

    internal CheckBox Check(string label, Func<T, bool> read, Func<T, bool, T> write)
    {
        var box = new CheckBox { Content = label };
        box.Checked   += (_, _) => _edit(s => write(s, true));
        box.Unchecked += (_, _) => _edit(s => write(s, false));
        _refresh.Add(() => box.IsChecked = read(_current()));
        return box;
    }

    /// <summary>
    /// A selection pool. The profile stores an empty list for "everything", so all boxes show ticked
    /// until the operator narrows it; the last box cannot be unticked, since an empty pool would mean
    /// "everything" again and silently contradict what the boxes show.
    /// </summary>
    internal StackPanel Pool<TItem>(
        string label, string caption, (string Text, TItem Value)[] items,
        Func<T, IReadOnlyList<TItem>> read, Func<T, IReadOnlyList<TItem>, T> write)
        where TItem : notnull
    {
        var boxes = new List<(CheckBox Box, TItem Value)>();
        var last  = new List<TItem>();     // the selection after the last valid change
        bool restoring = false;
        var grid = new Grid { ColumnSpacing = 8 };
        for (int c = 0; c < 3; c++) grid.ColumnDefinitions.Add(new ColumnDefinition());

        for (int i = 0; i < items.Length; i++)
        {
            var (text, value) = items[i];
            var box = new CheckBox { Content = text, MinWidth = 0 };
            if (i % 3 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(box, i / 3);
            Grid.SetColumn(box, i % 3);
            grid.Children.Add(box);
            boxes.Add((box, value));

            box.Checked   += (_, _) => OnChanged();
            box.Unchecked += (_, _) => OnChanged();
        }

        void OnChanged()
        {
            if (_loading() || restoring) return;

            var chosen = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Value).ToList();
            if (chosen.Count == 0)
            {
                // Refuse: put back the one just unticked.
                restoring = true;
                foreach (var b in boxes) b.Box.IsChecked = last.Contains(b.Value);
                restoring = false;
                return;
            }
            last = chosen;

            IReadOnlyList<TItem> stored = chosen.Count == boxes.Count ? [] : chosen;
            _edit(s => write(s, stored));
        }

        _refresh.Add(() =>
        {
            var stored = read(_current());
            foreach (var (box, value) in boxes)
                box.IsChecked = stored.Count == 0 || stored.Contains(value);
            last = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Value).ToList();
        });

        var row = MotionUi.Row(label, grid);
        row.Children.Add(MotionUi.Caption(caption));
        return row;
    }
}
