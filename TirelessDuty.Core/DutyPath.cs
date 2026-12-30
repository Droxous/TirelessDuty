using System.Numerics;

namespace TirelessDuty.Core;

public enum StepKind
{
    /// <summary>Only for people who read the path.</summary>
    Note,
    Move,
    Wait,
    WaitFor,
    StopForCombat,
    Interact,
    Treasure,
    Boss,
    KillInRange,

    /// <summary>Where to go on after a death.</summary>
    Checkpoint,
    Rotation,

    /// <summary>Whether the boss plugin may move the character.</summary>
    Dodging,
    GoToStep,
    Command,
    AnswerYesNo,
    PickOption,
    Jump,
    WalkForward,
    Attack,
    Target,

    /// <summary>A step from another plugin's path that this one can't do.</summary>
    Unsupported,
}

/// <summary>Limits a step to some runs. Without any it always counts.</summary>
[Flags]
public enum StepScope
{
    Always = 0,
    Synced = 1,
    Unsynced = 2,
    WallToWall = 4,
    Loot = 8,
}

public sealed record PathStep(StepKind Kind)
{
    /// <summary>Where to walk before the step starts.</summary>
    public Vector3? At { get; init; }

    public IReadOnlyList<string> Args { get; init; } = [];

    public StepScope Scope { get; init; }

    /// <summary>The step is left out when this doesn't hold on arrival at it.</summary>
    public Condition? When { get; init; }

    /// <summary>The step ends early once this no longer holds.</summary>
    public Condition? While { get; init; }

    /// <summary>The step starts over until this holds.</summary>
    public Condition? Until { get; init; }

    public string Note { get; init; } = "";

    public string? Arg(int index) => index < this.Args.Count && !string.IsNullOrWhiteSpace(this.Args[index]) ? this.Args[index].Trim() : null;

    public bool IsOn => this.Arg(0) is { } arg && (arg.Equals("on", StringComparison.OrdinalIgnoreCase) || arg.Equals("true", StringComparison.OrdinalIgnoreCase));

    public int Number(int fallback) => int.TryParse(this.Arg(0), out var number) ? number : fallback;
}

public sealed record DutyPath(uint TerritoryId, string Name, IReadOnlyList<PathStep> Steps)
{
    /// <summary>Steps that can't be done, each only once.</summary>
    public IReadOnlyList<string> Problems { get; init; } = [];

    public bool IsRunnable => this.Problems.Count == 0 && this.Steps.Any(x => x.Kind is not StepKind.Note);
}
