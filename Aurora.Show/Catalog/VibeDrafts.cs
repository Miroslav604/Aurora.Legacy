namespace Aurora.Show;

/// <summary>
/// The four reserved, undesigned slots (reserved numbers 9–12) of each Phase. Ids follow the designed Vibes' own pattern (<c>d00P00NN</c>:
/// phase P, slot NN), so they cannot collide with them, and are reserved for the Vibes that will fill the slots. See <see cref="VibeDraft"/>.
/// </summary>
/// <remarks>
/// Display position is separate from the reserved slot. Sunset shows its four drafts first (positions 1–4) because its new opening Vibes
/// are to lead the phase; the other phases keep them after their eight designed Vibes (positions 9–12), where they are not shown at all
/// (<see cref="PhaseDefinition.ShowDrafts"/>).
/// </remarks>
internal static class VibeDrafts
{
    internal static readonly IReadOnlyList<VibeDraft> Sunset    = Slots("Sunset",    1, firstPosition: 1);
    internal static readonly IReadOnlyList<VibeDraft> Moonlight = Slots("Moonlight", 2, firstPosition: 9);
    internal static readonly IReadOnlyList<VibeDraft> Starbound = Slots("Starbound", 3, firstPosition: 9);
    internal static readonly IReadOnlyList<VibeDraft> Afterglow = Slots("Afterglow", 4, firstPosition: 9);

    private static IReadOnlyList<VibeDraft> Slots(string phase, int phaseNumber, int firstPosition) =>
        [.. Enumerable.Range(9, 4).Select(slot => new VibeDraft
        {
            Id          = new Guid($"d00{phaseNumber}00{slot:00}-0000-0000-0000-000000000000"),
            Name        = $"{phase}Slot{slot:00}",
            DisplayName = $"{phase} · Slot {slot} (draft)",
            Slot        = slot,
            Position    = firstPosition + (slot - 9),
        })];
}
