using Aurora.Show;
using Aurora.UI.Controls.Common;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Aurora.UI.Controls.Show;

/// <summary>
/// Studio control for editing <see cref="TransitionProfile"/>, in two workspaces. <b>Cadence</b> is how Color and
/// Stage evolve within the running Vibe: the cadence editors do the trigger / blend work, and this control adds the
/// choice between one shared cadence and a separate cadence for Stage, and the quiet-suppression window they share.
/// <b>Handover</b> describes what a Vibe, Phase or profile change does, with read-only live state — it edits nothing.
/// </summary>
internal sealed partial class TransitionEngineControl : UserControl
{
    private bool _loading;
    private bool _separate;

    // Level 3 navigation. Switching it only changes which workspace is visible; the profile is untouched.
    internal NavStrip CapabilityStrip { get; } = NavStrip.Capabilities("Cadence", "Handover");

    // Separate only: which layer's cadence the Cadence workspace shows. Local to that workspace.
    private bool _stageTarget;

    // The profile picker lives in the shared header block, which Studio hosts above the scrolling workspace.
    private ComboBox ProfilePicker => ProfileHeaderControl.Picker;
    /// <summary>
    /// Hands the profile header to Studio's persistent region: it is taken out of this control's own layout (which
    /// then starts at the workspace) and returned, still wired to this control's picker logic.
    /// </summary>
    internal ProfileHeader TakeHeader()
    {
        (Content as Panel)?.Children.Remove(ProfileHeaderControl);
        return ProfileHeaderControl;
    }

    internal event Action<TransitionProfile>? ProfileChanged;

    internal TransitionEngineControl()
    {
        _loading = true;
        InitializeComponent();
        ProfilePicker.SelectionChanged += OnProfilePickerChanged;
        ProfileHeaderControl.Flat = true;
        CapabilityStrip.SelectionChanged += (_, _) => ShowWorkspace();
        ColorCadence.Changed += NotifyChanged;
        StageCadence.Changed += NotifyChanged;
        _loading = false;
    }

    internal void Initialize(IShowService showService)
    {
        PopulateProfilePicker(showService.GetTransitionProfiles());
    }

    internal void LoadProfile(TransitionProfile profile)
    {
        _loading = true;

        SyncProfilePicker(profile);

        var color = new LayerCadence
        {
            Mode = profile.Mode, BlendDuration = profile.BlendDuration, Timer = profile.Timer, Music = profile.Music,
        };
        ColorCadence.Load(color);
        // A profile with no Stage cadence leaves the editor holding Color's, so choosing Separate starts equal.
        StageCadence.Load(profile.StageCadence ?? color);

        QuietSuppression.Value   = profile.QuietSuppressionMinDuration;
        QuietSuppressionVal.Text = profile.QuietSuppressionMinDuration.ToString("0.0") + " s";

        SetLinkage(separate: profile.StageCadence is not null);

        _loading = false;
    }

    // ── Change handlers ──────────────────────────────────────────────────────

    private void OnProfilePickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ProfilePicker.SelectedItem is ComboBoxItem item &&
            item.Tag is TransitionProfile profile)
        {
            LoadProfile(profile);
            ProfileChanged?.Invoke(profile);
        }
    }

    private void OnLinkageClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;

        bool separate = btn.Tag as string == "Separate";
        // Going separate, Stage begins with the cadence Color has now, so nothing changes until it is edited.
        if (separate && !_separate) StageCadence.Load(ColorCadence.Read());

        SetLinkage(separate);
        NotifyChanged();
    }

    private void OnQuietSuppressionChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        QuietSuppressionVal.Text = e.NewValue.ToString("0.0") + " s";
        NotifyChanged();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private void NotifyChanged()
    {
        if (_loading) return;
        UpdateQuietSection();
        ClearProfilePickerIfCustom();
        var profile = BuildProfile();
        ReflectInPicker(profile);
        ProfileChanged?.Invoke(profile);
    }

    private TransitionProfile BuildProfile()
    {
        var color = ColorCadence.Read();

        return new TransitionProfile
        {
            Name                        = "",
            Mode                        = color.Mode,
            BlendDuration               = color.BlendDuration,
            Timer                       = color.Timer,
            Music                       = color.Music,
            QuietSuppressionMinDuration = (float)QuietSuppression.Value,
            StageCadence                = _separate ? StageCadence.Read() : null,
        };
    }

    private void SetLinkage(bool separate)
    {
        _separate = separate;
        // SessionSegmentButtonStyle renders disabled = active/selected.
        BtnLinked.IsEnabled   = separate;
        BtnSeparate.IsEnabled = !separate;

        LinkageCaption.Text = separate
            ? "Color and Stage evolve independently — each has its own trigger, interval and blend."
            : "Color and Stage evolve together — one trigger, one blend. (Every catalog Vibe.)";

        ShowCadenceTarget();
        UpdateQuietSection();
    }

    private void OnCadenceTargetClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;

        // A view choice, not an edit: nothing is built and nothing is raised.
        _stageTarget = tag == "Stage";
        ShowCadenceTarget();
    }

    /// <summary>
    /// Linked: one editor, headed "COLOR + STAGE", and no Color / Stage choice to make. Separate: the local selector,
    /// and the editor for the chosen layer.
    /// </summary>
    private void ShowCadenceTarget()
    {
        bool stage = _separate && _stageTarget;

        CadenceTargetRow.Visibility = _separate ? Visibility.Visible : Visibility.Collapsed;
        BtnTargetColor.IsEnabled    = stage;      // disabled = selected, as elsewhere
        BtnTargetStage.IsEnabled    = !stage;

        ColorCadence.HeadingText = _separate ? "" : "COLOR + STAGE";
        StageCadence.HeadingText = "";

        ColorCadence.Visibility = stage ? Visibility.Collapsed : Visibility.Visible;
        StageCadence.Visibility = stage ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowWorkspace()
    {
        bool handover = CapabilityStrip.SelectedIndex == 1;
        CadenceWorkspace.Visibility  = handover ? Visibility.Collapsed : Visibility.Visible;
        HandoverWorkspace.Visibility = handover ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Fills the Handover workspace's live readout from the show's status. Read-only; called by Studio's preview tick
    /// while this tab is showing. Every value is taken straight from <see cref="ShowStatus"/>.
    /// </summary>
    internal void UpdateHandoverState(ShowStatus status)
    {
        if (HandoverWorkspace.Visibility != Visibility.Visible) return;

        HandoverState.Text = status.HandoverActive ? "In progress" : "Idle";
        ArmsState.Text     = status.SpiderArmsHeld ? "Held until the handover finishes" : "Free";

        ShowBlend(ColorBlendBar, ColorBlendState, status.ColorTransitionProgress);
        ShowBlend(StageBlendBar, StageBlendState, status.StageTransitionProgress);

        static void ShowBlend(ProgressBar bar, TextBlock label, float progress)
        {
            bar.Value  = progress;
            label.Text = progress > 0f ? $"{progress:P0}" : "idle";
        }
    }

    // Quiet suppression holds music-triggered changes, so it matters only while some layer is on Music.
    private void UpdateQuietSection()
    {
        bool music = ColorCadence.Mode == TransitionTriggerMode.Music
                     || (_separate && StageCadence.Mode == TransitionTriggerMode.Music);
        QuietSection.Visibility = music ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PopulateProfilePicker(IReadOnlyList<TransitionProfile> profiles)
    {
        _loading = true;
        ProfilePicker.FillProfiles(profiles, p => (p.DisplayName, p.Description), maxDescriptionLines: 2);
        _loading = false;
    }

    private void SyncProfilePicker(TransitionProfile profile)
        => ProfilePicker.SelectProfile(profile, p => p.Name);

    // After an edit the picker names whichever catalog profile the controls now equal, else custom.
    private void ReflectInPicker(TransitionProfile profile)
    {
        bool was = _loading;
        _loading = true;
        SyncProfilePicker(profile);
        _loading = was;
    }

    private void ClearProfilePickerIfCustom()
    {
        if (_loading) return;
        ProfilePicker.MarkProfileCustom();
    }
}
