using Aurora.Rig;
using Aurora.UI.Services;
using Aurora.UI.Themes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Aurora.UI.Controls.Rig;

/// <summary>
/// Semantic laser editor — thin UI layer over LaserPlaybackState.
/// All frame advancement and playback state lives in AuroraSessionService.
/// In Live mode: polls RigIntent at ~30 Hz, read-only, decoding Show's actual laser output back into
/// these controls via <see cref="LaserPlaybackState.FromIntent"/>.
/// In Manual mode: edits push FixtureIntent via <see cref="AuroraSessionService.SetLaserPlayback"/>.
/// </summary>
internal sealed partial class LaserEditor : UserControl
{
    private AuroraSessionService?          _session;
    private Func<RigIntent?>?              _getIntent;
    private DispatcherQueueTimer?          _liveTimer;
    private IReadOnlyList<FixtureInstance> _selection = [];
    private Guid                           _primaryId = Guid.Empty;
    private bool                           _suppressCallbacks;
    private bool                           _manualMode;

    internal LaserEditor()
    {
        InitializeComponent();
    }

    // ── Public API ────────────────────────────────────────────────────

    /// <remarks>
    /// Takes a <c>RigIntent</c> delegate, not a rig or a frame delegate like <see cref="BeamEditor.Initialize"/>
    /// — only live tracking needs it, and only intent, not <c>RigFrame</c>: there is no fallback here for
    /// the brief window before the first intent exists, unlike <c>BeamEditor</c>'s frame-based one, since
    /// that would mean reverse-mapping raw <c>LaserPayload</c> bytes a second way for a one-tick gap.
    /// </remarks>
    internal void Initialize(Func<RigIntent?> getIntent)
    {
        _getIntent = getIntent;

        foreach (var clip in LaserPlaybackState.Animations)
            AnimationPicker.Items.Add(clip.Name);
        AnimationPicker.SelectedIndex = 0;

        BuildMotionRows(MotionASection, "A");
        BuildMotionRows(MotionBSliders, "B");

        ApplyModeHighlight(LaserPlaybackMode.Dark);
        UpdateSectionVisibility(LaserPlaybackMode.Dark, LaserBankMode.Single);
        ApplyManualGate();
        UpdateShapeReadout();

        _liveTimer = DispatcherQueue.CreateTimer();
        _liveTimer.Interval    = TimeSpan.FromMilliseconds(33);
        _liveTimer.IsRepeating = true;
        _liveTimer.Tick       += (_, _) => UpdateLiveValues();

        Loaded   += (_, _) => { if (_selection.Count > 0 && !_manualMode) _liveTimer.Start(); };
        Unloaded += (_, _) => _liveTimer.Stop();
    }

    internal void SetSession(AuroraSessionService session)
    {
        _session = session;

        // Painted from the session's stored override in Manual — that is the thing this editor
        // authored. In Live there is nothing of this editor's to show; UpdateLiveValues reads the
        // fixture's actual output instead. FixtureEditor calls this a second time on every laser-chip
        // reselection (after SetSelection already did the right thing for the new fixture), so this must
        // not blindly repaint from session.LaserPlayback or it would stomp a correct Live-mode read-back
        // with stale Manual-mode state.
        if (_manualMode) PopulateFromState(session.LaserPlayback);
        else              UpdateLiveValues();
    }

    /// <remarks>
    /// <paramref name="primaryId"/> now drives which fixture's live output <see cref="DecodeLiveState"/>
    /// reads, the same role it plays in <see cref="BeamEditor"/> — it stopped being unused the moment
    /// laser read-back existed to select a primary from (<c>BACKLOG.md</c>, "the read-back gap").
    /// </remarks>
    internal void SetSelection(IReadOnlyList<FixtureInstance> selection, Guid primaryId)
    {
        _selection = selection;
        _primaryId = primaryId;

        // Update laser fixture IDs in session state.
        if (_session is not null)
        {
            var ids = selection.Select(f => f.Id).ToList();
            _session.SetLaserPlayback(_session.LaserPlayback with { LaserFixtureIds = ids });
        }

        if (selection.Count == 0) return;

        if (_manualMode)
        {
            // Re-seed from the newly selected fixture's live output before taking it over — the same
            // reason BeamEditor.SetSelection snapshots on a selection change while already in Manual.
            // Without this, switching which laser is selected kept showing (and re-pushing) whichever
            // fixture was selected before — the read-back gap BACKLOG.md records.
            var snapshot = DecodeLiveState();
            PopulateFromState(snapshot);
            PushState(snapshot);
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
    /// Clears <c>LaserPlaybackState.LaserFixtureIds</c>, which does two things. It stops
    /// <c>AuroraSessionService.AdvanceLaserPlayback</c> pushing animation frames at lasers the operator
    /// has navigated away from, and — since <c>PushLaserIntent</c> rebuilds the laser override slot from
    /// that list rather than merging into a shared one — it also retracts the intents those lasers were
    /// holding, so they return to the show exactly as a deselected beam does.
    /// <para>
    /// Retracting used to be impossible: the slot was shared with <c>BeamEditor</c> and the only way to
    /// remove an id was <c>SetManualOverrides</c>, which replaced the whole dictionary and would have
    /// taken the beams' overrides with it. A deselected laser therefore froze on its last frame. That
    /// was the recorded deselect bug in <c>BACKLOG.md</c>.
    /// </para>
    /// </remarks>
    internal void ReleaseSelection()
    {
        if (_selection.Count == 0) return;
        SetSelection([], Guid.Empty);
    }

    /// <summary>
    /// Arms or disarms editing. Controls are read-only and track Show's live output in Live mode, the
    /// same contract <see cref="BeamEditor"/> has always had — see <see cref="DecodeLiveState"/>.
    /// </summary>
    /// <remarks>
    /// Arming snapshots the live output into the controls, then pushes exactly that — mirroring
    /// <c>BeamEditor.SnapshotLiveValues</c>/<c>PushIntent</c> — so the fixture holds its current look
    /// instead of snapping to whatever this editor last held. Before read-back existed, arming instead
    /// re-pushed the stale session state verbatim, and nothing advanced it onto the screen until the
    /// operator happened to re-click a control in Dark or static Geometry, where nothing else ticks it
    /// forward.
    /// <para>
    /// This no longer has to run after <c>BeamEditor.SetManualMode</c>. It did while both editors wrote
    /// one shared override dictionary, because the beams' arm-time <c>PushIntent</c> replaced it
    /// wholesale — with an empty set, since a laser selection means the beams were released — so a laser
    /// push ordered any earlier was wiped. The session now keeps a slot per editor, each replacing only
    /// its own, so the two arm in either order.
    /// </para>
    /// </remarks>
    internal void SetManualMode(bool manual)
    {
        _manualMode = manual;
        ApplyManualGate();

        if (manual)
        {
            _liveTimer?.Stop();
            if (_selection.Count > 0)
            {
                var snapshot = DecodeLiveState();
                PopulateFromState(snapshot);
                PushState(snapshot);
            }
        }
        else
        {
            _liveTimer?.Start();
            UpdateLiveValues();
        }
    }

    /// <summary>Makes Live mode genuinely read-only rather than merely relabelled.</summary>
    private void ApplyManualGate()
    {
        SetBranchEnabled(ModeRow,          _manualMode);
        SetBranchEnabled(AnimationSection, _manualMode);
        SetBranchEnabled(GeometrySection,  _manualMode);

        LiveLabel.Text    = _manualMode
            ? "Manual · changes apply to selected lasers"
            : "Live · tracking Aurora output";
        LiveLabel.Opacity = _manualMode ? 0.8 : 0.6;
    }

    // ── Live value tracking ───────────────────────────────────────────

    private void UpdateLiveValues()
    {
        if (_manualMode || _selection.Count == 0) return;
        PopulateFromState(DecodeLiveState());
    }

    /// <summary>
    /// The selected laser's actual live output, decoded from <c>RigIntent</c>. Falls back to
    /// <see cref="LaserPlaybackState.FromIntent"/>'s own Dark default when intent isn't available yet or
    /// the fixture isn't in it — there is deliberately no <c>RigFrame</c> fallback; see <see cref="Initialize"/>.
    /// </summary>
    private LaserPlaybackState DecodeLiveState()
    {
        FixtureIntent? fi = null;
        var intent = _getIntent?.Invoke();
        if (intent is not null && _selection.Count > 0)
        {
            var primary = _selection.FirstOrDefault(f => f.Id == _primaryId) ?? _selection[0];
            intent.Fixtures.TryGetValue(primary.Id, out fi);
        }
        return LaserPlaybackState.FromIntent(fi);
    }

    /// <summary>
    /// Sets <c>IsEnabled</c> on every control under <paramref name="panel"/>, descending through nested
    /// panels. WinUI declares <c>IsEnabled</c> on <c>Control</c> rather than on <c>Panel</c>, so a
    /// section cannot be disabled as a unit the way <see cref="BeamEditor"/> disables its individual
    /// sliders.
    /// </summary>
    /// <remarks>
    /// A walk rather than a list of named controls, for two reasons: it already has to reach the motion
    /// buttons <see cref="BuildMotionRows"/> creates at runtime, and the geometry panel is about to grow
    /// scale, distortion, dot-rendering and draw-reveal controls. A list is the kind of thing the
    /// fourteenth control gets left out of, and the symptom — one live control on a read-only panel — is
    /// exactly the class of bug this method exists to close.
    /// <para>
    /// It walks the logical children rather than the visual tree on purpose: this runs from
    /// <see cref="Initialize"/>, before the sections have been realized, and <c>VisualTreeHelper</c>
    /// would report no children. <c>TextBlock</c> is not a <c>Control</c>, so section headers and the
    /// shape readout stay legible while the controls beside them grey out.
    /// </para>
    /// </remarks>
    private static void SetBranchEnabled(Panel panel, bool enabled)
    {
        foreach (var child in panel.Children)
        {
            switch (child)
            {
                case Control control: control.IsEnabled = enabled;      break;
                case Panel nested:    SetBranchEnabled(nested, enabled); break;
            }
        }
    }

    // ── Populate UI from session state ────────────────────────────────

    /// <summary>
    /// Rebuilds every control's appearance from <paramref name="s"/> — on navigate-in, and on each
    /// change of laser selection.
    /// </summary>
    /// <remarks>
    /// This used to restore the mode highlight and section visibility and nothing else. Laser playback
    /// state lives in the session and survives navigation, so everything below came back showing its
    /// default highlight over whatever the state actually was: a panel reading Off · Native · Loop while
    /// the rig ran a fast pastel-cycling two-bank geometry. It misreported itself precisely when the
    /// operator had been away long enough to have stopped remembering what they left it on, and the only
    /// way to make it agree again was to re-click a control — which changed the state rather than
    /// revealing it.
    /// <para>
    /// Restores appearance only — never pushes. The state painted is not always this editor's own: in
    /// Manual it is the session's stored <c>LaserPlaybackState</c>, the thing this editor authored; in
    /// Live, callers pass <see cref="DecodeLiveState"/>'s read-back of what Show is actually projecting.
    /// Both are "the current state as of the call," which is exactly what this method restores appearance
    /// from — it has no opinion on where that state came from.
    /// </para>
    /// </remarks>
    private void PopulateFromState(LaserPlaybackState s)
    {
        _suppressCallbacks = true;

        ApplyModeHighlight(s.Mode);
        UpdateSectionVisibility(s.Mode, s.BankMode);

        // ── Animation ──
        AnimationPicker.SelectedIndex =
            s.AnimIndex >= 0 && s.AnimIndex < LaserPlaybackState.Animations.Count ? s.AnimIndex : 0;

        // Set here rather than leaning on OnAnimationChanged, which the suppression guard above stops
        // from running — the picker's own handler is what normally keeps these two in step.
        UpdateCompanionNote(AnimationPicker.SelectedIndex);

        ApplySegmentHighlight([BtnLoop, BtnOneShot, BtnPingPong], s.Playback switch
        {
            LaserPlaybackEnum.OneShot  => BtnOneShot,
            LaserPlaybackEnum.PingPong => BtnPingPong,
            _                          => BtnLoop,
        });

        ApplySegmentHighlight([BtnAnimNative, BtnAnimFixed, BtnAnimCycle], s.AnimColor switch
        {
            LaserAnimColor.Fixed => BtnAnimFixed,
            LaserAnimColor.Cycle => BtnAnimCycle,
            _                    => BtnAnimNative,
        });

        AnimZoomSlider.Value = s.AnimZoom;
        UpdateAnimZoomLabel(s);

        // ── Geometry ──
        ApplySegmentHighlight([BtnCycleOff, BtnCycleSlow, BtnCycleMed, BtnCycleFast], s.CycleSpeed switch
        {
            LaserCycleSpeed.Slow => BtnCycleSlow,
            LaserCycleSpeed.Med  => BtnCycleMed,
            LaserCycleSpeed.Fast => BtnCycleFast,
            _                    => BtnCycleOff,
        });

        ApplySegmentHighlight([BtnGeoSingle, BtnGeoTwo],
            s.BankMode == LaserBankMode.Two ? BtnGeoTwo : BtnGeoSingle);

        ApplySegmentHighlight([BtnGeoNative, BtnGeoFixed, BtnGeoSlow, BtnGeoBeat], s.GeoColor switch
        {
            LaserGeoColor.Fixed => BtnGeoFixed,
            LaserGeoColor.Slow  => BtnGeoSlow,
            LaserGeoColor.Beat  => BtnGeoBeat,
            _                   => BtnGeoNative,
        });

        SyncGeoSliders(s);
        RestoreMotionHighlights(s);
        UpdateShapeReadout();

        _suppressCallbacks = false;
    }

    // ── Animation zoom ────────────────────────────────────────────────

    /// <summary>
    /// Animation mode's zoom byte. Separate from the Geometry sliders because it writes a different state
    /// field, and separate from the preset rows because zoom has no named levels worth stepping here.
    /// </summary>
    /// <remarks>
    /// Null-guarded for the construction-order hazard the Geometry handler documents. This slider's XAML
    /// <c>Value</c> is 0 and so cannot fire during parse, but it is one edit away from being non-zero.
    /// </remarks>
    private void OnAnimZoomChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_suppressCallbacks || AnimZoomSlider is null) return;

        var s = CurrentState with { AnimZoom = (byte)AnimZoomSlider.Value };
        PushState(s);
        UpdateAnimZoomLabel(s);
    }

    private void UpdateAnimZoomLabel(LaserPlaybackState s)
    {
        if (AnimZoomValueLabel is null) return;
        AnimZoomValueLabel.Text = $"DMX {s.AnimZoom}";
    }

    // ── Free content and transform bytes ──────────────────────────────

    /// <summary>
    /// Moves the four sliders to match <paramref name="s"/>, without treating the move as operator
    /// input. Called whenever something other than a drag changes one of their values — the shape
    /// stepper, a transform preset, or a navigate-in.
    /// </summary>
    /// <remarks>
    /// Saves and restores <c>_suppressCallbacks</c> rather than clearing it, because
    /// <see cref="PopulateFromState"/> calls this while already suppressed and would otherwise find
    /// itself un-suppressed halfway through.
    /// </remarks>
    private void SyncGeoSliders(LaserPlaybackState s)
    {
        bool wasSuppressed = _suppressCallbacks;
        _suppressCallbacks = true;

        // Maximum before Value: WinUI clamps an incoming Value against the Maximum already in place, so
        // restoring a movie-bank state while the ceiling is still the geometry bank's 127 would silently
        // drop a Select of 200 down to 127.
        SelectSlider.Maximum = LaserContentCatalog.LastAddressableSelect(s.GeoGroup);
        SelectSlider.Value   = s.GeoSelect;
        GroupSlider.Value    = s.GeoGroup;
        RotationSlider.Value = s.GeoRotation;
        ZoomSlider.Value     = s.GeoZoom;

        _suppressCallbacks = wasSuppressed;
        UpdateGeoLabels(s);
    }

    private void UpdateGeoLabels(LaserPlaybackState s)
    {
        // Same construction-order hazard as the handler below: a label is assigned after the slider it
        // sits beside, so a very early call can find it null.
        if (SelectValueLabel is null || GroupValueLabel is null
            || RotationValueLabel is null || ZoomValueLabel is null || ContentByteHint is null) return;

        SelectValueLabel.Text   = $"DMX {s.GeoSelect}";
        GroupValueLabel.Text    = $"DMX {s.GeoGroup}";
        RotationValueLabel.Text = $"DMX {s.GeoRotation}";
        ZoomValueLabel.Text     = $"DMX {s.GeoZoom}";

        // The Bank slider changes what Shape *means*, so say so rather than leaving the operator to
        // infer it from the shape on the wall going unrecognisable.
        ContentByteHint.Text = s.GeoGroup >= LaserContentCatalog.GeometryGroup
            ? "Geometry bank, shapes at 0-127. Shape steps the named 25; the slider reaches the rest."
            : "Movie bank, frames at 0-234 — Shape indexes animation frames, not geometry. Bank 240+ returns to geometry.";
    }

    /// <summary>
    /// Any of the four sliders. Reads all four each time rather than switching on the sender, because
    /// the state they write is one record and a partial update would need the other three anyway.
    /// </summary>
    /// <remarks>
    /// The null check is the WinUI construction-order hazard <c>AtmosphereEditor.OnSliderChanged</c> and
    /// <c>EffectsEngineControl.OnHazeSliderChanged</c> both document: a slider whose XAML sets a non-zero
    /// <c>Value</c> — <c>GroupSlider</c> at 240 — can raise this while later siblings are still unassigned
    /// fields. Reading all four is exactly what makes this reachable here. Do not collapse it away.
    /// </remarks>
    private void OnGeoSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_suppressCallbacks) return;
        if (SelectSlider is null || GroupSlider is null || RotationSlider is null || ZoomSlider is null)
            return;

        byte group = (byte)GroupSlider.Value;

        // The Shape slider's ceiling belongs to whichever bank the Group slider is on — 127 for geometry,
        // 234 for movie frames. Without this the geometry bank gives half the travel to bytes that emit
        // nothing, which is what the first hardware test of these sliders ran into. Moving the ceiling
        // down can strand the current Select above it, so read the value back after setting it rather than
        // clamping by hand: WinUI has already done the clamp, and re-deriving it here is how the slider
        // and the state come to disagree.
        byte max = LaserContentCatalog.LastAddressableSelect(group);
        if (Math.Abs(SelectSlider.Maximum - max) > 0.5)
        {
            bool wasSuppressed = _suppressCallbacks;
            _suppressCallbacks = true;
            SelectSlider.Maximum = max;
            _suppressCallbacks = wasSuppressed;
        }

        var s = CurrentState with
        {
            GeoSelect   = (byte)SelectSlider.Value,
            GeoGroup    = group,
            GeoRotation = (byte)RotationSlider.Value,
            GeoZoom     = (byte)ZoomSlider.Value,
        };

        // Moving a content byte stops the cycle timer, for the reason stepping does: the next interval
        // would move off whatever was just chosen. Rotation and zoom do not, the timer never touches them.
        if (ReferenceEquals(sender, SelectSlider) || ReferenceEquals(sender, GroupSlider))
        {
            s = s with { CycleSpeed = LaserCycleSpeed.Off, GeoShapeTimer = 0 };
            ApplySegmentHighlight([BtnCycleOff, BtnCycleSlow, BtnCycleMed, BtnCycleFast], BtnCycleOff);
        }

        PushState(s);
        UpdateGeoLabels(s);
        RestoreMotionHighlights(s);
        UpdateShapeReadout();
    }

    /// <summary>
    /// Restores the six motion rows' highlights.
    /// </summary>
    /// <remarks>
    /// The buttons are created by <see cref="BuildMotionRows"/> at runtime and so have no field names.
    /// They are found by parsing the same <c>Tag</c> that <see cref="OnMotionClick"/> parses — one
    /// encoding read in both directions, rather than a parallel list of references kept beside the
    /// builder that could come to disagree with what it built.
    /// <para>
    /// Lit is decided on the emitted byte, not on a remembered level: bank A's rotation and zoom are now
    /// free bytes a slider can move, so there is no stored level to compare against. Comparing bytes also
    /// means dragging a slider onto a preset's exact value lights it, and dragging away unlights it,
    /// without the editor tracking which of the two surfaces moved last. All six rows use the same rule
    /// so there is only one, even though the four bank-B-and-drift rows could still compare levels.
    /// </para>
    /// </remarks>
    private void RestoreMotionHighlights(LaserPlaybackState s)
    {
        foreach (var host in new[] { MotionASection, MotionBSliders })
            foreach (var row in host.Children.OfType<Grid>())
                foreach (var group in row.Children.OfType<StackPanel>())
                    foreach (var btn in group.Children.OfType<Button>())
                    {
                        var parts = (btn.Tag as string ?? "").Split('_');
                        if (parts.Length != 3) continue;

                        var speed = Enum.Parse<LaserMotionSpeed>(parts[2]);
                        btn.Opacity = s.EmittedByte(parts[0], parts[1])
                                          == LaserPlaybackState.PresetByte(parts[1], speed) ? 1.0 : 0.40;
                    }
    }

    // ── Push state to session ─────────────────────────────────────────

    private void PushState(LaserPlaybackState state)
    {
        if (_session is null) return;
        _session.SetLaserPlayback(state with { LaserFixtureIds = _selection.Select(f => f.Id).ToList() });
    }

    private LaserPlaybackState CurrentState => _session?.LaserPlayback ?? new LaserPlaybackState();

    // ── Mode selector ─────────────────────────────────────────────────

    private void OnModeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var mode = Enum.Parse<LaserPlaybackMode>(btn.Tag as string ?? "Dark");
        ApplyModeHighlight(mode);
        UpdateSectionVisibility(mode, CurrentState.BankMode);
        PushState(CurrentState with { Mode = mode });
        UpdateShapeReadout();
    }

    private void ApplyModeHighlight(LaserPlaybackMode mode)
    {
        BtnDark.Opacity      = mode == LaserPlaybackMode.Dark      ? 1.0 : 0.40;
        BtnAnimation.Opacity = mode == LaserPlaybackMode.Animation ? 1.0 : 0.40;
        BtnGeometry.Opacity  = mode == LaserPlaybackMode.Geometry  ? 1.0 : 0.40;
    }

    private void UpdateSectionVisibility(LaserPlaybackMode mode, LaserBankMode bankMode)
    {
        AnimationSection.Visibility = mode == LaserPlaybackMode.Animation ? Visibility.Visible : Visibility.Collapsed;
        GeometrySection.Visibility  = mode == LaserPlaybackMode.Geometry  ? Visibility.Visible : Visibility.Collapsed;
        MotionBSection.Visibility   = bankMode == LaserBankMode.Two ? Visibility.Visible : Visibility.Collapsed;
    }

    // ── Animation handlers ────────────────────────────────────────────

    private void OnAnimationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressCallbacks) return;
        int idx = AnimationPicker.SelectedIndex < 0 ? 0 : AnimationPicker.SelectedIndex;
        UpdateCompanionNote(idx);
        PushState(CurrentState with { AnimIndex = idx });
    }

    /// <summary>
    /// Reports the support layer the selected clip brings with it, for clips that have one.
    /// </summary>
    /// <remarks>
    /// Bank B filling itself is worth one line of explanation, or the operator is left to wonder where
    /// the extra content came from. It is a note and not a toggle because the pairing is how the content
    /// was drawn: the ostrich runs on these lines, so the only thing a toggle could offer was the
    /// ostrich mid-stride over nothing.
    /// </remarks>
    private void UpdateCompanionNote(int animIndex)
    {
        if (CompanionNote is null) return;

        var clip = animIndex >= 0 && animIndex < LaserPlaybackState.Animations.Count
            ? LaserPlaybackState.Animations[animIndex]
            : null;

        if (clip?.ComposesWith is not { } support)
        {
            CompanionNote.Visibility = Visibility.Collapsed;
            return;
        }

        CompanionNote.Text       = $"{support} on Bank B — {clip.Name} was drawn to run on them.";
        CompanionNote.Visibility = Visibility.Visible;
    }

    private void OnPlaybackClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var playback = Enum.Parse<LaserPlaybackEnum>(btn.Tag as string ?? "Loop");
        ApplySegmentHighlight(new[] { BtnLoop, BtnOneShot, BtnPingPong }, btn);
        PushState(CurrentState with { Playback = playback });
    }

    private void OnAnimColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var color = Enum.Parse<LaserAnimColor>(btn.Tag as string ?? "Native");
        ApplySegmentHighlight(new[] { BtnAnimNative, BtnAnimFixed, BtnAnimCycle }, btn);
        PushState(CurrentState with { AnimColor = color });
    }

    // ── Geometry handlers ─────────────────────────────────────────────

    private void OnShapePrevClick(object sender, RoutedEventArgs e) => StepShape(-1);
    private void OnShapeNextClick(object sender, RoutedEventArgs e) => StepShape(+1);

    /// <summary>
    /// Selects and holds one geometry pattern. This is the first control on any surface that can:
    /// <c>GeoShapeIndex</c> used to be moved only by the cycle timer or reset to 0, so a pattern could
    /// be glimpsed but never held. The commissioning session needs exactly this — step, look at the
    /// wall, confirm or correct the name (<c>BACKLOG.md</c>).
    /// </summary>
    /// <remarks>
    /// Stepping turns cycling off. Picking a shape while the timer owns it is self-defeating — the next
    /// interval moves off it — so the control does what it appears to do instead of leaving the operator
    /// to discover the conflict. Cycling is one click away again.
    /// </remarks>
    private void StepShape(int delta)
    {
        int n   = LaserPlaybackState.GeoCatalogLength;
        int idx = ((CurrentState.GeoShapeIndex + delta) % n + n) % n;

        ApplySegmentHighlight([BtnCycleOff, BtnCycleSlow, BtnCycleMed, BtnCycleFast], BtnCycleOff);

        // Writes GeoSelect, which is the byte bank A emits, and puts Bank back on geometry — the
        // operator's Bank slider can have walked it into the movie range, where a geometry selector
        // addresses unrelated content. This is the "jump to that value" half of the pair; the sliders
        // are the "then move freely" half.
        var next = CurrentState with
        {
            GeoShapeIndex = idx,
            GeoSelect     = LaserPlaybackState.GeoCatalog[idx].Select,
            GeoGroup      = LaserContentCatalog.GeometryGroup,
            GeoShapeTimer = 0,
            CycleSpeed    = LaserCycleSpeed.Off,
        };
        PushState(next);
        SyncGeoSliders(next);
        UpdateShapeReadout();
    }

    /// <remarks>
    /// Reads "Cycling" rather than a shape while the timer owns it. This control has no tick of its own,
    /// so a name shown then would be whatever was last pushed and would go stale within one interval —
    /// the same kind of claim the Live label used to make.
    /// <para>
    /// The DMX selector is shown beside the name, which a finished operator surface would not do. It is
    /// there for the commissioning session: the byte is what a correction gets recorded against, and
    /// nine of the names are still unconfirmed guesses (<c>LaserContentCatalog.GeometryPatterns</c>).
    /// Worth removing once they are settled.
    /// </para>
    /// </remarks>
    private void UpdateShapeReadout()
    {
        if (ShapeReadout is null) return;

        var s = CurrentState;
        if (s.CycleSpeed != LaserCycleSpeed.Off)
        {
            ShapeReadout.Text = "Cycling · step to hold one";
            return;
        }

        if (s.GeoGroup < LaserContentCatalog.GeometryGroup)
        {
            ShapeReadout.Text = $"Movie bank · DMX {s.GeoSelect}";
            return;
        }

        // Named from the emitted byte rather than from GeoShapeIndex, because the slider can take the
        // byte somewhere the curated list has no entry for — which is most of the range.
        var named = LaserContentCatalog.FindGeometryPattern(s.GeoSelect);
        ShapeReadout.Text = named is not null
            ? $"{named.Name} · DMX {named.Select}"
            : $"Unnamed · DMX {s.GeoSelect}";
    }

    private void OnCycleSpeedClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var speed = Enum.Parse<LaserCycleSpeed>(btn.Tag as string ?? "Off");
        ApplySegmentHighlight(new[] { BtnCycleOff, BtnCycleSlow, BtnCycleMed, BtnCycleFast }, btn);
        PushState(CurrentState with { CycleSpeed = speed });
        UpdateShapeReadout();
    }

    private void OnBankModeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var bankMode = Enum.Parse<LaserBankMode>(btn.Tag as string ?? "Single");
        ApplySegmentHighlight(new[] { BtnGeoSingle, BtnGeoTwo }, btn);
        MotionBSection.Visibility = bankMode == LaserBankMode.Two ? Visibility.Visible : Visibility.Collapsed;
        PushState(CurrentState with { BankMode = bankMode });
    }

    private void OnGeoColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var color = Enum.Parse<LaserGeoColor>(btn.Tag as string ?? "Native");
        ApplySegmentHighlight(new[] { BtnGeoNative, BtnGeoFixed, BtnGeoSlow, BtnGeoBeat }, btn);
        PushState(CurrentState with { GeoColor = color });
    }

    private void OnMotionClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var parts = (btn.Tag as string ?? "").Split('_');
        if (parts.Length != 3) return;

        var speed = Enum.Parse<LaserMotionSpeed>(parts[2]);
        var s     = CurrentState;

        s = (parts[0], parts[1]) switch
        {
            // Bank A rotation and zoom are free bytes with a slider each, so a preset click is a jump
            // on that slider rather than a separate state.
            ("A", "Rot")   => s with { GeoRotation = LaserPlaybackState.PresetByte("Rot",  speed) },
            ("A", "Zoom")  => s with { GeoZoom     = LaserPlaybackState.PresetByte("Zoom", speed) },
            ("A", "Drift") => s with { DriftA = speed },
            ("B", "Rot")   => s with { RotB   = speed },
            ("B", "Zoom")  => s with { ZoomB  = speed },
            ("B", "Drift") => s with { DriftB = speed },
            _              => s,
        };

        PushState(s);
        SyncGeoSliders(s);

        // Recomputed from the emitted bytes rather than just lighting the clicked button. Two presets
        // can mean the same byte — Rotation Off and a slider at 0 are the same thing — and after this
        // click the slider has moved, so the row has to be derived from the value, not from the gesture.
        RestoreMotionHighlights(s);
    }

    // ── Motion row builder ────────────────────────────────────────────

    private void BuildMotionRows(StackPanel host, string bank)
    {
        foreach (var (label, param) in new[] { ("Rotation", "Rot"), ("Zoom", "Zoom"), ("Drift", "Drift") })
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var lbl = new TextBlock
            {
                Text = label, FontSize = 10,
                Foreground = AuroraTheme.GetBrush("AuroraBrush.TextMuted"),
                VerticalAlignment = VerticalAlignment.Center,
            };

            var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
            foreach (var (speedLabel, speedTag, corner) in new[]
            {
                ("Off",  "Off",  new CornerRadius(4,0,0,4)),
                ("Slow", "Slow", new CornerRadius(0)),
                ("Med",  "Med",  new CornerRadius(0)),
                ("Fast", "Fast", new CornerRadius(0,4,4,0)),
            })
            {
                var btn = new Button
                {
                    Content      = speedLabel,
                    Tag          = $"{bank}_{param}_{speedTag}",
                    Style        = AuroraTheme.GetStyle("SessionSegmentButtonStyle"),
                    CornerRadius = corner,
                    Opacity      = speedTag == "Off" ? 1.0 : 0.40,
                };
                btn.Click += OnMotionClick;
                btns.Children.Add(btn);
            }

            Grid.SetColumn(lbl,  0);
            Grid.SetColumn(btns, 1);
            row.Children.Add(lbl);
            row.Children.Add(btns);
            host.Children.Add(row);
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────

    private static void ApplySegmentHighlight(Button[] buttons, Button active)
    {
        foreach (var b in buttons) b.Opacity = b == active ? 1.0 : 0.40;
    }
}
