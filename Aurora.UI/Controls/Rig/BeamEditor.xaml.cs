using Aurora.Rig;
using Aurora.UI.Controls.Fixtures;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Aurora.UI.Controls.Rig;

/// <summary>
/// Editor for Wash, Spot, and Spider fixtures.
/// Spider also shows lens selector and TiltA/TiltB sliders.
/// In Live mode: polls RigIntent at 30 Hz, read-only. RigFrame is a fallback only
/// for the first tick before the first intent is available.
/// In Manual mode: changes push FixtureIntent via IntentChanged. The picker's HSV Value is the
/// sole brightness control for every family — there is no separate Dimmer slider anywhere in this
/// editor. For Spot and Spider, Value folds straight into Color, same as always. For Wash, Value
/// instead drives the hardware Dimmer channel (CH1) directly — see
/// <see cref="OnColorPickerChanged"/> — so Color always decomposes at full Value and Dimmer alone
/// carries brightness, matching the real LPC1218 (CH1 multiplies onto RGBLA on the fixture itself;
/// folding Value into both would attenuate twice).
/// </summary>
internal sealed partial class BeamEditor : UserControl
{
    internal event Action<IReadOnlyDictionary<Guid, FixtureIntent>>? IntentChanged;

    private Func<RigFrame?>?  _getFrame;
    private Func<RigIntent?>? _getIntent;
    private IReadOnlyList<FixtureInstance> _selection = [];
    private Guid                           _primaryId = Guid.Empty;
    private bool                           _manualMode;
    private bool                           _suppressCallbacks;
    private DispatcherQueueTimer?          _liveTimer;

    private float _color_R = 1f, _color_G = 1f, _color_B = 1f;

    // Wash-only master channels — CH1 Dimmer, CH7 UV and CH8 Strobe are independent hardware
    // bytes. CH1 has no slider of its own: it's driven entirely by the color picker's own Value
    // axis (see OnColorPickerChanged). Meaningless for Spot and Spider (PushIntent forces
    // Dimmer = 1.0f for those, as it always has, and never sets UV/Strobe); for them Value still
    // folds straight into Color as before.
    private float _dimmer = 1f, _uv, _strobe;

    /// <summary>
    /// The primary fixture's exact raw bytes, captured whenever a snapshot
    /// (<see cref="ReadIntentValues"/>/<see cref="ReadFrameValues"/>) finds one in effect —
    /// non-null only when nothing has actually been edited here yet since that capture. While set,
    /// <see cref="PushIntent"/> re-emits these bytes verbatim instead of re-decomposing the
    /// (necessarily approximate) RGB this editor reconstructed for display, which is what makes
    /// Channels → Color → Channels, with no edit in between, byte-identical rather than drifting
    /// through <see cref="ColorMath.DecomposeToRgbla"/> on every round trip. Cleared when the
    /// operator actually picks a new color (<see cref="OnColorPickerChanged"/>, when it detects a
    /// genuine Hue/Saturation change) or moves tilt (<see cref="OnTiltChanged"/>) — from that point
    /// the operator is explicitly authoring in Color/RGBLA space and a fresh decomposition is
    /// exactly what they asked for. A Value-only picker edit (Wash's Dimmer — see
    /// <see cref="OnColorPickerChanged"/>) or a master-channel edit (<see cref="OnMasterChannelChanged"/>,
    /// UV/Strobe) is narrower: those are independent hardware bytes within these same raw channels,
    /// so both patch them in place here rather than clearing this, preserving Lime/Amber (or Spot's
    /// Lime, or the Spider lens block) exactly through a brightness-only tweak.
    /// <para>
    /// Also the one authoritative signal for the read-only DMX Color Output section's "Approximate"
    /// badge (<see cref="UpdateEmitterApproxBadge"/>): whenever this is set, that section's R/G/B/
    /// Lime/Amber display reads the exact bytes here rather than re-decomposing the swatch's RGB.
    /// The property wrapper keeps the badge correct from every writer at once — a plain field would
    /// need the same <see cref="UpdateEmitterApproxBadge"/> call repeated at every assignment site,
    /// one missed call away from a stale badge.
    /// </para>
    /// </summary>
    private IReadOnlyList<byte>? _rawPassthroughValue;
    private IReadOnlyList<byte>? _rawPassthrough
    {
        get => _rawPassthroughValue;
        set
        {
            _rawPassthroughValue = value;
            UpdateEmitterApproxBadge();
        }
    }

    // Spider lens targeting — null = all lenses.
    private string? _targetLens;

    // Per-lens color memory for Spider — preserves other lens colors when targeting one.
    // Index order: A1=0, A2=1, A3=2, A4=3, B1=4, B2=5, B3=6, B4=7.
    private readonly RgbColor[] _lensColors = Enumerable.Repeat(RgbColor.White, 8).ToArray();

    private static readonly string[] s_lensOrder = ["A1", "A2", "A3", "A4", "B1", "B2", "B3", "B4"];

    private readonly Dictionary<string, Slider> _tiltSliders = new();

    // Lens chip groups — null = separator.
    private static readonly string?[] s_lensChips =
        [null, "All", null, null, "A", "A1", "A2", "A3", "A4", null, null, "B", "B1", "B2", "B3", "B4"];

    // Pixel Bar: per-pixel colour and UV memory, index 0 = left-most pixel — preserves the other
    // pixels while one is targeted, the same way _lensColors does for a Spider. _targetLens holds
    // "1".."8" for a single pixel and null for all of them. Brightness folds into each pixel's colour
    // (the picker's Value), exactly as for Spot and Spider; the master dimmer is forced to 1.
    private readonly RgbColor[] _pixelColors = Enumerable.Repeat(RgbColor.White, PixelBarPayload.PixelCount).ToArray();
    private readonly float[]    _pixelUv     = new float[PixelBarPayload.PixelCount];

    private static readonly string?[] s_pixelChips = [null, "All", null, "1", "2", "3", "4", "5", "6", "7", "8"];

    private bool HasPixelBar => _selection.Any(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);

    /// <summary>The pixel indices the colour picker and UV slider currently act on.</summary>
    private IEnumerable<int> TargetPixels() =>
        int.TryParse(_targetLens, out int n) && n is >= 1 and <= PixelBarPayload.PixelCount
            ? [n - 1]
            : Enumerable.Range(0, PixelBarPayload.PixelCount);

    internal BeamEditor()
    {
        InitializeComponent();
    }

    // ── Public API ────────────────────────────────────────────────────

    internal void Initialize(RigDefinition rig, Func<RigFrame?> getFrame, Func<RigIntent?> getIntent)
    {
        _getFrame  = getFrame;
        _getIntent = getIntent;

        BuildTiltSliders();

        _liveTimer = DispatcherQueue.CreateTimer();
        _liveTimer.Interval    = TimeSpan.FromMilliseconds(33);
        _liveTimer.IsRepeating = true;
        _liveTimer.Tick       += (_, _) => UpdateLiveValues();

        Loaded   += (_, _) => { if (_selection.Count > 0 && !_manualMode) _liveTimer.Start(); };
        Unloaded += (_, _) => _liveTimer.Stop();
    }

    internal void SetSelection(IReadOnlyList<FixtureInstance> selection, Guid primaryId)
    {
        _selection = selection;
        _primaryId = primaryId;

        RebuildLensSelector();
        UpdateSectionVisibility();

        if (_manualMode)
        {
            // Snapshot current live values into controls before pushing so the fixture
            // stays at its current color rather than snapping to the last picker value.
            SnapshotLiveValues();
            PushIntent();
        }
        else
        {
            _liveTimer?.Start();
            UpdateLiveValues();
        }
    }

    /// <summary>
    /// Drops the selection because another family's editor is taking the panel. Idempotent.
    /// </summary>
    /// <remarks>
    /// An editor that is off screen must not keep acting on fixtures the operator can no longer see:
    /// without this, switching to the Laser or Haze section left this control holding its last beam
    /// selection, and the next Manual arm — from the footer, or from <c>SyncFromSession</c> on page
    /// activation — pushed an override for a wash that had no visible control anywhere on the page.
    /// </remarks>
    internal void ReleaseSelection()
    {
        if (_selection.Count == 0) return;
        SetSelection([], Guid.Empty);
    }

    internal void SetManualMode(bool manual)
    {
        _manualMode = manual;
        LiveColorLabel.Text    = manual ? "Manual · changes apply to selected fixtures"
                                        : "Live · tracking Aurora output";
        LiveColorLabel.Opacity = manual ? 0.8 : 0.6;

        ColorPickerControl.IsEnabled = manual;
        UvSlider.IsEnabled           = manual;
        StrobeSlider.IsEnabled       = manual;
        foreach (var s in _tiltSliders.Values) s.IsEnabled = manual;

        UpdateSectionVisibility();

        if (manual)
        {
            _liveTimer?.Stop();
            PushIntent();
        }
        else
        {
            _liveTimer?.Start();
            UpdateLiveValues();
        }
    }

    // ── Live value tracking ───────────────────────────────────────────

    /// <summary>
    /// Snapshots current intent values into the picker before entering manual mode,
    /// so the fixture stays at its current color rather than snapping to white.
    /// </summary>
    private void SnapshotLiveValues()
    {
        if (!ReadIntentValues()) ReadFrameValues(); // frame fallback if intent not yet available
    }

    private void UpdateLiveValues()
    {
        if (_selection.Count == 0 || _manualMode) return;
        if (!ReadIntentValues()) ReadFrameValues();
    }

    // Reads RigIntent for the primary fixture. For Wash, Dimmer is a real independent hardware
    // channel (CH1) that the fixture itself multiplies onto RGB — so _color_R/G/B must stay the
    // raw, unattenuated Color PushIntent() will re-send, or the live dimmer bakes into the swatch
    // and then gets applied a second time by the hardware once Manual re-pushes it. Spot and
    // Spider have no such channel (PushIntent always forces their Dimmer to 1.0 in Manual), so for
    // them Color * Dimmer remains correct — it is the only place that attenuation survives.
    // Returns true if intent was available and values were applied.
    private bool ReadIntentValues()
    {
        var intent = _getIntent?.Invoke();
        if (intent is null || _selection.Count == 0) return false;

        var primary = _selection.FirstOrDefault(f => f.Id == _primaryId) ?? _selection[0];
        if (!intent.Fixtures.TryGetValue(primary.Id, out var fi)) return false;

        // A raw Channels override leaves Color/Dimmer/UV/Strobe/SpiderMotion at their defaults
        // (black, 0, neutral) — the raw bytes bypass them entirely, so reading them as-is would
        // reset the color picker to black (and, for Wash, the dimmer to 0%) the instant Channels
        // hands back to Color. Reconstruct from the raw bytes instead — see
        // ApplyRawWashReconstruction/ApplyRawSpotReconstruction/ApplyRawSpiderReconstruction for
        // which channels each family maps and which it drops.
        if (fi.RawChannels is { } rawAny)
        {
            if (primary.ProfileId == FixtureProfileStore.WashProfileId && rawAny.Count == 10)
            {
                ApplyRawWashReconstruction(rawAny);
                _rawPassthrough = rawAny;
                return true;
            }
            if (primary.ProfileId == FixtureProfileStore.SpotProfileId && rawAny.Count == 5)
            {
                ApplyRawSpotReconstruction(rawAny);
                _rawPassthrough = rawAny;
                return true;
            }
            if (primary.ProfileId == FixtureProfileStore.SpiderProfileId && rawAny.Count == 36)
            {
                ApplyRawSpiderReconstruction(rawAny);
                _rawPassthrough = rawAny;
                return true;
            }
            if (primary.ProfileId == FixtureProfileStore.PixelBarProfileId && rawAny.Count == 50)
            {
                ApplyRawPixelBarReconstruction(rawAny);
                _rawPassthrough = rawAny;
                return true;
            }
            // Unexpected profile/count combination — shouldn't happen since ChannelsEditor only
            // ever pushes a profile-matched byte count. Fall through to the semantic read below
            // rather than guess; it will just show the (meaningless) defaults.
        }

        // The semantic path: nothing to pass through verbatim — PushIntent must build Color from
        // _color_R/G/B same as always. Also reached for the "unexpected combination" fallthrough
        // above, where there is no byte array to trust anyway.
        _rawPassthrough = null;

        bool isWash = primary.ProfileId == FixtureProfileStore.WashProfileId;
        bool isSpot = primary.ProfileId == FixtureProfileStore.SpotProfileId;
        float d = Math.Clamp(fi.Dimmer, 0f, 1f);
        float colorScale = isWash ? 1f : d;
        _color_R = Math.Clamp(fi.Color.R * colorScale, 0f, 1f);
        _color_G = Math.Clamp(fi.Color.G * colorScale, 0f, 1f);
        _color_B = Math.Clamp(fi.Color.B * colorScale, 0f, 1f);

        _suppressCallbacks = true;
        SetColorPickerFromRgb(_color_R, _color_G, _color_B);

        // Raw CH1/CH7/CH8 — not folded with Color, unlike the swatch above.
        _dimmer            = d;
        _uv                = Math.Clamp(fi.UV, 0f, 1f);
        _strobe            = Math.Clamp(fi.Strobe, 0f, 1f);
        UvSlider.Value     = _uv * 100.0;
        StrobeSlider.Value = _strobe * 100.0;

        // No raw override in effect — this fi.Color is what WashRenderer itself will decompose,
        // so showing that same decomposition here is exact, not an approximation (unlike the raw
        // branches' swatch reconstruction above).
        if (isWash)
        {
            var emitter = ColorMath.DecomposeToRgbla(new RgbColor(_color_R, _color_G, _color_B));
            SetEmitterDisplay(ToByte(emitter.R), ToByte(emitter.G), ToByte(emitter.B), ToByte(emitter.Lime), ToByte(emitter.Amber));
        }

        // SpotRenderer decomposes intent.Color directly — unlike the swatch above, never scaled by
        // Dimmer (CH5 is a separate hardware byte; see SpotDmxMapper) — so this must decompose
        // fi.Color, not _color_R/G/B, to show the real CH1-4 bytes rather than a dimmer-folded one.
        if (isSpot)
        {
            var emitter = ColorMath.DecomposeToRgbl(fi.Color);
            SetSpotEmitterDisplay(ToByte(emitter.R), ToByte(emitter.G), ToByte(emitter.B), ToByte(emitter.Lime));
        }

        // PixelBar: the per-pixel colours (Color is the fallback for any pixel SegmentColors does not
        // name, scaled by Dimmer like Spider's) and UV, with the picker and UV slider showing the
        // targeted pixel.
        if (primary.ProfileId == FixtureProfileStore.PixelBarProfileId)
        {
            for (int i = 0; i < PixelBarPayload.PixelCount; i++)
            {
                var c = fi.SegmentColors is { } seg ? (i < seg.Count ? seg[i] : RgbColor.Black) : fi.Color;
                _pixelColors[i] = new RgbColor(Math.Clamp(c.R * d, 0f, 1f), Math.Clamp(c.G * d, 0f, 1f), Math.Clamp(c.B * d, 0f, 1f));
                _pixelUv[i]     = Math.Clamp(fi.SegmentUv is { } uvs && i < uvs.Count ? uvs[i] : fi.UV, 0f, 1f);
            }
            ShowTargetPixel();
        }

        // Spider tilt comes from SpiderMotionIntent on the same FixtureIntent
        if (fi.SpiderMotion is { } motion)
        {
            if (_tiltSliders.TryGetValue("TiltA", out var sa)) sa.Value = motion.TiltA * 45.0;
            if (_tiltSliders.TryGetValue("TiltB", out var sb)) sb.Value = motion.TiltB * 45.0;
        }

        _suppressCallbacks = false;
        return true;
    }

    // Fallback: reconstruct approximate RGB from RigFrame payload (used only when intent unavailable).
    private void ReadFrameValues()
    {
        var frame = _getFrame?.Invoke();
        if (frame is null || _selection.Count == 0) return;

        var primary = _selection.FirstOrDefault(f => f.Id == _primaryId) ?? _selection[0];
        var ff      = frame.FixtureFrames.FirstOrDefault(f => f.FixtureId == primary.Id);
        if (ff is null) return;

        // A raw Channels override renders with FixtureFrame.Dimmer/Strobe always 0 (see
        // WashRenderer/SpotRenderer) — the real values are in the payload's RawChannels bytes
        // instead. Must be checked before the generic d/dimmer/strobe read below, which would
        // otherwise read 0 regardless of what the real master-dimmer channel holds.
        if (ff.Payload is WashPayload { RawChannels: { Count: 10 } washRaw })
        {
            ApplyRawWashReconstruction(washRaw);
            _rawPassthrough = washRaw;
            return;
        }
        if (ff.Payload is SpotPayload { RawChannels: { Count: 5 } spotRaw })
        {
            ApplyRawSpotReconstruction(spotRaw);
            _rawPassthrough = spotRaw;
            return;
        }
        if (ff.Payload is SpiderPayload { RawChannels: { Count: 36 } spiderRaw })
        {
            ApplyRawSpiderReconstruction(spiderRaw);
            _rawPassthrough = spiderRaw;
            return;
        }

        if (ff.Payload is PixelBarPayload { RawChannels: { Count: 50 } pixelBarRaw })
        {
            ApplyRawPixelBarReconstruction(pixelBarRaw);
            _rawPassthrough = pixelBarRaw;
            return;
        }

        _rawPassthrough = null;
        float d = Math.Clamp(ff.Dimmer, 0f, 1f);
        _suppressCallbacks = true;

        // Raw CH1/CH8 — not folded with Color, unlike the swatch below.
        _dimmer            = d;
        _strobe            = Math.Clamp(ff.Strobe, 0f, 1f);
        StrobeSlider.Value = _strobe * 100.0;

        switch (ff.Payload)
        {
            // Dimmer is NOT folded in here, unlike Spot/Spider below: Wash's Dimmer is a real
            // hardware channel (CH1) the fixture itself multiplies onto RGB, and PushIntent()
            // re-sends _color_R/G/B as Color verbatim — folding d in here would have the hardware
            // apply it a second time once Manual takes over. See ReadIntentValues for the same
            // reasoning on the primary (non-fallback) path.
            case WashPayload wash:
            {
                var (r, g, b) = EmitterPreview.ToDisplayRgb(wash);
                _color_R = r;
                _color_G = g;
                _color_B = b;
                SetColorPickerFromRgb(_color_R, _color_G, _color_B);

                _uv            = Math.Clamp(wash.UV, 0f, 1f);
                UvSlider.Value = _uv * 100.0;

                // wash.R/G/B/Lime/Amber are already WashRenderer's own decomposition — exact,
                // not an approximation, same reasoning as the semantic branch in ReadIntentValues.
                SetEmitterDisplay(ToByte(wash.R), ToByte(wash.G), ToByte(wash.B), ToByte(wash.Lime), ToByte(wash.Amber));
                break;
            }
            case SpotPayload spot:
            {
                var (r, g, b) = EmitterPreview.ToDisplayRgb(spot);
                _color_R = r * d;
                _color_G = g * d;
                _color_B = b * d;
                SetColorPickerFromRgb(_color_R, _color_G, _color_B);

                // spot.R/G/B/Lime are already SpotRenderer's own decomposition — exact, not an
                // approximation, same reasoning as the Wash case above.
                SetSpotEmitterDisplay(ToByte(spot.R), ToByte(spot.G), ToByte(spot.B), ToByte(spot.Lime));
                break;
            }
            case SpiderPayload spider:
                if (_tiltSliders.TryGetValue("TiltA", out var sa)) sa.Value = spider.TiltA * 45.0;
                if (_tiltSliders.TryGetValue("TiltB", out var sb)) sb.Value = spider.TiltB * 45.0;
                break;
            case PixelBarPayload bar:
                for (int i = 0; i < PixelBarPayload.PixelCount; i++)
                {
                    var px = EmitterPreview.PixelBarPixelValue(bar, i);
                    var (r, g, b) = EmitterPreview.ToDisplayRgb(px);
                    _pixelColors[i] = new RgbColor(r * d, g * d, b * d);   // Dimmer folds in, as for Spider
                    _pixelUv[i]     = Math.Clamp(px.UV, 0f, 1f);
                }
                ShowTargetPixel();
                break;
        }

        _suppressCallbacks = false;
    }

    /// <summary>
    /// Reconstructs the color picker and master-channel sliders from a raw 10-byte Wash Channels
    /// override: CH1 as master dimmer, CH7 as UV, CH8 as strobe — the same channels Color mode
    /// itself drives. CH2-6 (RGB + Lime + Amber) fold through <see cref="EmitterPreview.ToDisplayRgb(WashPayload)"/>,
    /// the same Lime/Amber-aware mixing the Stage preview uses, rather than reading CH2-4 alone —
    /// a Channels edit that drives only Lime/Amber (leaving R/G/B at 0, as the macro-free way to
    /// get a pure yellow/amber out of this fixture) must not hand Color back a black swatch.
    /// Also feeds the read-only DMX Color Output section directly from CH2-6, the exact bytes —
    /// not the swatch's approximation above, since these bytes already are the fixture's real
    /// emitter mix.
    /// Shared by <see cref="ReadIntentValues"/> and <see cref="ReadFrameValues"/>.
    /// </summary>
    private void ApplyRawWashReconstruction(IReadOnlyList<byte> raw)
    {
        _suppressCallbacks = true;

        var (r, g, b) = EmitterPreview.ToDisplayRgb(new WashPayload { RawChannels = raw });
        _color_R = r;
        _color_G = g;
        _color_B = b;
        SetColorPickerFromRgb(_color_R, _color_G, _color_B);

        _dimmer            = raw[0] / 255f;
        _uv                = raw[6] / 255f;
        _strobe            = raw[7] / 255f;
        UvSlider.Value     = _uv * 100.0;
        StrobeSlider.Value = _strobe * 100.0;

        SetEmitterDisplay(raw[1], raw[2], raw[3], raw[4], raw[5]);

        _suppressCallbacks = false;
    }

    /// <summary>
    /// Writes the read-only DMX Color Output section's five byte values at once. Always the actual
    /// 0-255 output — exact raw bytes when a passthrough is in effect (see <see cref="_rawPassthrough"/>),
    /// otherwise <see cref="ColorMath.DecomposeToRgbla"/>'s own result rounded through <see cref="ToByte"/>
    /// — never an independent approximation.
    /// </summary>
    private void SetEmitterDisplay(byte r, byte g, byte b, byte lime, byte amber)
    {
        EmitterRValueLabel.Text     = r.ToString();
        EmitterGValueLabel.Text     = g.ToString();
        EmitterBValueLabel.Text     = b.ToString();
        EmitterLimeValueLabel.Text  = lime.ToString();
        EmitterAmberValueLabel.Text = amber.ToString();
    }

    /// <summary>Spot counterpart of <see cref="SetEmitterDisplay"/> — four values, no Amber.</summary>
    private void SetSpotEmitterDisplay(byte r, byte g, byte b, byte lime)
    {
        SpotEmitterRValueLabel.Text    = r.ToString();
        SpotEmitterGValueLabel.Text    = g.ToString();
        SpotEmitterBValueLabel.Text    = b.ToString();
        SpotEmitterLimeValueLabel.Text = lime.ToString();
    }

    /// <summary>
    /// Reconstructs the color picker from a raw 5-byte Spot Channels override: CH1-3 (folded
    /// through <see cref="EmitterPreview.ToDisplayRgb(SpotPayload)"/> together with CH4's Lime, the
    /// same Lime-aware mixing the Stage preview uses — see <see cref="ApplyRawWashReconstruction"/>
    /// for why Lime can't just be dropped), scaled by CH5's master dimmer fraction — the same fold
    /// <see cref="ReadIntentValues"/> already applies when reading a Spot's semantic intent, since
    /// Spot's Color mode has no separate dimmer control (<c>WashMasterSection</c> is Wash-only) and
    /// PushIntent always forces Dimmer back to 1.0, relying on the baked-in color for brightness.
    /// Also feeds the read-only DMX Color Output section directly from CH1-4 — the exact bytes,
    /// unlike the swatch's dimmer-folded approximation above.
    /// </summary>
    private void ApplyRawSpotReconstruction(IReadOnlyList<byte> raw)
    {
        _suppressCallbacks = true;

        float d = raw[4] / 255f;
        var (r, g, b) = EmitterPreview.ToDisplayRgb(new SpotPayload { RawChannels = raw });
        _color_R = r * d;
        _color_G = g * d;
        _color_B = b * d;
        SetColorPickerFromRgb(_color_R, _color_G, _color_B);

        SetSpotEmitterDisplay(raw[0], raw[1], raw[2], raw[3]);

        _suppressCallbacks = false;
    }

    /// <summary>
    /// Reconstructs tilt sliders exactly, and the color picker approximately, from a raw 36-byte
    /// Spider Channels override.
    /// </summary>
    /// <remarks>
    /// TiltA/TiltB (CH1-2) round-trip exactly — <c>SpiderMotionIntent</c> has a real slot for each,
    /// decoded the same way <see cref="Aurora.UI.Controls.Fixtures.EmitterPreview.SpiderTiltA"/>
    /// does for the Stage preview.
    /// <para>
    /// The color picker is a documented limitation, not a best-effort guess: this editor has one
    /// shared RGB picker for all 8 lenses (lens-chip targeting aside), and the existing live-
    /// tracking path has never reconstructed per-lens detail from <c>SegmentColors</c> either — so
    /// reconstructing from lens A1 alone (CH5-8, White added back into RGB, the same exact
    /// inversion <c>EmitterPreview.ToDisplayRgb(SpiderLensValue)</c> already documents) matches the
    /// granularity the Color editor already operates at for this fixture. The other 7 lenses'
    /// independent raw colors, and any lens whose White does not match what RGBW extraction would
    /// naturally re-derive from its own RGB, are not representable in a single picker and are not
    /// preserved by this handoff.
    /// </para>
    /// </remarks>
    private void ApplyRawSpiderReconstruction(IReadOnlyList<byte> raw)
    {
        _suppressCallbacks = true;

        float tiltA = raw[0] / 255f * 2f - 1f;
        float tiltB = raw[1] / 255f * 2f - 1f;
        if (_tiltSliders.TryGetValue("TiltA", out var sa)) sa.Value = tiltA * 45.0;
        if (_tiltSliders.TryGetValue("TiltB", out var sb)) sb.Value = tiltB * 45.0;

        var a1 = new SpiderLensValue(raw[4] / 255f, raw[5] / 255f, raw[6] / 255f, raw[7] / 255f);
        var (r, g, b) = EmitterPreview.ToDisplayRgb(a1);
        _color_R = r;
        _color_G = g;
        _color_B = b;
        SetColorPickerFromRgb(_color_R, _color_G, _color_B);

        _suppressCallbacks = false;
    }

    /// <summary>
    /// Reconstructs the per-pixel colours, UV and strobe from a raw 50-byte PixelBar Channels
    /// override. Each pixel's six emitters fold back to an RGB through
    /// <see cref="EmitterPreview.ToDisplayRgb(PixelBarPixel)"/> (White and Amber added back, UV kept
    /// apart) — an approximation of a mix the picker cannot represent exactly, which is why the raw
    /// bytes themselves stay in <see cref="_rawPassthrough"/> until the operator picks a new colour.
    /// CH1 (master) is not given a control of its own in Color mode, so it is folded into the pixel
    /// colours here, the way Spider's dimmer is.
    /// </summary>
    private void ApplyRawPixelBarReconstruction(IReadOnlyList<byte> raw)
    {
        _suppressCallbacks = true;

        float d = raw[0] / 255f;
        var bar = new PixelBarPayload { RawChannels = raw };
        for (int i = 0; i < PixelBarPayload.PixelCount; i++)
        {
            var px = EmitterPreview.PixelBarPixelValue(bar, i);
            var (r, g, b) = EmitterPreview.ToDisplayRgb(px);
            _pixelColors[i] = new RgbColor(r * d, g * d, b * d);
            _pixelUv[i]     = px.UV;
        }

        _strobe            = EmitterPreview.PixelBarStrobe(new FixtureFrame(), bar);
        StrobeSlider.Value = _strobe * 100.0;

        _rawPassthrough = raw;   // before ShowTargetPixel, which reads the exact bytes for its readout
        ShowTargetPixel();

        _suppressCallbacks = false;
    }

    /// <summary>
    /// Shows the targeted pixel (the left-most of the targets when more than one) in the colour
    /// picker, the UV slider and the read-only emitter readout. The readout is the exact raw bytes
    /// while a passthrough is in effect, otherwise <see cref="ColorMath.DecomposeToRgbwa"/>'s own
    /// result for the pixel's colour — what <c>PixelBarRenderer</c> will produce.
    /// </summary>
    private void ShowTargetPixel()
    {
        int p = TargetPixels().First();
        bool wasSuppressed = _suppressCallbacks;
        _suppressCallbacks = true;

        var c = _pixelColors[p];
        (_color_R, _color_G, _color_B) = (c.R, c.G, c.B);
        SetColorPickerFromRgb(_color_R, _color_G, _color_B);

        _uv            = _pixelUv[p];
        UvSlider.Value = _uv * 100.0;

        if (_rawPassthrough is { Count: 50 } raw)
        {
            int i = 2 + p * 6;
            SetPixelBarEmitterDisplay(raw[i], raw[i + 1], raw[i + 2], raw[i + 3], raw[i + 4], raw[i + 5]);
        }
        else
        {
            var px = ColorMath.DecomposeToRgbwa(c);
            SetPixelBarEmitterDisplay(ToByte(px.R), ToByte(px.G), ToByte(px.B), ToByte(px.White), ToByte(px.Amber), ToByte(_pixelUv[p]));
        }

        _suppressCallbacks = wasSuppressed;
    }

    /// <summary>PixelBar counterpart of <see cref="SetEmitterDisplay"/> — six values for the targeted pixel.</summary>
    private void SetPixelBarEmitterDisplay(byte r, byte g, byte b, byte white, byte amber, byte uv)
    {
        PixelBarRValueLabel.Text     = r.ToString();
        PixelBarGValueLabel.Text     = g.ToString();
        PixelBarBValueLabel.Text     = b.ToString();
        PixelBarWValueLabel.Text     = white.ToString();
        PixelBarAmberValueLabel.Text = amber.ToString();
        PixelBarUvValueLabel.Text    = uv.ToString();

        int p = TargetPixels().First();
        PixelBarEmitterTitle.Text = int.TryParse(_targetLens, out _)
            ? $"DMX COLOR OUTPUT · PIXEL {p + 1} · READ-ONLY"
            : "DMX COLOR OUTPUT · PIXEL 1 · READ-ONLY";
    }

    // ── Manual intent construction ────────────────────────────────────

    private void PushIntent()
    {
        if (!_manualMode) return;

        // An empty selection is a *release*, not a no-op. IntentChanged replaces the session's
        // override set outright, so publishing nothing is how a deselected fixture goes back to the
        // show. Returning early here instead would leave the last selection frozen under an override
        // that no visible control still corresponds to — including after the operator has navigated
        // to another nav section entirely.
        if (_selection.Count == 0)
        {
            IntentChanged?.Invoke(new Dictionary<Guid, FixtureIntent>());
            return;
        }

        // Nothing has been edited since the last snapshot captured these — re-emit the primary
        // fixture's own bytes verbatim for every fixture that shares its profile, rather than
        // decomposing the approximate RGB those bytes were only reconstructed into for display.
        // See _rawPassthrough's remarks for why this is what makes repeated Channels/Color
        // switching stop drifting. Only ever applies to fixtures of the captured profile — a mixed
        // selection's other families fall through to the semantic branch below exactly as before.
        var primary = _selection.FirstOrDefault(f => f.Id == _primaryId) ?? _selection[0];
        bool havePassthrough = _rawPassthrough is { } rp && rp.Count == ExpectedRawChannelCount(primary.ProfileId);

        var color  = new RgbColor(_color_R, _color_G, _color_B);
        var intents = new Dictionary<Guid, FixtureIntent>();

        // Update _lensColors once before the loop — shared by all spider fixtures in selection.
        IReadOnlyList<RgbColor>? spiderSegmentColors = null;
        if (_selection.Any(f => f.ProfileId == FixtureProfileStore.SpiderProfileId))
        {
            if (_targetLens == "A")
            {
                for (int i = 0; i < 4; i++) _lensColors[i] = color;
                spiderSegmentColors = _lensColors.ToList();
            }
            else if (_targetLens == "B")
            {
                for (int i = 4; i < 8; i++) _lensColors[i] = color;
                spiderSegmentColors = _lensColors.ToList();
            }
            else if (_targetLens is not null)
            {
                var idx = Array.IndexOf(s_lensOrder, _targetLens);
                if (idx >= 0) _lensColors[idx] = color;
                spiderSegmentColors = _lensColors.ToList();
            }
            else
            {
                for (int i = 0; i < 8; i++) _lensColors[i] = color;
                // segmentColors stays null — Color applies to all lenses
            }
        }

        float tiltA = (float)(_tiltSliders.TryGetValue("TiltA", out var sa) ? sa.Value / 45.0 : 0.0);
        float tiltB = (float)(_tiltSliders.TryGetValue("TiltB", out var sb) ? sb.Value / 45.0 : 0.0);

        foreach (var fixture in _selection)
        {
            if (havePassthrough && fixture.ProfileId == primary.ProfileId)
            {
                intents[fixture.Id] = new FixtureIntent { IsActive = true, RawChannels = _rawPassthrough };
                continue;
            }

            FixtureIntent intent;

            if (fixture.ProfileId == FixtureProfileStore.SpiderProfileId)
            {
                intent = new FixtureIntent
                {
                    IsActive      = true,
                    Dimmer        = 1.0f,
                    Color         = color,
                    SegmentColors = spiderSegmentColors,
                    SpiderMotion  = new SpiderMotionIntent { TiltA = tiltA, TiltB = tiltB },
                };
            }
            else if (fixture.ProfileId == FixtureProfileStore.WashProfileId)
            {
                // The only family with independent Dimmer/UV/Strobe sliders — see WashMasterSection.
                intent = new FixtureIntent
                {
                    IsActive = true,
                    Dimmer   = _dimmer,
                    UV       = _uv,
                    Strobe   = _strobe,
                    Color    = color,
                };
            }
            else if (fixture.ProfileId == FixtureProfileStore.PixelBarProfileId)
            {
                // Per-pixel colour and UV; the master dimmer stays at 1 (brightness is each pixel's
                // colour Value, as for Spider) and strobe is the one global slider.
                intent = new FixtureIntent
                {
                    IsActive      = true,
                    Dimmer        = 1.0f,
                    Strobe        = _strobe,
                    SegmentColors = _pixelColors.ToList(),
                    SegmentUv     = _pixelUv.ToList(),
                };
            }
            else
            {
                intent = new FixtureIntent
                {
                    IsActive = true,
                    Dimmer   = 1.0f,
                    Color    = color,
                };
            }

            intents[fixture.Id] = intent;
        }

        IntentChanged?.Invoke(intents);
    }

    /// <summary>
    /// Raw byte count for <paramref name="profileId"/>'s Channels layout, or -1 if unknown/
    /// unsupported. <c>internal</c> (rather than <c>private</c>) solely so
    /// <c>Aurora.UI.Tests</c> can exercise this gate directly — the rest of
    /// <see cref="PushIntent"/>'s passthrough logic lives on a live, XAML-initialized control and
    /// has no test seam, same as every other method on this class.
    /// </summary>
    internal static int ExpectedRawChannelCount(string profileId) => profileId switch
    {
        FixtureProfileStore.WashProfileId   => 10,
        FixtureProfileStore.SpotProfileId   => 5,
        FixtureProfileStore.SpiderProfileId => 36,
        FixtureProfileStore.PixelBarProfileId => 50,
        _                                   => -1,
    };

    // ── Control event handlers ────────────────────────────────────────

    private void OnColorPickerChanged(ColorPicker sender, ColorChangedEventArgs e)
    {
        if (_suppressCallbacks || !_manualMode) return;

        bool hasWash = _selection.Any(f => f.ProfileId == FixtureProfileStore.WashProfileId);
        bool refreshWashDisplay = true;
        if (hasWash)
        {
            // The picker's own Value axis — the box's vertical drag, the slider beneath it, or a
            // typed hex/RGB value, there is no way to tell which moved it — is now the only handle
            // on the Wash's hardware Dimmer (CH1); there is no separate Dimmer slider to carry it
            // (see WashMasterSection's remarks). Dimmer already multiplies onto RGB in hardware
            // (WashDmxMapper), so Value can't also attenuate Color — the exact bug 7a0f164 fixed on
            // the read side. Whatever Value comes out becomes the new Dimmer; Hue/Saturation
            // becomes the new Color, always rebuilt at full Value, never itself carrying brightness.
            var (h, s, v) = RgbToHsv(e.NewColor.R / 255f, e.NewColor.G / 255f, e.NewColor.B / 255f);
            var (curH, curS, _) = RgbToHsv(_color_R, _color_G, _color_B);

            // Distinguishes "the operator picked a new color" from "the operator only moved the
            // Value/Dimmer handle" — the two cases this single picker now has to tell apart without
            // WinUI ever saying which of Hue/Saturation/Value actually moved. A near-zero Value on
            // either side makes Hue/Saturation numerically meaningless (every near-black RGB byte
            // triple decodes to noisy, unstable HSV), so those are never treated as a real color
            // change — nobody drags brightness to near-off while also deliberately retargeting hue.
            bool nearBlack    = v < 0.02f || _dimmer < 0.02f;
            bool colorChanged = !nearBlack && HueOrSaturationChanged(h, s, curH, curS);

            (_color_R, _color_G, _color_B) = HsvToRgb(h, s, 1f);
            _dimmer = v;

            if (colorChanged)
            {
                // Explicit new color — exactly the case _rawPassthrough's remarks carve out. From
                // here a fresh RGBLA decomposition is the intended behavior, not drift: discard
                // whatever bytes were only ever a reconstruction for display.
                _rawPassthrough = null;
            }
            else if (_rawPassthrough is { Count: 10 } washRaw)
            {
                // Brightness only — patch CH1 in place exactly like OnMasterChannelChanged does for
                // UV/Strobe, instead of discarding a manually configured Lime/Amber mix over what
                // the operator experiences as a dimmer nudge, not a color edit. CH2-6 are
                // untouched, so the DMX Color Output section — which is already showing them
                // exactly — must not be overwritten with a fresh (and only approximate)
                // decomposition of the reconstructed swatch color below.
                var patched = washRaw.ToArray();
                patched[0] = ToByte(_dimmer);
                _rawPassthrough = patched;
                refreshWashDisplay = false;
            }
        }
        else
        {
            _rawPassthrough = null;
            _color_R = e.NewColor.R / 255f;
            _color_G = e.NewColor.G / 255f;
            _color_B = e.NewColor.B / 255f;
        }

        // Refresh the read-only DMX Color Output section from this new color's own decomposition.
        // Spot's Dimmer is forced to 1.0 in Manual (baked into the picker's own RGB, same as the
        // swatch), so decomposing _color_R/G/B directly here matches what SpotRenderer will see.
        if (hasWash && refreshWashDisplay)
        {
            var emitter = ColorMath.DecomposeToRgbla(new RgbColor(_color_R, _color_G, _color_B));
            SetEmitterDisplay(ToByte(emitter.R), ToByte(emitter.G), ToByte(emitter.B), ToByte(emitter.Lime), ToByte(emitter.Amber));
        }
        if (_selection.Any(f => f.ProfileId == FixtureProfileStore.SpotProfileId))
        {
            var emitter = ColorMath.DecomposeToRgbl(new RgbColor(_color_R, _color_G, _color_B));
            SetSpotEmitterDisplay(ToByte(emitter.R), ToByte(emitter.G), ToByte(emitter.B), ToByte(emitter.Lime));
        }
        if (HasPixelBar)
        {
            // The picked colour goes to every targeted pixel; the others keep theirs.
            var picked = new RgbColor(_color_R, _color_G, _color_B);
            foreach (int p in TargetPixels()) _pixelColors[p] = picked;
            ShowTargetPixel();
        }

        PushIntent();
    }

    /// <summary>
    /// Tilt (Spider-only) is a motion channel, independent of the 8 lenses' RGBW — same relationship
    /// Wash's Dimmer/UV/Strobe have to its RGBLA (see <see cref="OnMasterChannelChanged"/>). When a
    /// Spider raw passthrough is in effect, patch CH1/CH2 in place rather than clearing it, so tilting
    /// a Spider that is mid-handoff from Channels doesn't flatten its 8 independent lens colors down
    /// to this editor's single picker the moment the operator nudges a tilt slider.
    /// </summary>
    private void OnTiltChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_suppressCallbacks || !_manualMode) return;

        if (_rawPassthrough is { Count: 36 } spiderRaw)
        {
            float tiltA = (float)(_tiltSliders.TryGetValue("TiltA", out var sa) ? sa.Value / 45.0 : 0.0);
            float tiltB = (float)(_tiltSliders.TryGetValue("TiltB", out var sb) ? sb.Value / 45.0 : 0.0);
            var patched = spiderRaw.ToArray();
            patched[0] = EncodeTilt(tiltA);
            patched[1] = EncodeTilt(tiltB);
            _rawPassthrough = patched;
        }

        PushIntent();
    }

    /// <summary>Mirrors <c>SpiderDmxMapper.EncodeTilt</c> and <c>ChannelsEditor.BuildSpiderBytes</c> — see <see cref="OnTiltChanged"/>.</summary>
    private static byte EncodeTilt(float tilt) =>
        (byte)MathF.Round((Math.Clamp(tilt, -1f, 1f) + 1f) * 0.5f * 255f);

    // Text updates unconditionally — ReadIntentValues/ReadFrameValues set the sliders' Value under
    // _suppressCallbacks, and this still needs to run then to keep the % labels in sync, the same
    // way OnTiltChanged's paired lambda does for TiltA/TiltB.
    //
    // CH7/CH8 (UV/Strobe) are independent hardware bytes within the Wash's raw channels, the same
    // way Color's R/G/B/Lime/Amber (CH2-6) are not — see _rawPassthrough's remarks. CH1 (Dimmer) is
    // not touched here at all: it has no slider of its own (see WashMasterSection/OnColorPickerChanged)
    // and is left exactly as the existing passthrough already has it. A Wash raw passthrough is
    // patched in place here, not cleared, so tuning UV/Strobe mid-handoff from Channels never
    // forces an RGBLA re-decomposition it wasn't asked for.
    private void OnMasterChannelChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        UvValueLabel.Text     = $"{(int)Math.Round(UvSlider.Value)}%";
        StrobeValueLabel.Text = $"{(int)Math.Round(StrobeSlider.Value)}%";

        if (_suppressCallbacks || !_manualMode) return;

        _uv     = (float)(UvSlider.Value / 100.0);
        _strobe = (float)(StrobeSlider.Value / 100.0);

        if (HasPixelBar)
        {
            // UV acts on the targeted pixel(s) only; strobe is global. With a raw passthrough in
            // effect, patch just those bytes in place (CH2 strobe, each targeted pixel's UV byte) so
            // a UV or strobe tweak never re-decomposes a manually configured emitter mix.
            // The UV slider shows the first targeted pixel, so only its own movement may write UV —
            // a strobe nudge with "All" targeted must not stamp that one pixel's UV onto the rest.
            bool uvMoved = ReferenceEquals(sender, UvSlider);
            if (uvMoved) foreach (int p in TargetPixels()) _pixelUv[p] = _uv;

            if (_rawPassthrough is { Count: 50 } pixelBarRaw)
            {
                var patched = pixelBarRaw.ToArray();
                patched[1] = _strobe <= 0f ? (byte)0 : (byte)Math.Min(255, 5 + (int)MathF.Round(_strobe * 250f));
                if (uvMoved) foreach (int p in TargetPixels()) patched[2 + p * 6 + 5] = ToByte(_uv);
                _rawPassthrough = patched;
            }
            ShowTargetPixel();
            PushIntent();
            return;
        }

        if (_rawPassthrough is { Count: 10 } washRaw)
        {
            var patched = washRaw.ToArray();
            patched[6] = ToByte(_uv);
            patched[7] = ToByte(_strobe);
            _rawPassthrough = patched;
        }

        PushIntent();
    }

    /// <summary>Matches <c>DmxMapperLibrary.FloatToByte</c>'s rounding convention — see <see cref="OnMasterChannelChanged"/>.</summary>
    private static byte ToByte(float v) => (byte)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);

    /// <summary>
    /// Decomposes RGB into Hue [0,360)/Saturation/Value [0,1]. Exists solely so the Wash's Dimmer
    /// slider and the color picker's own Value axis can act as two handles for the same number
    /// (see <see cref="OnColorPickerChanged"/>/<see cref="OnMasterChannelChanged"/>) instead of
    /// Value becoming a second brightness multiplier stacked on top of Dimmer's own hardware one.
    /// </summary>
    private static (float h, float s, float v) RgbToHsv(float r, float g, float b)
    {
        float max   = MathF.Max(r, MathF.Max(g, b));
        float min   = MathF.Min(r, MathF.Min(g, b));
        float delta = max - min;

        float h;
        if (delta <= 0f)   h = 0f;
        else if (max == r) h = 60f * (((g - b) / delta) % 6f);
        else if (max == g) h = 60f * (((b - r) / delta) + 2f);
        else                h = 60f * (((r - g) / delta) + 4f);
        if (h < 0f) h += 360f;

        float s = max <= 0f ? 0f : delta / max;
        return (h, s, max);
    }

    /// <summary>Inverse of <see cref="RgbToHsv"/>.</summary>
    private static (float r, float g, float b) HsvToRgb(float h, float s, float v)
    {
        float c = v * s;
        float x = c * (1f - MathF.Abs(h / 60f % 2f - 1f));
        float m = v - c;

        var (r, g, b) = h switch
        {
            < 60f  => (c, x, 0f),
            < 120f => (x, c, 0f),
            < 180f => (0f, c, x),
            < 240f => (0f, x, c),
            < 300f => (x, 0f, c),
            _      => (c, 0f, x),
        };
        return (r + m, g + m, b + m);
    }

    /// <summary>
    /// True if Hue or Saturation meaningfully differ — the test <see cref="OnColorPickerChanged"/>
    /// uses to tell "the operator picked a new color" apart from "the operator only moved the
    /// Value/Dimmer handle," since WinUI's <c>ColorChanged</c> event never says which HSV axis
    /// actually moved. Hue compares on the shorter circular distance (0°/360° wrap); the
    /// thresholds are set above the 8-bit RGB round-trip's own quantization noise (observed up to
    /// ~3° / ~0.05 near black) so that a pure Value drag never misreads as a color change.
    /// </summary>
    private static bool HueOrSaturationChanged(float h1, float s1, float h2, float s2)
    {
        float dh = MathF.Abs(h1 - h2);
        dh = MathF.Min(dh, 360f - dh);
        float ds = MathF.Abs(s1 - s2);
        return dh > 4f || ds > 0.06f;
    }

    /// <summary>
    /// Shows <see cref="EmitterApproxBadge"/> whenever a Wash-shaped raw passthrough with nonzero
    /// Lime or Amber, or a Spot-shaped one with nonzero Lime, is currently in effect — the one case
    /// where the color picker's swatch cannot represent the true emitter mix, since that
    /// passthrough came from a Channels handoff whose Lime/Amber bytes the picker's RGB can only
    /// approximate (see <see cref="ApplyRawWashReconstruction"/>/<see cref="ApplyRawSpotReconstruction"/>).
    /// The semantic (non-passthrough) path needs no badge: there, <see cref="_color_R"/>/
    /// <see cref="_color_G"/>/<see cref="_color_B"/> is the authored input to decomposition, not an
    /// approximation of its output.
    /// </summary>
    private void UpdateEmitterApproxBadge()
    {
        bool approximate = _rawPassthrough is { Count: 10 } washRaw && (washRaw[4] != 0 || washRaw[5] != 0)
                         || _rawPassthrough is { Count: 5 } spotRaw && spotRaw[3] != 0
                         || _rawPassthrough is { Count: 50 } barRaw && Enumerable.Range(0, PixelBarPayload.PixelCount)
                                .Any(p => barRaw[2 + p * 6 + 3] != 0 || barRaw[2 + p * 6 + 4] != 0);
        EmitterApproxBadge.Visibility = approximate ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnLensChipClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        _targetLens = btn.Tag as string == "All" ? null : btn.Tag as string;
        UpdateLensChipHighlights();
        if (HasPixelBar) ShowTargetPixel();   // the picker and UV slider follow the targeted pixel
    }

    // ── Section visibility ────────────────────────────────────────────

    private void UpdateSectionVisibility()
    {
        if (_selection.Count == 0) return;

        bool hasSpider = _selection.Any(f => f.ProfileId == FixtureProfileStore.SpiderProfileId);
        bool hasWash   = _selection.Any(f => f.ProfileId == FixtureProfileStore.WashProfileId);
        bool hasSpot   = _selection.Any(f => f.ProfileId == FixtureProfileStore.SpotProfileId);
        bool hasBar    = HasPixelBar;
        LensSelectorSection.Visibility      = hasSpider || hasBar ? Visibility.Visible : Visibility.Collapsed;
        LensSectionTitle.Text               = hasBar ? "PIXEL" : "LENS";
        TiltSection.Visibility              = hasSpider ? Visibility.Visible : Visibility.Collapsed;
        // The Pixel Bar shares the Wash's UV and Strobe sliders (UV per targeted pixel, strobe global).
        WashMasterSection.Visibility        = hasWash || hasBar ? Visibility.Visible : Visibility.Collapsed;
        PixelBarEmitterOutputSection.Visibility = hasBar ? Visibility.Visible : Visibility.Collapsed;
        EmitterOutputSection.Visibility     = hasWash   ? Visibility.Visible : Visibility.Collapsed;
        SpotEmitterOutputSection.Visibility = hasSpot   ? Visibility.Visible : Visibility.Collapsed;
    }

    // ── Lens selector ─────────────────────────────────────────────────

    private void RebuildLensSelector()
    {
        LensChipRow.Children.Clear();
        _targetLens = null;

        bool pixels = HasPixelBar;
        if (!pixels && !_selection.Any(f => f.ProfileId == FixtureProfileStore.SpiderProfileId)) return;

        foreach (var name in pixels ? s_pixelChips : s_lensChips)
        {
            if (name is null)
            {
                // Small gap separator.
                LensChipRow.Children.Add(new Border { Width = 6 });
                continue;
            }

            var lbl = new TextBlock
            {
                Text       = name,
                FontSize   = 9,
                Foreground = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
            };
            var btn = new Button
            {
                Content               = lbl,
                Tag                   = name,
                Padding               = new Thickness(6, 3, 6, 3),
                CornerRadius          = new CornerRadius(3),
                Background            = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                BorderBrush           = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                BorderThickness       = new Thickness(1),
                UseSystemFocusVisuals = false,
            };
            btn.Click += OnLensChipClick;
            LensChipRow.Children.Add(btn);
        }
        UpdateLensChipHighlights();
    }

    private void UpdateLensChipHighlights()
    {
        foreach (var child in LensChipRow.Children)
        {
            if (child is not Button btn || btn.Tag is not string) continue;
            bool active = (btn.Tag as string == "All" && _targetLens is null) ||
                          (btn.Tag as string == _targetLens);

            if (active)
            {
                // Violet — primary/focus, same as fixture chip primary state.
                btn.Style       = GetLockedStyle();
                btn.Background  = new SolidColorBrush(Color.FromArgb(0x28, 0x7B, 0x5E, 0xFF));
                btn.BorderBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x3A, 0x2E, 0x6E));
                if (btn.Content is TextBlock lbl) lbl.Foreground = AuroraTheme.GetBrush("AuroraBrush.Focus");
            }
            else
            {
                btn.Style       = null;
                btn.Background  = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
                btn.BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
                if (btn.Content is TextBlock lbl) lbl.Foreground = AuroraTheme.GetBrush("AuroraBrush.TextMuted");
            }
        }
    }

    private Style? _lockedStyle;
    private Style? GetLockedStyle()
    {
        if (_lockedStyle is not null) return _lockedStyle;
        if (Application.Current.Resources.TryGetValue("FixtureChipLockedStyle", out var res) && res is Style s)
            _lockedStyle = s;
        return _lockedStyle;
    }

    // ── Tilt sliders ──────────────────────────────────────────────────

    private void BuildTiltSliders()
    {
        foreach (var (name, label) in new[] { ("TiltA", "A"), ("TiltB", "B") })
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

            var lbl = new TextBlock
            {
                Text              = label,
                FontSize          = 10,
                Foreground        = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var valueLabel = new TextBlock
            {
                Text              = "0°",
                FontSize          = 10,
                Foreground        = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
                VerticalAlignment = VerticalAlignment.Center,
                Width             = 32,
                TextAlignment     = Microsoft.UI.Xaml.TextAlignment.Right,
            };

            var slider = new Slider
            {
                Minimum                    = -45,
                Maximum                    = 45,
                Value                      = 0,
                StepFrequency              = 1,
                IsEnabled                  = _manualMode,
                VerticalAlignment          = VerticalAlignment.Center,
                ThumbToolTipValueConverter = new TiltDegreeConverter(),
            };
            slider.ValueChanged += OnTiltChanged;
            slider.ValueChanged += (_, e) =>
            {
                int deg = (int)Math.Round(e.NewValue);
                valueLabel.Text = $"{(deg >= 0 ? "+" : "")}{deg}°";
            };
            _tiltSliders[name] = slider;

            Grid.SetColumn(lbl,        0);
            Grid.SetColumn(slider,     1);
            Grid.SetColumn(valueLabel, 2);
            grid.Children.Add(lbl);
            grid.Children.Add(slider);
            grid.Children.Add(valueLabel);
            TiltSliders.Children.Add(grid);
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────

    private void SetColorPickerFromRgb(float r, float g, float b)
    {
        ColorPickerControl.Color = Color.FromArgb(
            0xFF,
            (byte)Math.Clamp((int)(r * 255), 0, 255),
            (byte)Math.Clamp((int)(g * 255), 0, 255),
            (byte)Math.Clamp((int)(b * 255), 0, 255));
    }
}
