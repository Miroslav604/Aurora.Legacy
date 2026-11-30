namespace Aurora.Rig;

/// <summary>
/// The explicit desired state for one fixture for one tick. Produced by Aurora.Show;
/// consumed by Aurora.Rig renderers. Every field expresses a current-tick instruction —
/// renderers hold no memory of prior ticks.
/// </summary>
public sealed record FixtureIntent
{
    /// <summary>false = fixture must be dark regardless of other fields.</summary>
    public bool IsActive { get; init; }
    /// <summary>[0, 1] master intensity.</summary>
    public float Dimmer { get; init; }
    /// <summary>[0, 1] strobe rate; 0 = no strobe.</summary>
    public float Strobe { get; init; }
    /// <summary>
    /// [0, 1] UV special-effect intensity. Used by WashRenderer and PixelBarRenderer (where it
    /// applies to every pixel unless <see cref="SegmentUv"/> says otherwise).
    /// Not derived from Color; not part of RGBLA decomposition.
    /// </summary>
    public float UV { get; init; }
    /// <summary>
    /// Explicit color for this tick. Aurora.Show must re-emit the previous color
    /// on every tick to maintain a look — renderers are stateless.
    /// </summary>
    public RgbColor Color { get; init; }
    /// <summary>
    /// Per-segment/lens colors for Spider and PixelBar (8 entries; index 0 = lens A1 / the left-most
    /// pixel). null → expand Color to all 8. Shorter lists pad with black, longer ones truncate.
    /// </summary>
    public IReadOnlyList<RgbColor>? SegmentColors { get; init; }
    /// <summary>
    /// PixelBar-only: independent per-pixel UV, 8 entries in [0, 1], index 0 = left-most pixel.
    /// null → every pixel takes <see cref="UV"/>. Shorter lists pad with <see cref="UV"/>, longer
    /// ones truncate. Show does not author this yet; the Rig page does.
    /// </summary>
    public IReadOnlyList<float>? SegmentUv { get; init; }
    /// <summary>
    /// Spider-only: independent bar tilt targets. null = neutral (TiltA=0, TiltB=0).
    /// </summary>
    public SpiderMotionIntent? SpiderMotion { get; init; }
    /// <summary>
    /// Semantic laser intent. null → dark fixture.
    /// Translated to 34 DMX bytes by <see cref="Renderers.LaserRenderer"/>.
    /// </summary>
    public LaserIntent? Laser { get; init; }
    /// <summary>
    /// Atmosphere-only: pump and fan targets. null → pump closed.
    /// Every other field on this record is meaningless for an Atmosphere fixture — not an
    /// unused default, but without any pump or fan meaning to assign it. <see cref="Dimmer"/>
    /// in particular must never reach the pump.
    /// </summary>
    public AtmosphereIntent? Atmosphere { get; init; }
    /// <summary>
    /// Raw channel override, used by WashRenderer, SpotRenderer, SpiderRenderer and
    /// PixelBarRenderer only — never more than one for the same fixture, since each fixture is
    /// dispatched to exactly one family renderer. When non-null and the count matches the
    /// fixture's registered profile (10 for Wash, 5 for Spot, 36 for Spider, 50 for PixelBar), the renderer copies these bytes verbatim and ignores
    /// <see cref="Color"/>, <see cref="Dimmer"/>, <see cref="UV"/>, <see cref="Strobe"/> and
    /// <see cref="SpiderMotion"/> entirely — mirrors <see cref="LaserIntent.RawChannels"/>, which
    /// plays the same role for Laser. For diagnostics and hardware commissioning only.
    /// </summary>
    public IReadOnlyList<byte>? RawChannels { get; init; }
}
