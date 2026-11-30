namespace Aurora.Show;

internal enum ChoreographyStage { Reposition, Build, Hold, Move, Release }

/// <summary>Everything one execution was planned with. Fixed for the execution's whole life.</summary>
internal sealed record ChoreographyPlan
{
    public ChoreographyFamily Family { get; init; }

    /// <summary>All sixteen cells in this execution's order (a permutation of the topology).</summary>
    public int[] Pool { get; init; } = [];

    /// <summary>The palette role of each pool entry, parallel to <see cref="Pool"/>. Never Off.</summary>
    public LensRole[] Roles { get; init; } = [];

    /// <summary>How many lenses are lit at full composition. 0 is a fully dark execution.</summary>
    public int Density { get; init; }

    public RevealStyle Build { get; init; }
    public RevealStyle Release { get; init; }
    public bool Reposition { get; init; }
    public ArmGrouping Grouping { get; init; }
    public ArmRelationship Relationship { get; init; }
    public bool IndependentArms { get; init; }

    /// <summary>The soft target for the Hold/Move middle, in steps.</summary>
    public int Lifetime { get; init; }
}

/// <summary>
/// The arm-group maths shared by beat-stepped movement and the choreography: which of the two groups
/// each of Spider L/R's four arms belongs to, and where the second group sits relative to the first.
/// </summary>
internal static class SpiderArmGroups
{
    internal static float Follow(ArmRelationship relationship, float first, float lo, float hi) => relationship switch
    {
        ArmRelationship.Mirrored => -first,
        ArmRelationship.Opposing => (lo + hi) - first,
        _                        => first,
    };

    internal static SpiderMotionIntent Tilt(int fixtureIndex, ArmGrouping grouping, float first, float second)
    {
        float Arm(int arm)
        {
            int group = grouping switch
            {
                ArmGrouping.ByFixture => fixtureIndex,
                ArmGrouping.ByArm     => arm,
                ArmGrouping.Crossed   => fixtureIndex ^ arm,
                _                     => 0,
            };
            return Math.Clamp(group == 0 ? first : second, -1f, 1f);
        }

        return new SpiderMotionIntent { TiltA = Arm(0), TiltB = Arm(1) };
    }
}

/// <summary>
/// The Spider L/R choreography state machine: <b>[Reposition] → Build → (Hold | Move)* → Release →
/// Regenerate</b>. It is advanced one <i>step</i> at a time by whoever owns the clock (the engine feeds it
/// the shared musical clock), so it is entirely independent of timing and can be driven directly.
/// </summary>
/// <remarks>
/// An execution is never interrupted: Release always plays in full, and a new plan is generated only
/// once it has — regeneration happens exactly there, and nowhere else. The Hold/Move middle aims at the
/// plan's lifetime but is a soft target: the segment in progress finishes first, and a Move that slides
/// the lit window finishes only on a whole revolution.
/// <para>
/// Lens output is a third producer of <see cref="SpiderLensField"/>, alongside M5's relationship and
/// global producers, so the same consumer shapes and splits it. Arm output is two positions (one per arm
/// group), turned into per-fixture tilts by <see cref="SpiderArmGroups"/> and written through the
/// engine's ordinary movement path — which is how the M0 freeze/release protection keeps applying.
/// </para>
/// <para>
/// Both arm positions move at most one <c>StepSize</c> per step, always, including when a new plan
/// changes the arm relationship: the second group <i>settles</i> toward where the relationship wants it
/// rather than jumping there.
/// </para>
/// </remarks>
internal sealed class SpiderChoreographyMachine
{
    internal const int PoolSize = SpiderTopology.CellCount;

    private const float IndependentStepScale = 0.5f;
    private const float Arrived              = 1e-4f;

    private static readonly ChoreographyFamily[]    AllFamilies    = Enum.GetValues<ChoreographyFamily>();
    private static readonly ChoreographyColorMode[] AllColorModes  = Enum.GetValues<ChoreographyColorMode>();
    private static readonly RevealStyle[]           AllReveals     = Enum.GetValues<RevealStyle>();
    private static readonly ArmGrouping[]           AllGroupings   = Enum.GetValues<ArmGrouping>();
    private static readonly ArmRelationship[]       AllRelations   = Enum.GetValues<ArmRelationship>();
    private static readonly LensRole[]              AllRoles       = [LensRole.Primary, LensRole.Secondary, LensRole.Accent];

    private readonly Random _rng;

    private ChoreographyStage _stage;
    private int   _revealed, _removed, _head;
    private int   _segLen, _segDone, _middleDone;
    private float _target;
    private int   _dir0 = 1, _dir1 = -1;
    private bool  _regeneratedThisStep;

    internal SpiderChoreographyMachine(Random rng) => _rng = rng;

    internal ChoreographyStage Stage      => _stage;
    internal ChoreographyPlan? Plan       { get; private set; }

    /// <summary>How many plans have been generated. Changes exactly when an execution completes.</summary>
    internal int Executions               { get; private set; }

    /// <summary>
    /// True from the moment a plan is generated until the first step is taken on it — the instant an execution is ready but has not
    /// begun. A layer that wants executions to start on an external event holds the machine here (see <see cref="MotionEngine"/>).
    /// </summary>
    internal bool AwaitingStart           { get; private set; }

    /// <summary>Where the lit window starts in the pool (moves only during a lens-motion Move).</summary>
    internal int Head                     => _head;

    /// <summary>Position of the first and second arm groups, in tilt units [-1..1].</summary>
    internal float Position0              { get; private set; }
    internal float Position1              { get; private set; }

    internal void Reset()
    {
        Plan = null;
        AwaitingStart = false;
        Executions = 0;
        _stage = ChoreographyStage.Reposition;
        _revealed = _removed = _head = _segLen = _segDone = _middleDone = 0;
        _dir0 = 1; _dir1 = -1;
    }

    /// <summary>Creates the first plan if there is none yet, and keeps the positions inside the (possibly retuned) band.</summary>
    internal void Prepare(SpiderChoreographySettings s)
    {
        var (lo, hi) = Band(s);
        if (Plan is null)
        {
            Position0 = (lo + hi) / 2f;
            Position1 = Position0;
            _regeneratedThisStep = false;
            Regenerate(s);
        }

        Position0 = Math.Clamp(Position0, lo, hi);
        Position1 = Math.Clamp(Position1, lo, hi);
    }

    /// <summary>Advances the choreography by one step.</summary>
    internal void Step(SpiderChoreographySettings s)
    {
        Prepare(s);
        AwaitingStart = false;
        _regeneratedThisStep = false;

        var (lo, hi) = Band(s);
        float step   = Math.Max(0f, s.StepSize);
        var plan     = Plan!;

        switch (_stage)
        {
            case ChoreographyStage.Reposition:
                Position0 += Math.Clamp(_target - Position0, -step, step);
                SettleSecond(lo, hi, step);
                if (Math.Abs(Position0 - _target) <= Arrived || step <= 0f)
                    EnterBuild(s);
                break;

            case ChoreographyStage.Build:
                SettleSecond(lo, hi, step);
                _revealed = Math.Min(plan.Density, _revealed + Chunk(plan.Build, s, plan.Density));
                if (_revealed >= plan.Density) EnterMiddle(s);
                break;

            case ChoreographyStage.Hold:
            case ChoreographyStage.Move:
                MiddleStep(s, lo, hi, step);
                break;

            case ChoreographyStage.Release:
                SettleSecond(lo, hi, step);
                _removed = Math.Min(plan.Density, _removed + Chunk(plan.Release, s, plan.Density));
                if (_removed >= plan.Density) Regenerate(s);
                break;
        }
    }

    /// <summary>The lenses lit right now, as the common 16-cell field.</summary>
    internal SpiderLensField Field()
    {
        var field = new SpiderLensField(SpiderTopology.CellCount, SpiderLensColorSource.Off);
        if (Plan is not { } plan) return field;

        var (from, to) = _stage switch
        {
            ChoreographyStage.Build                              => (0, _revealed),
            ChoreographyStage.Hold or ChoreographyStage.Move     => (0, plan.Density),
            ChoreographyStage.Release                            => (_removed, plan.Density),
            _                                                    => (0, 0),   // Reposition: dark
        };

        for (int k = from; k < to; k++)
        {
            int entry = (_head + k) % PoolSize;
            int cell  = plan.Pool[entry];
            field.Heat[cell]   = 1f;
            field.Source[cell] = SpiderLensColorSource.FromRole(plan.Roles[entry] switch
            {
                LensRole.Secondary => PaletteRole.Secondary,
                LensRole.Accent    => PaletteRole.Accent,
                _                  => PaletteRole.Primary,
            });
        }
        return field;
    }

    // ── Stage transitions ────────────────────────────────────────────────────

    private void EnterBuild(SpiderChoreographySettings s)
    {
        _stage    = ChoreographyStage.Build;
        _revealed = 0;

        // A zero-length Build (nothing to light, or everything at once) takes no steps at all.
        if (Plan!.Density == 0 || Plan.Build == RevealStyle.Instant)
        {
            _revealed = Plan.Density;
            EnterMiddle(s);
        }
    }

    private void EnterMiddle(SpiderChoreographySettings s)
    {
        _middleDone = 0;
        if (!NextSegment(s)) EnterRelease(s);
    }

    private void EnterRelease(SpiderChoreographySettings s)
    {
        _stage   = ChoreographyStage.Release;
        _removed = 0;

        if (Plan!.Density == 0 || Plan.Release == RevealStyle.Instant)
        {
            _removed = Plan.Density;
            Regenerate(s);
        }
    }

    /// <summary>Picks the next Hold or Move segment. False when the plan has no middle to play.</summary>
    private bool NextSegment(SpiderChoreographySettings s)
    {
        if (Plan!.Lifetime <= 0) return false;

        bool holdOk = s.HoldStepsMax > 0, moveOk = s.MoveStepsMax > 0;
        if (!holdOk && !moveOk) return false;

        bool move = moveOk && (!holdOk || _rng.NextSingle() < s.MoveProbability);
        _stage    = move ? ChoreographyStage.Move : ChoreographyStage.Hold;
        _segLen   = move ? Range(s.MoveStepsMin, s.MoveStepsMax, 1) : Range(s.HoldStepsMin, s.HoldStepsMax, 1);
        _segDone  = 0;
        return true;
    }

    private void MiddleStep(SpiderChoreographySettings s, float lo, float hi, float step)
    {
        var plan   = Plan!;
        bool slide = _stage == ChoreographyStage.Move && s.LensMotion && plan.Density is > 0 and < PoolSize;

        if (_stage == ChoreographyStage.Move)
        {
            var (o0, d0) = TriangleWalk.Step(Position0 - lo, _dir0, step, hi - lo);
            Position0 = lo + o0;
            _dir0     = d0;

            if (plan.IndependentArms)
            {
                var (o1, d1) = TriangleWalk.Step(Position1 - lo, _dir1, step * IndependentStepScale, hi - lo);
                Position1 = lo + o1;
                _dir1     = d1;
            }
            else
            {
                SettleSecond(lo, hi, step);
            }

            if (slide) _head = (_head + 1) % PoolSize;
        }
        else
        {
            SettleSecond(lo, hi, step);
        }

        _segDone++;

        // A sliding Move finishes its natural cycle — the window back where it started — before it may end.
        bool cycleComplete = !slide || _head == 0;
        if (_segDone < _segLen || !cycleComplete) return;

        _middleDone += _segDone;
        if (_middleDone >= plan.Lifetime || !NextSegment(s))
            EnterRelease(s);
    }

    /// <summary>The second arm group eases toward where the relationship puts it — never more than one step.</summary>
    private void SettleSecond(float lo, float hi, float step)
    {
        if (Plan!.IndependentArms && _stage == ChoreographyStage.Move) return;

        float wanted = SpiderArmGroups.Follow(Plan.Relationship, Position0, lo, hi);
        Position1 += Math.Clamp(wanted - Position1, -step, step);
    }

    private static int Chunk(RevealStyle style, SpiderChoreographySettings s, int density) => style switch
    {
        RevealStyle.Grouped => Math.Max(1, s.GroupSize),
        RevealStyle.Instant => Math.Max(1, density),
        _                   => 1,
    };

    // ── Planning ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Completes the current execution and plans the next. At most once per step, so a plan with every
    /// stage empty cannot spin: its follow-on is left to start on the next step.
    /// </summary>
    private void Regenerate(SpiderChoreographySettings s)
    {
        var (lo, hi) = Band(s);

        Plan = Generate(s);
        Executions++;
        AwaitingStart = true;
        _head = 0;
        _middleDone = 0;
        _revealed = _removed = 0;
        _target = lo + _rng.NextSingle() * (hi - lo);

        if (_regeneratedThisStep)
        {
            _stage = ChoreographyStage.Build;
            return;
        }
        _regeneratedThisStep = true;

        if (Plan.Reposition) _stage = ChoreographyStage.Reposition;
        else EnterBuild(s);
    }

    private ChoreographyPlan Generate(SpiderChoreographySettings s)
    {
        var family = Pick(s.Families, AllFamilies);

        int dLo = Math.Clamp(Math.Min(s.DensityMin, s.DensityMax), 0, PoolSize);
        int dHi = Math.Clamp(Math.Max(s.DensityMin, s.DensityMax), 0, PoolSize);
        int density = _rng.Next(dLo, dHi + 1);

        var pool = FamilyOrder(family);
        if (_rng.Next(2) == 1) Array.Reverse(pool);
        if (family is ChoreographyFamily.Serpentine or ChoreographyFamily.Interleave)
            pool = Rotate(pool, _rng.Next(PoolSize));

        var roles = AssignRoles(Pick(s.ColorModes, AllColorModes), pool, s);

        var grouping = Pick(s.Groupings, AllGroupings);
        return new ChoreographyPlan
        {
            Family          = family,
            Pool            = pool,
            Roles           = roles,
            Density         = density,
            Build           = Pick(s.BuildStyles, AllReveals),
            Release         = Pick(s.ReleaseStyles, AllReveals),
            Reposition      = _rng.NextSingle() < s.RepositionProbability,
            Grouping        = grouping,
            Relationship    = Pick(s.Relationships, AllRelations),
            IndependentArms = grouping != ArmGrouping.AllFour && _rng.NextSingle() < s.IndependentProbability,
            Lifetime        = Range(s.LifetimeMin, s.LifetimeMax, 0),
        };
    }

    private LensRole[] AssignRoles(ChoreographyColorMode mode, int[] pool, SpiderChoreographySettings s)
    {
        var permitted = s.Colors.Where(r => r != LensRole.Off).Distinct().ToArray();
        if (permitted.Length == 0) permitted = AllRoles;
        int k = permitted.Length;

        var roles = new LensRole[pool.Length];
        switch (mode)
        {
            case ChoreographyColorMode.PerFixture:
            {
                int a = _rng.Next(k);
                int b = k > 1 ? (a + 1 + _rng.Next(k - 1)) % k : a;
                for (int i = 0; i < pool.Length; i++)
                    roles[i] = permitted[SpiderTopology.Decompose(pool[i]).Fixture == 0 ? a : b];
                break;
            }
            case ChoreographyColorMode.PerArm:
            {
                int start = _rng.Next(k);
                for (int i = 0; i < pool.Length; i++)
                {
                    var (fixture, arm, _) = SpiderTopology.Decompose(pool[i]);
                    roles[i] = permitted[(start + fixture * SpiderTopology.Arms + arm) % k];
                }
                break;
            }
            case ChoreographyColorMode.PerLens:
            {
                int start = _rng.Next(k);
                for (int i = 0; i < pool.Length; i++) roles[i] = permitted[(start + i) % k];
                break;
            }
            default:
                Array.Fill(roles, permitted[_rng.Next(k)]);
                break;
        }
        return roles;
    }

    private int[] FamilyOrder(ChoreographyFamily family)
    {
        var path = SpiderLensLayout.SerpentinePath;

        switch (family)
        {
            case ChoreographyFamily.ArmToArm:
            {
                var order = new List<int>();
                for (int p = 0; p < SpiderTopology.LensesPerArm; p++)
                    for (int fixture = 0; fixture < SpiderTopology.Fixtures; fixture++)
                        for (int arm = 0; arm < SpiderTopology.Arms; arm++)
                            order.Add(SpiderTopology.CellOf(fixture, arm, p));
                return [.. order];
            }
            case ChoreographyFamily.Serpentine:
                return [.. path, .. path.Select(c => c + SpiderTopology.CellsPerFixture)];

            case ChoreographyFamily.Interleave:
                return [.. path.SelectMany(c => new[] { c, c + SpiderTopology.CellsPerFixture })];

            case ChoreographyFamily.Converge:
                return [.. Enumerable.Range(0, PoolSize).OrderByDescending(Outwardness).ThenBy(c => c)];

            case ChoreographyFamily.Ripple:
                return [.. Enumerable.Range(0, PoolSize).OrderBy(Outwardness).ThenBy(c => c)];

            case ChoreographyFamily.Scatter:
            {
                var order = Enumerable.Range(0, PoolSize).ToArray();
                for (int i = order.Length - 1; i > 0; i--)
                {
                    int j = _rng.Next(i + 1);
                    (order[i], order[j]) = (order[j], order[i]);
                }
                return order;
            }
            default: // ArmByArm
                return Enumerable.Range(0, PoolSize).ToArray();
        }
    }

    /// <summary>How far a lens sits from the middle of its arm: 0.5 for the two centre lenses, 1.5 for the ends.</summary>
    private static float Outwardness(int cell) =>
        MathF.Abs(SpiderTopology.Decompose(cell).Position - (SpiderTopology.LensesPerArm - 1) / 2f);

    private static int[] Rotate(int[] order, int by)
    {
        var rotated = new int[order.Length];
        for (int i = 0; i < order.Length; i++) rotated[i] = order[(i + by) % order.Length];
        return rotated;
    }

    private T Pick<T>(IReadOnlyList<T> enabled, T[] all)
    {
        var pool = enabled.Count > 0 ? enabled : all;
        return pool[_rng.Next(pool.Count)];
    }

    private int Range(int a, int b, int floor)
    {
        int lo = Math.Max(floor, Math.Min(a, b)), hi = Math.Max(lo, Math.Max(a, b));
        return _rng.Next(lo, hi + 1);
    }

    private static (float Lo, float Hi) Band(SpiderChoreographySettings s) =>
        (Math.Clamp(Math.Min(s.StepMin, s.StepMax), -1f, 1f), Math.Clamp(Math.Max(s.StepMin, s.StepMax), -1f, 1f));
}
