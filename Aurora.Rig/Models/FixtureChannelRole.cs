namespace Aurora.Rig;

/// <summary>Semantic role of one DMX channel within a fixture profile.</summary>
public enum FixtureChannelRole
{
    Unknown = 0,
    /// <summary>Global intensity — 0 = off, 255 = full.</summary>
    MasterDimmer,
    Red,
    Green,
    Blue,
    White,
    Lime,
    Amber,
    UV,
    Strobe,
    /// <summary>Built-in macro / effect selection.</summary>
    Macro,
    /// <summary>Built-in macro effect speed.</summary>
    Speed,
    /// <summary>Reserved — not rendered in current rig.</summary>
    Pan,
    /// <summary>Reserved — not rendered in current rig.</summary>
    Tilt,
    /// <summary>
    /// Atmosphere — fluid/density output. Structurally this resembles
    /// <see cref="MasterDimmer"/> and must not be mistaken for one: the pump drives fluid
    /// against a heat exchanger, so intensity-shaped values do not belong on it.
    /// </summary>
    Pump,
    /// <summary>Atmosphere — dispersal. Has no off; the hardware floor is 20%.</summary>
    Fan,
}
