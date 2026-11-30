namespace Aurora.Rig;

/// <summary>
/// Semantic laser intent for one fixture per tick. Produced by Aurora.Show;
/// translated to a 34-byte <see cref="LaserPayload"/> by <see cref="Renderers.LaserRenderer"/>.
/// Aurora.Show never constructs <see cref="LaserPayload"/> directly.
/// </summary>
public sealed record LaserIntent
{
    public LaserProjectionBankIntent BankA { get; init; } = new();
    public LaserProjectionBankIntent BankB { get; init; } = new();

    /// <summary>
    /// Raw 34-byte override. When non-null and exactly 34 bytes, the renderer copies these
    /// verbatim and ignores all semantic fields. For diagnostics and experimentation only.
    /// </summary>
    public IReadOnlyList<byte>? RawChannels { get; init; }
}

/// <summary>One projection bank on the dual-bank laser compositor.</summary>
public sealed record LaserProjectionBankIntent
{
    public bool Enabled { get; init; }

    public LaserPatternIntent   Pattern   { get; init; } = new();
    public LaserTransformIntent Transform { get; init; } = new();
    public LaserColorIntent     Color     { get; init; } = new();
    public LaserLineStyleIntent LineStyle { get; init; } = new();
    public LaserDrawingIntent   Drawing   { get; init; } = new();

}

/// <summary>Pattern group and selection within a bank (CH3–4 / CH20–21).</summary>
public sealed record LaserPatternIntent
{
    public byte Group  { get; init; }
    public byte Select { get; init; }
}

/// <summary>Spatial transform channels for a bank (CH2, CH5–10, CH16–17 / mirrored in Bank B).</summary>
public sealed record LaserTransformIntent
{
    public byte BoundaryScale  { get; init; }  // CH2/CH19
    public byte Zoom           { get; init; }  // CH5/CH22 — static scale or autonomous animation
    public byte Rotation       { get; init; }  // CH6/CH23
    public byte X              { get; init; }  // CH7/CH24
    public byte Y              { get; init; }  // CH8/CH25
    public byte XDistortion    { get; init; }  // CH9/CH26
    public byte YDistortion    { get; init; }  // CH10/CH27
    public byte ZoomDepthLimit { get; init; }  // CH16/CH33 — 0 = shrink to dot, 255 = no shrink
    public byte CyclicGrating  { get; init; }  // CH17/CH34
}

/// <summary>Color palette and animation channels (CH11–12 / CH28–29).</summary>
public sealed record LaserColorIntent
{
    /// <summary>
    /// Palette remap — four 64-value groups. 0 = native palette. See Specs.Reference/Rig/07-Laser.md for full group structure.
    /// This is not a fixed-color override; it selects a palette family.
    /// </summary>
    public byte PaletteRemap   { get; init; }  // CH11/CH28
    /// <summary>0–7 = native palette; 8–63 = fixed color; 64–255 = color cycle / chasing animation.</summary>
    public byte ColorAnimation { get; init; }  // CH12/CH29
}

/// <summary>Point sampling / dot rendering (CH13 / CH30).</summary>
public sealed record LaserLineStyleIntent
{
    public byte SampleRendering { get; init; }
}

/// <summary>Draw-hold-erase engine (CH14–15 / CH31–32).</summary>
public sealed record LaserDrawingIntent
{
    /// <summary>Hold duration after draw completes. 0 = immediate erase, 255 = very long hold.</summary>
    public byte HoldDuration  { get; init; }  // CH14/CH31
    /// <summary>Draw/erase/ping-pong mode and speed encoded in a single byte.</summary>
    public byte AnimationMode { get; init; }  // CH15/CH32
}

