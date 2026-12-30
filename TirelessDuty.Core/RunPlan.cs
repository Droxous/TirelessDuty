namespace TirelessDuty.Core;

/// <summary>When to stop by itself. Zero switches a rule off.</summary>
public sealed class StopRules
{
    public int Level { get; set; }

    public int Minutes { get; set; }

    public int Failures { get; set; } = 2;

    public int FreeSlots { get; set; } = 5;

    /// <summary>Starts over after the last entry.</summary>
    public bool Repeat { get; set; }

    /// <summary>For a plan that starts over.</summary>
    public int Runs { get; set; }
}

public sealed record PlanFacts(DateTime Now, int Level, int FreeSlots, Func<byte, bool> HasBonus);

/// <summary>What comes next. Without an entry the plan is over, for the reason given.</summary>
public readonly record struct PlanChoice(PlanEntry? Entry, string Reason);

/// <summary>Goes through a list of duties and roulettes.</summary>
public sealed class RunPlan(IReadOnlyList<PlanEntry> entries, StopRules rules, DateTime started)
{
    private readonly int[] left = [.. entries.Select(x => Math.Max(x.Runs, 1))];
    private readonly bool[] skipped = new bool[entries.Count];
    private int current;
    private int failuresInARow;

    public int Completed { get; private set; }

    public int Failed { get; private set; }

    public IReadOnlyList<PlanEntry> Entries => entries;

    public int RunsLeft(int index) => this.left[index];

    public PlanChoice Next(PlanFacts facts)
    {
        if (entries.Count == 0)
            return Stop("There is nothing on the list.");
        if (rules.Failures > 0 && this.failuresInARow >= rules.Failures)
            return Stop($"{this.failuresInARow} runs in a row didn't work.");
        if (rules.Runs > 0 && rules.Repeat && this.Completed >= rules.Runs)
            return Stop($"All {rules.Runs} runs are done.");
        if (rules.Level > 0 && facts.Level >= rules.Level)
            return Stop($"You reached level {facts.Level}.");
        if (rules.Minutes > 0 && facts.Now - started >= TimeSpan.FromMinutes(rules.Minutes))
            return Stop("The time is up.");
        if (rules.FreeSlots > 0 && facts.FreeSlots < rules.FreeSlots)
            return Stop($"The bags have only {facts.FreeSlots} free slots.");

        // Twice, so that a list that starts over is looked at from the beginning too.
        for (var round = 0; round < 2; round++)
        {
            for (; this.current < entries.Count; this.current++)
            {
                var entry = entries[this.current];
                if (this.left[this.current] > 0 && !this.skipped[this.current] && !this.IsDone(entry, facts))
                    return new PlanChoice(entry, "");
            }

            if (!rules.Repeat)
                break;
            this.current = 0;
            for (var i = 0; i < entries.Count; i++)
                this.left[i] = Math.Max(entries[i].Runs, 1);
        }

        return Stop(this.skipped.Contains(true) ? "Nothing on the list is left that works." :
            this.Completed > 0 ? "Everything on the list is done." :
            entries.All(x => x.IsRoulette) ? "Today's bonuses are already earned." : "Everything on the list is already reached.");
    }

    /// <summary>Goes on with the next entry, because this one has nothing left to do.</summary>
    public void Complete()
    {
        if (this.current < this.left.Length)
            this.left[this.current] = 0;
    }

    /// <summary>The game doesn't let the player in, and asking again won't change that.</summary>
    public void Skip()
    {
        this.Failed++;
        if (this.current < this.skipped.Length)
            this.skipped[this.current] = true;
    }

    public void Finish(bool success)
    {
        if (success)
        {
            this.Completed++;
            this.failuresInARow = 0;
            // Leveling ends with the level, and not with a number of runs.
            if (this.current < this.left.Length && entries[this.current] is not { IsLeveling: true, UntilLevel: > 0 })
                this.left[this.current]--;
        }
        else
        {
            this.Failed++;
            this.failuresInARow++;
        }
    }

    private bool IsDone(PlanEntry entry, PlanFacts facts) =>
        entry is { IsRoulette: true, OnlyForBonus: true } && !facts.HasBonus((byte)entry.Id) ||
        // After a change of the gearset the level is another one, so that is looked at once the character wears it.
        entry is { IsLeveling: true, UntilLevel: > 0, Gearset: 0 } && facts.Level >= entry.UntilLevel;

    private static PlanChoice Stop(string reason) => new(null, reason);
}
