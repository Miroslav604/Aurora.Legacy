using Aurora.Rig;

namespace Aurora.UI.Services;

internal enum LaserPlaybackMode { Dark, Animation, Geometry }
internal enum LaserPlaybackEnum  { Loop, OneShot, PingPong }
internal enum LaserAnimColor     { Native, Fixed, Cycle }
internal enum LaserCycleSpeed    { Off, Slow, Med, Fast }
// One bank or two, never a pairing rule. The fixture composites both banks through one scanner, so a
// second bank layers into the same beam field rather than covering more room — the mirrored and
// counter-drifting twins this used to offer read as clutter, not as looks. See LaserBehavior.
internal enum LaserBankMode      { Single, Two }
internal enum LaserGeoColor      { Native, Fixed, Slow, Beat }
internal enum LaserMotionSpeed   { Off, Slow, Med, Fast }

/// <summary>
/// All laser playback state owned by AuroraSessionService.
/// Persists across page navigation. Immutable record — session replaces on change.
/// </summary>
internal sealed record LaserPlaybackState
{
    // Content and byte knowledge lives in Aurora.Rig's LaserContentCatalog — the manual controls
    // point at the same clips and patterns the show does. Only the operator-facing option sets and
    // the interval table below are UI concerns.
    // SelectableClips, not Clips: a support layer is not a look on its own. AnimIndex indexes this list,
    // and the picker is built from it, so the two cannot drift.
    internal static IReadOnlyList<LaserClip>            Animations       => LaserContentCatalog.SelectableClips;
    internal static IReadOnlyList<LaserGeometryPattern> GeoCatalog       => LaserContentCatalog.GeometryPatterns;
    internal static int                                 GeoCatalogLength => GeoCatalog.Count;

    internal static readonly Dictionary<LaserCycleSpeed, double> CycleIntervals =
        new() { [LaserCycleSpeed.Off]=0, [LaserCycleSpeed.Slow]=8.0, [LaserCycleSpeed.Med]=4.0, [LaserCycleSpeed.Fast]=2.0 };

    // ── Option-set mapping onto the catalog's named levels ─────────────
    private static LaserMotion Motion(LaserMotionSpeed speed) => speed switch
    {
        LaserMotionSpeed.Slow => LaserMotion.Slow,
        LaserMotionSpeed.Med  => LaserMotion.Medium,
        LaserMotionSpeed.Fast => LaserMotion.Fast,
        _                     => LaserMotion.Off,
    };

    // The Rig page's single "Fixed" button picks one of the seven solid colours the fixture has;
    // cyan is the one it has always sent. Offering the other six is a UI decision, not a mapping one.
    private const LaserColorTreatment ManualFixedColor = LaserColorTreatment.Cyan;

    private static LaserColorTreatment Treatment(LaserAnimColor color) => color switch
    {
        LaserAnimColor.Fixed => ManualFixedColor,
        LaserAnimColor.Cycle => LaserColorTreatment.Cycle,
        _                    => LaserColorTreatment.Native,
    };

    private static LaserColorTreatment Treatment(LaserGeoColor color) => color switch
    {
        LaserGeoColor.Fixed => ManualFixedColor,
        LaserGeoColor.Slow  => LaserColorTreatment.Cycle,
        LaserGeoColor.Beat  => LaserColorTreatment.PastelCycle,
        _                   => LaserColorTreatment.Native,
    };

    // ── Inverse of the option-set mapping, for reading live Show output back into these option sets ──

    private static LaserMotionSpeed SpeedOf(LaserMotion motion) => motion switch
    {
        LaserMotion.Slow   => LaserMotionSpeed.Slow,
        LaserMotion.Medium => LaserMotionSpeed.Med,
        LaserMotion.Fast   => LaserMotionSpeed.Fast,
        _                  => LaserMotionSpeed.Off,
    };

    // Lossy, same as AnimColorOf below: LaserColorTreatment has seven solid colours and this editor's
    // Fixed button only ever writes Cyan (ManualFixedColor). A live Red reads as "Fixed" with no way to
    // say which — the same narrowing BACKLOG.md already records for the forward direction, now visible
    // in the reverse one too.
    private static LaserAnimColor AnimColorOf(LaserColorTreatment t) => t switch
    {
        LaserColorTreatment.Native                                   => LaserAnimColor.Native,
        LaserColorTreatment.Cycle or LaserColorTreatment.PastelCycle => LaserAnimColor.Cycle,
        _                                                             => LaserAnimColor.Fixed,
    };

    private static LaserGeoColor GeoColorOf(LaserColorTreatment t) => t switch
    {
        LaserColorTreatment.Native      => LaserGeoColor.Native,
        LaserColorTreatment.Cycle       => LaserGeoColor.Slow,
        LaserColorTreatment.PastelCycle => LaserGeoColor.Beat,
        _                                => LaserGeoColor.Fixed,
    };

    // ── State fields ──────────────────────────────────────────────────
    public LaserPlaybackMode  Mode           { get; init; } = LaserPlaybackMode.Dark;
    public LaserPlaybackEnum  Playback       { get; init; } = LaserPlaybackEnum.Loop;
    public LaserAnimColor     AnimColor      { get; init; } = LaserAnimColor.Native;
    public int                AnimIndex      { get; init; } = 0;

    // Animation's own zoom byte, separate from GeoZoom rather than shared. CH5 applies equally to movie
    // frames and geometry (behavioral model: "Observed with dancer frame: CH5=192 makes dancer
    // shrink/grow identically"), but the two modes are different content at different authored scales,
    // and carrying a shape's zoom onto a dancer when the mode changes would be a surprise, not a
    // convenience. Mutually exclusive modes, so this is not two names for one live byte.
    public byte               AnimZoom       { get; init; } = 0;

    public LaserCycleSpeed    CycleSpeed     { get; init; } = LaserCycleSpeed.Slow;
    public LaserBankMode      BankMode       { get; init; } = LaserBankMode.Single;
    public LaserGeoColor      GeoColor       { get; init; } = LaserGeoColor.Native;
    public LaserMotionSpeed   DriftA         { get; init; } = LaserMotionSpeed.Off;
    public LaserMotionSpeed   RotB           { get; init; } = LaserMotionSpeed.Off;
    public LaserMotionSpeed   ZoomB          { get; init; } = LaserMotionSpeed.Off;
    public LaserMotionSpeed   DriftB         { get; init; } = LaserMotionSpeed.Off;

    // ── Bank A's four free bytes ──────────────────────────────────────
    //
    // These are what bank A actually emits for content and for rotation/zoom, and the Rig page puts a
    // slider on each. They are bytes rather than named levels because LaserIntent is byte-native by
    // design (Specs.Reference/Rig/07-Laser.md) — Pattern.Group, Pattern.Select, Transform.Rotation and Zoom are
    // fixture-native values, not abstract units, so a slider here is a slider on a FixtureIntent field
    // and not a DMX console in disguise.
    //
    // RotA and ZoomA used to be LaserMotionSpeed and are gone: with a slider present they would have
    // been a second source of truth for the same byte. The Off/Slow/Med/Fast buttons remain as
    // jump-to-preset shortcuts that write these bytes, and a button lights only while its preset byte
    // is the value — so dragging off a preset lights nothing, which is honest. DriftA keeps its named
    // levels because no slider was asked for it; it is the one row of the three still preset-only.
    public byte GeoGroup  { get; init; } = LaserContentCatalog.GeometryGroup;
    public byte GeoSelect { get; init; } = 0;
    public byte GeoRotation { get; init; } = 0;
    public byte GeoZoom     { get; init; } = 0;

    // Playback counters — advanced by session each tick.
    public double AnimFrame      { get; init; } = 0;
    public bool   AnimForward    { get; init; } = true;
    public double AnimAccum      { get; init; } = 0;
    public int    GeoShapeIndex  { get; init; } = 0;
    public double GeoShapeTimer  { get; init; } = 0;

    // Laser fixture IDs to apply intent to.
    public IReadOnlyList<Guid> LaserFixtureIds { get; init; } = [];

    // ── Derived helpers ───────────────────────────────────────────────

    public int FrameCount => AnimIndex < Animations.Count ? Animations[AnimIndex].FrameCount : 1;
    public double CycleInterval => CycleIntervals[CycleSpeed];

    /// <summary>
    /// The byte a motion row is currently emitting, by the same <c>bank_param</c> encoding the row's
    /// buttons carry in their <c>Tag</c>.
    /// </summary>
    /// <remarks>
    /// Bank A's rotation and zoom read their free bytes; everything else resolves its named level. The
    /// Rig page compares this against <see cref="PresetByte"/> to decide which preset button is lit,
    /// which is what lets a slider and a row of buttons share one value without a second state field
    /// recording "which of the two moved last".
    /// </remarks>
    internal byte EmittedByte(string bank, string param) => (bank, param) switch
    {
        ("A", "Rot")   => GeoRotation,
        ("A", "Zoom")  => GeoZoom,
        ("A", "Drift") => LaserContentCatalog.DriftByte(Motion(DriftA)),
        ("B", "Rot")   => LaserContentCatalog.RotationByte(Motion(RotB)),
        ("B", "Zoom")  => LaserContentCatalog.ZoomByte(Motion(ZoomB)),
        ("B", "Drift") => LaserContentCatalog.DriftByte(Motion(DriftB)),
        _              => 0,
    };

    /// <summary>The byte one preset level means for one transform parameter.</summary>
    internal static byte PresetByte(string param, LaserMotionSpeed speed) => param switch
    {
        "Rot"   => LaserContentCatalog.RotationByte(Motion(speed)),
        "Zoom"  => LaserContentCatalog.ZoomByte(Motion(speed)),
        "Drift" => LaserContentCatalog.DriftByte(Motion(speed)),
        _       => 0,
    };

    public FixtureIntent? BuildIntent()
    {
        if (Mode == LaserPlaybackMode.Dark)
            return new FixtureIntent { IsActive = false };

        if (Mode == LaserPlaybackMode.Animation)
            return BuildAnimationIntent();

        return BuildGeometryIntent();
    }

    private FixtureIntent BuildAnimationIntent()
    {
        var  clip      = Animations[AnimIndex];
        byte colorByte = LaserContentCatalog.ColorByte(Treatment(AnimColor));

        var bankA = new LaserProjectionBankIntent
        {
            Enabled = true,
            Pattern = new LaserPatternIntent
            {
                Group  = clip.Group,
                Select = LaserContentCatalog.FrameSelect(clip, (int)AnimFrame),
            },
            Color     = new LaserColorIntent     { ColorAnimation = colorByte },
            Transform = new LaserTransformIntent { Zoom = AnimZoom },
        };

        // Unconditional. Composition is a property of how the content was drawn, not an operator choice:
        // the ostrich was drawn running on these lines, so a toggle only ever offered the ostrich
        // mid-stride over nothing. The support layer is still an ordinary single-frame clip resolved by
        // name — there is no companion-frame mechanism, just a second bank playing other content.
        var support = clip.ComposesWith is { } name
            ? LaserContentCatalog.FindClip(name)
            : null;

        // The support layer takes the same zoom as the subject. One slider for the pair is not a shortcut:
        // the ground lines exist for the ostrich to stand on, so zooming the runner while the ground holds
        // its scale pulls the composition apart. The two banks have independent zoom channels, which is
        // exactly why this has to be set rather than left to default.
        var bankB = support is not null
            ? new LaserProjectionBankIntent
            {
                Enabled   = true,
                Pattern   = new LaserPatternIntent    { Group = support.Group, Select = support.FirstFrame },
                Color     = new LaserColorIntent      { ColorAnimation = colorByte },
                Transform = new LaserTransformIntent { Zoom = AnimZoom },
            }
            : new LaserProjectionBankIntent { Enabled = false };

        return new FixtureIntent { IsActive = true, Laser = new LaserIntent { BankA = bankA, BankB = bankB } };
    }

    private FixtureIntent BuildGeometryIntent()
    {
        byte geoColor = LaserContentCatalog.ColorByte(Treatment(GeoColor));

        // Bank A emits the four free bytes verbatim. GeoSelect rather than GeoCatalog[GeoShapeIndex]:
        // the stepper and the cycle timer both write GeoSelect as they move, so the catalog still drives
        // them, but the slider can take the byte anywhere in 0–255 — including the 42 working selectors
        // the curated list leaves out and the 18 nobody has ever observed.
        var bankA = new LaserProjectionBankIntent
        {
            Enabled   = true,
            Pattern   = new LaserPatternIntent { Group = GeoGroup, Select = GeoSelect },
            Color     = new LaserColorIntent   { ColorAnimation = geoColor },
            Transform = new LaserTransformIntent
            {
                Rotation = GeoRotation,
                Zoom     = GeoZoom,
                X        = LaserContentCatalog.DriftByte(Motion(DriftA)),
            },
        };

        // Bank B carries its own shape and its own motion, but the operator cannot yet choose that
        // shape — the half-catalog offset stands in for a second picker. The shapes are named now, so
        // the picker is buildable; what it waits on is the commissioning session confirming the nine
        // circle names, since a second shape list is where near-identical names would hurt most.
        LaserProjectionBankIntent bankB = BankMode == LaserBankMode.Two
            ? new LaserProjectionBankIntent
            {
                Enabled   = true,
                Pattern   = new LaserPatternIntent
                {
                    Group  = LaserContentCatalog.GeometryGroup,
                    Select = GeoCatalog[(GeoShapeIndex + GeoCatalogLength / 2) % GeoCatalogLength].Select,
                },
                Color     = new LaserColorIntent { ColorAnimation = geoColor },
                Transform = new LaserTransformIntent
                {
                    Rotation = LaserContentCatalog.RotationByte(Motion(RotB)),
                    Zoom     = LaserContentCatalog.ZoomByte(Motion(ZoomB)),
                    X        = LaserContentCatalog.DriftByte(Motion(DriftB)),
                },
            }
            : new LaserProjectionBankIntent { Enabled = false };

        return new FixtureIntent { IsActive = true, Laser = new LaserIntent { BankA = bankA, BankB = bankB } };
    }

    // ── Reading live Show output back into display state ──────────────

    /// <summary>
    /// Reconstructs display state from a live <see cref="FixtureIntent"/> — what Show is actually
    /// projecting on this fixture, as opposed to <see cref="AuroraSessionService.LaserPlayback"/>, which
    /// is this editor's own stored override. For painting controls in Live mode and for seeding them the
    /// instant Manual is armed, the same role <c>BeamEditor.ReadIntentValues</c>/<c>SnapshotLiveValues</c>
    /// play for Wash/Spot/Spider. Never written back to the session on its own — only <c>PushState</c> does that.
    /// </summary>
    /// <remarks>
    /// Lossy by construction, same spirit as <see cref="RestoreMotionHighlights"/> already accepts for
    /// this editor's own output: a byte that doesn't land on one of <c>LaserContentCatalog</c>'s named
    /// presets reads as Off/Native rather than as a true "custom" state. In practice this rarely bites,
    /// because Aurora.Show only ever emits these bytes through the same catalog functions this reverses —
    /// the one case it cannot decode at all is <see cref="LaserIntent.RawChannels"/>, which reads as Dark.
    /// </remarks>
    internal static LaserPlaybackState FromIntent(FixtureIntent? fi)
    {
        if (fi is not { IsActive: true, Laser: { RawChannels: null } laser } ||
            (!laser.BankA.Enabled && !laser.BankB.Enabled))
            return new LaserPlaybackState { Mode = LaserPlaybackMode.Dark, CycleSpeed = LaserCycleSpeed.Off };

        var primary = laser.BankA.Enabled ? laser.BankA : laser.BankB;

        return primary.Pattern.Group >= LaserContentCatalog.GeometryGroup
            ? FromGeometry(primary, laser.BankB, laser.BankA.Enabled && laser.BankB.Enabled)
            : FromAnimation(primary);
    }

    private static LaserPlaybackState FromAnimation(LaserProjectionBankIntent a)
    {
        // Found by frame range, not by Pattern.Select equality: a clip spans many selector bytes and
        // Select is wherever playback currently sits within it. Defaults to index 0 if nothing's byte
        // range contains it — content Show is authoring outside this catalog, which cannot happen today.
        int animIndex = 0;
        for (int i = 0; i < Animations.Count; i++)
        {
            var clip = Animations[i];
            if (a.Pattern.Select >= clip.FirstFrame && a.Pattern.Select < clip.FirstFrame + clip.FrameCount)
            {
                animIndex = i;
                break;
            }
        }

        return new LaserPlaybackState
        {
            Mode       = LaserPlaybackMode.Animation,
            CycleSpeed = LaserCycleSpeed.Off,
            AnimIndex  = animIndex,
            AnimColor  = AnimColorOf(LaserContentCatalog.ColorTreatmentFromByte(a.Color.ColorAnimation)),
            AnimZoom   = a.Transform.Zoom,
            // BankMode stays Single regardless of whether bank B is actually lit: a composed clip's
            // support layer (the ostrich's ground lines) is drawn by content, not by the operator's
            // Single/Two choice, and that control only exists in the Geometry section. Deriving it from
            // bank B here would flash the Motion B panel open with every row reading Off.
            BankMode   = LaserBankMode.Single,
        };
    }

    private static LaserPlaybackState FromGeometry(LaserProjectionBankIntent a, LaserProjectionBankIntent b, bool bankTwo)
    {
        int shapeIndex = 0;
        for (int i = 0; i < GeoCatalog.Count; i++)
        {
            if (GeoCatalog[i].Select != a.Pattern.Select) continue;
            shapeIndex = i;
            break;
        }

        return new LaserPlaybackState
        {
            Mode          = LaserPlaybackMode.Geometry,
            CycleSpeed    = LaserCycleSpeed.Off,
            GeoSelect     = a.Pattern.Select,
            GeoGroup      = a.Pattern.Group,
            GeoRotation   = a.Transform.Rotation,
            GeoZoom       = a.Transform.Zoom,
            GeoShapeIndex = shapeIndex,
            GeoColor      = GeoColorOf(LaserContentCatalog.ColorTreatmentFromByte(a.Color.ColorAnimation)),
            BankMode      = bankTwo ? LaserBankMode.Two : LaserBankMode.Single,
            DriftA        = SpeedOf(LaserContentCatalog.MotionFromDriftByte(a.Transform.X)),
            RotB          = bankTwo ? SpeedOf(LaserContentCatalog.MotionFromRotationByte(b.Transform.Rotation)) : LaserMotionSpeed.Off,
            ZoomB         = bankTwo ? SpeedOf(LaserContentCatalog.MotionFromZoomByte(b.Transform.Zoom))         : LaserMotionSpeed.Off,
            DriftB        = bankTwo ? SpeedOf(LaserContentCatalog.MotionFromDriftByte(b.Transform.X))           : LaserMotionSpeed.Off,
        };
    }
}
