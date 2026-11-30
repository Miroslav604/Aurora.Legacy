using System.Globalization;
using System.Linq;
using System.Reflection;

namespace Aurora.Show.Tests;

/// <summary>
/// The safety net that justifies <see cref="ProfileSource"/> living in Aurora.Show rather than
/// beside the button that calls it. No test project covers Aurora.UI, so an emitter there could
/// silently omit a field added to a profile record later and nothing would catch it until an
/// operator pasted a profile that quietly lost a value.
/// </summary>
/// <remarks>
/// <see cref="EveryCatalogProfile_emits_everyValueItSets"/> is the load-bearing one: it discovers
/// properties by reflection, so it covers fields that do not exist yet.
/// </remarks>
public sealed class ProfileSourceTests
{
    // ── The guarantee ────────────────────────────────────────────────────────

    [Fact]
    public void EveryCatalogProfile_emits_withoutThrowing()
    {
        var failures = new List<string>();

        foreach (var profile in AllCatalogProfiles())
        {
            try   { EmitAny(profile); }
            catch (Exception ex) { failures.Add($"{Describe(profile)}: {ex.Message}"); }
        }

        failures.Should().BeEmpty(
            "ProfileSource throws on a type it cannot render, so a profile record that gained an "
          + "unhandled field type must fail here rather than emit source that does not compile");
    }

    [Fact]
    public void EveryCatalogProfile_emits_everyValueItSets()
    {
        var failures = new List<string>();

        foreach (var profile in AllCatalogProfiles())
        {
            // Collapsed, because alignment padding puts a variable number of spaces before each '='.
            string emitted = Collapse(EmitAny(profile));

            var expected = new List<string>();
            CollectSetProperties(profile, expected);

            foreach (string name in expected.Distinct())
                if (!emitted.Contains($"{name} ="))
                    failures.Add($"{Describe(profile)} sets {name}, but the emitted source omits it");
        }

        failures.Should().BeEmpty(
            "emitted catalog source that drops a field the operator tuned would silently "
          + "reintroduce the vibe default when pasted");
    }

    [Fact]
    public void EveryCatalogVibe_bindsAllFiveProfiles_byCatalogReference()
    {
        var failures = new List<string>();

        foreach (var vibe in Phases.All.SelectMany(p => p.Vibes))
        {
            string emitted = ProfileSource.Emit(vibe);

            if (emitted.Contains("TODO"))
                failures.Add($"{vibe.Name} emitted an unresolved binding:\n{emitted}");
        }

        failures.Should().BeEmpty(
            "every profile a catalog vibe binds is itself a catalog profile, so all five "
          + "bindings must resolve to a {Catalog}.{Field} reference");
    }

    // ── Identity and description handling ────────────────────────────────────

    [Fact]
    public void EmittedProfile_replacesIdentity_withPlaceholders()
    {
        string emitted = Collapse(ProfileSource.Emit(ColorProfiles.All[0]));

        emitted.Should().Contain("Name = \"TODO\"")
               .And.Contain("DisplayName = \"TODO\"",
                   "the operator is authoring a new profile — carrying the source profile's name "
                 + "through would produce a duplicate catalog identity");
    }

    [Fact]
    public void EmittedProfile_generatesDescription_ratherThanCarryingItThrough()
    {
        var tuned = ColorProfiles.All[0] with
        {
            Description = "carried through from the source profile",
            Saturation  = 0.42f,
            Brightness  = 0.13f,
        };

        string emitted = ProfileSource.Emit(tuned);

        emitted.Should().Contain("Saturation 0.42, Brightness 0.13",
            "the description is generated from the values beside it — which is how Sunset's "
          + "mid-saturation analogous profile came to claim a brightness it did not set");
        emitted.Should().NotContain("carried through from the source profile");
    }

    [Fact]
    public void EmittedDescription_leadsWithTheAuthoringPrompt_notTheMechanics()
    {
        string emitted = Collapse(ProfileSource.Emit(ColorProfiles.All[0]));

        emitted.Should().Contain("Description = \"TODO: describe when to pick this. Saturation",
            "when to pick a profile is the half nothing else records and the half the picker is "
          + "scanned for, so it leads — and a marker at the front cannot be pasted past unnoticed");
    }

    [Fact]
    public void EmittedVibe_keepsItsIdentity()
    {
        var vibe = Phases.All[0].Vibes[0];

        string emitted = ProfileSource.Emit(vibe);

        emitted.Should().Contain($"\"{vibe.Name}\"")
               .And.Contain($"\"{vibe.DisplayName}\"")
               .And.Contain(vibe.Id.ToString(),
                   "a vibe edited on the Vibes page already exists — the paste replaces it, so "
                 + "identity is carried through rather than replaced with a placeholder");
    }

    [Fact]
    public void EmittedVibe_marksAProfileThatIsNotInTheCatalog()
    {
        var vibe  = Phases.All[0].Vibes[0];
        var tuned = vibe with { Color = vibe.Color with { Saturation = 0.99f } };

        string emitted = ProfileSource.Emit(tuned);

        emitted.Should().Contain("ColorProfiles.TODO",
            "a profile tuned in Studio has no catalog name to reference; the placeholder must not "
          + "compile, because a vibe that silently bound null would render nothing at the party");
    }

    // ── Format ───────────────────────────────────────────────────────────────

    [Fact]
    public void EmittedFloats_useAnInvariantDecimalPoint()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            string emitted = ProfileSource.Emit(ColorProfiles.All[0] with { Saturation = 0.7f });

            emitted.Should().Contain("0.7f").And.NotContain("0,7",
                "emitted text is C# source, not display text — a comma decimal separator would "
              + "not compile");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void EmittedProfile_isShapedLikeTheCatalogFileItIsPastedInto()
    {
        string emitted = ProfileSource.Emit(new ColorProfile
        {
            Name       = "Ignored",
            DriftSpeed = HueStep.Slow,
            Harmony    = ColorHarmony.SplitComplementary,
            Saturation = 0.7f,
            Brightness = 0.1f,
        });

        emitted.Should().StartWith("    internal static readonly ColorProfile TODO = new()",
            "the paste target is a catalog class body, indented one level");
        emitted.Should().Contain("    };");

        string collapsed = Collapse(emitted);
        collapsed.Should().Contain("DriftSpeed = HueStep.Slow,")
                 .And.Contain("Harmony = ColorHarmony.SplitComplementary,")
                 .And.Contain("Saturation = 0.7f,");
        emitted.Should().Contain("Split complementary", "descriptions read as prose, not identifiers");
    }

    /// <summary>
    /// Asserted structurally rather than against hardcoded column numbers, so adding a field with a
    /// longer name shifts the whole block without breaking this test.
    /// </summary>
    [Fact]
    public void EmittedProfile_alignsAssignmentsWithinEachBlock()
    {
        string[] lines = ProfileSource.Emit(WithNestedRecord)
            .Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.Contains(" = "))
            .ToArray();

        foreach (var block in lines.GroupBy(Indent))
        {
            var columns = block.Select(l => l.IndexOf('=')).Distinct().ToArray();
            columns.Should().HaveCount(1,
                $"every assignment at indent {block.Key} shares one '=' column:\n"
              + string.Join("\n", block));
        }
    }

    [Fact]
    public void EmittedNestedRecord_namesItsType()
    {
        string emitted = ProfileSource.Emit(WithNestedRecord);

        Collapse(emitted).Should().Contain("Laser = new LaserBehavior",
            "the catalog writes nested records with an explicit type name, so a paste needs no "
          + "reformatting");
    }

    [Fact]
    public void EmittedFlagsEnum_isWrittenAsAnOrChain()
    {
        var profile = new TransitionProfile
        {
            Mode  = TransitionTriggerMode.Music,
            Music = new MusicSettings { Triggers = MusicTriggerType.Beat | MusicTriggerType.BassHit },
        };

        ProfileSource.Emit(profile).Should()
            .Contain("MusicTriggerType.Beat | MusicTriggerType.BassHit");
    }

    /// <summary>
    /// A shuffle's pools are the only lists of enums and the only authored string list a profile carries,
    /// and <c>AppendValue</c> throws on a type it has no case for — so an emitter that had not been
    /// taught about them would not misformat the paste, it would take down the TUNED button. Both pools
    /// are also the whole artistic content of a shuffle: emitted source that dropped them would compile
    /// and then project a dark bank.
    /// </summary>
    [Fact]
    public void EmittedShuffle_writesItsPoolsAsCollectionExpressions()
    {
        string emitted = Collapse(ProfileSource.Emit(WithShuffledShapes));

        emitted.Should().Contain(
            "Colors = [LaserColorTreatment.Red, LaserColorTreatment.Cyan]",
            "a colour pool pastes back as the collection expression the catalog itself writes");
        emitted.Should().Contain("Shapes = [\"Spiral\", \"Square\"]");
        emitted.Should().Contain("GeometryShuffle = new LaserGeometryShuffle");
    }

    /// <summary>
    /// An empty pool is written, not skipped. The emitter skips nulls because null is a record's own
    /// default; an empty list is a real authored state with its own meaning — no colours ticked is how a
    /// shuffle says "every clip in its native palette" — and it has to survive the round trip intact.
    /// </summary>
    [Fact]
    public void EmittedShuffle_writesAnEmptyPool_ratherThanTreatingItAsAbsent()
    {
        var profile = new EffectsProfile
        {
            Name       = "Ignored",
            FrontLaser = new LaserBehavior
            {
                BankA = new LaserBankBehavior
                {
                    Mode        = LaserContentMode.ClipShuffle,
                    ClipShuffle = new LaserClipShuffle { Colors = [] },
                },
            },
        };

        Collapse(ProfileSource.Emit(profile)).Should()
            .Contain("ClipShuffle = new LaserClipShuffle")
            .And.Contain("Colors = []",
                "an empty collection is not null, so the emitter writes it — and it has to be writable "
              + "at all, because AppendValue is fatal on a type it cannot render");
    }

    [Fact]
    public void EmittedProfile_omitsNullOptionalSections()
    {
        string emitted = ProfileSource.Emit(new MotionProfile { Name = "Ignored" });

        emitted.Should().NotContain("Chase").And.NotContain("Sweep").And.NotContain("Pulsation",
            "null is the record's own default — writing it back adds noise the catalog does not have");
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// A profile carrying a nested record, for the two tests that assert how nesting is emitted.
    /// Built here rather than found in the catalog (<c>EffectsProfiles.All.First(p =&gt; p.FrontLaser is
    /// not null)</c>): the catalog is down to a single baseline with no baseline laser authored and
    /// so holds no <see cref="LaserBehavior"/>, and these tests are about the emitter's formatting
    /// rather than about what the catalog happens to author.
    /// </summary>
    private static readonly EffectsProfile WithNestedRecord = new()
    {
        Name       = "WithNestedRecord",
        FrontLaser = new LaserBehavior
        {
            BankA = new LaserBankBehavior
            {
                Mode             = LaserContentMode.Geometry,
                ShapeHoldSeconds = 6f,
                Rotation         = LaserMotion.Slow,
                Zoom             = LaserMotion.Medium,
                Drift            = LaserMotion.Off,
                Color            = LaserColorTreatment.Cycle,
            },
            BankB = new LaserBankBehavior
            {
                Mode             = LaserContentMode.Geometry,
                ShapeHoldSeconds = 9f,
                Rotation         = LaserMotion.Fast,
                Color            = LaserColorTreatment.Pink,
            },
        },
    };

    /// <summary>
    /// A geometry shuffle, for the pool-emission tests. Two shapes and two colours rather than one of
    /// each: a single-item collection expression would pass a test that a list separator bug would fail.
    /// </summary>
    private static readonly EffectsProfile WithShuffledShapes = new()
    {
        Name       = "WithShuffledShapes",
        FrontLaser = new LaserBehavior
        {
            BankA = new LaserBankBehavior
            {
                Mode     = LaserContentMode.GeometryShuffle,
                Rotation = LaserMotion.Slow,
                GeometryShuffle = new LaserGeometryShuffle
                {
                    Shapes         = ["Spiral", "Square"],
                    MinHoldSeconds = 4f,
                    MaxHoldSeconds = 10f,
                    Colors         = [LaserColorTreatment.Red, LaserColorTreatment.Cyan],
                },
            },
        },
    };

    private static IEnumerable<object> AllCatalogProfiles() =>
        ColorProfiles.All.Cast<object>()
            .Concat(StageProfiles.All)
            .Concat(MotionProfiles.All)
            .Concat(TransitionProfiles.All)
            .Concat(EffectsProfiles.All)
            .Concat(UvProfiles.All)
            .Concat(StrobeProfiles.All)
            .Concat(AtmosphereProfiles.All);

    private static string EmitAny(object profile) => profile switch
    {
        ColorProfile      p => ProfileSource.Emit(p),
        StageProfile      p => ProfileSource.Emit(p),
        MotionProfile     p => ProfileSource.Emit(p),
        TransitionProfile p => ProfileSource.Emit(p),
        EffectsProfile    p => ProfileSource.Emit(p),
        UvProfile         p => ProfileSource.Emit(p),
        StrobeProfile     p => ProfileSource.Emit(p),
        AtmosphereProfile p => ProfileSource.Emit(p),
        _ => throw new InvalidOperationException(
            $"No ProfileSource.Emit overload for {profile.GetType().Name} — add one, and add the "
          + "type to AllCatalogProfiles so it is covered here."),
    };

    /// <summary>
    /// Every property the profile actually sets, walked recursively. Discovered by reflection so
    /// this covers fields that do not exist yet — which is the entire point of the test above.
    /// Nulls are excluded: <see cref="ProfileSource"/> omits them deliberately.
    /// </summary>
    private static void CollectSetProperties(object record, List<string> into)
    {
        foreach (var p in record.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.SetMethod is null || p.GetIndexParameters().Length > 0) continue;
            if (p.GetValue(record) is not { } value) continue;

            into.Add(p.Name);

            if (value is not string && IsRecord(value.GetType())) CollectSetProperties(value, into);
        }
    }

    private static bool IsRecord(Type type) =>
        type.GetMethod("PrintMembers", BindingFlags.Instance | BindingFlags.NonPublic) is not null;

    /// <summary>
    /// Collapses alignment padding so value assertions do not encode a column that shifts whenever
    /// a field with a longer name is added. Alignment itself is covered by
    /// <see cref="EmittedProfile_alignsAssignmentsWithinEachBlock"/>.
    /// </summary>
    private static string Collapse(string emitted) =>
        System.Text.RegularExpressions.Regex.Replace(emitted, "(?<=\\S) {2,}", " ");

    private static int Indent(string line) => line.Length - line.TrimStart(' ').Length;

    private static string Describe(object profile) =>
        $"{profile.GetType().Name} "
      + $"'{profile.GetType().GetProperty("Name")?.GetValue(profile) ?? "?"}'";
}
