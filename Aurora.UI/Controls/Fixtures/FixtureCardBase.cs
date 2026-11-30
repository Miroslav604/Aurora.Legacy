using Aurora.Rig;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Aurora.UI.Controls.Fixtures;

/// <summary>
/// Base class for all four fixture card types.
/// Cards are purely visual — they display the fixture image, lens emission,
/// and fixture name. All selection state lives in FixtureRoster.
/// </summary>
public abstract class FixtureCardBase : UserControl
{
    private FixtureInstance? _fixture;

    protected abstract TextBlock FixtureNameElement { get; }

    public void SetFixture(FixtureInstance fixture)
    {
        _fixture = fixture;
        OnFixtureSet(fixture);
    }

    /// <summary>
    /// Sets the fixture name label colour — driven by roster selection state.
    /// Pass AuroraBrush.Focus (primary), AuroraBrush.Accent (selected),
    /// or AuroraBrush.TextMuted (unselected/disabled).
    /// </summary>
    public void SetNameColor(string brushKey)
    {
        if (Application.Current.Resources.TryGetValue(brushKey, out var res) && res is Brush b)
            FixtureNameElement.Foreground = b;
    }

    protected virtual void OnFixtureSet(FixtureInstance fixture) { }

    /// <summary>Called at ~30 Hz with the latest rendered frame for this fixture.</summary>
    public virtual void UpdateFrame(FixtureFrame frame) { }

    /// <summary>
    /// Rotates the fixture's own graphic — body, arms, lenses — in place, leaving the name label
    /// upright. For a card whose physical mount is rotated relative to the fixture family's usual
    /// orientation (e.g. Spider C, mounted with its arms splaying up/down rather than left/right —
    /// see <c>Stage.BuildCurtainCard</c>). Purely cosmetic: no-op by default, since most cards never
    /// need it, and overriding it never touches DMX, motion, or any other rendering logic.
    /// </summary>
    public virtual void SetBodyRotation(double angleDegrees) { }

    protected static byte  ToByte(float v) => (byte)Math.Clamp((int)(v * 255f), 0, 255);
    protected static Color ToColor(float r, float g, float b, byte a = 255) =>
        Color.FromArgb(a, ToByte(r), ToByte(g), ToByte(b));
}
