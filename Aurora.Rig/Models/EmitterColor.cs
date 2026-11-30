namespace Aurora.Rig;

/// <summary>
/// Full multi-channel emitter value for the Wash fixture. Does not cross the Show → Rig
/// boundary — Show always thinks in <see cref="RgbColor"/>, never this. Public (not Rig-
/// internal) solely so Aurora.UI's read-only DMX Color Output display (<c>BeamEditor</c>'s
/// Color tab) can read <see cref="ColorMath.DecomposeToRgbla"/>'s result to show the actual
/// 0-255 emitter bytes Aurora is driving, the same escape-hatch precedent
/// <see cref="WashPayload.RawChannels"/> already sets for hardware-level UI access. UV is
/// always 0 from <see cref="ColorMath.DecomposeToRgbla"/>; <see cref="Renderers.WashRenderer"/>
/// assigns it from <see cref="FixtureIntent.UV"/> after decomposition.
/// </summary>
public readonly record struct EmitterColor(float R, float G, float B, float Lime, float Amber, float UV);
