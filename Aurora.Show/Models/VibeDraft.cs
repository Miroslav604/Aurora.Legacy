namespace Aurora.Show;

/// <summary>
/// A reserved slot in a Phase's catalog for a Vibe that has not been designed yet. It holds an identity and a place in the order and
/// nothing else: <b>no profile bindings</b>, so there is no lighting behaviour for it to send, and it is deliberately not a
/// <see cref="VibeDefinition"/>, so no code that activates, lists or tunes Vibes can reach it by accident.
/// </summary>
/// <remarks>
/// <para>
/// Three things are kept apart. <b>Reserved identity</b> is <see cref="Id"/> and <see cref="Slot"/> (9–12): they never change, and the
/// designed Vibe that fills the slot takes this Id, so anything that recorded it keeps working. <b>Display position</b> is
/// <see cref="Position"/> (1–12): where the slot sits in the phase's grid, which is a presentation choice and may differ from
/// <see cref="Slot"/> — Sunset's four drafts sit first (positions 1–4) while keeping slots 9–12. <b>Draft status</b> is simply being
/// a <see cref="VibeDraft"/> rather than a <see cref="VibeDefinition"/>; a slot stops being a draft when its entry is deleted from
/// <c>Catalog/VibeDrafts.cs</c> and a Vibe with its Id is added to the phase's list.
/// </para>
/// <para>
/// <see cref="Name"/> is only a placeholder key; a designed Vibe chooses its own. Lookup by name or Id (<c>VibeCatalog.Find</c>,
/// <c>FindAnyPhase</c>, <c>SetVibe</c>) searches designed Vibes only, so a draft can never be activated.
/// </para>
/// </remarks>
public sealed record VibeDraft
{
    public Guid   Id          { get; init; }

    /// <summary>Placeholder key, e.g. <c>SunsetSlot09</c>. Never a Vibe name.</summary>
    public string Name        { get; init; } = "";

    /// <summary>Operator-facing label, e.g. "Sunset · Slot 9 (draft)".</summary>
    public string DisplayName { get; init; } = "";

    /// <summary>Reserved identity number, 9–12. Stable; not the position it is shown at.</summary>
    public int    Slot        { get; init; }

    /// <summary>Where the slot is shown in its phase's grid, 1–12 (reading order, four to a row). Presentation only.</summary>
    public int    Position    { get; init; }
}

/// <summary>One place in a phase's grid: either a designed Vibe or a draft.</summary>
public sealed record PhaseSlot
{
    /// <summary>1-based position in the grid (reading order).</summary>
    public int              Position { get; init; }
    public VibeDefinition?  Vibe     { get; init; }
    public VibeDraft?       Draft    { get; init; }

    public bool IsDraft => Draft is not null;
}
