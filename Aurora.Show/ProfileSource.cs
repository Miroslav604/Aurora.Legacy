using System.Globalization;
using System.Reflection;
using System.Text;

namespace Aurora.Show;

/// <summary>
/// Renders a profile record as the C# literal that would declare it in <c>Catalog/</c>.
/// The operator tunes on Studio or Vibes, clicks TUNED, and pastes the result into the
/// catalog — recompiling is Aurora's only persistence mechanism, so this is the whole
/// promote path.
/// </summary>
/// <remarks>
/// Structural emission is reflection-driven on purpose. Enumerating the record's properties
/// means a field added to a profile later cannot be silently left out of the output, and a
/// type the emitter does not know how to render throws rather than emitting something that
/// will not compile. Five hand-written serialisers would have had neither property — and a
/// profile whose source omits a field it actually set is exactly how catalog values drift
/// from what the operator heard in the room.
///
/// Only <c>Description</c> is written per type, because summarising what values *mean* is
/// not derivable from their types. It is generated rather than carried through: a hand-typed
/// description drifts from the values beside it, which is how Sunset's mid-saturation analogous
/// colour profile came to claim "Brightness 0.20" while setting 0.10f.
/// </remarks>
public static class ProfileSource
{
    private const string Todo = "TODO";

    /// <summary>
    /// Leads every generated description. The role — when an author would reach for this profile —
    /// is what gets scanned in the Vibes picker, so it comes first and the mechanics follow it.
    /// The mechanics are also the part the name and the fields already carry; this sentence is the
    /// only part of a profile that nothing else records. See Specs.Reference/07-Profiles.md, "Naming".
    /// </summary>
    private const string DescribeGap = "TODO: describe when to pick this.";

    // One decimal minimum: a whole number emits as "8.0f", not "8.00f", and never as a bare "8f"
    // that reads as an int at a glance.
    private const string LiteralFormat = "0.0###";

    // ── Profile records ──────────────────────────────────────────────────────

    public static string Emit(ColorProfile      profile) => EmitDeclaration(profile, Describe(profile));
    public static string Emit(StageProfile      profile) => EmitDeclaration(profile, Describe(profile));
    public static string Emit(MotionProfile     profile) => EmitDeclaration(profile, Describe(profile));
    public static string Emit(TransitionProfile profile) => EmitDeclaration(profile, Describe(profile));
    public static string Emit(EffectsProfile    profile) => EmitDeclaration(profile, Describe(profile));
    public static string Emit(UvProfile         profile) => EmitDeclaration(profile, Describe(profile));
    public static string Emit(StrobeProfile     profile) => EmitDeclaration(profile, Describe(profile));
    public static string Emit(AtmosphereProfile profile) => EmitDeclaration(profile, Describe(profile));

    /// <summary>
    /// Emits a <see cref="VibeDefinition"/> as it appears inside a
    /// <c>Catalog/Vibes/{Phase}Vibes.cs</c> collection expression: profile bindings by
    /// catalog reference, not five inlined records.
    /// </summary>
    /// <remarks>
    /// Unlike a profile record, a vibe being edited on the Vibes page already exists and
    /// already has an identity, so <c>Id</c>, <c>Name</c> and <c>DisplayName</c> are carried
    /// through rather than replaced with placeholders — the paste is meant to replace the
    /// vibe it came from. See [[project-aurora-vibe-identity]]: <c>Name</c> is the key.
    /// </remarks>
    public static string Emit(VibeDefinition vibe)
    {
        var bindings = new List<(string Name, string Value)>
        {
            ("Id",          $"new Guid(\"{vibe.Id}\")"),
            ("Name",        Quote(vibe.Name)),
            ("DisplayName", Quote(vibe.DisplayName)),
            ("Color",       CatalogReference(vibe.Color)),
            ("Stage",       CatalogReference(vibe.Stage)),
            ("Motion",      CatalogReference(vibe.Motion)),
            ("Transition",  CatalogReference(vibe.Transition)),
            ("Effects",     CatalogReference(vibe.Effects)),
        };

        // A Character is not silently dropped: a Vibe that has one gets a binding that must be resolved by hand, exactly like a tuned profile.
        if (vibe.Character is { } character)
            bindings.Add(("Character", CharacterReference(character)));

        int width = bindings.Max(b => b.Name.Length);
        var sb    = new StringBuilder();

        sb.AppendLine("        new()");
        sb.AppendLine("        {");
        foreach (var (name, value) in bindings)
            sb.Append("            ").Append(name.PadRight(width)).Append(" = ").Append(value).AppendLine(",");
        sb.AppendLine("        },");

        return sb.ToString();
    }

    /// <summary>
    /// The <c>{Catalog}.{Field}</c> reference for a profile instance that came from the catalog.
    /// </summary>
    /// <remarks>
    /// A profile tuned on Studio is a fresh record that no catalog field holds, so there is no
    /// name to reference. That emits a deliberately uncompilable placeholder: silently writing
    /// <c>null!</c> would produce a vibe that compiles and then renders nothing.
    /// </remarks>
    private static string CatalogReference(object profile)
    {
        Type catalog = profile switch
        {
            ColorProfile      => typeof(ColorProfiles),
            StageProfile      => typeof(StageProfiles),
            MotionProfile     => typeof(MotionProfiles),
            TransitionProfile => typeof(TransitionProfiles),
            EffectsProfile    => typeof(EffectsProfiles),
            UvProfile         => typeof(UvProfiles),
            _ => throw new NotSupportedException(
                $"ProfileSource has no catalog for {profile.GetType().Name}."),
        };

        // The catalogue first; then the experimental Characters' own profiles, which are named but deliberately not in any picker.
        foreach (var holder in new[] { catalog, typeof(WallAtmosphere), typeof(CurtainAtmosphere) })
        foreach (var field in holder.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (field.FieldType != profile.GetType()) continue;
            if (ReferenceEquals(field.GetValue(null), profile)) return $"{holder.Name}.{field.Name}";
        }

        return $"{catalog.Name}.{Todo}, // TODO: tuned here, not a catalog profile — "
             + $"paste its record into {catalog.Name}.cs and name it first";
    }

    // ── Character ────────────────────────────────────────────────────────

    /// <summary>
    /// Emits a <see cref="Character"/> as the declaration that would sit in <c>ExperimentalCharacters</c>: its compositions' profiles by catalogue
    /// reference, everything else as literals. Unlike a profile, a Character's <c>Name</c> and its compositions' <c>Id</c>s are identity that the
    /// rest of the Character refers to (successors, history), so they are carried through rather than replaced with a placeholder.
    /// </summary>
    /// <remarks>
    /// Reflection-driven, like the profile emitters, so a field added to a Character or Composition later cannot be silently left out: a type
    /// this method does not know how to write throws. There is no Effects member to emit, by construction.
    /// </remarks>
    public static string Emit(Character character)
    {
        var sb = new StringBuilder();
        sb.Append("    internal static readonly Character ").Append(Todo).AppendLine(" = new()");
        AppendCharacterBody(sb, character, indent: 4);
        sb.AppendLine(";");
        sb.Append("    // Rename ").Append(Todo).Append(" and add it to ExperimentalCharacters.All, or it will not appear in Studio's picker.").AppendLine();
        return sb.ToString();
    }

    private static void AppendCharacterBody(StringBuilder sb, object record, int indent)
    {
        string pad = new(' ', indent);
        var props = record.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is not null && p.GetIndexParameters().Length == 0 && p.GetValue(record) is not null)
            .ToList();
        int width = props.Count == 0 ? 0 : props.Max(p => p.Name.Length);

        sb.Append(pad).AppendLine("{");
        foreach (var p in props)
        {
            sb.Append(pad).Append("    ").Append(p.Name.PadRight(width)).Append(" = ");
            AppendCharacterValue(sb, p.GetValue(record)!, indent + 4);
            sb.AppendLine(",");
        }
        sb.Append(pad).Append('}');
    }

    private static void AppendCharacterValue(StringBuilder sb, object value, int indent)
    {
        switch (value)
        {
            case ColorProfile or StageProfile or MotionProfile or TransitionProfile:
                sb.Append(CatalogReference(value));
                return;

            case Character or Composition:
                sb.Append("new ").AppendLine(value.GetType().Name);
                AppendCharacterBody(sb, value, indent);
                return;

            case IReadOnlyList<Composition> compositions:
            {
                string pad = new(' ', indent);
                sb.AppendLine().Append(pad).AppendLine("[");
                foreach (var c in compositions)
                {
                    sb.Append(pad).Append("    new ").AppendLine(nameof(Composition));
                    AppendCharacterBody(sb, c, indent + 4);
                    sb.AppendLine(",");
                }
                sb.Append(pad).Append(']');
                return;
            }
        }

        // Strings, numbers, enums, string lists and the plain records (DwellRange, ConductorPreferences) are the profile emitter's own cases.
        AppendValue(sb, value, indent);
    }

    /// <summary>The <c>ExperimentalCharacters.{Field}</c> reference for a Character that is registered, else a deliberately uncompilable placeholder.</summary>
    private static string CharacterReference(Character character)
    {
        foreach (var field in typeof(ExperimentalCharacters).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            if (field.FieldType == typeof(Character) && ReferenceEquals(field.GetValue(null), character))
                return $"{nameof(ExperimentalCharacters)}.{field.Name}";

        return $"{nameof(ExperimentalCharacters)}.{Todo}, // TODO: this Character is not registered — emit it with ProfileSource.Emit(Character) and name it first";
    }

    // ── Declaration ──────────────────────────────────────────────────────────

    private static string EmitDeclaration(object profile, string description)
    {
        string type = profile.GetType().Name;
        var    sb   = new StringBuilder();

        sb.Append("    internal static readonly ").Append(type).Append(' ').Append(Todo).AppendLine(" = new()");
        AppendBody(sb, profile, indent: 4, description);
        sb.AppendLine(";");
        sb.Append("    // Add ").Append(Todo).Append(" to the All list at the bottom of ")
          .Append(type).AppendLine("s.cs, or it will not appear in the pickers.");

        return sb.ToString();
    }

    private static void AppendBody(StringBuilder sb, object record, int indent, string? description)
    {
        string pad   = new(' ', indent);
        var    props = Emittable(record, description);
        int    width = props.Count == 0 ? 0 : props.Max(p => p.Name.Length);

        sb.Append(pad).AppendLine("{");
        foreach (var (name, value) in props)
        {
            sb.Append(pad).Append("    ").Append(name.PadRight(width)).Append(" = ");
            AppendValue(sb, value, indent + 4);
            sb.AppendLine(",");
        }
        sb.Append(pad).Append('}');
    }

    /// <summary>
    /// The properties worth writing: settable, non-null, with the three identity fields handled
    /// specially. Null is skipped because it is the record's own default — writing it adds noise.
    /// </summary>
    private static List<(string Name, object Value)> Emittable(object record, string? description)
    {
        var result = new List<(string, object)>();

        foreach (var p in record.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            // No setter means computed (ProfileOverrides.HasAny) — not part of construction.
            if (p.SetMethod is null || p.GetIndexParameters().Length > 0) continue;

            // "Id" is AtmosphereProfile's identity field, playing the same role "Name" plays for
            // every other profile type — blanked for the same reason: pasting a tuned rung back
            // over its own id without retyping it would be a silent, unreviewed overwrite of a
            // named catalog entry.
            if (p.Name is "Name" or "Id" or "DisplayName")
            {
                result.Add((p.Name, Todo));
                continue;
            }

            if (p.Name is "Description")
            {
                if (description is not null) result.Add((p.Name, description));
                continue;
            }

            if (p.GetValue(record) is { } value) result.Add((p.Name, value));
        }

        return result;
    }

    private static void AppendValue(StringBuilder sb, object value, int indent)
    {
        switch (value)
        {
            case string s: sb.Append(Quote(s));                                        return;
            case bool b:   sb.Append(b ? "true" : "false");                            return;
            case float f:  sb.Append(Literal(f)).Append('f');                          return;
            case int i:    sb.Append(i.ToString(CultureInfo.InvariantCulture));        return;

            // A bare decimal literal in range implicitly converts to byte in a field initializer, the
            // same constant-conversion C# already gives int — no (byte) cast needed in the emitted source.
            case byte bt:  sb.Append(bt.ToString(CultureInfo.InvariantCulture));       return;
            case Guid g:   sb.Append("new Guid(\"").Append(g).Append("\")");           return;
            case Enum e:   AppendEnum(sb, e);                                          return;
            case IReadOnlyList<string> list: AppendStringList(sb, list);                return;
            case IReadOnlyList<IntensityModulation> rules: AppendRecordList(sb, rules, indent); return;
            case IReadOnlyList<PathNode> pathNodes: AppendRecordList(sb, pathNodes, indent);      return;

            // Before the int case below, and for a reason: a PaletteRole[] is also an IReadOnlyList<int> to the CLR (enum and
            // underlying-type arrays are interchangeable), so StageFixtureRules.LensRoles used to land there and be written as
            // bare numbers - `[0, 0, 0, 0, 2, 2, 2, 2]` - which does not compile as an IReadOnlyList<PaletteRole>.
            case IReadOnlyList<PaletteRole> paletteRoles: AppendEnumList(sb, paletteRoles); return;
            case IReadOnlyList<int> numbers: AppendNumberList(sb, numbers);                 return;
            case IReadOnlyList<LensRole> lensRoles: AppendEnumList(sb, lensRoles);          return;
            case IReadOnlyList<ChoreographyFamily> families: AppendEnumList(sb, families);  return;
            case IReadOnlyList<ChoreographyColorMode> modes: AppendEnumList(sb, modes);     return;
            case IReadOnlyList<RevealStyle> reveals: AppendEnumList(sb, reveals);           return;
            case IReadOnlyList<ArmGrouping> groupings: AppendEnumList(sb, groupings);       return;
            case IReadOnlyList<ArmRelationship> relationships: AppendEnumList(sb, relationships); return;

            // Enum lists need their own case: variance does not apply to value types, so a list of
            // LaserColorTreatment is not an IEnumerable<Enum> and no general case can catch it.
            case IReadOnlyList<LaserColorTreatment> colors: AppendEnumList(sb, colors);  return;
        }

        if (IsRecord(value.GetType()))
        {
            // Named rather than target-typed, matching the catalog's own `new LaserBehavior { … }`.
            sb.Append("new ").AppendLine(value.GetType().Name);
            AppendBody(sb, value, indent, description: null);
            return;
        }

        // Scope-keyed settings maps (e.g. MotionProfile.SpiderMovement/SpiderLensAnimation) —
        // declared as IReadOnlyDictionary<string, T> on the record, but the catalog can only
        // construct a concrete type, so this emits the Dictionary<string, T> form rather than a
        // bare `new()` an interface-typed property could not target.
        if (value is System.Collections.IDictionary dict)
        {
            var valueType = value.GetType().IsGenericType && value.GetType().GetGenericArguments().Length == 2
                ? value.GetType().GetGenericArguments()[1]
                : typeof(object);
            AppendDictionary(sb, dict, valueType, indent);
            return;
        }

        // Deliberately fatal. A field the emitter cannot render must not become a silent
        // omission or a garbage literal — ProfileSourceTests turns this into a build failure
        // the moment a profile record gains an unhandled type.
        throw new NotSupportedException(
            $"ProfileSource cannot emit {value.GetType().Name}. Add a case in AppendValue — "
          + "silently skipping it would make emitted catalog source disagree with what the "
          + "operator tuned.");
    }

    private static void AppendDictionary(StringBuilder sb, System.Collections.IDictionary dict, Type valueType, int indent)
    {
        string pad = new(' ', indent);
        sb.Append("new Dictionary<string, ").Append(valueType.Name).AppendLine(">");
        sb.Append(pad).AppendLine("{");
        foreach (System.Collections.DictionaryEntry entry in dict)
        {
            sb.Append(pad).Append("    [").Append(Quote((string)entry.Key)).Append("] = ");
            AppendValue(sb, entry.Value!, indent + 4);
            sb.AppendLine(",");
        }
        sb.Append(pad).Append('}');
    }

    /// <summary>Collection-expression form, matching how the catalog itself writes FixtureNames.</summary>
    private static void AppendStringList(StringBuilder sb, IReadOnlyList<string> items)
    {
        sb.Append('[');
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(Quote(items[i]));
        }
        sb.Append(']');
    }

    private static void AppendNumberList(StringBuilder sb, IReadOnlyList<int> items)
    {
        sb.Append('[');
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(items[i].ToString(CultureInfo.InvariantCulture));
        }
        sb.Append(']');
    }

    /// <summary>One <c>new Type { … }</c> per item in a collection expression, each body indented under the list.</summary>
    private static void AppendRecordList<T>(StringBuilder sb, IReadOnlyList<T> items, int indent) where T : notnull
    {
        string pad = new(' ', indent);
        sb.AppendLine("[");
        foreach (var item in items)
        {
            sb.Append(pad).Append("    new ").AppendLine(typeof(T).Name);
            AppendBody(sb, item, indent + 4, description: null);
            sb.AppendLine(",");
        }
        sb.Append(pad).Append(']');
    }

    /// <summary>Collection-expression form, as <see cref="AppendStringList"/> but fully qualified.</summary>
    private static void AppendEnumList<T>(StringBuilder sb, IReadOnlyList<T> items) where T : Enum
    {
        sb.Append('[');
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            AppendEnum(sb, items[i]);
        }
        sb.Append(']');
    }

    private static void AppendEnum(StringBuilder sb, Enum value)
    {
        string type = value.GetType().Name;

        if (value.GetType().GetCustomAttribute<FlagsAttribute>() is null)
        {
            sb.Append(type).Append('.').Append(value);
            return;
        }

        // "Beat, BassHit" → "MusicTriggerType.Beat | MusicTriggerType.BassHit"
        var members = value.ToString().Split(", ", StringSplitOptions.RemoveEmptyEntries);
        sb.AppendJoin(" | ", members.Select(m => $"{type}.{m}"));
    }

    /// <summary>Records carry a compiler-generated <c>PrintMembers</c>; plain classes do not.</summary>
    private static bool IsRecord(Type type) =>
        type.GetMethod("PrintMembers", BindingFlags.Instance | BindingFlags.NonPublic) is not null;

    // ── Descriptions ─────────────────────────────────────────────────────────

    private static string Describe(ColorProfile p) => p.Generation switch
    {
        PaletteGeneration.Curated =>
            $"{DescribeGap} Curated palettes ({DescribePalettes(p)}), a fresh one each look.",
        _ =>
            $"{DescribeGap} Saturation {Level(p.Saturation)}, Brightness {Level(p.Brightness)}. "
          + $"{DescribeProgression(p)} {Spaced(p.Harmony)}.",
    };

    private static string DescribePalettes(ColorProfile p) =>
        p.Palettes.Count == 0 ? "all" : p.Palettes.Count == 1 ? p.Palettes[0] : $"{p.Palettes.Count} chosen";

    // Drift keeps the wording every existing catalog description already uses.
    private static string DescribeProgression(ColorProfile p) => p.Progression switch
    {
        HueProgression.Random => $"Random hue jumps ({p.DriftSpeed} minimum).",
        _                     => $"{p.DriftSpeed} drift.",
    };

    private static string Describe(StageProfile p)
    {
        var lit = p.Fixtures
            .Where(kv => kv.Value.Enabled)
            .Select(kv => $"{kv.Key} {Band(kv.Value)}")
            .ToList();

        string fixtures = lit.Count == 0 ? "Nothing lit" : $"Lights {Join(lit)}";
        return $"{DescribeGap} {fixtures}.";
    }

    /// <summary>
    /// A fixture's intensity envelope as prose: "at 22–30%", or "at 40%" when the band is a single
    /// value. Named because in this room the band *is* the profile's character — Specs.Reference/05-Rig.md
    /// records that a few fixtures at high output overpower the room, so a stage description that
    /// listed which fixtures are lit without saying how hard would omit the part that matters most.
    /// </summary>
    private static string Band(StageFixtureRules rules)
    {
        int lo = Percent(Math.Min(rules.MinIntensity, rules.MaxIntensity));
        int hi = Percent(Math.Max(rules.MinIntensity, rules.MaxIntensity));
        return lo == hi ? $"at {lo}%" : $"at {lo}–{hi}%";
    }

    private static string Describe(MotionProfile p)
    {
        var moves = new List<string>();

        if (p.WashChoreography is { } washes)
            moves.Add($"{Spaced(washes.Pattern).ToLowerInvariant()} across {washes.Fixtures.Count} wash(es)");

        foreach (var scope in new[] { FixtureGroup.Spiders, FixtureGroup.Curtain })
        {
            if (p.SpiderMovement?.TryGetValue(scope, out var m) == true)
                moves.Add(Describe(scope, m));

            if (p.SpiderLensAnimation?.TryGetValue(scope, out var a) == true)
                moves.Add(a.Global is not null && scope == FixtureGroup.Spiders
                    ? $"{ScopeName(scope)} global lens choreography over {a.Global.Order.Count} lens(es)"
                    : $"{ScopeName(scope)} {a.Pattern.ToString().ToLowerInvariant()} lens animation");
        }

        if (p.SpiderChoreography is { } choreo)
            moves.Add($"Spider L/R multi-stage choreography ({(choreo.Families.Count == 0 ? "all" : choreo.Families.Count.ToString())} pattern famil{(choreo.Families.Count == 1 ? "y" : "ies")}, {choreo.DensityMin}–{choreo.DensityMax} lenses)");

        if (p.PixelBar is { } bar)
            moves.Add(Describe(bar));

        foreach (var m in p.Modulation ?? [])
            moves.Add(Describe(m));

        string motion = moves.Count == 0
            ? "Static — no chase, sweep or modulation"
            : Capitalise(Join(moves));

        return $"{DescribeGap} {motion}.";
    }

    private static string Describe(PixelBarSettings s)
    {
        var b = s.Base;
        string bas = b.Source switch
        {
            PixelBarBaseSource.Off      => "dark",
            PixelBarBaseSource.Solid    => "solid",
            _ => (b.RoleC is null ? "two-colour gradient" : "three-colour gradient")
                 + (b.DriftSeconds > 0f ? $" drifting {b.DriftSeconds:0.#} s" : ""),
        };

        string text = $"Pixel Bar {bas} base";
        if (s.Animation is { } a)
        {
            string look = PixelBarPresets.All.FirstOrDefault(p => PixelBarPatterns.Normalize(p.Animation).Equals(PixelBarPatterns.Normalize(a with
            {
                Colour = p.Animation.Colour, Strength = p.Animation.Strength, Motion = p.Animation.Motion,
                Timing = p.Animation.Timing, StepBeats = p.Animation.StepBeats, StepBars = p.Animation.StepBars,
                StepSeconds = p.Animation.StepSeconds,
            })))?.Name.ToLowerInvariant() ?? "custom";
            text += $", animated by {look}";
        }
        return text;
    }

    private static string Describe(IntensityModulation m)
    {
        string who = m.FixtureNames.Count == 0 ? "all lit fixtures" : string.Join(", ", m.FixtureNames);
        string kind = m.Kind switch
        {
            ModulationKind.MusicReactive => $"{m.Source.ToString().ToLowerInvariant()}-reactive intensity",
            ModulationKind.RiseAndHold   => "rise-and-hold intensity",
            ModulationKind.Suppression   => "suppression",
            _                            => $"{m.Kind.ToString().ToLowerInvariant()} intensity",
        };
        return $"{kind} on {who}";
    }

    private static string ScopeName(string scope) =>
        scope == FixtureGroup.Curtain ? "Spider C" : "SL/SR";

    private static string Describe(string scope, SpiderMovementSettings m) => m.Mode switch
    {
        SpiderMovementMode.Fixed =>
            $"{ScopeName(scope)} fixed tilt ({Plain(m.FixedTiltA)}/{Plain(m.FixedTiltB)})",
        SpiderMovementMode.BeatStepped =>
            $"{ScopeName(scope)} beat-stepped arms, {(int)m.StepBeats} beat(s) a step"
                + (m.Grouping == ArmGrouping.AllFour ? "" : $", {m.Grouping.ToString().ToLowerInvariant()} pairs {m.Relationship.ToString().ToLowerInvariant()}"),
        _ =>
            $"{ScopeName(scope)} {m.Speed.ToString().ToLowerInvariant()} spider sweep, "
                + $"{Plain(m.SweepRange)}° around {Plain(m.BaseAngle)}°",
    };

    private static string Describe(TransitionProfile p)
    {
        // A profile with its own Stage cadence schedules Color with the fields above it and Stage apart.
        string stage = p.StageCadence is { } s
            ? $" Stage: {Trigger(s.Mode, s.Timer, s.Music)}. {Plain(s.BlendDuration)}s blend."
            : "";
        string color = p.StageCadence is null ? "" : "Color: ";

        return $"{DescribeGap} {color}{Trigger(p.Mode, p.Timer, p.Music)}. {Plain(p.BlendDuration)}s blend.{stage}";
    }

    private static string Trigger(TransitionTriggerMode mode, TimerSettings? timer, MusicSettings? music) => mode switch
    {
        TransitionTriggerMode.Timer =>
            timer is { } t ? $"Timer {Plain(t.MinSeconds)}–{Plain(t.MaxSeconds)}s" : "Timer",
        TransitionTriggerMode.Music =>
            music is { } m ? $"Music on {m.Triggers}, {Spaced(m.Quantization).ToLowerInvariant()}" : "Music",
        _ => "Manual only",
    };

    // Baseline laser content is the only thing an EffectsProfile carries now that the two re-trigger
    // cooldowns are gone, so a profile authoring neither laser has nothing mechanical to state — hence
    // the explicit sentence rather than a bare DescribeGap with a dangling full stop.
    private static string Describe(EffectsProfile p)
    {
        string lasers = $"{DescribeLaser("Front", p.FrontLaser)}{DescribeLaser("Back", p.BackLaser)}";
        if (lasers.Length == 0) lasers = " No baseline laser authored.";

        return $"{DescribeGap}{lasers}";
    }

    private static string DescribeLaser(string slot, LaserBehavior? behavior)
    {
        if (behavior is not { } l) return "";

        string banks = l.BankB is null ? "" : ", two banks";
        return $" {slot} laser: {Spaced(l.BankA.Mode).ToLowerInvariant()}{banks}.";
    }

    private static string Describe(UvProfile p)
    {
        string fixtures = p.FixtureNames.Count == 0 ? "no washes" : Join(p.FixtureNames.ToList());
        string darken   = p.DarkenSpotAndSpiders ? " Spot and Spiders go dark." : "";
        return $"{DescribeGap} UV on {fixtures} at {Percent(p.Intensity)}%.{darken}";
    }

    private static string Describe(StrobeProfile p) =>
        $"{DescribeGap} {Spaced(p.Color)} at {Percent(p.Speed)}% speed, {Plain(p.Duration)}s burst.";

    private static string Describe(AtmosphereProfile p) =>
        $"{DescribeGap} Pump {Percent(p.Pump)}%, fan {Percent(p.Fan)}%.";

    // ── Formatting helpers ───────────────────────────────────────────────────

    /// <summary>An emitted C# float literal. Invariant — this is source text, not display text.</summary>
    private static string Literal(float value) => value.ToString(LiteralFormat, CultureInfo.InvariantCulture);

    /// <summary>A normalised [0..1] level in prose, where two decimals read as a level: "Saturation 0.70".</summary>
    private static string Level(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>A physical quantity in prose — seconds and degrees, where "20–45s" beats "20.00–45.00s".</summary>
    private static string Plain(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>A normalised [0..1] level as whole percent, for prose that reads as a dimmer setting.</summary>
    private static int Percent(float value) => (int)MathF.Round(Math.Clamp(value, 0f, 1f) * 100f);

    private static string Quote(string value) =>
        $"\"{value.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    /// <summary>"SplitComplementary" → "Split complementary".</summary>
    private static string Spaced(Enum value)
    {
        string name = value.ToString();
        var    sb   = new StringBuilder(name.Length + 4);

        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
            {
                sb.Append(' ').Append(char.ToLowerInvariant(name[i]));
                continue;
            }
            sb.Append(name[i]);
        }

        return sb.ToString();
    }

    private static string Join(List<string> parts) => parts.Count switch
    {
        1 => parts[0],
        2 => $"{parts[0]} and {parts[1]}",
        _ => $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}",
    };

    private static string Capitalise(string value) =>
        value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..];
}
