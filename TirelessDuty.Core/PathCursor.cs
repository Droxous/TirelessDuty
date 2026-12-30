namespace TirelessDuty.Core;

/// <summary>How a run is played, which decides about the steps that count.</summary>
public sealed record RunStyle(bool Unsynced, bool WallToWall, bool Loot);

/// <summary>Goes through a path, one step at a time.</summary>
public sealed class PathCursor(DutyPath path, RunStyle style)
{
    public DutyPath Path => path;

    public int Index { get; private set; }

    public bool IsDone => this.Index >= path.Steps.Count;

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
    /// Goes back to where a run continues after everyone was sent to the entrance: the last checkpoint, or else the way
    /// after the last boss. A boss stays the goal, because the shortcut leads to its arena.
    /// </summary>
    public void ReturnFromDeath()
    {
        var from = Math.Min(this.Index, path.Steps.Count - 1);
        for (var i = from; i >= 0; i--)
        {
            if (path.Steps[i].Kind != StepKind.Checkpoint)
                continue;
            this.Index = i;
            return;
        }

        if (from >= 0 && path.Steps[from].Kind == StepKind.Boss)
            return;

        for (var i = from - 1; i >= 0; i--)
        {
            if (path.Steps[i].Kind != StepKind.Boss)
                continue;
            this.Index = i + 1;
            return;
        }

        this.Index = 0;
    }

    private bool Counts(PathStep step) =>
        step.Kind != StepKind.Note &&
        (!step.Scope.HasFlag(StepScope.Synced) || !style.Unsynced) &&
        (!step.Scope.HasFlag(StepScope.Unsynced) || style.Unsynced) &&
        (!step.Scope.HasFlag(StepScope.WallToWall) || style.WallToWall) &&
        (!step.Scope.HasFlag(StepScope.Loot) || style.Loot);
}
