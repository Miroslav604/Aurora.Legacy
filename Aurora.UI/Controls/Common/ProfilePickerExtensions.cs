using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Aurora.UI.Controls.Common;

/// <summary>
/// The one shape every profile picker in Aurora presents: a "— custom —" entry at index 0, then one
/// two-line item per catalog profile.
/// </summary>
/// <remarks>
/// Studio's five engine controls and the Vibes page all show the same list, and each had grown its
/// own copy of the code that builds it — six identical item builders, five identical custom entries,
/// five identical "no match, fall back to custom" loops. Vibes was the sixth and had none of the
/// custom handling, which is how it came to display a catalog profile that was not the one running.
/// Which profiles are offered, and what counts as a match, stay with each control: the engine
/// controls differ there on purpose (Color matches on parameter values, the rest on name).
/// </remarks>
internal static class ProfilePickerExtensions
{
    /// <summary>Index of the "— custom —" entry — selected whenever no catalog profile matches.</summary>
    internal const int CustomIndex = 0;

    /// <summary>
    /// Replaces the picker's contents with the custom entry plus the given catalog, and selects
    /// custom. Raises <c>SelectionChanged</c>, so callers guard with their own loading flag.
    /// </summary>
    internal static void FillProfiles<T>(
        this ComboBox picker,
        IReadOnlyList<T> profiles,
        Func<T, (string DisplayName, string Description)> describe,
        int maxDescriptionLines = 0) where T : class
    {
        picker.Items.Clear();
        picker.Items.Add(CustomItem());

        foreach (var profile in profiles)
        {
            var (displayName, description) = describe(profile);
            picker.Items.Add(ProfileItem(displayName, description, profile, maxDescriptionLines));
        }

        picker.SelectedIndex = CustomIndex;
    }

    /// <summary>
    /// Appends one catalog item, for a picker that is a plain choice rather than a view of an
    /// overridable profile — Live's UV picker, which has no "custom" state because there is nothing
    /// to tune there. Only the two-line item shape is shared; <see cref="FillProfiles"/> is not,
    /// since its custom entry at index 0 would become such a picker's default selection.
    /// </summary>
    internal static void AddProfileItem(this ComboBox picker, string displayName, string description, object tag)
        => picker.Items.Add(ProfileItem(displayName, description, tag));

    /// <summary>
    /// Selects the first catalog entry satisfying <paramref name="matches"/>, or "— custom —" when
    /// none does. A tuned override matches nothing, which is exactly what custom is there to show.
    /// </summary>
    internal static void SelectProfile<T>(this ComboBox picker, Func<T, bool> matches) where T : class
    {
        foreach (var item in picker.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is T profile && matches(profile))
            {
                picker.SelectedItem = item;
                return;
            }
        }
        picker.SelectedIndex = CustomIndex;
    }

    /// <summary>
    /// Selects the catalog entry with the same settings as <paramref name="profile"/> — preferring the one carrying its
    /// own name, since two catalog entries can legitimately configure the same thing and the picker should not rename
    /// a profile the Vibe itself loaded — or "— custom —" when none matches. Value-based, so a profile rebuilt by a
    /// Studio control is recognised as the catalog one it equals, and an edited one is not mistaken for the one it started as.
    /// </summary>
    internal static void SelectProfile<T>(this ComboBox picker, T profile, Func<T, string> nameOf) where T : class
    {
        picker.SelectProfile<T>(p => nameOf(p) == nameOf(profile) && Aurora.Show.ProfileValues.SameSettings(p, profile));
        if (picker.SelectedIndex != CustomIndex) return;
        picker.SelectProfile<T>(p => Aurora.Show.ProfileValues.SameSettings(p, profile));
    }

    /// <summary>The catalog profile currently selected, or null when the picker shows custom.</summary>
    internal static T? SelectedProfile<T>(this ComboBox picker) where T : class
        => picker.SelectedItem is ComboBoxItem { Tag: T profile } ? profile : null;

    /// <summary>
    /// Moves the picker to "— custom —" when the operator edits a parameter while a catalog profile
    /// is selected: the values on screen are no longer that profile's. Custom is the only entry with
    /// no tag, so recognising it needs no profile type.
    /// </summary>
    internal static void MarkProfileCustom(this ComboBox picker)
    {
        if (picker.SelectedItem is ComboBoxItem { Tag: not null })
            picker.SelectedIndex = CustomIndex;
    }

    // -----------------------------------------------------------------------

    private static ComboBoxItem CustomItem() => new()
    {
        Content = "— custom —",
        Tag     = null,
        // Deliberately dimmer than AuroraBrush.TextMuted: this entry is a state, not a choice.
        Foreground = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)),
    };

    private static ComboBoxItem ProfileItem(string displayName, string description, object tag, int maxDescriptionLines = 0)
    {
        var panel = new StackPanel { Spacing = 1 };
        panel.Children.Add(new TextBlock
        {
            Text       = displayName,
            FontSize   = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.Medium,
        });
        if (!string.IsNullOrEmpty(description))
        {
            var text = new TextBlock
            {
                Text         = description,
                FontSize     = 13,
                Opacity      = 0.45,
                TextWrapping = TextWrapping.Wrap,
            };
            // Studio's profile header shows at most two lines; the full description stays one hover away.
            if (maxDescriptionLines > 0)
            {
                text.MaxLines     = maxDescriptionLines;
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                ToolTipService.SetToolTip(text, description);
            }
            panel.Children.Add(text);
        }
        return new ComboBoxItem { Content = panel, Tag = tag };
    }
}
