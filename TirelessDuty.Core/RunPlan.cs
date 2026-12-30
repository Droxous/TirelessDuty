namespace TirelessDuty.Core;

/// <summary>When to stop by itself. Zero switches a rule off.</summary>
public sealed class StopRules
{
    public int Level { get; set; }

    public int Minutes { get; set; }

    public int Failures { get; set; } = 2;

    public int FreeSlots { get; set; } = 5;

    /// <summary>The average of what is worn.</summary>
    public int ItemLevel { get; set; }

    /// <summary>Stops once there is no rested experience left.</summary>
    public bool OnlyRested { get; set; }

    /// <summary>Stops once the bags hold this many of something.</summary>
    public List<ItemGoal> Items { get; set; } = [];

    /// <summary>Whether all of the items are needed, and not just one.</summary>
    public bool AllItems { get; set; }

    /// <summary>The blue magic to learn, by its row in the game's list.</summary>
    public List<uint> Spells { get; set; } = [];

    public bool AllSpells { get; set; } = true;

    /// <summary>Leaves duties out once everything that drops there is collected.</summary>
    public bool OnlyMissing { get; set; }

    /// <summary>Stops once this week's tomestones are earned.</summary>
    public bool WeeklyTomestones { get; set; }

    /// <summary>Starts over after the last entry.</summary>
    public bool Repeat { get; set; }

    /// <summary>For a plan that starts over.</summary>
    public int Runs { get; set; }
}

public sealed record ItemGoal(uint Id, int Count);

public sealed record PlanFacts(DateTime Now, int Level, int FreeSlots, Func<byte, bool> HasBonus)
{
    public int ItemLevel { get; init; }

    public bool IsRested { get; init; } = true;

    public bool HasWeeklyTomestones { get; init; }

    /// <summary>The level of the job of a gearset, or zero when there is none with this number.</summary>
    public Func<int, int> LevelOf { get; init; } = _ => 0;

    /// <summary>What the player's version of the game allows.</summary>
    public int MostLevel { get; init; } = int.MaxValue;

    /// <summary>For leveling with all jobs: whether one is left that can still grow.</summary>
    public Func<PlanEntry, bool> HasJobToLevel { get; init; } = _ => false;

    public Func<uint, int> CountItem { get; init; } = _ => 0;

    /// <summary>Whether what an item gives is already learned: a mount, a minion, a card and so on.</summary>
    public Func<uint, bool> HasLearned { get; init; } = _ => false;

    public Func<uint, bool> KnowsSpell { get; init; } = _ => false;

    /// <summary>Whether everything that drops in a duty is collected.</summary>
    public Func<uint, bool> IsCollected { get; init; } = _ => false;
}

/// <summary>What comes next. Without an entry the plan is over, for the reason given.</summary>
public readonly record struct PlanChoice(PlanEntry? Entry, string Reason)
{
    /// <summary>The plan isn't over. What is left didn't work just now, and is tried again at this time.</summary>
    public DateTime? Again { get; init; }

    public bool IsOver => this.Entry is null && this.Again is null;
}

/// <summary>Goes through a list of duties and roulettes.</summary>
public sealed class RunPlan(IReadOnlyList<PlanEntry> entries, StopRules rules, DateTime started)
{
    private readonly int[] left = [.. entries.Select(x => Math.Max(x.Runs, 1))];
    private readonly bool[] skipped = new bool[entries.Count];

    /// <summary>How often the way in failed, and when to try it again.</summary>
    private readonly (int Times, DateTime Until)[] aside = new (int, DateTime)[entries.Count];
    private int current;

    /// <summary>The one that came up first when several were asked for, or null when it is the current one.</summary>
    private int? playing;
    private int failuresInARow;
    private int failedLast;
    private string? gaveUp;

    public int Completed { get; private set; }

    public int Failed { get; private set; }

    public IReadOnlyList<PlanEntry> Entries => entries;

    /// <summary>The one whose turn it is, or null at the end.</summary>
    /// <summary>Without the parts of a longer one, such as the first ten floors of a deep dungeon.</summary>
    private int whole;

    public PlanEntry? Current => this.playing is { } other ? entries[other] : this.current < entries.Count ? entries[this.current] : null;

    public int RunsLeft(int index) => this.left[index];

    public PlanChoice Next(PlanFacts facts)
    {
        if (entries.Count == 0)
            return Stop("There is nothing on the list.");
        if (rules.Failures > 0 && this.failuresInARow >= rules.Failures)
        {
            // The rest of the list may still work.
            this.gaveUp = $"{this.failuresInARow} runs in a row didn't work.";
            this.failuresInARow = 0;
            this.skipped[this.failedLast] = true;
        }

        if (rules.Runs > 0 && rules.Repeat && this.whole >= rules.Runs)
            return Stop($"All {rules.Runs} runs are done.");
        if (rules.Minutes > 0 && facts.Now - started >= TimeSpan.FromMinutes(rules.Minutes))
            return Stop("The time is up.");
        if (rules.FreeSlots > 0 && facts.FreeSlots < rules.FreeSlots)
            return Stop($"The bags have only {facts.FreeSlots} free slots.");

        if (rules.ItemLevel > 0 && facts.ItemLevel >= rules.ItemLevel)
            return Stop($"You reached item level {facts.ItemLevel}.");
        if (rules.OnlyRested && !facts.IsRested)
            return Stop("There is no rested experience left.");
        if (rules.WeeklyTomestones && facts.HasWeeklyTomestones)
            return Stop("This week's tomestones are earned.");
        if (Reached(rules.Items, rules.AllItems, x => facts.CountItem(x.Id) >= x.Count))
            return Stop("You have the items you wanted.");
        if (Reached(rules.Spells, rules.AllSpells, facts.KnowsSpell))
            return Stop("You learned the spells you wanted.");

        // Twice, so that a list that starts over is looked at from the beginning too.
        for (var round = 0; round < 2; round++)
        {
            for (; this.current < entries.Count; this.current++)
            {
                var entry = entries[this.current];
                if (!this.IsLeft(this.current, facts) || this.aside[this.current].Until > facts.Now)
                    continue;
                // With all jobs each one has a level of its own.
                return rules.Level > 0 && !entry.AllJobs && facts.Level >= rules.Level
                    ? Stop($"You reached level {facts.Level}.")
                    : new PlanChoice(entry, "");
            }

            if (!rules.Repeat)
                break;
            this.current = 0;
            for (var i = 0; i < entries.Count; i++)
                this.left[i] = Math.Max(entries[i].Runs, 1);
        }

        var later = Enumerable.Range(0, entries.Count).Where(x => this.aside[x].Times > 0 && this.IsLeft(x, facts)).ToList();
        if (later.Count > 0)
        {
            var first = later.MinBy(x => this.aside[x].Until);
            if (this.aside[first].Until > facts.Now)
                return new PlanChoice(null, "") { Again = this.aside[first].Until };
            this.current = first;
            return new PlanChoice(entries[first], "");
        }

        return Stop(this.gaveUp is { } failed ? failed :
            this.skipped.Contains(true) ? "Nothing on the list is left that works." :
            this.Completed > 0 ? "Everything on the list is done." :
            entries.All(x => x.IsRoulette) ? "Today's bonuses are already earned." : "Everything on the list is already reached.");
    }

    /// <summary>How often the way in may fail before an entry is left out for good.</summary>
    private const int MostAside = 2;

    private static readonly TimeSpan AsideFor = TimeSpan.FromMinutes(5);

    /// <summary>The most duties that the game takes at once.</summary>
    private const int MostAtOnce = 5;

    /// <summary>The current entry and those that can be asked for along with it. Whichever comes up first is played.</summary>
    /// <param name="canQueue">What the game would say to it now.</param>
    public IReadOnlyList<int> Together(PlanFacts facts, Func<PlanEntry, bool> canQueue)
    {
        if (this.Current is not { } first)
            return [];
        if (!CanShare(first) || !canQueue(first))
            return [this.current];
        var ids = new HashSet<uint> { first.Id };
        return
        [
            this.current,
            .. Enumerable.Range(this.current + 1, entries.Count - this.current - 1)
                .Where(x => CanShare(entries[x]) && entries[x].Gearset == first.Gearset && this.left[x] > 0 && !this.skipped[x] && !this.IsDone(entries[x], facts) &&
                            canQueue(entries[x]) && ids.Add(entries[x].Id))
                .Take(MostAtOnce - 1),
        ];
    }

    /// <summary>This one came up, and gets the credit.</summary>
    public void Play(int index) => this.playing = index == this.current ? null : index;

    /// <summary>None of these came up.</summary>
    public void Skip(IEnumerable<int> several)
    {
        foreach (var index in several.Where(x => x != this.current))
            this.skipped[index] = true;
        this.Skip();
    }

    private static bool CanShare(PlanEntry entry) => entry is { Mode: EntryMode.Matched, IsRoulette: false, IsOpen: false };

    /// <summary>The game doesn't let the player in, and asking again won't change that.</summary>
    public void Skip()
    {
        this.Failed++;
        if (this.current < this.skipped.Length)
            this.skipped[this.current] = true;
    }

    /// <summary>The way into the current entry failed. It is tried again later, up to three times in all.</summary>
    /// <returns>False when it is left out for good now.</returns>
    public bool SetAside(DateTime now)
    {
        if (this.current >= entries.Count || this.aside[this.current].Times >= MostAside)
        {
            this.Skip();
            return false;
        }

        this.aside[this.current] = (this.aside[this.current].Times + 1, now + AsideFor);
        return true;
    }

    /// <summary>What failed was one duty of several that would do, and the next one is another.</summary>
    public void Forgive() => this.failuresInARow = 0;

    /// <param name="isWhole">False when the same entry goes on with the next duty, as a deep dungeon does.</param>
    public void Finish(bool success, bool isWhole = true)
    {
        var played = this.playing ?? this.current;
        this.playing = null;
        if (success)
        {
            this.Completed++;
            if (isWhole)
                this.whole++;
            this.failuresInARow = 0;
            if (played < this.aside.Length)
                this.aside[played] = default;
            // Leveling and the like end with the goal, and not with a number of runs.
            if (isWhole && played < this.left.Length && !entries[played].EndsWithGoal)
                this.left[played]--;
        }
        else
        {
            this.Failed++;
            this.failuresInARow++;
            this.failedLast = played;
        }
    }

    private bool IsLeft(int index, PlanFacts facts) => this.left[index] > 0 && !this.skipped[index] && !this.IsDone(entries[index], facts);

    private bool IsDone(PlanEntry entry, PlanFacts facts) =>
        entry is { IsRoulette: true, OnlyForBonus: true } && !facts.HasBonus((byte)entry.Id) ||
        entry.IsWeekly && facts.HasWeeklyTomestones ||
        entry.UntilItem > 0 && (facts.CountItem(entry.UntilItem) >= entry.UntilCount || facts.HasLearned(entry.UntilItem)) ||
        entry.UntilCollected && facts.IsCollected(entry.Id) ||
        rules.OnlyMissing && entry is { IsRoulette: false, IsOpen: false } && facts.IsCollected(entry.Id) ||
        entry is { IsLeveling: true, AllJobs: false, UntilLevel: > 0 } &&
        (entry.Gearset == 0 ? facts.Level : facts.LevelOf(entry.Gearset)) >= Math.Min(entry.UntilLevel, facts.MostLevel) ||
        entry is { IsLeveling: true, AllJobs: true } && !facts.HasJobToLevel(entry);

    private static bool Reached<T>(List<T> goals, bool all, Func<T, bool> reached) => goals.Count > 0 && (all ? goals.All(reached) : goals.Any(reached));

    private static PlanChoice Stop(string reason) => new(null, reason);
}
