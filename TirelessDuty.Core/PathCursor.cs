namespace TirelessDuty.Core;

/// <summary>How a run is played, which decides about the steps that count.</summary>
public sealed record RunStyle(bool Unsynced, bool WallToWall, bool Loot)
{
    /// <summary>Leaves the coffers on the way alone.</summary>
    public bool OnlyBossLoot { get; init; }

    /// <summary>Goes this far off the way for a coffer. Zero only opens those that the path knows.</summary>
    public float LootWithin { get; init; }

    /// <summary>How long the coffer of a boss may take to show up.</summary>
    public TimeSpan LootPatience { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Someone who walks but doesn't get anywhere for this long is stuck. Zero never thinks so.</summary>
    public TimeSpan StandsStill { get; init; }

    /// <summary>How many steps to go back when there is no way on.</summary>
    public int ReturnSteps { get; init; }
}

/// <summary>Goes through a path, one step at a time.</summary>
public sealed class PathCursor(DutyPath path, RunStyle style)
{
    public DutyPath Path => path;

    public RunStyle Style => style;

    public int Index { get; private set; }

    public bool IsDone => this.Index >= path.Steps.Count;

    /// <summary>For the player: the steps of this run only, without notes and what is for other runs.</summary>
    public (int Number, int Count) Progress
    {
        get
        {
            var (number, count) = (0, 0);
            for (var i = 0; i < path.Steps.Count; i++)
            {
                if (!this.Counts(path.Steps[i]))
                    continue;
                count++;
                if (i <= this.Index)
                    number++;
            }

            return (Math.Max(number, Math.Min(count, 1)), count);
        }
    }

    /// <summary>The step to do now. Goes past the ones that don't count for this run. Null at the end.</summary>
    public PathStep? Arrive(IPathWorld world)
    {
        while (!this.IsDone)
        {
            var step = path.Steps[this.Index];
            if (this.Counts(step) && step.When?.Holds(world) != false)
                return step;
            this.Index++;
        }

        return null;
    }

    public void Advance() => this.Index = Math.Min(this.Index + 1, path.Steps.Count);

    /// <summary>"-2" and "+3" count from the current step, "12" is a step of the path. Returns false for anything else.</summary>
    public bool Jump(string? target)
    {
        if (string.IsNullOrWhiteSpace(target) || !int.TryParse(target.Trim(), out var number))
            return false;
        var next = target.Trim()[0] is '+' or '-' ? this.Index + number : number;
        this.Index = Math.Clamp(next, 0, path.Steps.Count);
        return true;
    }

    /// <summary>
    /// Goes back to where a run continues after everyone was sent to the entrance: the last checkpoint or the way after the last boss,
    /// whichever comes later. A boss stays the goal when there is no checkpoint after the one before it, because the shortcut leads to its arena.
    /// </summary>
    public void ReturnFromDeath()
    {
        var from = Math.Min(this.Index, path.Steps.Count - 1);
        var atBoss = from >= 0 && path.Steps[from].Kind == StepKind.Boss;
        for (var i = atBoss ? from - 1 : from; i >= 0; i--)
        {
            if (!this.Counts(path.Steps[i]) || path.Steps[i].Kind is not (StepKind.Checkpoint or StepKind.Boss))
                continue;
            if (path.Steps[i].Kind == StepKind.Checkpoint)
                this.Index = i;
            else if (!atBoss)
                this.Index = i + 1;
            return;
        }

        if (!atBoss)
            this.Index = 0;
    }

    private bool Counts(PathStep step) =>
        step.Kind != StepKind.Note &&
        (!step.Scope.HasFlag(StepScope.Synced) || !style.Unsynced) &&
        (!step.Scope.HasFlag(StepScope.Unsynced) || style.Unsynced) &&
        (!step.Scope.HasFlag(StepScope.WallToWall) || style.WallToWall) &&
        (!step.Scope.HasFlag(StepScope.Loot) || style is { Loot: true, OnlyBossLoot: false });
}
