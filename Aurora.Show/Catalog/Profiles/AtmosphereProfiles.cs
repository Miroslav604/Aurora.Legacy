namespace Aurora.Show;

// The haze ladder. Four rungs, one of which is Off — Specs.Reference/07-Profiles.md, "Profile ladder".
//
// EVERY PUMP AND FAN NUMBER HERE IS PROVISIONAL AND UNCOMMISSIONED. The correct density is a
// property of this room — cream and taupe walls raise ambient and *reduce* the dark that beams
// need, which is the opposite of how a hazer behaves in a black room — and it has not been found
// yet (BACKLOG.md, "Commission the hazer"). The window is expected well below the machine's
// rating, around Pump 0.01–0.12, so these are placed inside that window rather than guessed from
// the datasheet. Retune by editing the fields, the same way as every other catalog in this folder.
//
// Fan sits at one spread value for all three live rungs on purpose. Dispersal is what distinguishes
// a "minimal, spread" from a "minimal, local", and whether this room wants that distinction is a
// question the room answers — so the variants are not authored until it does.

internal static class AtmosphereProfiles
{
    /// <summary>
    /// Pump closed, fan at its floor, heat exchanger still hot. <b>Not a power-down</b> — resuming
    /// costs seconds instead of the 4.5-minute warm-up, and that reversibility is load-bearing: the
    /// reason to reach for Off is a guest reacting to the haze, and a control that cost five minutes
    /// to undo would not get used.
    /// </summary>
    internal static readonly AtmosphereProfile Off = new()
    {
        Id          = AtmosphereProfile.OffId,
        DisplayName = "Off",
        Description = "Pump closed. The machine stays hot, and air already in the room clears on its own.",
        Pump        = 0f,
        Fan         = AtmosphereProfile.FanFloor,
    };

    internal static readonly AtmosphereProfile Minimal = new()
    {
        Id          = "atmosphere.minimal",
        DisplayName = "Minimal",
        Description = "Just enough air to catch a beam.",
        Pump        = 0.02f,
        Fan         = Spread,
    };

    internal static readonly AtmosphereProfile Medium = new()
    {
        Id          = "atmosphere.medium",
        DisplayName = "Medium",
        Description = "The working level for beam work — shafts read across the room.",
        Pump        = 0.06f,
        Fan         = Spread,
    };

    internal static readonly AtmosphereProfile High = new()
    {
        Id          = "atmosphere.high",
        DisplayName = "High",
        Description = "The ceiling. Past this the room flattens to grey and colour stops separating.",
        Pump        = 0.12f,
        Fan         = Spread,
    };

    /// <summary>Provisional even dispersal. See the file header.</summary>
    private const float Spread = 0.60f;

    internal static readonly IReadOnlyList<AtmosphereProfile> All =
    [
        Off,
        Minimal,
        Medium,
        High,
    ];

    /// <summary>
    /// The profile with this <see cref="AtmosphereProfile.Id"/>, or null if none matches.
    /// Four entries, so a linear scan is the whole lookup.
    /// </summary>
    internal static AtmosphereProfile? Find(string id) =>
        All.FirstOrDefault(p => p.Id == id);
}
