using System.Linq;

namespace Aurora.Show.Tests;

/// <summary>
/// Baseline laser playback. EffectsEngine is exercised directly so frame arithmetic can be asserted
/// on exact bytes; the fixture-level wiring is covered by <see cref="ShowServiceTests"/>.
/// </summary>
public sealed class EffectsEngineLaserTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// A profile whose baseline laser runs <paramref name="bankA"/>, optionally layering
    /// <paramref name="bankB"/> over it. Most tests pass one bank, because most authored behaviour
    /// has one — the two banks share a scanner, so a second is a deliberate composition, not a default.
    /// </summary>
    /// <remarks>
    /// Authors the front laser. These tests are about frame arithmetic, which is identical per slot —
    /// the slots' independence from each other is covered separately below.
    /// </remarks>
    private static EffectsProfile WithLaser(LaserBankBehavior? bankA, LaserBankBehavior? bankB = null) => new()
    {
        Name       = "Test",
        FrontLaser = bankA is null ? null : new LaserBehavior { BankA = bankA, BankB = bankB },
    };

    private static LaserIntent Render(EffectsEngine engine, EffectsProfile profile, double seconds)
    {
        var laser = engine.Apply(profile, T0.AddSeconds(seconds)).FrontLaserIntent;
        laser.Should().NotBeNull("the profile allows a baseline laser");
        return laser!;
    }

    // ── Clip mode ────────────────────────────────────────────────────────────

    [Fact]
    public void Clip_advancesFrame_withElapsedTime()
    {
        var dolphin = LaserContentCatalog.FindClip("Dolphin")!;
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Clip, ClipName = "Dolphin", FramesPerSecond = 10f,
        });
        var engine = new EffectsEngine();

        Render(engine, profile, 0.0).BankA.Pattern.Select.Should().Be(dolphin.FirstFrame);
        Render(engine, profile, 0.5).BankA.Pattern.Select.Should().Be((byte)(dolphin.FirstFrame + 5));
        Render(engine, profile, 1.0).BankA.Pattern.Select.Should().Be((byte)(dolphin.FirstFrame + 10));
    }

    [Fact]
    public void Clip_playbackIsPureFunctionOfElapsedTime_notTickCount()
    {
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Clip, ClipName = "Dolphin", FramesPerSecond = 10f,
        });

        // One engine ticks every 33 ms; the other jumps straight to the same instant. A dropped or
        // long tick must not shift playback.
        var stepped = new EffectsEngine();
        for (double s = 0; s < 2.0; s += 0.033) Render(stepped, profile, s);
        var steppedFrame = Render(stepped, profile, 2.0).BankA.Pattern.Select;

        var jumped = new EffectsEngine();
        Render(jumped, profile, 0.0);
        var jumpedFrame = Render(jumped, profile, 2.0).BankA.Pattern.Select;

        steppedFrame.Should().Be(jumpedFrame);
    }

    [Fact]
    public void Clip_forwardLoop_neverLeavesTheClipsFrameRange()
    {
        var dolphin = LaserContentCatalog.FindClip("Dolphin")!;
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode     = LaserContentMode.Clip, ClipName = "Dolphin",
            Playback = LaserClipPlayback.ForwardLoop, FramesPerSecond = 10f,
        });
        var engine = new EffectsEngine();

        byte last = (byte)(dolphin.FirstFrame + dolphin.FrameCount - 1);
        for (double s = 0; s < 12.0; s += 0.1)
        {
            Render(engine, profile, s).BankA.Pattern.Select
                .Should().BeInRange(dolphin.FirstFrame, last);
        }
    }

    [Fact]
    public void Clip_forwardLoop_wrapsBackToTheFirstFrame()
    {
        var dolphin = LaserContentCatalog.FindClip("Dolphin")!;
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode     = LaserContentMode.Clip, ClipName = "Dolphin",
            Playback = LaserClipPlayback.ForwardLoop, FramesPerSecond = 10f,
        });
        var engine = new EffectsEngine();

        // 31 frames at 10 fps → the sequence restarts at 3.1 s.
        Render(engine, profile, 3.1).BankA.Pattern.Select.Should().Be(dolphin.FirstFrame);
    }

    [Fact]
    public void Clip_pingPong_reversesWithoutLeavingTheRange()
    {
        var dancer  = LaserContentCatalog.FindClip("Pearl Dancer")!;
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode     = LaserContentMode.Clip, ClipName = "Pearl Dancer",
            Playback = LaserClipPlayback.PingPong, FramesPerSecond = 10f,
        });
        var engine = new EffectsEngine();

        byte last   = (byte)(dancer.FirstFrame + dancer.FrameCount - 1);
        var  frames = new List<byte>();
        for (double s = 0; s < 4.0; s += 0.1) frames.Add(Render(engine, profile, s).BankA.Pattern.Select);

        frames.Should().OnlyContain(f => f >= dancer.FirstFrame && f <= last);
        frames.Should().Contain(last, "ping-pong reaches the end of the clip");
        frames.Skip(1).Should().Contain(dancer.FirstFrame, "and comes back to the start");
    }

    [Fact]
    public void Clip_onceAndHold_stopsOnTheLastFrame()
    {
        var pooh    = LaserContentCatalog.FindClip("Pooh & Butterfly")!;
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode     = LaserContentMode.Clip, ClipName = "Pooh & Butterfly",
            Playback = LaserClipPlayback.OnceAndHold, FramesPerSecond = 10f,
        });
        var engine = new EffectsEngine();

        byte last = (byte)(pooh.FirstFrame + pooh.FrameCount - 1);
        Render(engine, profile, 0.0).BankA.Pattern.Select.Should().Be(pooh.FirstFrame);
        Render(engine, profile, 5.0).BankA.Pattern.Select.Should().Be(last);
        Render(engine, profile, 60.0).BankA.Pattern.Select.Should().Be(last);
    }

    /// <summary>
    /// The composed case the catalog's <see cref="LaserClip.ComposesWith"/> hint points at: the running
    /// ostrich on one bank, the ground lines it was drawn to stand on held still on the other. Nothing
    /// derives the second bank from the first — it is authored, so this asserts both banks separately.
    /// </summary>
    [Fact]
    public void TwoBanks_eachPlayTheirOwnAuthoredContent()
    {
        var ostrich = LaserContentCatalog.FindClip("Ostrich Run")!;
        var ground   = LaserContentCatalog.FindClip("Ground Lines")!;
        ostrich.ComposesWith.Should().Be(ground.Name, "this test follows the catalog's own pairing hint");

        var profile = WithLaser(
            new LaserBankBehavior
            {
                Mode = LaserContentMode.Clip, ClipName = ostrich.Name, FramesPerSecond = 10f,
            },
            new LaserBankBehavior
            {
                Mode = LaserContentMode.Clip, ClipName = ground.Name,
                Playback = LaserClipPlayback.OnceAndHold,
            });
        var engine = new EffectsEngine();

        var frames = Enumerable.Range(0, 20).Select(i => Render(engine, profile, i * 0.1)).ToList();

        frames.Select(f => f.BankA.Pattern.Select).Distinct()
            .Should().HaveCountGreaterThan(1, "the ostrich runs");
        frames.Select(f => f.BankB.Pattern.Select).Distinct()
            .Should().Equal([ground.FirstFrame], "ground that moved would stop being ground");
    }

    [Fact]
    public void SecondBank_goesDarkOnItsOwn_withoutTakingBankAWithIt()
    {
        var dolphin = LaserContentCatalog.FindClip("Dolphin")!;
        var profile = WithLaser(
            new LaserBankBehavior { Mode = LaserContentMode.Clip, ClipName = dolphin.Name },
            new LaserBankBehavior { Mode = LaserContentMode.Clip, ClipName = "Kraken" });

        var intent = Render(new EffectsEngine(), profile, 0.4);

        intent.BankA.Enabled.Should().BeTrue("bank A's content is fine");
        intent.BankB.Enabled.Should().BeFalse();
    }

    [Fact]
    public void NoSecondBank_leavesBankBDark()
    {
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Clip, ClipName = "Dolphin",
        });

        Render(new EffectsEngine(), profile, 0.4).BankB.Enabled.Should().BeFalse(
            "one bank is the default — a second is always a deliberate composition");
    }

    [Fact]
    public void EachBank_carriesItsOwnColour()
    {
        var profile = WithLaser(
            new LaserBankBehavior
            {
                Mode = LaserContentMode.Clip, ClipName = "Dolphin", Color = LaserColorTreatment.Cyan,
            },
            new LaserBankBehavior
            {
                Mode = LaserContentMode.Clip, ClipName = "Ground Lines", Color = LaserColorTreatment.Green,
            });

        var intent = Render(new EffectsEngine(), profile, 0.0);

        intent.BankA.Color.ColorAnimation.Should().Be(LaserContentCatalog.ColorByte(LaserColorTreatment.Cyan));
        intent.BankB.Color.ColorAnimation.Should().Be(LaserContentCatalog.ColorByte(LaserColorTreatment.Green));
    }

    [Fact]
    public void Clip_unknownName_producesNoLaser()
    {
        var profile = WithLaser(new LaserBankBehavior { Mode = LaserContentMode.Clip, ClipName = "Kraken" });

        new EffectsEngine().Apply(profile, T0).FrontLaserIntent.Should().BeNull(
            "an unguessable name must go dark rather than project an arbitrary frame");
    }

    // ── Geometry mode ────────────────────────────────────────────────────────

    [Fact]
    public void Geometry_holdsAPatternForShapeHoldSeconds_thenAdvances()
    {
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Geometry, ShapeHoldSeconds = 4f,
        });
        var engine = new EffectsEngine();

        byte first = Render(engine, profile, 0.0).BankA.Pattern.Select;
        Render(engine, profile, 3.9).BankA.Pattern.Select.Should().Be(first);
        Render(engine, profile, 4.1).BankA.Pattern.Select.Should().NotBe(first);
    }

    [Fact]
    public void Geometry_zeroHold_freezesOnTheFirstPattern()
    {
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Geometry, ShapeHoldSeconds = 0f,
        });
        var engine = new EffectsEngine();

        byte expected = LaserContentCatalog.GeometryPatterns[0].Select;
        Render(engine, profile, 0.0).BankA.Pattern.Select.Should().Be(expected);
        Render(engine, profile, 90.0).BankA.Pattern.Select.Should().Be(expected);
    }

    [Fact]
    public void Geometry_onlyEverSelectsCuratedPatterns()
    {
        var profile = WithLaser(
            new LaserBankBehavior { Mode = LaserContentMode.Geometry, ShapeHoldSeconds = 0.5f },
            new LaserBankBehavior { Mode = LaserContentMode.Geometry, ShapeHoldSeconds = 1.5f });
        var engine = new EffectsEngine();

        for (double s = 0; s < 30.0; s += 0.5)
        {
            var intent = Render(engine, profile, s);
            var curated = LaserContentCatalog.GeometryPatterns.Select(p => p.Select);
            curated.Should().Contain(intent.BankA.Pattern.Select);
            curated.Should().Contain(intent.BankB.Pattern.Select);
            intent.BankA.Pattern.Group.Should().Be(LaserContentCatalog.GeometryGroup);
            intent.BankB.Pattern.Group.Should().Be(LaserContentCatalog.GeometryGroup);
        }
    }

    /// <summary>
    /// A second geometry bank is a shape in its own right, with its own motion — not a mirrored or
    /// counter-drifting twin of the first. Those derivations were dropped: through one shared scanner
    /// and one aperture they read as clutter rather than as coverage. See <see cref="LaserBehavior"/>.
    /// </summary>
    [Fact]
    public void Geometry_secondBank_holdsItsOwnShapeAndMotion()
    {
        var profile = WithLaser(
            new LaserBankBehavior
            {
                Mode = LaserContentMode.Geometry, ShapeHoldSeconds = 0f,
                Rotation = LaserMotion.Slow, Drift = LaserMotion.Medium,
            },
            new LaserBankBehavior
            {
                Mode = LaserContentMode.Geometry, ShapeHoldSeconds = 1f,
                Rotation = LaserMotion.Fast, Drift = LaserMotion.Off,
            });
        var engine = new EffectsEngine();

        Render(engine, profile, 0.0);            // the first tick is what starts the playback clock
        var intent = Render(engine, profile, 3.0);

        intent.BankB.Enabled.Should().BeTrue();
        intent.BankB.Pattern.Select.Should().NotBe(intent.BankA.Pattern.Select);
        intent.BankB.Transform.Rotation.Should().Be(LaserContentCatalog.RotationByte(LaserMotion.Fast));
        intent.BankB.Transform.X.Should().Be(LaserContentCatalog.DriftByte(LaserMotion.Off));
    }

    [Fact]
    public void Geometry_namedMotionLevels_resolveThroughTheCatalog()
    {
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode     = LaserContentMode.Geometry,
            Rotation = LaserMotion.Fast, Zoom = LaserMotion.Slow, Drift = LaserMotion.Medium,
            Color    = LaserColorTreatment.Cycle,
        });

        var bankA = Render(new EffectsEngine(), profile, 0.0).BankA;

        bankA.Transform.Rotation.Should().Be(LaserContentCatalog.RotationByte(LaserMotion.Fast));
        bankA.Transform.Zoom.Should().Be(LaserContentCatalog.ZoomByte(LaserMotion.Slow));
        bankA.Transform.X.Should().Be(LaserContentCatalog.DriftByte(LaserMotion.Medium));
        bankA.Color.ColorAnimation.Should().Be(LaserContentCatalog.ColorByte(LaserColorTreatment.Cycle));
    }

    // ── CH5's static-scale band, authored only while Zoom motion is Off ──────

    [Fact]
    public void Geometry_staticZoom_appliesWhileZoomMotionIsOff()
    {
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Geometry, Zoom = LaserMotion.Off, StaticZoom = 64,
        });

        Render(new EffectsEngine(), profile, 0.0).BankA.Transform.Zoom.Should().Be(64);
    }

    [Fact]
    public void Geometry_staticZoom_isIgnoredOnceZoomMotionIsActive()
    {
        // CH5/CH22 is one byte: it cannot be an autonomous speed and a pinned size at once, so an
        // authored StaticZoom left over from a previous edit must not leak into the motion band.
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Geometry, Zoom = LaserMotion.Slow, StaticZoom = 64,
        });

        Render(new EffectsEngine(), profile, 0.0).BankA.Transform.Zoom
            .Should().Be(LaserContentCatalog.ZoomByte(LaserMotion.Slow));
    }

    [Fact]
    public void Geometry_staticZoom_clampsAboveTheStaticBand()
    {
        // A hand-edited profile above 127 should lose the overrun, not the whole bank — the same
        // reasoning FrameSelect already applies to a clip's frame position.
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Geometry, Zoom = LaserMotion.Off, StaticZoom = 200,
        });

        Render(new EffectsEngine(), profile, 0.0).BankA.Transform.Zoom.Should().Be(127);
    }

    [Fact]
    public void GeometryShuffle_staticZoom_appliesTheSameWayAsGeometry()
    {
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode            = LaserContentMode.GeometryShuffle,
            GeometryShuffle = new LaserGeometryShuffle { Shapes = ["Spiral"], MinHoldSeconds = 1f, MaxHoldSeconds = 1f },
            Zoom            = LaserMotion.Off,
            StaticZoom      = 90,
        });

        Render(new EffectsEngine(), profile, 0.0).BankA.Transform.Zoom.Should().Be(90);
    }

    [Fact]
    public void Clip_staticZoom_appliesRegardlessOfTheMotionFields()
    {
        // A clip has no autonomous zoom speed to compete with static size, unlike Geometry — Rotation
        // and Drift are set here specifically to prove RenderClipBank never reads them.
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Clip, ClipName = "Dolphin",
            Rotation = LaserMotion.Fast, Zoom = LaserMotion.Fast, Drift = LaserMotion.Fast,
            StaticZoom = 50,
        });

        var bankA = Render(new EffectsEngine(), profile, 0.0).BankA;

        bankA.Transform.Zoom.Should().Be(50);
        bankA.Transform.Rotation.Should().Be(0);
        bankA.Transform.X.Should().Be(0);
    }

    [Fact]
    public void Clip_staticZoom_clampsAboveTheStaticBand()
    {
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Clip, ClipName = "Dolphin", StaticZoom = 200,
        });

        Render(new EffectsEngine(), profile, 0.0).BankA.Transform.Zoom.Should().Be(127);
    }

    [Fact]
    public void ClipShuffle_staticZoom_appliesTheSameWayAsClip()
    {
        var shuffle = new LaserClipShuffle { MinLoops = 1, MaxLoops = 1, MinFps = 10f, MaxFps = 10f };
        var profile = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.ClipShuffle, ClipShuffle = shuffle, StaticZoom = 75,
        });

        Render(new EffectsEngine(), profile, 0.0).BankA.Transform.Zoom.Should().Be(75);
    }

    // ── Behaviour lifecycle ──────────────────────────────────────────────────

    [Fact]
    public void BehaviorChange_restartsContentFromTheFirstFrame()
    {
        var engine = new EffectsEngine();
        var first  = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Clip, ClipName = "Dolphin", FramesPerSecond = 10f,
        });

        Render(engine, first, 0.0);
        Render(engine, first, 1.0).BankA.Pattern.Select.Should().NotBe(
            LaserContentCatalog.FindClip("Dolphin")!.FirstFrame);

        // A different authored behaviour — a new vibe or a Studio edit — starts over.
        var second = WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Clip, ClipName = "Belly Dancer", FramesPerSecond = 10f,
        });

        Render(engine, second, 1.0).BankA.Pattern.Select.Should().Be(
            LaserContentCatalog.FindClip("Belly Dancer")!.FirstFrame);
    }

    [Fact]
    public void IdenticalBehaviorRebuiltEachTick_doesNotRestartPlayback()
    {
        // Studio pushes a freshly constructed profile on every edit, and a caller could rebuild an
        // identical one per tick. Comparing by value keeps playback running instead of freezing it.
        var engine = new EffectsEngine();
        byte last  = 0;

        for (int tick = 0; tick <= 10; tick++)
        {
            var rebuilt = WithLaser(new LaserBankBehavior
            {
                Mode = LaserContentMode.Clip, ClipName = "Dolphin", FramesPerSecond = 10f,
            });
            last = Render(engine, rebuilt, tick * 0.1).BankA.Pattern.Select;
        }

        last.Should().Be((byte)(LaserContentCatalog.FindClip("Dolphin")!.FirstFrame + 10));
    }

    [Fact]
    public void NoAuthoredBehavior_producesNoLaser()
        => new EffectsEngine().Apply(WithLaser(null), T0).FrontLaserIntent.Should().BeNull();

    // ── The two lasers ───────────────────────────────────────────────────────

    [Fact]
    public void AuthoringOneLaser_leavesTheOtherDark()
    {
        var output = new EffectsEngine().Apply(WithLaser(new LaserBankBehavior
        {
            Mode = LaserContentMode.Geometry, ShapeHoldSeconds = 4f,
        }), T0);

        output.FrontLaserIntent.Should().NotBeNull();
        output.BackLaserIntent.Should().BeNull("nothing was authored for the back laser");
    }

    /// <summary>
    /// Each laser runs its own playback clock. Re-authoring one restarts that one's content from frame
    /// one — which is the documented behaviour of a behaviour change — and must leave the other advancing
    /// from where it already was. A single shared <c>since</c> would reset both.
    /// </summary>
    [Fact]
    public void ReAuthoringOneLaser_doesNotRestartTheOther()
    {
        var dolphin = LaserContentCatalog.FindClip("Dolphin")!;
        var hearts  = LaserContentCatalog.FindClip("Winged Hearts")!;

        LaserBehavior Clip(string name, float fps) => new()
        {
            BankA = new LaserBankBehavior
            {
                Mode = LaserContentMode.Clip, ClipName = name, FramesPerSecond = fps,
            },
        };

        var engine = new EffectsEngine();
        var before = new EffectsProfile
        {
            Name = "Both", FrontLaser = Clip("Dolphin", 10f), BackLaser = Clip("Winged Hearts", 10f),
        };

        engine.Apply(before, T0);

        // One second in, change only the front laser's content.
        var after = before with { FrontLaser = Clip("Dolphin", 5f) };
        var output = engine.Apply(after, T0.AddSeconds(1.0));

        output.FrontLaserIntent!.BankA.Pattern.Select.Should().Be(dolphin.FirstFrame,
            "the front laser's behaviour changed, so its content restarts");
        output.BackLaserIntent!.BankA.Pattern.Select.Should().Be((byte)(hearts.FirstFrame + 10),
            "the back laser was not re-authored and keeps its own elapsed time");
    }

    // ── Shuffle modes ────────────────────────────────────────────────────────
    //
    // The engine's RNG is unseeded, matching TransitionEngine's, so these assert *properties* of the
    // output rather than exact draws: the content came from the pool, it moved on when its budget ran
    // out, it never repeated back to back. A test that pinned a specific sequence would be asserting
    // the behaviour of Random.

    /// <summary>The clip a bank is currently showing, identified from the frame byte it emitted.</summary>
    /// <remarks>
    /// No clip's frame range overlaps another's, so the byte identifies the clip uniquely — which is
    /// what lets these tests read the engine's private selection without the engine exposing it.
    /// </remarks>
    private static LaserClip ClipShowing(LaserProjectionBankIntent bank)
    {
        var clip = LaserContentCatalog.Clips.SingleOrDefault(c =>
            c.Group == bank.Pattern.Group &&
            bank.Pattern.Select >= c.FirstFrame &&
            bank.Pattern.Select <  c.FirstFrame + c.FrameCount);

        clip.Should().NotBeNull(
            $"group {bank.Pattern.Group} select {bank.Pattern.Select} should fall inside exactly one clip");
        return clip!;
    }

    private static EffectsProfile WithClipShuffle(LaserClipShuffle shuffle) => WithLaser(
        new LaserBankBehavior { Mode = LaserContentMode.ClipShuffle, ClipShuffle = shuffle });

    /// <summary>Clip names in render order, sampled every <paramref name="step"/> seconds.</summary>
    private static List<string> ClipSequence(
        EffectsProfile profile, double until, double step = 0.25)
    {
        var engine = new EffectsEngine();
        var seen   = new List<string>();

        for (double t = 0.0; t <= until; t += step)
        {
            string name = ClipShowing(Render(engine, profile, t).BankA).Name;
            if (seen.Count == 0 || seen[^1] != name) seen.Add(name);
        }

        return seen;
    }

    [Fact]
    public void ClipShuffle_drawsOnlyFromTheAnimatedPool()
    {
        var profile = WithClipShuffle(new LaserClipShuffle
        {
            Pool = LaserClipPool.Animated, MinLoops = 1, MaxLoops = 1, MinFps = 20f, MaxFps = 20f,
        });

        var names = ClipSequence(profile, until: 120.0);
        names.Should().HaveCountGreaterThan(5, "a one-loop budget at 20 fps re-rolls often");

        foreach (var name in names)
        {
            LaserContentCatalog.AnimatedClips.Should().Contain(c => c.Name == name);
            name.Should().NotBe("Butterfly").And.NotBe("Flower").And.NotBe("Ground Lines");
        }
    }

    [Fact]
    public void ClipShuffle_withEverythingPool_mayIncludeStillFrames()
    {
        // The pool's whole purpose is that it is wider. Asserted as a subset rule rather than by waiting
        // for a still frame to come up, which is a coin flip.
        var profile = WithClipShuffle(new LaserClipShuffle
        {
            Pool = LaserClipPool.Everything, MinLoops = 1, MaxLoops = 1, MinFps = 20f, MaxFps = 20f,
        });

        foreach (var name in ClipSequence(profile, until: 120.0))
            LaserContentCatalog.SelectableClips.Should().Contain(c => c.Name == name);
    }

    /// <summary>
    /// Walks the engine forward selection by selection and checks each new clip against the one before.
    /// </summary>
    /// <remarks>
    /// Boundaries are computed rather than searched for: with a one-loop budget at a pinned rate, a
    /// selection lasts exactly <c>StepsPerLoop(clip) / fps</c>. Sampling on a fixed grid and collapsing
    /// equal neighbours instead would make this test vacuous — a re-roll onto the same clip is invisible
    /// to that approach, which is the very thing being asserted against.
    /// <para>
    /// Each step re-bases on the tick that observed the roll rather than on the ideal boundary, because
    /// the engine dates a new selection from the tick that *noticed* the old one expire. A selection
    /// therefore runs its budget plus up to one tick — at the show thread's rate, under 25 ms of slack
    /// that no one can see. Accumulating ideal boundaries instead drifts past a real boundary within
    /// about eight rolls and reads the drift as a repeat.
    /// </para>
    /// </remarks>
    [Fact]
    public void ClipShuffle_neverRollsOntoTheSameClipTwiceRunning()
    {
        const float Fps = 10f;
        var profile = WithClipShuffle(new LaserClipShuffle
        {
            MinLoops = 1, MaxLoops = 1, MinFps = Fps, MaxFps = Fps,
        });
        var engine = new EffectsEngine();

        double t        = 0.0;
        var    previous = ClipShowing(Render(engine, profile, t).BankA);

        for (int i = 0; i < 40; i++)
        {
            t += LaserContentCatalog.StepsPerLoop(previous) / Fps + 0.02;

            var current = ClipShowing(Render(engine, profile, t).BankA);
            current.Name.Should().NotBe(previous.Name,
                $"roll {i} landed on '{current.Name}' again — a repeat reads as a stall, not a choice");

            previous = current;
        }
    }

    /// <summary>
    /// The same rule on an authored two-shape pool, where it can be counted rather than sampled: with
    /// two shapes and no repeats allowed, the two must strictly alternate, so a fixed hold over a fixed
    /// window yields a known number of changes. A repeat would show up as a shortfall.
    /// </summary>
    [Fact]
    public void GeometryShuffle_alternates_whenThePoolHoldsTwoShapes()
    {
        var profile = WithGeometryShuffle(new LaserGeometryShuffle
        {
            Shapes = ["Spiral", "Square"], MinHoldSeconds = 1f, MaxHoldSeconds = 1f,
        });
        var engine = new EffectsEngine();

        var sequence = new List<byte>();
        for (double t = 0.0; t <= 20.0; t += 0.1)
        {
            byte select = Render(engine, profile, t).BankA.Pattern.Select;
            if (sequence.Count == 0 || sequence[^1] != select) sequence.Add(select);
        }

        // 20 one-second holds from t=0 means 20 distinct selections on this grid.
        sequence.Should().HaveCount(20, "a repeated roll would collapse two holds into one run");

        byte spiral = LaserContentCatalog.FindGeometryPattern("Spiral")!.Select;
        byte square = LaserContentCatalog.FindGeometryPattern("Square")!.Select;
        for (int i = 1; i < sequence.Count; i++)
        {
            sequence[i].Should().NotBe(sequence[i - 1]);
            sequence[i].Should().BeOneOf(spiral, square);
        }
    }

    /// <summary>
    /// Within one selection the frame rate is the rolled rate and nothing re-rolls. Pinned rates make
    /// this exact despite the random clip: every clip in the animated pool has at least 8 frames, so
    /// step 5 is frame 5 under all three playback styles.
    /// </summary>
    [Fact]
    public void ClipShuffle_advancesFramesAtTheRolledRate()
    {
        var profile = WithClipShuffle(new LaserClipShuffle
        {
            MinLoops = 4, MaxLoops = 4, MinFps = 10f, MaxFps = 10f,
        });
        var engine = new EffectsEngine();

        var first = Render(engine, profile, 0.0).BankA;
        var clip  = ClipShowing(first);
        first.Pattern.Select.Should().Be(clip.FirstFrame);

        LaserContentCatalog.AnimatedClips.Min(c => c.FrameCount).Should().BeGreaterThanOrEqualTo(8,
            "this test's arithmetic assumes no animated clip is shorter than the step it samples");

        var later = Render(engine, profile, 0.5).BankA;
        ClipShowing(later).Name.Should().Be(clip.Name, "a 4-loop budget has not run out in half a second");
        later.Pattern.Select.Should().Be((byte)(clip.FirstFrame + 5));
    }

    [Fact]
    public void ClipShuffle_holdsOneClip_untilItsLoopBudgetRunsOut()
    {
        var profile = WithClipShuffle(new LaserClipShuffle
        {
            MinLoops = 3, MaxLoops = 3, MinFps = 10f, MaxFps = 10f,
        });
        var engine = new EffectsEngine();

        var clip  = ClipShowing(Render(engine, profile, 0.0).BankA);
        double budget = 3 * LaserContentCatalog.StepsPerLoop(clip) / 10.0;

        // Just inside the budget it is still the same clip; just outside, it has moved on.
        ClipShowing(Render(engine, profile, budget - 0.05).BankA).Name.Should().Be(clip.Name);
        ClipShowing(Render(engine, profile, budget + 0.05).BankA).Name.Should().NotBe(clip.Name);
    }

    [Fact]
    public void ClipShuffle_rollsColorFromTheAuthoredPool()
    {
        var profile = WithClipShuffle(new LaserClipShuffle
        {
            MinLoops = 1, MaxLoops = 1, MinFps = 20f, MaxFps = 20f,
            Colors   = [LaserColorTreatment.Cyan, LaserColorTreatment.Pink],
        });
        var engine = new EffectsEngine();

        byte[] allowed =
        [
            LaserContentCatalog.ColorByte(LaserColorTreatment.Cyan),
            LaserContentCatalog.ColorByte(LaserColorTreatment.Pink),
        ];

        for (double t = 0.0; t <= 60.0; t += 0.25)
            allowed.Should().Contain(Render(engine, profile, t).BankA.Color.ColorAnimation);
    }

    [Fact]
    public void ClipShuffle_withNoAuthoredColors_playsEachClipsNativePalette()
    {
        var profile = WithClipShuffle(new LaserClipShuffle { MinLoops = 1, MaxLoops = 1 });
        var engine  = new EffectsEngine();

        byte native = LaserContentCatalog.ColorByte(LaserColorTreatment.Native);

        for (double t = 0.0; t <= 30.0; t += 0.25)
            Render(engine, profile, t).BankA.Color.ColorAnimation.Should().Be(native);
    }

    [Fact]
    public void ClipShuffle_withNoPool_leavesTheBankDark()
    {
        // Mode says shuffle and nothing says what from. Dark, never a guessed clip — the same rule an
        // unknown ClipName follows in Clip mode.
        var profile = WithLaser(new LaserBankBehavior { Mode = LaserContentMode.ClipShuffle });

        new EffectsEngine().Apply(profile, T0).FrontLaserIntent.Should().BeNull();
    }

    // ── Geometry shuffle ─────────────────────────────────────────────────────

    private static EffectsProfile WithGeometryShuffle(
        LaserGeometryShuffle shuffle, LaserMotion rotation = LaserMotion.Off) => WithLaser(
        new LaserBankBehavior
        {
            Mode = LaserContentMode.GeometryShuffle, GeometryShuffle = shuffle, Rotation = rotation,
        });

    /// <summary>
    /// The gap this closes: <see cref="LaserContentMode.Geometry"/> can only walk the whole catalog or
    /// hold whichever shape sits at index 0, so a one-item pool is the only way a profile can author one
    /// specific named shape.
    /// </summary>
    [Fact]
    public void GeometryShuffle_withOneShape_holdsThatShapeIndefinitely()
    {
        var spiral  = LaserContentCatalog.FindGeometryPattern("Spiral")!;
        var profile = WithGeometryShuffle(new LaserGeometryShuffle
        {
            Shapes = ["Spiral"], MinHoldSeconds = 2f, MaxHoldSeconds = 4f,
        });
        var engine = new EffectsEngine();

        foreach (double t in new[] { 0.0, 1.0, 5.0, 30.0, 300.0 })
        {
            var bank = Render(engine, profile, t).BankA;
            bank.Pattern.Group.Should().Be(LaserContentCatalog.GeometryGroup);
            bank.Pattern.Select.Should().Be(spiral.Select, $"the pool has only Spiral in it (t={t})");
        }
    }

    [Fact]
    public void GeometryShuffle_movesBetweenShapes_afterItsHold()
    {
        string[] authored = ["Spiral", "Square", "Star", "Figure Eight"];
        var      profile  = WithGeometryShuffle(new LaserGeometryShuffle
        {
            Shapes = authored, MinHoldSeconds = 1f, MaxHoldSeconds = 1f,
        });
        var engine = new EffectsEngine();

        var selects = new HashSet<byte>();
        for (double t = 0.0; t <= 40.0; t += 0.5)
            selects.Add(Render(engine, profile, t).BankA.Pattern.Select);

        selects.Should().HaveCountGreaterThan(1, "a 1 s hold over 40 s re-rolls many times");

        byte[] allowed = [.. authored.Select(n => LaserContentCatalog.FindGeometryPattern(n)!.Select)];
        selects.Should().BeSubsetOf(allowed, "only authored shapes may appear");
    }

    [Fact]
    public void GeometryShuffle_skipsNamesTheCatalogDoesNotKnow()
    {
        var spiral  = LaserContentCatalog.FindGeometryPattern("Spiral")!;
        var profile = WithGeometryShuffle(new LaserGeometryShuffle
        {
            Shapes = ["Spiral", "Not A Shape"], MinHoldSeconds = 1f, MaxHoldSeconds = 1f,
        });
        var engine = new EffectsEngine();

        for (double t = 0.0; t <= 20.0; t += 0.5)
            Render(engine, profile, t).BankA.Pattern.Select.Should().Be(spiral.Select);
    }

    [Fact]
    public void GeometryShuffle_withNothingResolvable_leavesTheBankDark()
    {
        var profile = WithGeometryShuffle(new LaserGeometryShuffle { Shapes = ["Not A Shape"] });

        new EffectsEngine().Apply(profile, T0).FrontLaserIntent.Should().BeNull();
    }

    [Fact]
    public void GeometryShuffle_keepsMotionAuthored_ratherThanRollingIt()
    {
        // Motion is the look's character, not its content. A shuffle that also randomised how the shape
        // moves would read as a malfunction rather than as variety.
        var profile = WithGeometryShuffle(
            new LaserGeometryShuffle { Shapes = ["Spiral", "Square"], MinHoldSeconds = 1f, MaxHoldSeconds = 1f },
            rotation: LaserMotion.Fast);
        var engine = new EffectsEngine();

        byte expected = LaserContentCatalog.RotationByte(LaserMotion.Fast);

        for (double t = 0.0; t <= 20.0; t += 0.5)
            Render(engine, profile, t).BankA.Transform!.Rotation.Should().Be(expected);
    }

    // ── Shuffle state is per bank and per behaviour ───────────────────────────

    [Fact]
    public void ShufflingBanks_rollIndependentlyOfEachOther()
    {
        var spiral  = LaserContentCatalog.FindGeometryPattern("Spiral")!;
        var profile = WithLaser(
            new LaserBankBehavior
            {
                Mode        = LaserContentMode.ClipShuffle,
                ClipShuffle = new LaserClipShuffle { MinLoops = 1, MaxLoops = 1, MinFps = 20f, MaxFps = 20f },
            },
            new LaserBankBehavior
            {
                Mode            = LaserContentMode.GeometryShuffle,
                GeometryShuffle = new LaserGeometryShuffle { Shapes = ["Spiral"] },
            });
        var engine = new EffectsEngine();

        for (double t = 0.0; t <= 30.0; t += 0.5)
        {
            var laser = Render(engine, profile, t);

            laser.BankB.Enabled.Should().BeTrue("bank B shuffles its own pool");
            laser.BankB.Pattern.Select.Should().Be(spiral.Select);
            LaserContentCatalog.AnimatedClips.Should().Contain(c => c.Name == ClipShowing(laser.BankA).Name);
        }
    }

    [Fact]
    public void ReAuthoringAShuffle_startsAFreshSelection_ratherThanFinishingTheOldOne()
    {
        var running = WithClipShuffle(new LaserClipShuffle
        {
            MinLoops = 8, MaxLoops = 8, MinFps = 10f, MaxFps = 10f,
        });
        var engine = new EffectsEngine();

        Render(engine, running, 0.0);
        Render(engine, running, 1.0).BankA.Pattern.Select
            .Should().NotBe(ClipShowing(Render(engine, running, 1.0).BankA).FirstFrame,
                "a second into an 8-loop budget, playback has moved off frame one");

        // A different pool is a different behaviour, so it rolls now rather than serving out the
        // remaining seven loops of the old selection.
        var replaced = WithClipShuffle(new LaserClipShuffle
        {
            Pool = LaserClipPool.Everything, MinLoops = 8, MaxLoops = 8, MinFps = 10f, MaxFps = 10f,
        });

        var fresh = Render(engine, replaced, 1.0).BankA;
        fresh.Pattern.Select.Should().Be(ClipShowing(fresh).FirstFrame,
            "a fresh selection starts from its own first frame");
    }

}
