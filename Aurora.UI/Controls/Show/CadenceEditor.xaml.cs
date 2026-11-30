using Aurora.Show;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// One layer's cadence: what triggers a look change, how long the blend takes, and the timer / music
/// settings behind the trigger. The Transition tab shows one for Color and, when Stage is on its own
/// cadence, a second for Stage — the same editor either way.
/// </summary>
internal sealed partial class CadenceEditor : UserControl
{
    private bool                  _loading;
    private TransitionTriggerMode _mode = TransitionTriggerMode.Timer;

    // The loaded music settings. The controls expose triggers, strength, cooldown and fallback; the
    // quantization and minimum reliability a profile authors are carried through untouched.
    private MusicSettings _music = new();

    internal event Action? Changed;

    internal CadenceEditor()
    {
        _loading = true;
        InitializeComponent();
        _loading = false;
    }

    /// <summary>The mode currently selected; the tab uses it to decide whether Quiet Suppression applies.</summary>
    internal TransitionTriggerMode Mode => _mode;

    /// <summary>Shows a small caption above the editor. Left empty, no caption is shown.</summary>
    internal string HeadingText
    {
        set
        {
            Heading.Text       = value;
            Heading.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    internal void Load(LayerCadence cadence)
    {
        _loading = true;

        _mode = cadence.Mode;
        SetModeActive(cadence.Mode);

        BlendDuration.Value   = cadence.BlendDuration;
        BlendDurationVal.Text = cadence.BlendDuration.ToString("0.0") + " s";

        var timer = cadence.Timer ?? new TimerSettings { MinSeconds = 8f, MaxSeconds = 16f };
        TimerMin.Value   = Math.Max(timer.MinSeconds, TimerMin.Minimum);
        TimerMinVal.Text = ((int)TimerMin.Value).ToString() + " s";
        TimerMax.Value   = Math.Max(timer.MaxSeconds, TimerMax.Minimum);
        TimerMaxVal.Text = ((int)TimerMax.Value).ToString() + " s";

        var music = _music = cadence.Music ?? new MusicSettings();
        TriggerBeat.IsChecked       = (music.Triggers & MusicTriggerType.Beat)       != 0;
        TriggerBassHit.IsChecked    = (music.Triggers & MusicTriggerType.BassHit)    != 0;
        TriggerTransient.IsChecked  = (music.Triggers & MusicTriggerType.Transient)  != 0;
        TriggerEnergyRise.IsChecked = (music.Triggers & MusicTriggerType.EnergyRise) != 0;

        MusicMinStrength.Value   = music.MinStrength;
        MusicMinStrengthVal.Text = music.MinStrength.ToString("0.00");
        MusicCooldown.Value      = music.Cooldown;
        MusicCooldownVal.Text    = music.Cooldown.ToString("0.0") + " s";
        MusicFallback.Value      = music.FallbackWindowSeconds;
        MusicFallbackVal.Text    = ((int)music.FallbackWindowSeconds).ToString() + " s";

        UpdateConditionalSections();

        _loading = false;
    }

    internal LayerCadence Read()
    {
        var cadence = new LayerCadence { Mode = _mode, BlendDuration = (float)BlendDuration.Value };

        if (_mode == TransitionTriggerMode.Timer || _mode == TransitionTriggerMode.Music)
            cadence = cadence with
            {
                Timer = new TimerSettings
                {
                    MinSeconds = (float)TimerMin.Value,
                    MaxSeconds = (float)TimerMax.Value,
                }
            };

        if (_mode == TransitionTriggerMode.Music)
            cadence = cadence with
            {
                Music = _music with
                {
                    Triggers              = ReadTriggers(),
                    MinStrength           = (float)MusicMinStrength.Value,
                    Cooldown              = (float)MusicCooldown.Value,
                    FallbackWindowSeconds = (float)MusicFallback.Value,
                }
            };

        return cadence;
    }

    // ── Change handlers ──────────────────────────────────────────────────────

    private void OnModeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<TransitionTriggerMode>(btn.Tag as string, out var mode))
        {
            _mode = mode;
            SetModeActive(mode);
            UpdateConditionalSections();
            NotifyChanged();
        }
    }

    private void OnBlendDurationChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        BlendDurationVal.Text = e.NewValue.ToString("0.0") + " s";
        NotifyChanged();
    }

    private void OnTimerChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        if (TimerMin.Value > TimerMax.Value)
        {
            if ((Slider)sender == TimerMin) TimerMax.Value = TimerMin.Value;
            else                            TimerMin.Value = TimerMax.Value;
        }
        TimerMinVal.Text = ((int)TimerMin.Value).ToString() + " s";
        TimerMaxVal.Text = ((int)TimerMax.Value).ToString() + " s";
        NotifyChanged();
    }

    private void OnMusicTriggerChanged(object sender, RoutedEventArgs e)
        => NotifyChanged();

    private void OnMusicChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        MusicMinStrengthVal.Text = MusicMinStrength.Value.ToString("0.00");
        MusicCooldownVal.Text    = MusicCooldown.Value.ToString("0.0") + " s";
        MusicFallbackVal.Text    = ((int)MusicFallback.Value).ToString() + " s";
        NotifyChanged();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private void NotifyChanged()
    {
        if (_loading) return;
        Changed?.Invoke();
    }

    private MusicTriggerType ReadTriggers()
    {
        var t = MusicTriggerType.None;
        if (TriggerBeat.IsChecked       == true) t |= MusicTriggerType.Beat;
        if (TriggerBassHit.IsChecked    == true) t |= MusicTriggerType.BassHit;
        if (TriggerTransient.IsChecked  == true) t |= MusicTriggerType.Transient;
        if (TriggerEnergyRise.IsChecked == true) t |= MusicTriggerType.EnergyRise;
        return t;
    }

    private void SetModeActive(TransitionTriggerMode mode)
    {
        BtnModeTimer.IsEnabled  = mode != TransitionTriggerMode.Timer;
        BtnModeMusic.IsEnabled  = mode != TransitionTriggerMode.Music;
        BtnModeManual.IsEnabled = mode != TransitionTriggerMode.Manual;
    }

    private void UpdateConditionalSections()
    {
        TimerSection.Visibility = (_mode == TransitionTriggerMode.Timer || _mode == TransitionTriggerMode.Music)
            ? Visibility.Visible : Visibility.Collapsed;
        MusicSection.Visibility = (_mode == TransitionTriggerMode.Music)
            ? Visibility.Visible : Visibility.Collapsed;
    }
}
