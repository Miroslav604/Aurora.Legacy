using Aurora.Rig;
using Aurora.UI.Controls.Fixtures;
using Aurora.UI.Services;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Aurora.UI.Controls.Rig;

/// <summary>
/// Direct DMX channel inspection and manual control for one or more selected fixtures sharing a
/// single, registered <see cref="FixtureProfile"/>. Batch 1 scope was Wash-only (Betopper
/// LPC1218, 10ch); Batch 2A added the ADJ Saber Spot (5ch); Batch 2B adds the Betopper LM80
/// Spider (36ch) — all through the same editor, driven by <see cref="FixtureProfile.Channels"/>
/// rather than a per-family row layout — that profile data already is the "channel-definition
/// model" each new fixture family needs, so nothing new was invented for it.
/// In Live mode: polls the actual rendered DMX bytes for the primary fixture at 30 Hz, read-only.
/// In Manual mode: edits push a raw <see cref="FixtureIntent.RawChannels"/> override straight to
/// <see cref="AuroraSessionService.SetChannelsOverrides"/> — its own slot, not BeamEditor's, for
/// the reason documented there — bypassing RGBLA/RGBL/RGBW decomposition entirely; see
/// <c>WashRenderer</c>/<c>WashDmxMapper</c>, <c>SpotRenderer</c>/<c>SpotDmxMapper</c>, and
/// <c>SpiderRenderer</c>/<c>SpiderDmxMapper</c>.
/// </summary>
internal sealed partial class ChannelsEditor : UserControl
{
    /// <summary>
    /// Upper bound on rows ever built — the largest <see cref="FixtureProfile.ChannelCount"/>
    /// among the profiles <see cref="IsProfileSupported"/> currently allows (the Pixel Bar's 50).
    /// Rows beyond a bound profile's own count are hidden, not removed; see
    /// <see cref="BindProfile"/>.
    /// </summary>
    private const int MaxChannels = 50;

    private static readonly FixtureProfileStore s_profileStore = new();

    private AuroraSessionService?           _session;
    private Func<RigFrame?>?                _getFrame;
    private Func<FixtureInstance, byte[]?>? _getDmxBytes;
    private IReadOnlyList<FixtureInstance>  _selection = [];
    private Guid                            _primaryId = Guid.Empty;
    private bool                            _manualMode;
    private bool                            _suppressCallbacks;
    private DispatcherQueueTimer?           _liveTimer;
    private FixtureProfile?                 _profile;

    private readonly StackPanel[] _rowContainers = new StackPanel[MaxChannels];
    private readonly TextBlock[]  _nameLabels     = new TextBlock[MaxChannels];
    private readonly TextBlock[]  _hints          = new TextBlock[MaxChannels];
    private readonly Slider[]     _sliders        = new Slider[MaxChannels];
    private readonly NumberBox[]  _numberBoxes    = new NumberBox[MaxChannels];
    private readonly byte[]       _values         = new byte[MaxChannels];

    /// <summary>
    /// Second, Spider-only presentation of raw channels 4-35 (CH5-36, the 8 RGBW lenses),
    /// grouped by lens inside the Arm A/B <see cref="Expander"/>s instead of the flat row list —
    /// see <see cref="BuildArmSections"/>. Index <c>k</c> here is raw channel index <c>4 + k</c>.
    /// Kept synchronized with <see cref="_sliders"/>/<see cref="_numberBoxes"/> at the same raw
    /// index everywhere a channel value changes, rather than moving controls between containers:
    /// both are always-valid objects, only one of which is ever attached to the visible tree for
    /// a given bound profile, so there is nothing to keep "in sync" beyond writing both.
    /// </summary>
    private readonly NumberBox[] _lensNumberBoxes = new NumberBox[32];

    // ── Zone / lens editing (Pixel Bar and Spider) ───────────────────────────
    //
    // A second presentation of the same _values bytes, never a second copy of them: the selector chooses
    // elements, the emitter sliders write one column of each chosen element's block straight through
    // SetChannelDisplay, and RefreshElementView reads the bytes back. So the flat rows, the Arm grids and these
    // controls cannot disagree, and PushIntent stays the single place a raw override is built.

    private static readonly string[] s_zoneEmitters = ["R", "G", "B", "W", "A", "UV"];
    private static readonly string[] s_lensEmitters = ["R", "G", "B", "W"];

    private ElementSelector? _zoneSelector;
    private EmitterSliders?  _zoneSliders;
    private ElementSelector? _lensSelector;
    private EmitterSliders?  _lensSliders;

    /// <summary>The selector and emitter sliders for the bound fixture, or null for Wash/Spot/unbound.</summary>
    private ElementSelector? ActiveSelector => _profile?.Family switch
    {
        FixtureFamily.PixelBar => _zoneSelector,
        FixtureFamily.Spider   => _lensSelector,
        _                      => null,
    };

    private EmitterSliders? ActiveSliders => ReferenceEquals(ActiveSelector, _zoneSelector) ? _zoneSliders : _lensSliders;

    /// <summary>Raw channel index of element <paramref name="element"/>'s first (R) byte — zone 2 + 6n, lens 4 + 4n.</summary>
    private int ElementBase(int element) => _profile?.Family == FixtureFamily.PixelBar ? 2 + element * 6 : 4 + element * 4;

    private int EmitterCount => _profile?.Family == FixtureFamily.PixelBar ? 6 : 4;

    /// <summary>How many leading channels are fixture-wide (kept in <see cref="ChannelRows"/>); 0 = all rows stay there.</summary>
    private int GlobalChannelCount => _profile?.Family switch
    {
        FixtureFamily.PixelBar => 2,   // master, strobe
        FixtureFamily.Spider   => 4,   // tilt A, tilt B, master, strobe
        _                      => 0,
    };

    /// <summary>Set whenever a byte changes; <see cref="RefreshElementView"/> clears it, so the 30 Hz Live poll repaints only on change.</summary>
    private bool _viewDirty;

    private int ChannelCount => _profile?.ChannelCount ?? 0;

    internal ChannelsEditor()
    {
        InitializeComponent();
        BuildRows();
        BuildElementSection();
        BuildArmSections();
    }

    /// <summary>The lens-grid NumberBox mirroring raw channel <paramref name="index"/>, if one exists (indices 4-35 only).</summary>
    private NumberBox? GetLensNumberBox(int index) =>
        index is >= 4 and <= 35 ? _lensNumberBoxes[index - 4] : null;

    // ── Public API ────────────────────────────────────────────────────

    /// <summary>
    /// Which registered fixture profiles this batch of Channels mode covers. Single source of
    /// truth for both this editor's own row layout and <see cref="FixtureEditor"/>'s decision of
    /// whether a selection is Channels-eligible — extending to a new family (Batch 2B: Spider) is
    /// adding one entry here, not a parallel gate maintained in two places.
    /// </summary>
    internal static bool IsProfileSupported(string profileId) =>
        profileId == FixtureProfileStore.WashProfileId
        || profileId == FixtureProfileStore.SpotProfileId
        || profileId == FixtureProfileStore.SpiderProfileId
        || profileId == FixtureProfileStore.PixelBarProfileId;

    /// <param name="getFrame">
    /// The same-UI-thread RigFrame delegate BeamEditor uses for its own live tracking. Used for
    /// handoff captures (entering Manual, taking a selection) in preference to <paramref name="getDmxBytes"/> —
    /// see <see cref="CaptureEffectiveOutput"/>.
    /// </param>
    /// <param name="getDmxBytes">
    /// Returns the actual rendered DMX bytes for one fixture (its profile's channel count,
    /// starting at its own CH1) — the real pipeline output, not an approximation from Color.
    /// Used for the continuous Live-mode poll, where wire-exact bytes are the point.
    /// </param>
    internal void Initialize(Func<RigFrame?> getFrame, Func<FixtureInstance, byte[]?> getDmxBytes)
    {
        _getFrame    = getFrame;
        _getDmxBytes = getDmxBytes;

        _liveTimer = DispatcherQueue.CreateTimer();
        _liveTimer.Interval    = TimeSpan.FromMilliseconds(33);
        _liveTimer.IsRepeating = true;
        _liveTimer.Tick       += (_, _) => UpdateLiveValues();

        Loaded   += (_, _) => { if (_selection.Count > 0 && !_manualMode) _liveTimer.Start(); };
        Unloaded += (_, _) => _liveTimer.Stop();
    }

    internal void SetSession(AuroraSessionService session) => _session = session;

    internal void SetSelection(IReadOnlyList<FixtureInstance> selection, Guid primaryId)
    {
        _selection = selection;
        _primaryId = primaryId;

        BindProfile(ResolveProfile(selection));

        if (_manualMode)
        {
            // An empty selection is a legitimate release — PushIntent handles that case itself.
            // A real selection must only push once CaptureEffectiveOutput actually has fresh
            // data: pushing _values[] on a failed capture would push whatever this editor last
            // held (all-zero for a fixture it has never read), which is exactly what was
            // visiting a freshly-handed-off fixture with "dark."
            if (_selection.Count == 0 || CaptureEffectiveOutput())
                PushIntent();
        }
        else
        {
            _liveTimer?.Start();
            UpdateLiveValues();
        }
    }

    /// <summary>Drops the selection because another editor is taking the panel. Idempotent.</summary>
    internal void ReleaseSelection()
    {
        if (_selection.Count == 0) return;
        SetSelection([], Guid.Empty);
    }

    internal void SetManualMode(bool manual)
    {
        _manualMode = manual;
        LiveLabel.Text    = manual ? "Manual · changes apply to selected fixtures" : "Live · tracking Aurora output";
        LiveLabel.Opacity = manual ? 0.8 : 0.6;

        foreach (var s in _sliders)          s.IsEnabled = manual;
        foreach (var n in _numberBoxes)      n.IsEnabled = manual;
        foreach (var n in _lensNumberBoxes)  n.IsEnabled = manual;
        if (_zoneSliders is not null) _zoneSliders.IsEditable = manual;
        if (_lensSliders is not null) _lensSliders.IsEditable = manual;

        if (manual)
        {
            _liveTimer?.Stop();
            // Same guard as SetSelection above — see its remarks.
            if (_selection.Count == 0 || CaptureEffectiveOutput())
                PushIntent();
        }
        else
        {
            _liveTimer?.Start();
            UpdateLiveValues();
        }
    }

    // ── Profile binding ──────────────────────────────────────────────────

    /// <summary>
    /// The profile this editor should lay itself out for, given the current selection — null if
    /// the selection is empty or not one <see cref="IsProfileSupported"/> recognizes.
    /// <see cref="FixtureEditor"/> only ever hands this editor a selection that already shares one
    /// profile (mixed-family selections stay in Color), so looking at the first fixture is enough.
    /// </summary>
    private static FixtureProfile? ResolveProfile(IReadOnlyList<FixtureInstance> selection)
    {
        if (selection.Count == 0) return null;
        var profileId = selection[0].ProfileId;
        return IsProfileSupported(profileId) && s_profileStore.TryGetProfile(profileId, out var profile)
            ? profile
            : null;
    }

    /// <summary>
    /// Re-lays the fixed row set out for <paramref name="profile"/>: names, DMX ranges, and which
    /// rows are visible come from <see cref="FixtureProfile.Channels"/> — the registered profile
    /// is the source of truth, not a hardcoded per-family array. A no-op when the profile hasn't
    /// actually changed (reselecting a different fixture of the same family), so this never
    /// discards <see cref="_values"/> output <see cref="CaptureEffectiveOutput"/> is about to
    /// read back in anyway.
    /// </summary>
    /// <remarks>
    /// For a Spider, CH1-4 stay in the flat row list (as "Motion &amp; Master") but CH5-36 are
    /// hidden there and shown instead via <see cref="ArmSections"/> (Batch 2B.1) — their row/
    /// slider/number-box objects still exist and still get their range/value reset here exactly
    /// as every other channel's does, since <see cref="_lensNumberBoxes"/> is a second display
    /// of the same <see cref="_values"/> entry, not a replacement for it.
    /// </remarks>
    private void BindProfile(FixtureProfile? profile)
    {
        if (profile?.ProfileId == _profile?.ProfileId) return;
        _profile = profile;

        bool isSpider = profile?.Family == FixtureFamily.Spider;

        _suppressCallbacks = true;
        Array.Clear(_values);

        int count = profile?.ChannelCount ?? 0;
        for (int i = 0; i < MaxChannels; i++)
        {
            bool hasChannel     = i < count;
            bool showInFlatList = hasChannel && !(isSpider && i >= 4);
            _rowContainers[i].Visibility = showInFlatList ? Visibility.Visible : Visibility.Collapsed;
            if (!hasChannel) continue;

            var def = profile!.Channels[i];
            _nameLabels[i].Text     = def.Label;
            _sliders[i].Minimum     = def.MinValue;
            _sliders[i].Maximum     = def.MaxValue;
            _sliders[i].Value       = 0;
            _numberBoxes[i].Minimum = def.MinValue;
            _numberBoxes[i].Maximum = def.MaxValue;
            _numberBoxes[i].Value   = 0;

            if (GetLensNumberBox(i) is { } lensBox)
            {
                lensBox.Minimum = def.MinValue;
                lensBox.Maximum = def.MaxValue;
                lensBox.Value   = 0;
            }

            // Flags any channel whose registered role is a built-in macro selector — the LPC1218's
            // CH9 today — rather than hardcoding "Wash row index 8": a future profile with its own
            // Macro-role channel gets the same warning for free, and the Spot's 5 channels (none of
            // which are Macro) never show it.
            bool isMacro = def.Role == FixtureChannelRole.Macro;
            _hints[i].Visibility = isMacro ? Visibility.Visible : Visibility.Collapsed;
            if (isMacro)
                _hints[i].Text = "≥ 20 activates the fixture's built-in automatic programs.";
        }

        PlaceRows(profile);

        bool hasElements = ActiveSelector is not null;
        GlobalHeader.Visibility     = hasElements ? Visibility.Visible : Visibility.Collapsed;
        ElementSection.Visibility   = hasElements ? Visibility.Visible : Visibility.Collapsed;
        AdvancedExpander.Visibility = hasElements ? Visibility.Visible : Visibility.Collapsed;
        ArmSections.Visibility      = isSpider    ? Visibility.Visible : Visibility.Collapsed;

        if (hasElements)
        {
            bool bar = profile!.Family == FixtureFamily.PixelBar;
            ElementHeader.Text   = bar ? "ZONES" : "LENSES";
            AdvancedHeader.Text  = $"ADVANCED · ALL {count} RAW DMX CHANNELS";
            SelectorHost.Content = ActiveSelector;
            EmitterHost.Content  = ActiveSliders;
        }

        _suppressCallbacks = false;
        RefreshElementView();
    }

    /// <summary>
    /// Puts each row container where the bound fixture wants it. Wash and Spot keep every row in
    /// <see cref="ChannelRows"/>. A Pixel Bar or Spider keeps only its fixture-wide channels there — in the order an
    /// operator reaches for them, master and strobe before a Spider's tilts — and moves the rest into the closed
    /// Advanced expander, so nothing is lost and nothing is reachable only by scrolling. Containers are reparented,
    /// never recreated: they hold the sliders <see cref="_values"/> is mirrored into.
    /// </summary>
    private void PlaceRows(FixtureProfile? profile)
    {
        ChannelRows.Children.Clear();
        AdvancedRows.Children.Clear();

        int global = GlobalChannelCount;
        if (global == 0)
        {
            foreach (var row in _rowContainers) ChannelRows.Children.Add(row);
            return;
        }

        // Spider: master (CH3), strobe (CH4), then tilt A (CH1), tilt B (CH2). Pixel Bar: master, strobe.
        int[] order = profile?.Family == FixtureFamily.Spider ? [2, 3, 0, 1] : [0, 1];
        foreach (int i in order) ChannelRows.Children.Add(_rowContainers[i]);
        for (int i = global; i < MaxChannels; i++) AdvancedRows.Children.Add(_rowContainers[i]);
    }

    // ── Zone / lens section (Pixel Bar and Spider) ─────────────────────────

    /// <summary>
    /// Builds both selector/slider pairs once; <see cref="BindProfile"/> shows the one that matches the fixture.
    /// The selector's order is the fixture's physical order, left to right — the Pixel Bar's zones 1-8, and each
    /// Spider arm's four lenses.
    /// </summary>
    private void BuildElementSection()
    {
        _zoneSelector = new ElementSelector([(null, ["1", "2", "3", "4", "5", "6", "7", "8"])]);
        _zoneSliders  = new EmitterSliders(s_zoneEmitters);
        _lensSelector = new ElementSelector([("Arm A", ["A1", "A2", "A3", "A4"]), ("Arm B", ["B1", "B2", "B3", "B4"])]);
        _lensSliders  = new EmitterSliders(s_lensEmitters);

        _zoneSelector.SelectionChanged += RefreshElementView;
        _lensSelector.SelectionChanged += RefreshElementView;
        _zoneSliders.ValueEdited       += OnEmitterEdited;
        _lensSliders.ValueEdited       += OnEmitterEdited;
    }

    /// <summary>
    /// Writes one emitter column to every selected element and nothing else — the other emitters of those elements,
    /// and every unselected element, keep the bytes they had.
    /// </summary>
    private void OnEmitterEdited(int column, byte value)
    {
        if (_suppressCallbacks || !_manualMode || ActiveSelector is not { } selector) return;

        _suppressCallbacks = true;
        foreach (int element in selector.SelectedIndices)
            SetChannelDisplay(ElementBase(element) + column, value);
        _suppressCallbacks = false;

        RefreshElementView();
        PushIntent();
    }

    /// <summary>
    /// Repaints the swatches and emitter sliders from <see cref="_values"/>. The sliders show the first selected
    /// element's levels and read "mixed" where another selected element differs.
    /// </summary>
    private void RefreshElementView()
    {
        _viewDirty = false;
        if (ActiveSelector is not { } selector || ActiveSliders is not { } sliders || _profile is null) return;

        bool bar = _profile.Family == FixtureFamily.PixelBar;
        var colors = new List<Windows.UI.Color>(8);
        for (int e = 0; e < 8; e++)
        {
            int b = ElementBase(e);
            (float r, float g, float bl) = bar
                ? EmitterPreview.ToDisplayRgb(new PixelBarPixel(_values[b] / 255f, _values[b + 1] / 255f, _values[b + 2] / 255f,
                                                                _values[b + 3] / 255f, _values[b + 4] / 255f, _values[b + 5] / 255f))
                : EmitterPreview.ToDisplayRgb(new SpiderLensValue(_values[b] / 255f, _values[b + 1] / 255f, _values[b + 2] / 255f, _values[b + 3] / 255f));
            colors.Add(Windows.UI.Color.FromArgb(255, (byte)(r * 255f), (byte)(g * 255f), (byte)(bl * 255f)));
        }
        selector.SetColors(colors);

        var picked = selector.SelectedIndices;
        if (picked.Count == 0) return;

        for (int c = 0; c < EmitterCount; c++)
        {
            byte first = _values[ElementBase(picked[0]) + c];
            bool mixed = picked.Any(e => _values[ElementBase(e) + c] != first);
            sliders.Show(c, first, mixed);
        }
        EmitterHeader.Text = $"EMITTERS · {Describe(picked, bar)}";
    }

    private static string Describe(IReadOnlyList<int> picked, bool bar)
    {
        if (picked.Count == 8) return bar ? "ALL 8 ZONES" : "ALL 8 LENSES";
        if (!bar && picked.Count == 4 && (picked.All(i => i < 4) || picked.All(i => i >= 4)))
            return picked[0] < 4 ? "ARM A" : "ARM B";

        string[] names = bar ? ["1", "2", "3", "4", "5", "6", "7", "8"] : ["A1", "A2", "A3", "A4", "B1", "B2", "B3", "B4"];
        string list = string.Join(", ", picked.Select(i => names[i]));
        return bar ? (picked.Count == 1 ? $"ZONE {list}" : $"ZONES {list}") : list;
    }

    // ── Live value tracking ─────────────────────────────────────────────

    private void UpdateLiveValues()
    {
        if (_selection.Count == 0 || _manualMode) return;
        ReadLiveValues();
    }

    /// <summary>
    /// Reads the primary fixture's actual rendered DMX bytes and paints the sliders/number boxes
    /// from them. The real DMX pipeline is the source of truth here, not a reconstruction from
    /// Color/Dimmer — unlike BeamEditor there is no frame-payload fallback to approximate from,
    /// because the universe snapshot is available from the first tick (preview mode included).
    /// </summary>
    /// <remarks>
    /// Only touches a slider/number box whose byte actually changed since the last poll. At a
    /// static look every one of the controls would otherwise be reassigned 30 times a second
    /// to the value it already holds — <see cref="NumberBox"/> re-runs its text formatter on every
    /// <c>Value</c> set regardless of equality, which is what the visible flicker traced back to
    /// (compounded by a since-fixed race in <c>DmxServiceWorker.CopyUniverseSnapshot</c> that could
    /// momentarily read a fixture's channels as zero mid-render).
    /// </remarks>
    private void ReadLiveValues()
    {
        int count = ChannelCount;
        if (_selection.Count == 0 || count == 0) return;
        var primary = _selection.FirstOrDefault(f => f.Id == _primaryId) ?? _selection[0];
        var bytes   = _getDmxBytes?.Invoke(primary);
        if (bytes is null || bytes.Length != count) return;

        _suppressCallbacks = true;
        for (int i = 0; i < count; i++)
        {
            if (_values[i] == bytes[i]) continue;
            SetChannelDisplay(i, bytes[i]);
        }
        _suppressCallbacks = false;
        if (_viewDirty) RefreshElementView();
    }

    /// <summary>
    /// Captures the primary fixture's current effective output for a handoff moment (entering
    /// Manual, or taking a selection while already in Manual), and paints it into
    /// <see cref="_values"/> and the controls. Returns false, having touched nothing, if no valid
    /// reading exists at all.
    /// </summary>
    /// <remarks>
    /// Deliberately reads <see cref="RigFrame"/> first, not the DMX universe
    /// <see cref="_getDmxBytes"/> this editor otherwise polls with. <c>RigFrame</c> is produced on
    /// the same UI thread, by the same session tick that just applied whatever override is being
    /// handed off; the DMX universe is published by an independently-scheduled background thread
    /// (<c>DmxServiceWorker</c>, its own ~44 Hz loop) one extra, unpredictable render cycle behind.
    /// That extra hop was intermittently stale enough, right at a handoff, to read a fixture back
    /// as still-zero — Live→Manual or Color→Channels landing on "dark." Falling back to the DMX
    /// snapshot only covers the one legitimate gap <c>RigFrame</c> itself has: before the very
    /// first session tick has ever run.
    /// </remarks>
    private bool CaptureEffectiveOutput()
    {
        int count = ChannelCount;
        if (_selection.Count == 0 || count == 0) return false;
        var primary = _selection.FirstOrDefault(f => f.Id == _primaryId) ?? _selection[0];

        byte[]? bytes = null;
        if (!TryReadFromFrame(primary, count, out bytes) &&
            _getDmxBytes?.Invoke(primary) is { } fromDmx && fromDmx.Length == count)
        {
            bytes = fromDmx;
        }

        if (bytes is null || bytes.Length != count) return false;

        _suppressCallbacks = true;
        for (int i = 0; i < count; i++)
        {
            if (_values[i] == bytes[i]) continue;
            SetChannelDisplay(i, bytes[i]);
        }
        _suppressCallbacks = false;
        if (_viewDirty) RefreshElementView();
        return true;
    }

    /// <summary>
    /// Writes <paramref name="value"/> to <see cref="_values"/> and every control displaying raw
    /// channel <paramref name="index"/> — the flat slider/number box, and the lens-grid number
    /// box if this index is one of the Spider's 32 lens channels. Callers wrap this in
    /// <see cref="_suppressCallbacks"/>.
    /// </summary>
    private void SetChannelDisplay(int index, byte value)
    {
        _values[index]            = value;
        _viewDirty                = true;
        _sliders[index].Value     = value;
        _numberBoxes[index].Value = value;
        if (GetLensNumberBox(index) is { } lensBox) lensBox.Value = value;
    }

    /// <summary>
    /// Reconstructs <paramref name="count"/> raw bytes from <paramref name="primary"/>'s
    /// <see cref="FixtureFrame"/> in the latest <see cref="RigFrame"/>: verbatim if it already
    /// carries a raw override, otherwise decoded from the family's own decomposed payload —
    /// Wash's master dimmer leads at CH1 with Lime/Amber/UV/Strobe following; the Spot's trails at
    /// CH5 after RGB/Lime, with no UV/Strobe channel at all; the Spider's tilt leads at CH1-2 ahead
    /// of dimmer/strobe/8 RGBW lenses. These are the same bytes each family's DMX mapper would
    /// write on the semantic path — including, for the Spider, <c>ToActivationByte</c>'s PWM
    /// threshold compensation (see <see cref="BuildSpiderBytes"/>). A null payload (inactive
    /// fixture) is a legitimate reading, not a failed one — all-zero for Wash/Spot, but tilt
    /// parked at center (128) for a dark Spider, matching <c>SpiderDmxMapper</c>'s own dark branch.
    /// </summary>
    private bool TryReadFromFrame(FixtureInstance primary, int count, out byte[]? bytes)
    {
        bytes = null;
        var frame = _getFrame?.Invoke();
        var ff    = frame?.FixtureFrames.FirstOrDefault(f => f.FixtureId == primary.Id);
        if (ff is null) return false;

        if (ff.Payload is null)
        {
            bytes = new byte[count];
            if (count == 36) { bytes[0] = 128; bytes[1] = 128; } // Spider tilt parks at center when dark
            return true;
        }

        switch (ff.Payload)
        {
            case WashPayload wash when count == 10:
                bytes = wash.RawChannels is { Count: 10 } washRaw
                    ? washRaw.ToArray()
                    :
                    [
                        ToByte(ff.Dimmer), ToByte(wash.R), ToByte(wash.G), ToByte(wash.B),
                        ToByte(wash.Lime), ToByte(wash.Amber), ToByte(wash.UV), ToByte(ff.Strobe), 0, 0,
                    ];
                return true;

            case SpotPayload spot when count == 5:
                // CH5 is the master dimmer on the ADJ Saber Spot — last, not first; see SpotDmxMapper.
                bytes = spot.RawChannels is { Count: 5 } spotRaw
                    ? spotRaw.ToArray()
                    : [ToByte(spot.R), ToByte(spot.G), ToByte(spot.B), ToByte(spot.Lime), ToByte(ff.Dimmer)];
                return true;

            case SpiderPayload spider when count == 36:
                bytes = spider.RawChannels is { Count: 36 } spiderRaw
                    ? spiderRaw.ToArray()
                    : BuildSpiderBytes(ff, spider);
                return true;

            case PixelBarPayload bar when count == 50:
                bytes = bar.RawChannels is { Count: 50 } barRaw
                    ? barRaw.ToArray()
                    : BuildPixelBarBytes(ff, bar);
                return true;

            default:
                return false;
        }
    }

    /// <summary>Matches <c>DmxMapperLibrary.FloatToByte</c>'s rounding convention exactly.</summary>
    private static byte ToByte(float v) => (byte)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);

    /// <summary>
    /// Reconstructs the Spider's 36 semantic-path bytes exactly as <c>SpiderDmxMapper</c> would
    /// write them, including tilt encoding, strobe range mapping, and per-lens activation-
    /// threshold compensation — deliberate, documented duplicates of that mapper's private
    /// formulas (<c>EncodeTilt</c>, <c>EncodeStrobe</c>, <c>ToActivationByte</c>), which are
    /// internal to Aurora.Dmx and so cannot be called from here directly. Capturing the Spider's
    /// true wire bytes at a handoff — rather than an uncompensated approximation — is what makes
    /// Live→Manual and Color→Channels preserve physical output exactly, including at the low
    /// dimmer levels where the activation threshold actually bites.
    /// </summary>
    private static byte[] BuildSpiderBytes(FixtureFrame ff, SpiderPayload spider)
    {
        byte dimmerByte = ToByte(ff.Dimmer);
        var  bytes      = new byte[36];

        bytes[0] = (byte)MathF.Round((Math.Clamp(spider.TiltA, -1f, 1f) + 1f) * 0.5f * 255f);
        bytes[1] = (byte)MathF.Round((Math.Clamp(spider.TiltB, -1f, 1f) + 1f) * 0.5f * 255f);
        bytes[2] = dimmerByte;
        bytes[3] = ff.Strobe <= 0f ? (byte)0 : (byte)(8 + (int)(Math.Clamp(ff.Strobe, 0f, 1f) * 123f + 0.5f));

        WriteSpiderLens(bytes, 4,  spider.Lenses.A1, dimmerByte);
        WriteSpiderLens(bytes, 8,  spider.Lenses.A2, dimmerByte);
        WriteSpiderLens(bytes, 12, spider.Lenses.A3, dimmerByte);
        WriteSpiderLens(bytes, 16, spider.Lenses.A4, dimmerByte);
        WriteSpiderLens(bytes, 20, spider.Lenses.B1, dimmerByte);
        WriteSpiderLens(bytes, 24, spider.Lenses.B2, dimmerByte);
        WriteSpiderLens(bytes, 28, spider.Lenses.B3, dimmerByte);
        WriteSpiderLens(bytes, 32, spider.Lenses.B4, dimmerByte);
        return bytes;
    }

    /// <summary>
    /// Reconstructs the Pixel Bar's 50 semantic-path bytes exactly as <c>PixelBarDmxMapper</c> would
    /// write them — a deliberate, documented duplicate of its layout and <c>StrobeToByte</c> (0 = off,
    /// anything above maps into the documented 5–255), which are internal to Aurora.Dmx. There is no
    /// activation-threshold compensation to mirror: the LW2418 documents none.
    /// </summary>
    private static byte[] BuildPixelBarBytes(FixtureFrame ff, PixelBarPayload bar)
    {
        var bytes = new byte[50];
        bytes[0] = ToByte(ff.Dimmer);
        bytes[1] = ff.Strobe <= 0f ? (byte)0 : (byte)Math.Min(255, 5 + (int)MathF.Round(Math.Min(ff.Strobe, 1f) * 250f));

        int count = Math.Min(bar.Pixels.Count, PixelBarPayload.PixelCount);
        for (int p = 0; p < count; p++)
        {
            var px = bar.Pixels[p];
            int o  = 2 + p * 6;
            bytes[o]     = ToByte(px.R);
            bytes[o + 1] = ToByte(px.G);
            bytes[o + 2] = ToByte(px.B);
            bytes[o + 3] = ToByte(px.White);
            bytes[o + 4] = ToByte(px.Amber);
            bytes[o + 5] = ToByte(px.UV);
        }
        return bytes;
    }

    private static void WriteSpiderLens(byte[] bytes, int offset, SpiderLensValue lens, byte masterByte)
    {
        bytes[offset + 0] = ToSpiderLensByte(lens.R,     masterByte);
        bytes[offset + 1] = ToSpiderLensByte(lens.G,     masterByte);
        bytes[offset + 2] = ToSpiderLensByte(lens.B,     masterByte);
        bytes[offset + 3] = ToSpiderLensByte(lens.White, masterByte);
    }

    /// <summary>Mirrors <c>SpiderDmxMapper.ToActivationByte</c> exactly — see <see cref="BuildSpiderBytes"/>.</summary>
    private static byte ToSpiderLensByte(float value, byte masterByte)
    {
        if (value <= 0f || masterByte == 0) return 0;
        int colorByte = (int)MathF.Round(MathF.Min(1f, value) * 255f);
        if (masterByte * colorByte >= 256) return (byte)colorByte;
        int threshold = (int)Math.Ceiling(256.0 / masterByte);
        return (byte)Math.Min(threshold, 255);
    }

    // ── Manual intent construction ───────────────────────────────────────

    private void PushIntent()
    {
        if (!_manualMode) return;

        // An empty selection is a release, not a no-op — see BeamEditor.PushIntent for why. Goes
        // to this editor's own session slot (SetChannelsOverrides), never BeamEditor's: the two
        // editors push on every SetManualMode/SetSelection call regardless of which is currently
        // shown, so a shared slot would let whichever one is empty wipe the other's real output.
        if (_selection.Count == 0)
        {
            _session?.SetChannelsOverrides(new Dictionary<Guid, FixtureIntent>());
            return;
        }

        int count = ChannelCount;
        if (count == 0) return; // unresolved/unsupported profile — nothing coherent to push

        var bytes     = _values[..count];
        var profileId = _profile?.ProfileId;
        var intents   = new Dictionary<Guid, FixtureIntent>();
        foreach (var fixture in _selection)
        {
            // Compatible channel layout only — only ever push to fixtures matching the bound profile.
            if (fixture.ProfileId != profileId) continue;
            intents[fixture.Id] = new FixtureIntent { IsActive = true, RawChannels = bytes };
        }
        _session?.SetChannelsOverrides(intents);
    }

    // ── Control event handlers ───────────────────────────────────────────

    private void OnSliderChanged(int index, double value)
    {
        if (_suppressCallbacks || !_manualMode) return;
        byte b = (byte)Math.Clamp(Math.Round(value), 0, 255);
        _values[index] = b;

        _suppressCallbacks = true;
        _numberBoxes[index].Value = b;
        if (GetLensNumberBox(index) is { } lensBox) lensBox.Value = b;
        _suppressCallbacks = false;

        RefreshElementView();
        PushIntent();
    }

    private void OnNumberBoxChanged(int index, double value)
    {
        if (_suppressCallbacks || !_manualMode || double.IsNaN(value)) return;
        byte b = (byte)Math.Clamp(Math.Round(value), 0, 255);
        _values[index] = b;

        _suppressCallbacks = true;
        _sliders[index].Value = b;
        if (GetLensNumberBox(index) is { } lensBox) lensBox.Value = b;
        _suppressCallbacks = false;

        RefreshElementView();
        PushIntent();
    }

    /// <summary>
    /// Edits made from a lens-grid number box (Spider Arm A/B sections) — mirrors
    /// <see cref="OnNumberBoxChanged"/>, but syncs the flat slider/number box instead of a lens
    /// box, since the lens box is the origin here.
    /// </summary>
    private void OnLensNumberBoxChanged(int index, double value)
    {
        if (_suppressCallbacks || !_manualMode || double.IsNaN(value)) return;
        byte b = (byte)Math.Clamp(Math.Round(value), 0, 255);
        _values[index] = b;

        _suppressCallbacks = true;
        _sliders[index].Value     = b;
        _numberBoxes[index].Value = b;
        _suppressCallbacks = false;

        RefreshElementView();
        PushIntent();
    }

    // ── Row construction ─────────────────────────────────────────────────

    /// <summary>
    /// Builds <see cref="MaxChannels"/> channel rows in code rather than by hand in XAML — the
    /// same choice <c>BeamEditor.BuildTiltSliders</c> and <c>LaserEditor.BuildMotionRows</c> make
    /// for a fixed set of near-identical rows. Built once, generic (channel number only); names,
    /// ranges and visibility are filled in per-profile by <see cref="BindProfile"/>.
    /// </summary>
    private void BuildRows()
    {
        for (int i = 0; i < MaxChannels; i++)
        {
            int index = i;

            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });

            var chLabel = new TextBlock
            {
                Text              = $"CH{index + 1}",
                FontSize          = 10,
                Foreground        = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var nameLabel = new TextBlock
            {
                FontSize          = 11,
                Foreground        = AuroraTheme.GetBrush("AuroraBrush.Text"),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping      = TextWrapping.NoWrap,
            };
            // IsEnabled is not set here — SetManualMode is the sole owner, exactly as BeamEditor's
            // XAML-declared sliders leave it unset and let SetManualMode assign it. Setting a
            // construction-time default out of step with that would just be a second place the
            // same state could drift from the other editor's.
            var slider = new Slider
            {
                Minimum           = 0,
                Maximum           = 255,
                StepFrequency     = 1,
                Value             = 0,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var numberBox = new NumberBox
            {
                Minimum                 = 0,
                Maximum                 = 255,
                SmallChange             = 1,
                LargeChange             = 10,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
                Value                   = 0,
                VerticalAlignment       = VerticalAlignment.Center,
            };

            slider.ValueChanged    += (_, e) => OnSliderChanged(index, e.NewValue);
            numberBox.ValueChanged += (_, e) => OnNumberBoxChanged(index, e.NewValue);

            _nameLabels[index]  = nameLabel;
            _sliders[index]     = slider;
            _numberBoxes[index] = numberBox;

            Grid.SetColumn(chLabel,    0);
            Grid.SetColumn(nameLabel,  1);
            Grid.SetColumn(slider,     2);
            Grid.SetColumn(numberBox,  3);
            row.Children.Add(chLabel);
            row.Children.Add(nameLabel);
            row.Children.Add(slider);
            row.Children.Add(numberBox);

            // Per-row warning slot — shown only when BindProfile finds this row's registered
            // Role to be Macro (today, only the Wash's CH9). Always created so visibility is a
            // simple per-row flag rather than a separate list of "which rows have a hint."
            var hint = new TextBlock
            {
                FontSize     = 9,
                Opacity      = 0.5,
                Margin       = new Thickness(30, 0, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Foreground   = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
                Visibility   = Visibility.Collapsed,
            };
            _hints[index] = hint;

            var container = new StackPanel { Spacing = 4 };
            container.Children.Add(row);
            container.Children.Add(hint);

            _rowContainers[index] = container;
            ChannelRows.Children.Add(container);
        }
    }

    // ── Arm sections (Spider only) ────────────────────────────────────────

    /// <summary>
    /// Builds the Arm A / Arm B collapsible lens sections once, at construction — the Spider-only
    /// grouping Batch 2B.1 adds on top of the flat 36-row list <see cref="BuildRows"/> already
    /// builds. Default expansion (A open, B closed) is set once here and never touched again, so
    /// an operator's own toggle persists across profile rebinds and Color/Channels switches for
    /// as long as this control instance lives — there is nothing in <see cref="BindProfile"/> that
    /// resets <see cref="Expander.IsExpanded"/>.
    /// </summary>
    private void BuildArmSections()
    {
        var armA = BuildArmSection("ARM A", baseRawIndex: 4,  defaultExpanded: true);
        var armB = BuildArmSection("ARM B", baseRawIndex: 20, defaultExpanded: false);
        ArmSections.Children.Add(armA);
        ArmSections.Children.Add(armB);
    }

    private static readonly string[] s_lensNames = ["A1", "A2", "A3", "A4"];
    private static readonly string[] s_lensNamesB = ["B1", "B2", "B3", "B4"];
    private static readonly string[] s_emitterLabels = ["R", "G", "B", "W"];

    /// <summary>
    /// One arm's Expander: header shows the arm name and channel count; content is a 4-lens ×
    /// 4-emitter grid of number boxes (no sliders — see the batch's "numeric fields are
    /// sufficient" scope). Each number box is wired straight to <see cref="OnLensNumberBoxChanged"/>
    /// with its raw channel index and recorded in <see cref="_lensNumberBoxes"/>; ranges and
    /// values are filled in later by <see cref="BindProfile"/>, same as every other channel.
    /// </summary>
    private Expander BuildArmSection(string title, int baseRawIndex, bool defaultExpanded)
    {
        var lensNames = baseRawIndex < 20 ? s_lensNames : s_lensNamesB;

        var grid = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        for (int c = 0; c < 4; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < 5; r++) // emitter-label header row + 4 lens rows
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int c = 0; c < 4; c++)
        {
            var emitterHeader = new TextBlock
            {
                Text                = s_emitterLabels[c],
                FontSize            = 9,
                FontWeight          = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground          = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            Grid.SetRow(emitterHeader, 0);
            Grid.SetColumn(emitterHeader, c + 1);
            grid.Children.Add(emitterHeader);
        }

        for (int lens = 0; lens < 4; lens++)
        {
            int row = lens + 1;

            var lensLabel = new TextBlock
            {
                Text              = lensNames[lens],
                FontSize          = 10,
                Foreground        = AuroraTheme.GetBrush("AuroraBrush.Text"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetRow(lensLabel, row);
            Grid.SetColumn(lensLabel, 0);
            grid.Children.Add(lensLabel);

            for (int c = 0; c < 4; c++)
            {
                int rawIndex = baseRawIndex + lens * 4 + c;
                var box = new NumberBox
                {
                    Minimum                 = 0,
                    Maximum                 = 255,
                    SmallChange             = 1,
                    LargeChange             = 10,
                    SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
                    Value                   = 0,
                };
                box.ValueChanged += (_, e) => OnLensNumberBoxChanged(rawIndex, e.NewValue);
                _lensNumberBoxes[rawIndex - 4] = box;

                Grid.SetRow(box, row);
                Grid.SetColumn(box, c + 1);
                grid.Children.Add(box);
            }
        }

        var header = new TextBlock
        {
            Text              = $"{title} · 16 channels",
            FontSize          = 10,
            FontWeight        = Microsoft.UI.Text.FontWeights.SemiBold,
            CharacterSpacing  = 40,
            Foreground        = AuroraTheme.GetBrush("AuroraBrush.Text"),
            VerticalAlignment = VerticalAlignment.Center,
        };

        return new Expander
        {
            Header                      = header,
            Content                     = grid,
            IsExpanded                  = defaultExpanded,
            HorizontalAlignment         = HorizontalAlignment.Stretch,
            HorizontalContentAlignment  = HorizontalAlignment.Stretch,
            Background                  = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
            BorderBrush                 = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderThickness             = new Thickness(1),
            CornerRadius                = new CornerRadius(6),
            Padding                     = new Thickness(4),
        };
    }
}
