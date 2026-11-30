using Aurora.Show;
using Aurora.UI.Services;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Controls.Session;

/// <summary>
/// Studio's Conductor strip: which experimental Character is on trial, what it is doing, and Hold / Next / Auto. It is a window onto
/// <see cref="ShowStatus.Conductor"/> and the Show's own operator API — no timer, no copy of the lifecycle, no state machine of its own.
/// The page calls <see cref="Refresh"/> from the preview timer it already runs and whenever session overrides change.
/// </summary>
internal sealed partial class ConductorStrip : UserControl
{
    private const string NoneLabel = "Vibe default (no Character)";

    private AuroraSessionService? _session;
    private IReadOnlyList<Character> _characters = [];
    private ConductorPanelState? _last;
    private bool _syncing;

    /// <summary>Resume was asked for: the page clears the creative overrides (and reloads its editors), since only it knows its editors.</summary>
    internal event Action? ResumeRequested;

    internal ConductorStrip() => InitializeComponent();

    internal void Initialize(AuroraSessionService session)
    {
        _session = session;
        _characters = session.ShowService.GetExperimentalCharacters();

        _syncing = true;
        CharacterPicker.Items.Clear();
        CharacterPicker.Items.Add(NoneLabel);
        foreach (var c in _characters) CharacterPicker.Items.Add(c.Name);
        CharacterPicker.SelectedIndex = 0;
        _syncing = false;
        Refresh();
    }

    /// <summary>Re-reads the Show's status and repaints only if something changed.</summary>
    internal void Refresh()
    {
        if (_session is null) return;

        var selected = _session.ExperimentalCharacter;
        SyncPicker(selected);

        var state = ConductorPanelModel.From(_session.ShowService.Status, selected, _session.CurrentProfileOverrides);
        if (state == _last) return;
        _last = state;

        CompositionText.Text = state.Composition.Length > 0 ? state.Composition : state.Character;
        DetailText.Text      = state.Detail;
        NoticeText.Text      = state.Notice;
        NoticeText.Visibility = state.Notice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        PresenceBar.Value    = state.Presence;
        PresenceBar.Opacity  = state.Mode is ConductorMode.Auto or ConductorMode.Held ? 1.0 : 0.25;

        BadgeText.Text = state.Badge;
        string key = state.Mode switch
        {
            ConductorMode.Auto      => "AuroraBrush.Accent",
            ConductorMode.Held      => "AuroraBrush.Warning",
            ConductorMode.Suspended => "AuroraBrush.Warning",
            ConductorMode.Faulted   => "AuroraBrush.Danger",
            ConductorMode.Invalid   => "AuroraBrush.Danger",
            _                       => "AuroraBrush.TextMuted",
        };
        BadgeText.Foreground = AuroraTheme.GetBrush(key);

        BtnHold.Content   = state.HoldOn ? "Held" : "Hold";
        BtnHold.IsEnabled = state.CanHold;
        BtnHold.Foreground = AuroraTheme.GetBrush(state.HoldOn ? "AuroraBrush.Warning" : "AuroraBrush.Text");

        BtnNextComposition.IsEnabled = state.CanNext;
        ToolTipService.SetToolTip(BtnNextComposition, state.NextHint);

        BtnAuto.Content   = state.AutoLabel;
        BtnAuto.IsEnabled = state.CanAuto;
        ToolTipService.SetToolTip(BtnAuto, state.AutoHint);

        ToolTipService.SetToolTip(CompositionText, state.Diagnostics.Length > 0 ? state.Diagnostics : null);
    }

    private void SyncPicker(Character? selected)
    {
        int want = selected is null ? 0 : 1 + IndexOf(selected);
        if (want < 0 || CharacterPicker.SelectedIndex == want) return;
        _syncing = true;
        CharacterPicker.SelectedIndex = want;
        _syncing = false;
    }

    private int IndexOf(Character c)
    {
        for (int i = 0; i < _characters.Count; i++) if (ReferenceEquals(_characters[i], c)) return i;
        return -1;
    }

    private void OnPickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _session is null) return;
        int i = CharacterPicker.SelectedIndex;
        _session.SetExperimentalCharacter(i <= 0 ? null : _characters[i - 1]);
        Refresh();
    }

    private void OnHoldClick(object sender, RoutedEventArgs e)
    {
        if (_session is null || _last is null) return;
        _session.ShowService.HoldComposition(!_last.HoldOn);
        Refresh();
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        _session?.ShowService.NextComposition();
        Refresh();
    }

    private void OnAutoClick(object sender, RoutedEventArgs e)
    {
        if (_session is null || _last is null) return;
        if (_last.Mode == ConductorMode.Suspended) ResumeRequested?.Invoke();   // clearing the operator's tuning is explicit, and the page's to do
        else _session.ShowService.HoldComposition(false);
        Refresh();
    }
}
