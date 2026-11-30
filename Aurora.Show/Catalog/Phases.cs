namespace Aurora.Show;

/// <summary>
/// Complete definition of a Party Phase — identity, metadata, and its Vibe collection.
/// </summary>
public sealed record PhaseDefinition
{
    public PartyPhase                    Phase           { get; init; }
    public string                        Name            { get; init; } = "";  // kebab-case, e.g. "sunset"
    public string                        DisplayName     { get; init; } = "";  // "Sunset"
    public IReadOnlyList<VibeDefinition> Vibes           { get; init; } = [];

    /// <summary>The phase's reserved, undesigned slots (9–12). Not Vibes: they carry no profiles and cannot be activated. See <see cref="VibeDraft"/>.</summary>
    public IReadOnlyList<VibeDraft>      Drafts          { get; init; } = [];

    /// <summary>Designed Vibes plus drafts: the slots the phase has.</summary>
    public int                           SlotCount       => Vibes.Count + Drafts.Count;
    public string                        DefaultVibeName { get; init; } = "";  // matches VibeDefinition.Name

    /// <summary>
    /// Whether the drafts are shown in the phase's grid, as inert tiles. Only Sunset, whose first four positions are reserved for opening
    /// Vibes still to be designed; the other phases show their designed Vibes alone. Drafts are never activatable either way.
    /// </summary>
    public bool                          ShowDrafts      { get; init; }

    /// <summary>
    /// The grid the operator sees, in reading order. With <see cref="ShowDrafts"/> each draft sits at its own <see cref="VibeDraft.Position"/> and
    /// the designed Vibes fill the remaining positions in <see cref="Vibes"/> order; without it, just the designed Vibes. Designed Vibes keep
    /// their relative order and their identity whatever position they are shown at.
    /// </summary>
    public IReadOnlyList<PhaseSlot>      Slots           => BuildSlots();

    private IReadOnlyList<PhaseSlot> BuildSlots()
    {
        if (!ShowDrafts)
            return [.. Vibes.Select((v, i) => new PhaseSlot { Position = i + 1, Vibe = v })];

        int total = Vibes.Count + Drafts.Count;
        var byPosition = Drafts.ToDictionary(d => d.Position);   // a duplicate position throws
        if (byPosition.Keys.Any(p => p < 1 || p > total))
            throw new InvalidOperationException($"A draft in phase {Phase} is positioned outside 1–{total}.");

        using var vibes = Vibes.GetEnumerator();
        var slots = new List<PhaseSlot>(total);
        for (int p = 1; p <= total; p++)
        {
            if (byPosition.TryGetValue(p, out var draft)) { slots.Add(new PhaseSlot { Position = p, Draft = draft }); continue; }
            vibes.MoveNext();
            slots.Add(new PhaseSlot { Position = p, Vibe = vibes.Current });
        }
        return slots;
    }
}

internal static class Phases
{
    internal static readonly IReadOnlyList<PhaseDefinition> All =
    [
        new()
        {
            Phase           = PartyPhase.Sunset,
            Name            = "sunset",
            DisplayName     = "Sunset",
            Vibes           = SunsetVibes.All,
            Drafts          = VibeDrafts.Sunset,
            ShowDrafts      = true,
            DefaultVibeName = SunsetVibes.Default,
        },

        new()
        {
            Phase           = PartyPhase.Moonlight,
            Name            = "moonlight",
            DisplayName     = "Moonlight",
            Vibes           = MoonlightVibes.All,
            Drafts          = VibeDrafts.Moonlight,
            DefaultVibeName = MoonlightVibes.Default,
        },

        new()
        {
            Phase           = PartyPhase.Starbound,
            Name            = "starbound",
            DisplayName     = "Starbound",
            Vibes           = StarboundVibes.All,
            Drafts          = VibeDrafts.Starbound,
            DefaultVibeName = StarboundVibes.Default,
        },

        new()
        {
            Phase           = PartyPhase.Afterglow,
            Name            = "afterglow",
            DisplayName     = "Afterglow",
            Vibes           = AfterglowVibes.All,
            Drafts          = VibeDrafts.Afterglow,
            DefaultVibeName = AfterglowVibes.Default,
        },
    ];
}
