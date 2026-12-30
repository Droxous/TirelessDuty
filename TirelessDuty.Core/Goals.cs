namespace TirelessDuty.Core;

/// <summary>When the game gives everything back.</summary>
public static class Resets
{
    private const int DailyHour = 15;
    private const int WeeklyHour = 8;

    public static DateTime NextDaily(DateTime now) => Next(now, now.Date.AddHours(DailyHour), 1);

    /// <summary>On Tuesdays.</summary>
    public static DateTime NextWeekly(DateTime now) => Next(now, now.Date.AddDays(((int)DayOfWeek.Tuesday - (int)now.DayOfWeek + 7) % 7).AddHours(WeeklyHour), 7);

    private static DateTime Next(DateTime now, DateTime reset, int days) => reset > now ? reset : reset.AddDays(days);
}

/// <summary>How much experience earlier runs gave. Every level is only looked at once, so that a long history costs no time.</summary>
public sealed class LevelRates(IReadOnlyList<RunRecord> history)
{
    /// <summary>The experience of a duty changes with the level, so only runs close to it count when there are any.</summary>
    private const int Near = 5;

    private readonly List<RunRecord> useful = [.. history.Where(x => x.Experience > 0 && x.Seconds > 0)];
    private readonly Dictionary<int, double> rates = [];

    /// <summary>How long a job takes, or null when nothing is known yet.</summary>
    /// <param name="have">The experience within the level.</param>
    /// <param name="toNext">What each level needs.</param>
    public TimeSpan? TimeFor(int level, long have, int until, Func<int, long> toNext)
    {
        if (this.useful.Count == 0)
            return null;
        var hours = 0.0;
        for (var at = level; at < until; at++)
            hours += Math.Max(toNext(at) - (at == level ? have : 0), 0) / this.RateAt(at);
        return TimeSpan.FromHours(hours);
    }

    private double RateAt(int level)
    {
        if (this.rates.TryGetValue(level, out var known))
            return known;
        var reach = Math.Max(Near, this.useful.Min(x => Math.Abs(x.Level - level)));
        var near = this.useful.Where(x => Math.Abs(x.Level - level) <= reach).ToList();
        return this.rates[level] = near.Sum(x => x.Experience) / near.Sum(x => (x.Seconds + x.Waited) / 3600.0);
    }
}

/// <summary>What earlier runs say about reaching something.</summary>
public static class GoalForecast
{
    /// <summary>How long this week's tomestones take in the duty that gives them the fastest.</summary>
    public static TimeSpan? Tomestones(int missing, DateTime now, IReadOnlyList<RunRecord> history)
    {
        if (missing <= 0)
            return TimeSpan.Zero;
        var best = history.Where(x => x is { Success: true, Tomestones: > 0 } && now - x.At < TomestoneSource.Fresh).GroupBy(x => x.Duty)
            .Select(x => (Runs: x.Average(y => (double)y.Tomestones!.Value), Time: x.Average(y => (double)y.Seconds + y.Waited)))
            .OrderByDescending(x => x.Runs / Math.Max(x.Time, 1)).Select(x => ((double, double)?)x).FirstOrDefault();
        return best is not var (each, seconds) ? null : TimeSpan.FromSeconds(Math.Ceiling(missing / each) * seconds);
    }

    /// <summary>How often an item was found in a duty, and in how many runs.</summary>
    public static (int Found, int Runs) Chance(uint duty, uint item, Memory memory, IReadOnlyList<RunRecord> history) =>
        (memory.Drops.GetValueOrDefault(duty)?.GetValueOrDefault(item) ?? 0, history.Count(x => x.Success && x.Duty == duty));
}

/// <summary>Finds the duty for the tomestones that are limited each week.</summary>
public static class TomestoneSource
{
    /// <summary>With an update other duties may give them.</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromDays(28);

    /// <summary>
    /// The game doesn't say which duty gives them. The newest ones at the highest level do, and after the first run it is known.
    /// </summary>
    public static DutyInfo? Choose(IEnumerable<DutyInfo> duties, int level, int itemLevel, Func<DutyInfo, bool> canPlay, DateTime now, IReadOnlyList<RunRecord> history)
    {
        var able = duties.Where(x => x.Kind == DutyKind.Dungeon && x.HasSupport && x.RequiredLevel == level && x.RequiredItemLevel <= itemLevel && canPlay(x))
            .OrderByDescending(x => x.RequiredItemLevel).ThenByDescending(x => x.Order).ToList();
        var known = history.Where(x => x is { Success: true, Tomestones: not null } && now - x.At < Fresh).ToLookup(x => x.Duty);
        return able.Where(x => known[x.Id].MaxBy(y => y.At) is { Tomestones: > 0 })
                   .MaxBy(x => known[x.Id].Sum(y => (double)y.Tomestones!.Value) / Math.Max(known[x.Id].Sum(y => (double)y.Seconds), 1)) ??
               able.FirstOrDefault(x => !known[x.Id].Any());
    }
}
