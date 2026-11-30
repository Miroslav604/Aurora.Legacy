namespace Aurora.Rig;

/// <summary>
/// A named group of fixture instances. Used by Aurora.Show (stage group rules) and Aurora.UI
/// for spatial display.
/// </summary>
public sealed record FixtureGroup
{
    /// <summary>
    /// The eight group IDs of the fixed Aurora rig, named so that Show can ask for a group without
    /// spelling it. Same reasoning as <see cref="FixtureProfileStore.WashProfileId"/>: the rig is
    /// fixed, these strings are part of its identity, and a typo in one is silent — a group rule
    /// simply matches nothing and those fixtures stay dark, with no error anywhere to say why.
    /// </summary>
    public const string BackdropWashes = "BackdropWashes";
    public const string TBarLeft       = "TBarLeft";
    public const string TBarRight      = "TBarRight";
    public const string SpotCenter     = "SpotCenter";
    public const string Spiders        = "Spiders";
    public const string Lasers         = "Lasers";
    public const string AllWashes      = "AllWashes";
    /// <summary>
    /// Spider C alone (**retired from the active rig**; the group and its Motion scope remain for any fixture
    /// placed in it) — not a third member of <see cref="Spiders"/>. That group's Split/
    /// Alternating/Mirror pattern logic in StageEngine is tuned for the existing symmetric L/R
    /// pair; joining it would silently reinterpret those patterns for every Vibe that already
    /// uses them. Spider C's role (curtain backlight accent) differs from Spider L/R's (room
    /// spider-web effect) anyway, so its own group — same shape as the single-fixture
    /// <see cref="SpotCenter"/> — keeps the two independent.
    /// </summary>
    public const string Curtain        = "Curtain";
    /// <summary>
    /// L1 (left T-bar outside) + R2 (right T-bar outside) — the outside spatial pair across both
    /// T-bars. Moonlight Phase's Outer Glow vibe uses this pairing.
    /// </summary>
    public const string TBarOutsidePair = "TBarOutsidePair";
    /// <summary>
    /// L2 (left T-bar inside) + R1 (right T-bar inside) — the inside spatial pair across both
    /// T-bars. Moonlight Phase's Color Shift vibe uses this pairing.
    /// </summary>
    public const string TBarInsidePair = "TBarInsidePair";

    /// <summary>Stable PascalCase ID — one of the constants above.</summary>
    public string GroupId { get; init; } = "";
    /// <summary>e.g. "Left T-Bar".</summary>
    public string DisplayName { get; init; } = "";
    public IReadOnlyList<Guid> FixtureIds { get; init; } = [];
    /// <summary>Optional capability tags, e.g. "wash", "motion", "laser".</summary>
    public IReadOnlyList<string> CapabilityTags { get; init; } = [];
}
