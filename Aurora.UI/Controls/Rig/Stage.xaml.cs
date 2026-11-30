using Aurora.Rig;
using Aurora.UI.Controls.Fixtures;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.UI;
using Windows.UI;

namespace Aurora.UI.Controls.Rig;

internal sealed partial class Stage : UserControl
{
    /// <summary>
    /// Sets the name label colour on a fixture card — driven by the roster selection state.
    /// brushKey should be one of: AuroraBrush.Focus (primary), AuroraBrush.Accent (selected),
    /// AuroraBrush.TextMuted (unselected), or empty string to reset to muted.
    /// </summary>
    public void SetFixtureNameColor(Guid id, string brushKey)
    {
        if (_cards.TryGetValue(id, out var card))
            card.SetNameColor(brushKey);
    }

    private RigDefinition?        _rig;
    private Func<RigFrame?>?      _getFrame;
    private DispatcherQueueTimer? _pollTimer;

    // Maps FixtureInstance.Id → card, for dispatching frame updates
    private readonly Dictionary<Guid, FixtureCardBase> _cards = new();

    private Guid _spotFixtureId;

    private readonly List<(Storyboard sb, Ellipse el, SparkleLayout.SparkleData data)> _sparkles = new();
    private bool _sparklesActive;

    // Shared clock for sparkle drift — elapsed seconds since app start.
    private static readonly System.Diagnostics.Stopwatch s_clock = System.Diagnostics.Stopwatch.StartNew();

    // Full horizontal sweep cycle in seconds — slow ambient drift.
    private const double DriftPeriod = 25.0;

    // Shared across all Stage instances so every page load starts with the last real spot color.
    private static (byte R, byte G, byte B) s_glowColor = (0xDC, 0x8C, 0x28); // matches XAML initial amber

    internal Stage()
    {
        InitializeComponent();
        Loaded   += OnLoaded;
        Unloaded += (_, _) =>
        {
            _pollTimer?.Stop();
            _pollTimer = null;
        };
    }

    internal void Initialize(RigDefinition rig, Func<RigFrame?> getFrame)
    {
        _rig      = rig;
        _getFrame = getFrame;

        var spot = rig.Fixtures.FirstOrDefault(f => f.ProfileId == FixtureProfileStore.SpotProfileId);
        _spotFixtureId = spot?.Id ?? Guid.Empty;

        if (IsLoaded)
            BuildStage();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_sparkles.Count == 0)
            BuildSparkles(SparkleLayout.GetOrCreate((float)ActualWidth));
        if (_glimmers.Count == 0)
            BuildGlimmer();
        if (_rig is not null)
            BuildStage();
        UpdateMirrorBallColor(s_glowColor.R, s_glowColor.G, s_glowColor.B);
        StartPollTimer();
        OnPollTick();
    }

    private void StartPollTimer()
    {
        _pollTimer = DispatcherQueue.CreateTimer();
        _pollTimer.Interval    = TimeSpan.FromMilliseconds(33); // ~30 Hz
        _pollTimer.IsRepeating = true;
        _pollTimer.Tick += (_, _) => OnPollTick();
        _pollTimer.Start();
    }

    private void OnPollTick()
    {
        var frame = _getFrame?.Invoke();
        if (frame is null) return;

        foreach (var fixtureFrame in frame.FixtureFrames)
        {
            if (_cards.TryGetValue(fixtureFrame.FixtureId, out var card))
                card.UpdateFrame(fixtureFrame);
        }

        // Sparkle drift — continuous rightward scroll, wraps from right edge back to left.
        if (_sparklesActive && _sparkles.Count > 0)
        {
            double t     = s_clock.Elapsed.TotalSeconds / DriftPeriod; // 0..1 per cycle
            double halfW = _sparkleLayout?.HalfWidth ?? 0;
            foreach (var (_, el, data) in _sparkles)
            {
                double p = (data.DriftPhase + t) % 1.0; // 0..1, unique per sparkle
                if (el.RenderTransform is TranslateTransform tt)
                    tt.X = -halfW + p * halfW * 2.0;    // maps 0..1 → -halfW..+halfW
            }
        }

        // Drive mirror ball from Spot payload
        if (_spotFixtureId != Guid.Empty)
        {
            var spotFrame = frame.FixtureFrames.FirstOrDefault(f => f.FixtureId == _spotFixtureId);
            if (spotFrame?.Payload is SpotPayload spot)
            {
                var (displayR, displayG, displayB) = EmitterPreview.ToDisplayRgb(spot);

                UpdateMirrorBallColor(
                    (byte)(displayR * 255),
                    (byte)(displayG * 255),
                    (byte)(displayB * 255));

                // Not spotFrame.Dimmer directly — see SpotCard's remarks on EmitterPreview.SpotDimmer.
                var dimmer = EmitterPreview.SpotDimmer(spotFrame, spot);
                MirrorBallGlow.Opacity         = 0.35 * dimmer;
                MirrorBallColorOverlay.Opacity  = 0.6  * dimmer;
                MirrorBallDarkCap.Opacity       = 0.81 * (1f - dimmer);
                SetSparklesActive(dimmer >= 0.05f);
            }
            else
            {
                // No spot payload — ball goes dark.
                MirrorBallGlow.Opacity        = 0;
                MirrorBallColorOverlay.Opacity = 0;
                MirrorBallDarkCap.Opacity      = 0.81;
                SetSparklesActive(false);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Stage layout
    // -------------------------------------------------------------------------

    private void BuildStage()
    {
        if (_rig is null) return;

        _cards.Clear();

        // Remove only previously-added fixture cards (tag = "card"), not the XAML mirror ball grid
        var toRemove = StageFixtureGrid.Children
            .Cast<FrameworkElement>()
            .Where(e => e.Tag is string s && s == "card")
            .ToList();
        foreach (var e in toRemove)
            StageFixtureGrid.Children.Remove(e);

        // Spot/LaserF are Zone=RoomCenter in the rig but physically sit on the T-bars
        var spot   = _rig!.Fixtures.FirstOrDefault(f => f.ProfileId == FixtureProfileStore.SpotProfileId);
        var laserF = _rig!.Fixtures.FirstOrDefault(f =>
            f.ProfileId == FixtureProfileStore.LaserProfileId &&
            f.Placement.Zone == FixtureMountZone.RoomCenter);

        BuildTBar(FixtureMountZone.LeftTBar,  column: 0, projection: spot);
        BuildTBar(FixtureMountZone.RightTBar, column: 2, projection: laserF);
        BuildCurtainCard();
        BuildBackdropRow();
        BuildHazeCard();
    }

    /// <summary>
    /// The centre-stage fixture, centered in the column between the two T-bars — not part of either
    /// <see cref="BuildTBar"/> block, since it isn't T-bar mounted. Today that is the Pixel Bar
    /// (<c>CurtainBase</c>), lying on the floor behind the curtains and lighting them upward; the same slot
    /// is what a Spider C (<c>CurtainCenter</c>, retired from the active rig) occupies if one is patched
    /// again. The two are alternatives, not a pair — both would claim the one slot.
    /// Row 3 is the row each T-bar's own spider card lands on
    /// (row 1 covers Spot/LaserF's projection row, row 2 the wash pair) — anchoring to that specific
    /// row, rather than centering across the T-bars' full row span, is what actually lines Spider C
    /// up level with Spider L/R instead of with the wash row above them. Bottom-aligned within that
    /// row to match where <see cref="BuildTBar"/>'s own spider card sits in its container.
    /// </summary>
    private void BuildCurtainCard()
    {
        var curtain = _rig!.Fixtures.FirstOrDefault(f =>
            f.Placement.Zone is FixtureMountZone.CurtainCenter or FixtureMountZone.CurtainBase);
        if (curtain is null) return;

        var card = CreateCard(curtain);

        if (card is PixelBarCard)
        {
            // The card is 320 wide and the centre column is narrower than that on a smaller window, where a
            // fixed-size card was cut off on its right. A down-only Viewbox shrinks it to the column and
            // never enlarges it; the card lays its own lenses out from its actual size
            // (PixelBarCard.PlaceLenses), so they stay on their apertures at any scale.
            var host = new Viewbox
            {
                Tag                 = "card",
                Stretch             = Stretch.Uniform,
                StretchDirection    = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Bottom,
                Child               = card,
            };
            Grid.SetRow(host, 3);
            Grid.SetColumn(host, 1);
            StageFixtureGrid.Children.Add(host);
            return;
        }

        card.Tag = "card";
        Grid.SetRow(card, 3);
        Grid.SetColumn(card, 1);
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment   = VerticalAlignment.Bottom;

        // Spider C's physical mount is rotated 90° from Spider L/R's — its two arms splay up/down
        // rather than left/right. Rotating just the fixture graphic (FixtureCardBase.SetBodyRotation)
        // rather than the whole card keeps the "Spider C" name label upright, matching every other
        // card's label — rotating the card itself turned the label sideways too. Purely cosmetic
        // either way: SpiderCard's lens positions and tilt-translate animation are untouched
        // underneath it, so this changes nothing about how Spider C is addressed, rendered to DMX,
        // or driven by MotionEngine.
        card.SetBodyRotation(90);
        StageFixtureGrid.Children.Add(card);
    }

    // The left T-bar's wash pair is two cards centred as one block, so the right-hand wash of that
    // pair (WashL2) sits half a pitch right of its column's centre. The Haze card lines up with it.
    private const double CardWidth       = 200;
    private const double WashPairSpacing = 120;
    private const double WashL2Offset    = (CardWidth + WashPairSpacing) / 2;

    private void BuildTBar(FixtureMountZone zone, int column, FixtureInstance? projection = null)
    {
        var fixtures = _rig!.Fixtures
            .Where(f => f.Placement.Zone == zone)
            .ToList();
        if (fixtures.Count == 0 && projection is null) return;

        var container = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        container.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        container.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        container.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        if (projection is not null)
        {
            var card = CreateCard(projection);
            Grid.SetRow(card, 0);
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.Margin = new Thickness(0, 0, 0, 24);
            container.Children.Add(card);
        }

        var washes = fixtures
            .Where(f => f.ProfileId == FixtureProfileStore.WashProfileId)
            .OrderBy(f => f.Placement.GroupIndex)
            .ToList();

        if (washes.Count >= 1)
        {
            var panel = new StackPanel
            {
                Orientation         = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing             = WashPairSpacing,
            };
            foreach (var w in washes.Take(2))
                panel.Children.Add(CreateCard(w));

            Grid.SetRow(panel, 1);
            panel.Margin = new Thickness(0, 0, 0, 24);
            container.Children.Add(panel);
        }

        var spider = fixtures.FirstOrDefault(f => f.ProfileId == FixtureProfileStore.SpiderProfileId);
        if (spider is not null)
        {
            var card = CreateCard(spider);
            Grid.SetRow(card, 2);
            card.HorizontalAlignment = HorizontalAlignment.Center;
            container.Children.Add(card);
        }

        container.Tag = "card";
        Grid.SetRow(container, 1);
        Grid.SetColumn(container, column);
        Grid.SetRowSpan(container, 3);
        StageFixtureGrid.Children.Add(container);
    }

    private void BuildBackdropRow()
    {
        var backdropWashes = _rig!.Fixtures
            .Where(f => f.Placement.Zone == FixtureMountZone.Backdrop
                     && f.ProfileId      == FixtureProfileStore.WashProfileId)
            .OrderBy(f => f.Placement.Side)
            .ToList();

        var wl = backdropWashes.FirstOrDefault(f => f.Placement.Side == FixtureSide.Left);
        if (wl is not null)
        {
            var card = CreateCard(wl);
            card.Tag = "card";
            Grid.SetRow(card, 4); Grid.SetColumn(card, 0);
            card.HorizontalAlignment = HorizontalAlignment.Left;
            card.VerticalAlignment   = VerticalAlignment.Top;
            card.Margin = new Thickness(60, 24, 0, 0);
            StageFixtureGrid.Children.Add(card);
        }

        var wr = backdropWashes.FirstOrDefault(f => f.Placement.Side == FixtureSide.Right);
        if (wr is not null)
        {
            var card = CreateCard(wr);
            card.Tag = "card";
            Grid.SetRow(card, 4); Grid.SetColumn(card, 2);
            card.HorizontalAlignment = HorizontalAlignment.Right;
            card.VerticalAlignment   = VerticalAlignment.Top;
            card.Margin = new Thickness(0, 24, 60, 0);
            StageFixtureGrid.Children.Add(card);
        }

        var laserB = _rig.Fixtures.FirstOrDefault(f =>
            f.Placement.Zone == FixtureMountZone.Backdrop &&
            f.ProfileId      == FixtureProfileStore.LaserProfileId);
        if (laserB is not null)
        {
            var card = CreateCard(laserB);
            card.Tag = "card";
            Grid.SetRow(card, 4); Grid.SetColumn(card, 1);
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment   = VerticalAlignment.Top;
            card.Margin = new Thickness(0, 24, 0, 0);
            StageFixtureGrid.Children.Add(card);
        }
    }

    /// <summary>
    /// One card, <c>Haze</c>, joining the backdrop row between WashL and LaserB and lined up with
    /// the WashL2 column above it.
    /// </summary>
    /// <remarks>
    /// <c>FixtureMountZone.RoomAmbient</c> carries no rendering meaning — the hazer shapes the whole
    /// room rather than pointing anywhere — so this position is a legibility choice, taking the gap
    /// the backdrop row leaves between its left wash and the centre laser, rather than a claim about
    /// where the unit stands.
    /// </remarks>
    private void BuildHazeCard()
    {
        var haze = _rig!.Fixtures.FirstOrDefault(f =>
            f.ProfileId == FixtureProfileStore.AtmosphereProfileId);
        if (haze is null) return;

        var card = CreateCard(haze);
        card.Tag = "card";
        Grid.SetRow(card, 4); Grid.SetColumn(card, 0);
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment   = VerticalAlignment.Top;

        // A left margin on a centred child shifts its centre by half that margin, so twice the
        // offset lands the card on WashL2's centre line. Top inset matches its row neighbours.
        card.Margin = new Thickness(WashL2Offset * 2, 24, 0, 0);
        StageFixtureGrid.Children.Add(card);
    }

    private FixtureCardBase CreateCard(FixtureInstance fixture)
    {
        FixtureCardBase card = fixture.ProfileId switch
        {
            FixtureProfileStore.WashProfileId       => new WashCard(),
            FixtureProfileStore.SpotProfileId       => new SpotCard(),
            FixtureProfileStore.SpiderProfileId     => new SpiderCard(),
            FixtureProfileStore.LaserProfileId      => new LaserCard(),
            FixtureProfileStore.AtmosphereProfileId => new HazeCard(),
            FixtureProfileStore.PixelBarProfileId   => new PixelBarCard(),
            _ => throw new NotSupportedException(
                     $"No card for profile '{fixture.ProfileId}'"),
        };
        card.SetFixture(fixture);
        _cards[fixture.Id] = card;
        return card;
    }

    // -------------------------------------------------------------------------
    // Mirror ball sparkles — positions from shared SparkleLayout
    // -------------------------------------------------------------------------

    private SparkleLayout? _sparkleLayout;

    private void BuildSparkles(SparkleLayout layout)
    {
        _sparkleLayout        = layout;
        SparkleCanvas.Opacity = 0;
        SparkleCanvas.Children.Clear();
        _sparkles.Clear();

        foreach (var data in layout.Sparkles)
        {
            var brush = new SolidColorBrush(Colors.White);
            var el = new Ellipse
            {
                Width           = data.Size,
                Height          = data.Size,
                Fill            = brush,
                Opacity         = 0,
                RenderTransform = new TranslateTransform(),
            };
            // X is always 0 — horizontal position driven entirely by drift in OnPollTick.
            Canvas.SetLeft(el, -data.Size / 2f);
            Canvas.SetTop (el,  data.Dy - data.Size / 2f);

            var anim = new DoubleAnimation
            {
                From           = 0,
                To             = data.PeakOpacity,
                Duration       = TimeSpan.FromSeconds(data.Duration),
                AutoReverse    = true,
                RepeatBehavior = RepeatBehavior.Forever,
            };
            Storyboard.SetTarget(anim, el);
            Storyboard.SetTargetProperty(anim, "Opacity");

            var sb = new Storyboard();
            sb.Children.Add(anim);
            sb.Begin();
            sb.SeekAlignedToLastTick(TimeSpan.FromSeconds(data.BeginTime)); // start mid-cycle, no fade-in delay

            el.Tag = data.Colored ? brush : null;

            SparkleCanvas.Children.Add(el);
            _sparkles.Add((sb, el, data));
        }
    }

    internal void UpdateMirrorBallColor(byte r, byte g, byte b)
    {
        s_glowColor = (r, g, b);
        var c = Color.FromArgb(255, r, g, b);

        MirrorBallGlow.Fill = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop { Color = Color.FromArgb(0,   r, g, b), Offset = 0.0 },
                new GradientStop { Color = Color.FromArgb(255, r, g, b), Offset = 0.7 },
                new GradientStop { Color = Color.FromArgb(0,   r, g, b), Offset = 1.0 },
            }
        };

        MirrorBallColorOverlay.Fill = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop { Color = Color.FromArgb(255, r, g, b), Offset = 0.0 },
                new GradientStop { Color = Color.FromArgb(128, r, g, b), Offset = 0.6 },
                new GradientStop { Color = Color.FromArgb( 51, r, g, b), Offset = 0.9 },
            }
        };

        foreach (var (_, el, _) in _sparkles)
        {
            if (el.Tag is SolidColorBrush brush)
                brush.Color = c;
        }
    }

    internal void SetSparklesActive(bool active)
    {
        if (active == _sparklesActive) return;
        _sparklesActive = active;
        SparkleCanvas.Opacity  = active ? 1.0 : 0.0;
        GlimmerCanvas.Opacity  = active ? 1.0 : 0.0;
    }

    // -------------------------------------------------------------------------
    // Glimmer cloud — tight white sparkle burst sitting on the ball surface
    // -------------------------------------------------------------------------

    private const int GlimmerCount = 40;
    private readonly List<Storyboard> _glimmers = new();

    private void BuildGlimmer()
    {
        GlimmerCanvas.Opacity = 0;
        GlimmerCanvas.Children.Clear();
        _glimmers.Clear();

        var rng = new Random();

        for (int i = 0; i < GlimmerCount; i++)
        {
            double angle = rng.NextDouble() * Math.PI * 2.0;
            double dist  = rng.NextDouble() * 62.0; // slightly outside ball radius (118/2 = 59)
            float  dx    = (float)(Math.Sin(angle) * dist);
            float  dy    = (float)(Math.Cos(angle) * dist);
            float  size  = (float)(1.0 + rng.NextDouble() * 2.5);
            float  peak  = (float)(0.6 + rng.NextDouble() * 0.4);
            float  dur   = (float)(0.3 + rng.NextDouble() * 0.5); // fast flutter

            var el = new Ellipse
            {
                Width   = size,
                Height  = size,
                Fill    = new SolidColorBrush(Colors.White),
                Opacity = 0,
            };
            Canvas.SetLeft(el, dx - size / 2f);
            Canvas.SetTop (el, dy - size / 2f);

            var anim = new DoubleAnimation
            {
                From           = 0,
                To             = peak,
                Duration       = TimeSpan.FromSeconds(dur),
                AutoReverse    = true,
                RepeatBehavior = RepeatBehavior.Forever,
            };
            Storyboard.SetTarget(anim, el);
            Storyboard.SetTargetProperty(anim, "Opacity");

            var sb = new Storyboard();
            sb.Children.Add(anim);
            sb.Begin();
            sb.SeekAlignedToLastTick(TimeSpan.FromSeconds(i * (2.0 / GlimmerCount)));

            GlimmerCanvas.Children.Add(el);
            _glimmers.Add(sb);
        }
    }
}
