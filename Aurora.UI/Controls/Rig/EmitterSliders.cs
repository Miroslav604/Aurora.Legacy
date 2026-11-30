using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Rig;

/// <summary>
/// One labelled slider plus number box per emitter (R, G, B, W …), each 0–255. Reports the edited column and byte;
/// what that edit applies to is the caller's business. <see cref="Show"/> repaints from the caller's data without
/// raising <see cref="ValueEdited"/>, and shows "mixed" in the number box when the targeted elements disagree.
/// </summary>
internal sealed class EmitterSliders : UserControl
{
    private readonly Slider[]    _sliders;
    private readonly NumberBox[] _boxes;
    private bool                 _quiet;

    internal event Action<int, byte>? ValueEdited;

    internal EmitterSliders(string[] labels)
    {
        _sliders = new Slider[labels.Length];
        _boxes   = new NumberBox[labels.Length];

        var stack = new StackPanel { Spacing = 6 };
        for (int c = 0; c < labels.Length; c++)
        {
            int column = c;

            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });

            var label = new TextBlock
            {
                Text              = labels[c],
                FontSize          = 10,
                Foreground        = AuroraTheme.GetBrush("AuroraBrush.Text"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var slider = new Slider { Minimum = 0, Maximum = 255, StepFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
            var box = new NumberBox
            {
                Minimum                 = 0,
                Maximum                 = 255,
                SmallChange             = 1,
                LargeChange             = 10,
                PlaceholderText         = "mixed",
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
                VerticalAlignment       = VerticalAlignment.Center,
                Value                   = 0,
            };

            slider.ValueChanged += (_, e) => Edited(column, e.NewValue);
            box.ValueChanged    += (_, e) => Edited(column, e.NewValue);

            _sliders[c] = slider;
            _boxes[c]   = box;

            Grid.SetColumn(label, 0);
            Grid.SetColumn(slider, 1);
            Grid.SetColumn(box, 2);
            row.Children.Add(label);
            row.Children.Add(slider);
            row.Children.Add(box);
            stack.Children.Add(row);
        }

        Content = stack;
    }

    /// <summary>True in Manual. Live mode shows values read-only, as every other editor on the page does.</summary>
    internal bool IsEditable
    {
        set
        {
            foreach (var s in _sliders) s.IsEnabled = value;
            foreach (var b in _boxes)   b.IsEnabled = value;
        }
    }

    /// <summary>Paints one emitter. <paramref name="mixed"/> blanks the number box; the slider keeps the primary value.</summary>
    internal void Show(int column, byte value, bool mixed)
    {
        _quiet = true;
        _sliders[column].Value = value;
        _boxes[column].Value   = mixed ? double.NaN : value;
        _quiet = false;
    }

    private void Edited(int column, double value)
    {
        if (_quiet || double.IsNaN(value)) return;
        ValueEdited?.Invoke(column, (byte)Math.Clamp(Math.Round(value), 0, 255));
    }
}
