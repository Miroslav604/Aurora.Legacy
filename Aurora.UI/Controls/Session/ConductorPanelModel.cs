using Aurora.Show;

namespace Aurora.UI.Controls.Session;

/// <summary>What the Conductor strip shows as its overall mode.</summary>
internal enum ConductorMode { NoCharacter, Auto, Held, Suspended, Faulted, Invalid }

/// <summary>
/// Everything the Conductor strip displays and enables, derived from a <see cref="ShowStatus"/> and the operator's selection — and from
/// nothing else. No clock, no simulation: the strip shows what the Show reports it did. A record so the strip can compare successive
/// states and repaint only when something changed.
/// </summary>
internal sealed record ConductorPanelState
{
    internal ConductorMode Mode { get; init; }

    /// <summary>The short badge: AUTO, HELD, SUSPENDED, FAULT, INVALID, or NO CHARACTER.</summary>
    internal string Badge { get; init; } = "";

    /// <summary>The Character being developed, or what to say when there is none.</summary>
    internal string Character { get; init; } = "";

    /// <summary>The current composition, with "· Home" when it is Home. Empty with no Character.</summary>
    internal string Composition { get; init; } = "";

    /// <summary>One line on the lifecycle: "Developing · 0:23 left", "Fading out → wave", or the reason for suspension or a fault.</summary>
    internal string Detail { get; init; } = "";

    /// <summary>Gesture presence, 0..1, for the thin bar. 1 when there is nothing to show.</summary>
    internal float Presence { get; init; } = 1f;

    internal bool HoldOn  { get; init; }
    internal bool CanHold { get; init; }
    internal bool CanNext { get; init; }
    /// <summary>Why Next is unavailable (or what it will do), for its tooltip.</summary>
    internal string NextHint { get; init; } = "";
    internal bool CanAuto { get; init; }
    /// <summary>"Auto" to release a Hold; "Resume" to clear the creative overrides that suspend the Conductor.</summary>
    internal string AutoLabel { get; init; } = "Auto";
    internal string AutoHint  { get; init; } = "";

    /// <summary>A plain caveat shown under the detail line when the editors would otherwise mislead: the Character is running its own Stage or Color, and the editors show the Vibe's.</summary>
    internal string Notice { get; init; } = "";

    /// <summary>Secondary diagnostics for a tooltip: recent compositions, last selection reason, planned profiles.</summary>
    internal string Diagnostics { get; init; } = "";
}

internal static class ConductorPanelModel
{
    internal static ConductorPanelState From(ShowStatus status, Character? selected, ProfileOverrides? overrides)
    {
        var d = status.Conductor;
        if (d is null)
        {
            return new ConductorPanelState
            {
                Mode = ConductorMode.NoCharacter, Badge = "NO CHARACTER",
                Character = "Vibe default", Detail = "This Vibe has no Character; pick one to develop it.",
                NextHint = "No Character", AutoLabel = "Auto", AutoHint = "No Character",
            };
        }

        string name = d.Character ?? selected?.Name ?? "Character";

        switch (d.State)
        {
            case ConductorState.Invalid:
                return new ConductorPanelState
                {
                    Mode = ConductorMode.Invalid, Badge = "INVALID", Character = name, Detail = "Not used: " + d.Message,
                    NextHint = "Invalid Character", AutoHint = "Invalid Character — the Vibe runs as if it had none.",
                };

            case ConductorState.Faulted:
                return new ConductorPanelState
                {
                    Mode = ConductorMode.Faulted, Badge = "FAULT", Character = name, Detail = "Stopped: " + d.Message + " (re-select, or change Vibe, to restart)",
                    NextHint = "Conductor stopped", AutoHint = "The Conductor stopped; the Vibe runs on its own profiles.",
                };

            case ConductorState.Suspended:
            {
                string which = Which(overrides);
                return new ConductorPanelState
                {
                    Mode = ConductorMode.Suspended, Badge = "SUSPENDED", Character = name,
                    Composition = Comp(d), Detail = $"Paused by {which} — the Conductor yields while any of these is tuned",
                    Presence = 1f, HoldOn = d.Held, CanHold = false, NextHint = "Suspended by an override",
                    CanAuto = true, AutoLabel = "Resume", AutoHint = $"Clear the {which} override(s) and resume from Home. Effects and the Character stay.",
                    Diagnostics = Diagnostics(d),
                };
            }
        }

        bool held = d.Held;
        bool develop = d.State == ConductorState.Develop;
        return new ConductorPanelState
        {
            Mode = held ? ConductorMode.Held : ConductorMode.Auto,
            Badge = held ? "HELD" : "AUTO",
            Character = name,
            Composition = Comp(d),
            Detail = Lifecycle(d, held),
            Presence = d.Presence,
            HoldOn = held, CanHold = true,
            CanNext = develop,
            NextHint = develop ? (held ? "Move to the next composition now. Hold stays on." : "Move to the next composition now.") : "A transition is under way",
            CanAuto = held, AutoLabel = "Auto", AutoHint = held ? "Release Hold and return to autonomous development." : "Already autonomous.",
            Diagnostics = Diagnostics(d),
            Notice = NoticeFor(d),
        };
    }

    private static string Comp(ConductorDiagnostics d) => d.AtHome ? $"{d.ActiveComposition} · Home" : d.ActiveComposition ?? "";

    private static string Lifecycle(ConductorDiagnostics d, bool held) => d.State switch
    {
        ConductorState.Develop when held       => "Held — dwell frozen",
        ConductorState.Develop when d.AwaitingBoundary => "Waiting for the music",
        ConductorState.Develop                 => $"Developing · {Clock(d.RemainingDwellSeconds)} left",
        ConductorState.Exit                    => $"Fading out → {d.PendingComposition}",
        ConductorState.Rest                    => Resting(d),
        ConductorState.Enter                   => $"Fading in · {d.ActiveComposition}",
        _                                      => "",
    };

    /// <summary>Rest, told in the Show's own steps: the gesture is not yet in, either because the rest is running or because a look it needs is not on stage.</summary>
    private static string Resting(ConductorDiagnostics d)
    {
        string next = d.ActiveComposition ?? "";
        string engines = Engines(d.AwaitingLooks);
        string eta = d.LookEstimateSeconds is { } s ? $" (~{Clock(s)})" : "";
        // A look change the Conductor asked for is told as such; otherwise it is the layer's own blend being waited for, with its estimate when one is known.
        string requested = d.LookRequested && d.AwaitingLooks != ConductorEngines.None ? $" · {engines} look change requested" : "";

        return d.Establishment switch
        {
            CompositionEstablishment.Planned             when d.AwaitingLooks != ConductorEngines.None => $"Settling → {next} · waiting for the next {engines} look{eta}{requested}",
            CompositionEstablishment.LooksGenerated      => $"Settling → {next} · {engines} look ready, waiting for its blend{eta}{requested}",
            CompositionEstablishment.LooksBecomingActive => $"Settling → {next} · {engines} look blending in",
            _ when d.AwaitingLooks != ConductorEngines.None => $"Settling → {next} · waiting for the {engines} look",
            _ => $"Resting · {Clock(Math.Max(0f, d.PhaseDurationSeconds - d.PhaseElapsedSeconds))} → {next}",
        };
    }

    private static string Engines(ConductorEngines e) =>
        e.HasFlag(ConductorEngines.Stage) && e.HasFlag(ConductorEngines.Color) ? "Stage + Color"
        : e.HasFlag(ConductorEngines.Color) ? "Color" : "Stage";

    private static string NoticeFor(ConductorDiagnostics d)
    {
        bool stage = d.Executed.HasFlag(ConductorEngines.Stage), color = d.Executed.HasFlag(ConductorEngines.Color);
        if (!stage && !color) return "";
        string which = stage && color ? "Stage and Color" : stage ? "Stage" : "Color";
        return $"Runs its own {which} — the {which} editor{(stage && color ? "s show" : " shows")} the Vibe's.";
    }

    /// <summary>m:ss, rounded up so the display never shows 0:00 while time remains.</summary>
    internal static string Clock(float seconds)
    {
        int s = (int)Math.Ceiling(Math.Max(0f, seconds));
        return $"{s / 60}:{s % 60:00}";
    }

    private static string Which(ProfileOverrides? o)
    {
        var names = new List<string>(4);
        if (o?.Color      is not null) names.Add("Color");
        if (o?.Stage      is not null) names.Add("Stage");
        if (o?.Motion     is not null) names.Add("Motion");
        if (o?.Transition is not null) names.Add("Transition");
        return names.Count == 0 ? "an override" : string.Join(" + ", names);
    }

    private static string AppliedList(ConductorEngines e) => string.Join(" + ", new[]
    {
        e.HasFlag(ConductorEngines.Motion) ? "Motion" : null, e.HasFlag(ConductorEngines.Stage) ? "Stage" : null, e.HasFlag(ConductorEngines.Color) ? "Color" : null,
    }.Where(x => x is not null));

    private static string Diagnostics(ConductorDiagnostics d)
    {
        string history = string.Join(" → ", d.History);
        string plan = d.Planned is { } p ? $"Plan: {p.Color} / {p.Stage} / {p.Motion} / {p.Transition} (applied: {AppliedList(d.Executed)})" : "";
        string why = d.LastReason == SelectionReason.None ? "" : $"Last choice: {d.LastReason}{(d.LastByOperator ? " (Next)" : "")}";
        string onStage = d.OnStage is { } o ? $"On stage now: Color {o.Color ?? "-"} / Stage {o.Stage ?? "-"}" : "";
        string waiting = d.AwaitingLooks != ConductorEngines.None
            ? $"Waiting for: {Engines(d.AwaitingLooks)}{(d.LookEstimateSeconds is { } s ? $" (natural blend in ~{Clock(s)})" : "")}{(d.LookRequested ? ", look change requested" : "")}"
            : "";
        return string.Join(Environment.NewLine, new[] { $"Recent: {history}", why, plan, onStage, waiting }.Where(x => x.Length > 0));
    }
}
