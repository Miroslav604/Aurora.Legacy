namespace Aurora.Rig;

/// <summary>
/// Optical/mechanical family of a fixture. Used by the rendering dispatcher to route
/// <see cref="FixtureIntent"/> to the correct <see cref="IRigRenderer"/>.
/// </summary>
public enum FixtureFamily
{
    Unknown = 0,
    /// <summary>RGBLAW wash light (10ch) — Betopper LPC1218-class.</summary>
    Wash,
    /// <summary>RGBL spot fixture (5ch) — ADJ Saber Spot-class.</summary>
    Spot,
    /// <summary>Multi-lens spider / effect light (36ch) — Betopper LM80-class.</summary>
    Spider,
    /// <summary>Pattern-based laser projector (34ch raw passthrough).</summary>
    Laser,
    /// <summary>
    /// Pump + fan fazer (2ch) — Antari Z-350-class. The only family that emits no light:
    /// it renders two non-optical channels, so every colour, dimmer, strobe and motion
    /// field on <see cref="FixtureIntent"/> is meaningless for it.
    /// </summary>
    Atmosphere,
    /// <summary>
    /// Linear pixel bar (50ch) — Betopper LW2418-class: eight independently controlled RGBWA+UV
    /// pixels behind one global master dimmer and one global strobe. Mixes its emitters
    /// continuously, unlike the Spider's one-emitter-per-lens selection.
    /// </summary>
    PixelBar,
}
