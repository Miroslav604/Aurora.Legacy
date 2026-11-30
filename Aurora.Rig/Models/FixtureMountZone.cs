namespace Aurora.Rig;

/// <summary>Physical location in the venue.</summary>
public enum FixtureMountZone
{
    Unknown = 0,
    LeftTBar,
    RightTBar,
    Backdrop,
    OppositeWall,
    RoomCenter,
    RoomAmbient,
    /// <summary>Behind the window-wall sheer curtain, center stage — not T-bar mounted. Spider C's zone; no active fixture uses it.</summary>
    CurtainCenter,
    /// <summary>Floor level at the foot of the curtain wall, lighting it from below.</summary>
    CurtainBase,
}
