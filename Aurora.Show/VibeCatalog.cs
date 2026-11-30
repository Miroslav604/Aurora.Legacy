namespace Aurora.Show;

/// <summary>
/// Lookup methods over the Phase and Vibe catalog. Data lives in <c>Catalog/</c>.
/// </summary>
internal static class VibeCatalog
{
    private static readonly IReadOnlyDictionary<PartyPhase, PhaseDefinition> _byPhase =
        Phases.All.ToDictionary(p => p.Phase);

    internal static IReadOnlyList<VibeDefinition> GetVibesForPhase(PartyPhase phase)
        => _byPhase.TryGetValue(phase, out var def) ? def.Vibes : [];

    internal static VibeDefinition GetDefault(PartyPhase phase)
    {
        if (!_byPhase.TryGetValue(phase, out var def))
            throw new InvalidOperationException($"No phase registered for {phase}.");

        return def.Vibes.FirstOrDefault(v => v.Name == def.DefaultVibeName)
            ?? def.Vibes.FirstOrDefault()
            ?? throw new InvalidOperationException($"No vibes registered for phase {phase}.");
    }

    internal static VibeDefinition? Find(PartyPhase phase, string vibeId)
        => GetVibesForPhase(phase).FirstOrDefault(v => v.Name == vibeId || v.Id.ToString() == vibeId);

    /// <summary>
    /// Searches all phases for a vibe by name or ID, returning (vibe, phase) if found.
    /// Use this when the phase is not known, e.g. when clicking a vibe tile from a browsed phase.
    /// </summary>
    internal static (VibeDefinition Vibe, PartyPhase Phase)? FindAnyPhase(string vibeId)
    {
        foreach (var (phase, def) in _byPhase)
        {
            var vibe = def.Vibes.FirstOrDefault(v => v.Name == vibeId || v.Id.ToString() == vibeId);
            if (vibe is not null) return (vibe, phase);
        }
        return null;
    }

    /// <summary>The grid for a phase: designed Vibes, plus drafts where the phase shows them. What the Live and Vibes pages draw.</summary>
    internal static IReadOnlyList<PhaseSlot> GetSlotsForPhase(PartyPhase phase)
        => _byPhase.TryGetValue(phase, out var def) ? def.Slots : [];

    /// <summary>The phase's undesigned slots. For display and bookkeeping only: nothing that activates a Vibe searches these.</summary>
    internal static IReadOnlyList<VibeDraft> GetDraftsForPhase(PartyPhase phase)
        => _byPhase.TryGetValue(phase, out var def) ? def.Drafts : [];

    /// <summary>The draft with this name or Id, wherever it sits; null if it is not a draft.</summary>
    internal static (VibeDraft Draft, PartyPhase Phase)? FindDraft(string slotId)
    {
        foreach (var (phase, def) in _byPhase)
        {
            var draft = def.Drafts.FirstOrDefault(d => d.Name == slotId || d.Id.ToString() == slotId);
            if (draft is not null) return (draft, phase);
        }
        return null;
    }

    internal static PhaseDefinition? GetPhase(PartyPhase phase)
        => _byPhase.GetValueOrDefault(phase);
}
