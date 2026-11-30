namespace Aurora.Show;

/// <summary>
/// Checks a <see cref="Character"/> once, when its Vibe is activated — never on a tick. Returns every problem found; an empty list means the
/// Character is safe to hand to a <see cref="Conductor"/>. An invalid Character is not repaired: the Vibe simply runs without one.
/// </summary>
internal static class CharacterValidator
{
    private const float MaxPhaseSeconds = 600f;
    private const float Epsilon = 1e-6f;

    internal static IReadOnlyList<string> Validate(Character? character, VibeDefinition vibe)
    {
        var errors = new List<string>();
        if (character is null) { errors.Add("Character is null."); return errors; }
        if (character.Home is null) { errors.Add("Home composition is missing."); return errors; }
        if (character.Compositions is null) { errors.Add("Compositions list is missing."); return errors; }

        var all = new List<Composition> { character.Home };
        all.AddRange(character.Compositions);

        // Identity ---------------------------------------------------------
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in all)
        {
            if (c is null) { errors.Add("A composition is null."); return errors; }
            if (string.IsNullOrWhiteSpace(c.Id)) errors.Add("A composition has an empty Id.");
            else if (!ids.Add(c.Id)) errors.Add($"Duplicate composition Id '{c.Id}'.");
        }

        // What it executes -----------------------------------------------
        if (!character.Executes.HasFlag(ConductorEngines.Motion)) errors.Add("Executes must include Motion.");
        if (character.Executes.HasFlag(ConductorEngines.Transition)) errors.Add("Transition composition changes cannot be executed yet (Executes may combine Motion, Stage and Color).");

        // Per-composition numbers -----------------------------------------
        foreach (var c in all)
        {
            string who = $"'{c.Id}'";
            if (c.Dwell is null || !Finite(c.Dwell.MinSeconds) || !Finite(c.Dwell.MaxSeconds) || c.Dwell.MinSeconds < 0.5f || c.Dwell.MaxSeconds < c.Dwell.MinSeconds || c.Dwell.MaxSeconds > 3600f)
                errors.Add($"{who}: dwell must satisfy 0.5 ≤ min ≤ max ≤ 3600 seconds.");
            if (!Finite(c.Weight) || c.Weight < 0f) errors.Add($"{who}: weight must be finite and not negative.");
            if (!Finite(c.EntrySeconds) || c.EntrySeconds < 0f || c.EntrySeconds > MaxPhaseSeconds) errors.Add($"{who}: entry must be 0..{MaxPhaseSeconds:0} seconds.");
            if (!Finite(c.ExitSeconds) || c.ExitSeconds < 0f || c.ExitSeconds > MaxPhaseSeconds) errors.Add($"{who}: exit must be 0..{MaxPhaseSeconds:0} seconds.");
            if (c.Successors is { } s)
            {
                if (s.Count == 0) errors.Add($"{who}: an empty successor list would strand the Conductor (use null for 'any').");
                foreach (var id in s)
                    if (!ids.Contains(id ?? "")) errors.Add($"{who}: successor '{id}' is not a composition of this Character.");
            }
        }

        // Preferences -------------------------------------------------------
        var p = character.Preferences;
        if (p is null) errors.Add("Preferences are missing.");
        else
        {
            if (!Finite(p.RestMinSeconds) || !Finite(p.RestMaxSeconds) || p.RestMinSeconds < 0f || p.RestMaxSeconds < p.RestMinSeconds || p.RestMaxSeconds > MaxPhaseSeconds)
                errors.Add($"Rest must satisfy 0 ≤ min ≤ max ≤ {MaxPhaseSeconds:0} seconds.");
            if (!Finite(p.HomeWeightBoost) || p.HomeWeightBoost < 0f) errors.Add("HomeWeightBoost must be finite and not negative.");
            if (p.MaxAwayCompositions < 0) errors.Add("MaxAwayCompositions must not be negative.");
            if (p.HistoryDepth is < 0 or > 8) errors.Add("HistoryDepth must be 0..8.");
            if (!Finite(p.RecencyPenalty) || p.RecencyPenalty is < 0f or > 1f) errors.Add("RecencyPenalty must be 0..1.");
            if (!Finite(p.AlignmentGraceSeconds) || p.AlignmentGraceSeconds is < 0f or > 60f) errors.Add("AlignmentGraceSeconds must be 0..60.");
            if (!Finite(p.LookWaitSeconds) || p.LookWaitSeconds is < 10f or > 3600f) errors.Add("LookWaitSeconds must be 10..3600.");
            if (!Finite(p.NaturalWaitSeconds) || p.NaturalWaitSeconds is < 0f or > 3600f) errors.Add("NaturalWaitSeconds must be 0..3600.");
        }

        // Variants against Home -------------------------------------------
        var homeStage      = character.Home.Stage ?? vibe.Stage;
        var homeTransition = character.Home.Transition ?? vibe.Transition;
        foreach (var c in character.Compositions)
        {
            if (c.Stage is { } stage && homeStage is not null) CheckStage(c.Id, stage, homeStage, errors);
            if (c.Transition is { } t && homeTransition is not null && (t.StageCadence is null) != (homeTransition.StageCadence is null))
                errors.Add($"'{c.Id}': a Transition variant must keep Home's Color/Stage clock linkage (Home is {(homeTransition.StageCadence is null ? "linked" : "separate")}).");
        }

        // Selection must never deadlock -------------------------------------
        if (errors.Count == 0) CheckGraph(character, all, errors);
        return errors;
    }

    private static void CheckStage(string id, StageProfile variant, StageProfile home, List<string> errors)
    {
        foreach (var (name, rules) in variant.Fixtures)
        {
            if (!rules.Enabled) continue;
            if (!home.Fixtures.TryGetValue(name, out var h) || !h.Enabled)
            {
                errors.Add($"'{id}': Stage variant lights '{name}', which Home's Stage does not.");
                continue;
            }
            if (rules.Ceiling > h.Ceiling + Epsilon) errors.Add($"'{id}': Stage variant ceiling for '{name}' ({rules.Ceiling:0.##}) exceeds Home's ({h.Ceiling:0.##}).");
            if (rules.MaxIntensity > h.MaxIntensity + Epsilon) errors.Add($"'{id}': Stage variant maximum for '{name}' ({rules.MaxIntensity:0.##}) exceeds Home's ({h.MaxIntensity:0.##}).");
        }
    }

    /// <summary>Everything reachable from Home must always have somewhere to go, and at least one other composition must be reachable.</summary>
    private static void CheckGraph(Character character, List<Composition> all, List<string> errors)
    {
        var byId = all.ToDictionary(c => c.Id, StringComparer.Ordinal);
        IEnumerable<Composition> Successors(Composition c) => c.Successors is null ? all : c.Successors.Select(id => byId[id]);

        var seen = new HashSet<string>(StringComparer.Ordinal) { character.Home.Id };
        var queue = new Queue<Composition>();
        queue.Enqueue(character.Home);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            var next = Successors(c).ToList();
            if (!next.Any(n => n.Weight > 0f))
                errors.Add($"'{c.Id}': none of its successors has a positive weight, so selection could never leave it.");
            foreach (var n in next)
                if (n.Weight > 0f && seen.Add(n.Id)) queue.Enqueue(n);
        }

        if (!seen.Any(id => id != character.Home.Id))
            errors.Add("No composition other than Home is reachable from Home.");
    }

    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
}
