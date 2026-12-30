using System.Globalization;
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

    /// <summary>Accepts or refuses the reward of a finished quest or lesson.</summary>
    AnswerReward,

    /// <summary>Walks in a straight line to a point and jumps on the way, after some milliseconds.</summary>
    JumpTo,

    /// <summary>Uses an action of the game, such as "Action" "7559".</summary>
    UseAction,

    /// <summary>Turns character and camera to a point.</summary>
    Face,

    /// <summary>Votes for a way in a variant dungeon.</summary>
    Vote,

    /// <summary>Puts a spell into the blue mage's set, or takes it out. "off" "92" is number 92 in the book.</summary>
    BlueSpell,

    /// <summary>Whether the boss plugin uses what it knows about one boss.</summary>
    BossModule,

    /// <summary>Marks enemies one after the other, such as "ignore1" "attack1".</summary>
    Mark,

    /// <summary>Remembers which of some objects is there. "5:7" means that 5 was there, and that a later step uses 7.</summary>
    Remember,

    /// <summary>Gets into a machine and shoots with it until the step comes again with "off".</summary>
    Shoot,

    /// <summary>Goes back a step until some friends have all their health.</summary>
    Tend,

    /// <summary>Stays with someone who may not be attacked, until they are gone.</summary>
    Outlast,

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

    /// <summary>For an object that asks something: "no", or the number of an answer. Without it the answer is yes.</summary>
    public string? Answer { get; init; }

    public string Note { get; init; } = "";

    public string? Arg(int index) => index < this.Args.Count && !string.IsNullOrWhiteSpace(this.Args[index]) ? this.Args[index].Trim() : null;

    public bool IsOn => this.Arg(0) is { } arg && (arg.Equals("on", StringComparison.OrdinalIgnoreCase) || arg.Equals("true", StringComparison.OrdinalIgnoreCase));

    /// <summary>For a walk without the map, for example over an edge or into a lift.</summary>
    public const string Straight = "straight";

    public bool IsStraight => this.Kind == StepKind.Move && this.Arg(0) == Straight;

    /// <summary>"1.5, 2, -3" as a point, or null.</summary>
    public static Vector3? ParsePoint(string? text)
    {
        var parts = text?.Split(',');
        return parts is { Length: 3 } && Parse(parts[0]) is { } x && Parse(parts[1]) is { } y && Parse(parts[2]) is { } z ? new Vector3(x, y, z) : null;
        static float? Parse(string part) => float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    public int Number(int fallback) => int.TryParse(this.Arg(0), out var number) ? number : fallback;
}

public sealed record DutyPath(uint TerritoryId, string Name, IReadOnlyList<PathStep> Steps)
{
    /// <summary>Steps that can't be done, each only once.</summary>
    public IReadOnlyList<string> Problems { get; init; } = [];

    public bool IsRunnable => this.Problems.Count == 0 && this.Steps.Any(x => x.Kind is not StepKind.Note);
}
