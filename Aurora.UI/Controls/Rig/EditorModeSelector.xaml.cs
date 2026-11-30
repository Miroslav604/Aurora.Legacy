using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Rig;

/// <summary>Which editor <see cref="FixtureEditor"/> is showing for a Beams selection.</summary>
internal enum FixtureEditorMode
{
    Color,
    Channels,
}

/// <summary>
/// Color | Channels toggle, shown immediately below the fixture chips for Wash/Spot/Spider
/// selections. Purely a mode switch — it never touches DMX output itself.
/// </summary>
internal sealed partial class EditorModeSelector : UserControl
{
    internal event Action<FixtureEditorMode>? ModeChanged;

    private FixtureEditorMode _mode = FixtureEditorMode.Color;
    private bool              _channelsEnabled = true;

    internal EditorModeSelector()
    {
        InitializeComponent();
        ApplyHighlight();
    }

    /// <summary>
    /// Whether Channels is reachable for the current selection — Batch 1 only supports the Wash
    /// 10-channel profile, so a Spot/Spider/mixed selection disables the button rather than
    /// showing an empty or broken editor. Does not change <see cref="FixtureEditorMode"/>: if the
    /// operator had Channels selected, it is simply unavailable to view until a Wash-only
    /// selection makes it reachable again, so the choice doesn't silently reset on them.
    /// </summary>
    internal bool ChannelsEnabled
    {
        set
        {
            _channelsEnabled = value;
            BtnChannels.IsEnabled = value;
            ApplyHighlight();
        }
    }

    private void OnColorClick(object sender, RoutedEventArgs e)
    {
        if (_mode == FixtureEditorMode.Color) return;
        _mode = FixtureEditorMode.Color;
        ApplyHighlight();
        ModeChanged?.Invoke(_mode);
    }

    private void OnChannelsClick(object sender, RoutedEventArgs e)
    {
        if (_mode == FixtureEditorMode.Channels) return;
        _mode = FixtureEditorMode.Channels;
        ApplyHighlight();
        ModeChanged?.Invoke(_mode);
    }

    private void ApplyHighlight()
    {
        BtnColor.Opacity    = _mode == FixtureEditorMode.Color ? 1.0 : 0.40;
        BtnChannels.Opacity = !_channelsEnabled ? 0.20 : _mode == FixtureEditorMode.Channels ? 1.0 : 0.40;
    }
}
