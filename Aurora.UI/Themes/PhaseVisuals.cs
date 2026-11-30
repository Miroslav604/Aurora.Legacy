using Aurora.Show;
using Windows.UI;

namespace Aurora.UI.Themes;

/// <summary>
/// How a party phase presents itself: its operator-facing name, its accent colour, and the tile
/// artwork that stands for it. Presentation only — the phases themselves belong to Aurora.Show.
/// </summary>
/// <remarks>
/// The Live and Vibes pages both offer the same phase-and-vibe choice, and each used to carry its
/// own copy of this table plus a third hardcoded list of the names for the panel nav. Nothing kept
/// the copies in step, so a change to one page's accent would have quietly split the two apart.
/// Declaration order is the navigation order, which is why the list is indexable.
/// </remarks>
internal static class PhaseVisuals
{
    internal readonly record struct PhaseVisual(PartyPhase Phase, string DisplayName, Color Accent)
    {
        /// <summary>
        /// The phase tile artwork. Asset filenames track <see cref="DisplayName"/>, so renaming a
        /// phase means renaming its PNG.
        /// </summary>
        internal string TileImagePath => $"ms-appx:///Assets/Phases/{DisplayName}.png";
    }

    /// <summary>Every phase, in the order the panel navigation presents them.</summary>
    internal static readonly IReadOnlyList<PhaseVisual> All =
    [
        new(PartyPhase.Sunset,    "Sunset",    Color.FromArgb(0xFF, 0xF7, 0xBA, 0x2D)),
        new(PartyPhase.Moonlight, "Moonlight", Color.FromArgb(0xFF, 0x40, 0x60, 0xFF)),
        new(PartyPhase.Starbound, "Starbound", Color.FromArgb(0xFF, 0xC4, 0x5D, 0xFF)),
        new(PartyPhase.Afterglow, "Afterglow", Color.FromArgb(0xFF, 0x2E, 0xD4, 0xC5)),
    ];

    // Methods rather than properties because each call allocates, and because AuroraPanel's
    // navigation properties take a mutable IList.
    internal static List<string> Names()   => All.Select(p => p.DisplayName).ToList();
    internal static List<Color>  Accents() => All.Select(p => p.Accent).ToList();

    internal static PhaseVisual For(PartyPhase phase) => All.First(p => p.Phase == phase);

    /// <summary>Position in the panel navigation, or -1 for a phase that isn't listed.</summary>
    internal static int IndexOf(PartyPhase phase)
    {
        for (int i = 0; i < All.Count; i++)
            if (All[i].Phase == phase) return i;
        return -1;
    }
}
